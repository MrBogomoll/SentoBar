using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SentoBar;

internal sealed class OfflineTranslation
{
    internal const int MaximumInputLength = 5_000;
    private const string ReadyMarker = "verified.txt";
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly SemaphoreSlim InstallGate = new(1, 1);
    private readonly string root;

    internal OfflineTranslation(string profileDirectory) =>
        root = Path.GetFullPath(Path.Combine(profileDirectory, "offline-translation"));

    internal static IReadOnlyList<OfflineTranslationPackage> Packages => OfflineTranslationAssets.Packages;
    internal static bool IsSupported => OperatingSystem.IsWindows() &&
        RuntimeInformation.OSArchitecture == Architecture.X64 && Sse41.IsSupported;

    private string RuntimePath => Path.Combine(root, OfflineTranslationAssets.RuntimeFolder);
    private string ModelPath(OfflineTranslationPackage package) => Path.Combine(root, package.Folder);

    private bool RuntimeReady => HasMarker(RuntimePath) &&
        File.Exists(Path.Combine(RuntimePath, "python.exe")) &&
        File.Exists(Path.Combine(RuntimePath, "site-packages", "ctranslate2", "ctranslate2.dll"));

    private static bool HasMarker(string path) => File.Exists(Path.Combine(path, ReadyMarker));
    private static bool ModelReady(string path) => HasMarker(path) &&
        File.Exists(Path.Combine(path, "sentencepiece.model")) &&
        File.Exists(Path.Combine(path, "model", "model.bin"));

    private static OfflineTranslationPackage? Find(string source, string target) =>
        Packages.FirstOrDefault(package =>
            string.Equals(package.SourceLanguage, source, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(package.TargetLanguage, target, StringComparison.OrdinalIgnoreCase));

    internal bool IsInstalled(string source, string target) =>
        IsSupported && Find(source, target) is { } package && RuntimeReady && ModelReady(ModelPath(package));

    internal long DownloadBytes(string source, string target)
    {
        if (!IsSupported || Find(source, target) is not { } package) return 0;
        long runtimeBytes = RuntimeReady ? 0 : OfflineTranslationAssets.Runtime.Sum(asset => asset.Bytes);
        return runtimeBytes + (ModelReady(ModelPath(package)) ? 0 : package.DownloadBytes);
    }

    internal async Task InstallAsync(string source, string target, IProgress<string>? progress, CancellationToken token)
    {
        RequirePlatform();
        var package = RequirePair(source, target);
        await InstallGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (IsInstalled(source, target)) return;
            Directory.CreateDirectory(root);
            string staging = Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(30));
            try
            {
                if (!RuntimeReady) await InstallRuntime(staging, progress, deadline.Token).ConfigureAwait(false);
                if (!ModelReady(ModelPath(package)))
                    await InstallModel(package, staging, progress, deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new IOException(Localization.Text("The offline translation download timed out. Try again."));
            }
            catch (HttpRequestException ex)
            {
                throw new IOException(Localization.Text("Could not download the offline translation pack. Check your internet connection and try again."), ex);
            }
            finally
            {
                DeleteOwnedDirectory(staging);
            }
        }
        finally
        {
            InstallGate.Release();
        }
    }

