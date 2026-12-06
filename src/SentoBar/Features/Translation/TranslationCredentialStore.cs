using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SentoBar;

internal sealed class TranslationCredentialStore(Store store)
{
    internal CloudTranslationCredentials? Load(CloudTranslationProvider provider)
    {
        try
        {
            using var stream = new FileStream(PathFor(provider), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length is < 1 or > 16384) throw new IOException();
            byte[] encrypted = new byte[(int)stream.Length];
            stream.ReadExactly(encrypted);
            byte[] clear = ProtectedData.Unprotect(encrypted, Entropy(provider), DataProtectionScope.CurrentUser);
            try
            {
                var credentials = JsonSerializer.Deserialize<CloudTranslationCredentials>(clear) ?? throw new JsonException();
                return CloudTranslationClient.ValidateCredentials(provider, credentials);
            }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or InvalidOperationException)
        { throw new IOException(Localization.Text("Could not open the saved translation key. Enter it again.")); }
    }

    internal void Save(CloudTranslationProvider provider, CloudTranslationCredentials credentials)
    {
        credentials = CloudTranslationClient.ValidateCredentials(provider, credentials);
        string path = PathFor(provider);
        string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] clear = JsonSerializer.SerializeToUtf8Bytes(credentials);
        try
        {
            byte[] encrypted = ProtectedData.Protect(clear, Entropy(provider), DataProtectionScope.CurrentUser);
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(encrypted);
                stream.Flush(true);
            }
            File.Move(staged, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        { throw new IOException(Localization.Text("Could not save the translation key.")); }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
            try { File.Delete(staged); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal void Delete(CloudTranslationProvider provider)
    {
        try { File.Delete(PathFor(provider)); }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new IOException(Localization.Text("Could not remove the saved translation key.")); }
    }

    private string PathFor(CloudTranslationProvider provider) => Path.Combine(store.DirectoryPath, provider switch
    {
        CloudTranslationProvider.Google => "translation-google.protected",
        CloudTranslationProvider.Yandex => "translation-yandex.protected",
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    });

    private static byte[] Entropy(CloudTranslationProvider provider) => Encoding.UTF8.GetBytes("SentoBar.Translation:" + provider);
}
