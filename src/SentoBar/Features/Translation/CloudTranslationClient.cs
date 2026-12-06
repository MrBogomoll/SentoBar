using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SentoBar;

internal enum CloudTranslationProvider { Google, Yandex }

internal sealed record CloudTranslationCredentials(string ApiKey)
{
    public override string ToString() => nameof(CloudTranslationCredentials);
}

internal sealed record CloudTranslationResult(string Text, string? DetectedSourceLanguage);

internal static class CloudTranslationClient
{
    internal const int MaximumTextLength = 5000;

    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(25),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    internal static async Task<CloudTranslationResult> TranslateAsync(CloudTranslationProvider provider,
        CloudTranslationCredentials credentials, string text, string? sourceLanguage, string targetLanguage,
        CancellationToken cancellationToken, HttpClient? client = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) throw Error("Enter text to translate.");
        if (text.Length > MaximumTextLength) throw Error("The translation limit is 5,000 characters per request.");
        string? source = sourceLanguage?.Trim();
        if (string.IsNullOrEmpty(source) || source.Equals("auto", StringComparison.OrdinalIgnoreCase)) source = null;
        string target = targetLanguage.Trim();
        bool google = provider == CloudTranslationProvider.Google;
        int maximumCodeLength = google ? 35 : 3;
        if (!IsLanguageCode(target, maximumCodeLength) || target.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
            (source is not null && !IsLanguageCode(source, maximumCodeLength)))
            throw Error("Choose valid translation languages.");

        credentials = ValidateCredentials(provider, credentials);
        using var request = new HttpRequestMessage(HttpMethod.Post, google
            ? "https://translation.googleapis.com/language/translate/v2"
            : "https://translate.api.cloud.yandex.net/translate/v2/translate");
        var body = new Dictionary<string, object>
        {
            [google ? "q" : "texts"] = new[] { text },
            [google ? "target" : "targetLanguageCode"] = target,
            ["format"] = google ? "text" : "PLAIN_TEXT"
        };
        if (source is not null) body[google ? "source" : "sourceLanguageCode"] = source;
        if (google) request.Headers.Add("X-Goog-Api-Key", credentials.ApiKey);
        else request.Headers.Authorization = new AuthenticationHeaderValue("Api-Key", credentials.ApiKey);
        request.Content = JsonContent.Create(body);

        try
        {
            using var response = await (client ?? Client).SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw Error(await FailureMessageAsync(response, google, cancellationToken).ConfigureAwait(false));

            using var payload = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            JsonElement translations = Field(google ? Field(payload.RootElement, "data") : payload.RootElement, "translations");
            if (translations.ValueKind != JsonValueKind.Array || translations.GetArrayLength() == 0)
                throw Error("The translator returned an empty response.");
            JsonElement translation = translations[0];
            string? translatedText = StringField(translation, google ? "translatedText" : "text");
            if (string.IsNullOrWhiteSpace(translatedText)) throw Error("The translator returned an empty response.");
            return new(translatedText, StringField(translation, google ? "detectedSourceLanguage" : "detectedLanguageCode"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { throw Error("The translator took too long to respond. Try again."); }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        { throw Error("Could not reach the translator. Check your internet connection."); }
        catch (JsonException)
        { throw Error("The translator returned an unreadable response."); }
    }

    internal static CloudTranslationCredentials ValidateCredentials(CloudTranslationProvider provider, CloudTranslationCredentials credentials)
    {
        if (provider is not (CloudTranslationProvider.Google or CloudTranslationProvider.Yandex))
            throw new ArgumentOutOfRangeException(nameof(provider));
        string key = credentials.ApiKey?.Trim() ?? "";
        if (!IsApiKey(key)) throw Error("Enter a valid translation API key.");
        return new(key);
    }

    private static bool IsApiKey(string value)
    {
        if (value.Length is 0 or > 1024) return false;
        foreach (char character in value)
            if (!char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_' && character != '.') return false;
        return true;
    }

    private static bool IsLanguageCode(string code, int maximumLength)
    {
        if (code.Length < 2 || code.Length > maximumLength || !char.IsAsciiLetter(code[0]) || !char.IsAsciiLetterOrDigit(code[^1])) return false;
        foreach (char character in code)
            if (!char.IsAsciiLetterOrDigit(character) && character != '-') return false;
        return true;
    }

    private static async Task<string> FailureMessageAsync(HttpResponseMessage response, bool google, CancellationToken cancellationToken)
    {
        if (google && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden)
        {
            try
            {
                using var payload = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                JsonElement details = Field(Field(payload.RootElement, "error"), "details");
                if (details.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement detail in details.EnumerateArray())
                        switch (StringField(detail, "reason"))
                        {
                            case "API_KEY_INVALID": return "Check your Google Cloud API key.";
                            case "SERVICE_DISABLED": return "Enable Cloud Translation API in your Google Cloud project.";
                            case "BILLING_DISABLED": return "Enable billing in your Google Cloud project.";
                            case "RATE_LIMIT_EXCEEDED":
                            case "QUOTA_EXCEEDED": return "The translator's usage limit was reached. Try again later.";
                        }
            }
            catch (JsonException) { }
        }

        return response.StatusCode switch
        {
            HttpStatusCode.BadRequest => "The translator rejected the request. Check the languages and provider settings.",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The translator denied access. Check your API key and cloud project permissions.",
            HttpStatusCode.TooManyRequests => "The translator's usage limit was reached. Try again later.",
            _ => "The translator is unavailable. Try again later."
        };
    }

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string? StringField(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static InvalidOperationException Error(string message) => new(Localization.Text(message));
}