    internal async Task<string> TranslateAsync(string text, string source, string target, CancellationToken token)
    {
        RequirePlatform();
        var package = RequirePair(source, target);
        if (!IsInstalled(source, target))
            throw new InvalidOperationException(Localization.Text("Download this language pair to translate offline."));
        if (text.Length > MaximumInputLength)
            throw new ArgumentException(Localization.Format("Enter up to {0} characters for offline translation.", MaximumInputLength), nameof(text));
        if (string.IsNullOrWhiteSpace(text)) return "";

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            string translated = await RunPython(RuntimePath, Worker, ModelPath(package), text, deadline.Token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(translated)) return translated;
            throw new IOException(Localization.Text("The offline model returned an empty translation."));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new IOException(Localization.Text("Offline translation took too long. Try a shorter text."));
        }
    }

    private static void RequirePlatform()
    {
        if (!IsSupported)
            throw new PlatformNotSupportedException(Localization.Text("Offline translation requires a 64-bit Intel or AMD PC."));
    }

    private static OfflineTranslationPackage RequirePair(string source, string target) =>
        Find(source, target) ?? throw new InvalidOperationException(Localization.Text("This language pair is unavailable offline."));

    private async Task InstallRuntime(string staging, IProgress<string>? progress, CancellationToken token)
    {
        string runtime = Path.Combine(staging, "runtime");
        var assets = OfflineTranslationAssets.Runtime;
        for (int i = 0; i < assets.Count; i++)
        {
            string archive = Path.Combine(staging, "runtime.zip");
            await Download(assets[i], archive, progress, token).ConfigureAwait(false);
            string destination = i == 0 ? runtime : Path.Combine(runtime, "site-packages");
            await Task.Run(() => ExtractArchive(archive, destination, token), token).ConfigureAwait(false);
            File.Delete(archive);
        }

        // The embeddable distribution keeps library resolution independent of user Python.
        await File.WriteAllTextAsync(Path.Combine(runtime, "python313._pth"),
            "python313.zip\n.\nsite-packages\n", Utf8, token).ConfigureAwait(false);
        progress?.Report(Localization.Text("Checking the offline translation engine…"));
        try
        {
            await RunPython(runtime, "import ctranslate2, sentencepiece", null, "", token).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new IOException(Localization.Text("Could not start the offline translation engine. Check that Microsoft Visual C++ Redistributable (x64) is installed."), ex);
        }

        await File.WriteAllTextAsync(Path.Combine(runtime, ReadyMarker), OfflineTranslationAssets.RuntimeFolder, token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        PublishDirectory(runtime, RuntimePath);
    }

    private async Task InstallModel(OfflineTranslationPackage package, string staging, IProgress<string>? progress,
        CancellationToken token)
    {
        string archive = Path.Combine(staging, "model.zip");
        await Download(package.Model, archive, progress, token).ConfigureAwait(false);
        progress?.Report(Localization.Text("Installing the offline language pack…"));
        await Task.Run(() => ExtractArchive(archive, staging, token, package.Folder + "/"), token).ConfigureAwait(false);
        File.Delete(archive);

        string model = Path.Combine(staging, package.Folder);
        string sample = package.SourceLanguage == "ru" ? "Привет, мир!" : "Hello, world!";
        string result = await RunPython(RuntimePath, Worker, model, sample, token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(result))
            throw new IOException(Localization.Text("The offline model returned an empty translation."));

        await File.WriteAllTextAsync(Path.Combine(model, ReadyMarker), package.Model.Sha256, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        PublishDirectory(model, ModelPath(package));
    }

    private void PublishDirectory(string source, string destination)
    {
        DeleteOwnedDirectory(destination);
        Directory.Move(source, destination);
    }

    private void DeleteOwnedDirectory(string path)
    {
        string resolved = Path.GetFullPath(path);
        if (string.Equals(Path.GetDirectoryName(resolved), root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(resolved))
            Directory.Delete(resolved, recursive: true);
    }

    private static async Task Download(OfflineTranslationAsset asset, string destination, IProgress<string>? progress,
        CancellationToken token)
    {
        using var result = await Http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        result.EnsureSuccessStatusCode();
        if (result.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
            throw new IOException(Localization.Text("The download redirected outside HTTPS."));
        if (result.Content.Headers.ContentLength is long length && length != asset.Bytes)
            throw new IOException(Localization.Text("Download size differs from the offline translation catalog."));

        await using var source = await result.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long received = 0;
        long lastUpdate = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            received += count;
            if (received > asset.Bytes)
                throw new IOException(Localization.Text("Download exceeds its expected size."));
            hash.AppendData(buffer, 0, count);
            await target.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            long now = Environment.TickCount64;
            if (now - lastUpdate >= 250 || received == asset.Bytes)
            {
                lastUpdate = now;
                progress?.Report(Localization.Format("Downloading {0} · {1:0.0} / {2:0.0} MB",
                    asset.Title, received / 1_000_000d, asset.Bytes / 1_000_000d));
            }
        }
        if (received != asset.Bytes || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.Ordinal))
            throw new IOException(Localization.Text("Checksum verification failed. Retry the download."));
    }

    private static void ExtractArchive(string archive, string directory, CancellationToken token, string? modelFolder = null)
    {
        Directory.CreateDirectory(directory);
        string prefix = Path.GetFullPath(directory) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string name = entry.FullName;
            if (modelFolder != null && (!name.StartsWith(modelFolder, StringComparison.Ordinal) ||
                name.StartsWith(modelFolder + "stanza/", StringComparison.Ordinal))) continue;

            string path = Path.GetFullPath(Path.Combine(directory, name));
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new IOException(Localization.Text("Unsafe runtime archive path."));
            if (entry.Name.Length == 0) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path);
        }
    }

    private static async Task<string> RunPython(string runtime, string script, string? modelPath, string text, CancellationToken token)
    {
        var startInfo = new ProcessStartInfo(Path.Combine(runtime, "python.exe"))
        {
            WorkingDirectory = runtime,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8
        };
        startInfo.ArgumentList.Add("-I");
        startInfo.ArgumentList.Add("-B");
        startInfo.ArgumentList.Add("-X");
        startInfo.ArgumentList.Add("utf8");
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(script);
        if (modelPath != null) startInfo.ArgumentList.Add(modelPath);

        token.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new IOException(Localization.Text("Could not start the offline translation engine."));
        }
        catch (Win32Exception ex)
        {
            throw new IOException(Localization.Text("Could not start the offline translation engine."), ex);
        }

        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        try
        {
            await process.StandardInput.WriteAsync(text.AsMemory(), token).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            await stderr.ConfigureAwait(false);
            string translated = await stdout.ConfigureAwait(false);
            if (process.ExitCode == 0) return translated;
            throw new IOException(Localization.Text("The offline translation engine could not translate this text. Try again."));
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().ConfigureAwait(false);
                }
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }
    }

    private const string Worker = """
        import re
        import sys
        from pathlib import Path
        import ctranslate2
        import sentencepiece

        model = Path(sys.argv[1])
        tokenizer = sentencepiece.SentencePieceProcessor(model_file=str(model / "sentencepiece.model"))
        engine = ctranslate2.Translator(str(model / "model"), device="cpu", compute_type="auto",
                                      inter_threads=1, intra_threads=2)

        def chunks(tokens):
            while len(tokens) > 120:
                boundary = next((i for i in range(120, 79, -1) if tokens[i].startswith("▁")), 120)
                yield tokens[:boundary]
                tokens = tokens[boundary:]
            if tokens:
                yield tokens

        def translate_line(line):
            if not line.strip():
                return line
            sentences = re.split(r"(?<=[.!?…])\s+", line.strip())
            inputs = [chunk for sentence in sentences for chunk in chunks(tokenizer.encode(sentence, out_type=str))]
            translations = engine.translate_batch(inputs, beam_size=3, max_input_length=136,
                                                   max_decoding_length=190, max_batch_size=360, batch_type="tokens")
            return " ".join(tokenizer.decode(translation.hypotheses[0]) for translation in translations)

        text = sys.stdin.buffer.read().decode("utf-8")
        parts = re.split(r"(\r\n|\n|\r)", text)
        translated = "".join(translate_line(part) for part in parts)
        sys.stdout.buffer.write(translated.encode("utf-8"))
        """;
}
