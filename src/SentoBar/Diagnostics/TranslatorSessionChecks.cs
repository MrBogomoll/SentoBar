using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SentoBar;

internal static class TranslatorSessionChecks
{
    private sealed record Example(string Provider, string Host, string Text, string[] FrenchWords);

    internal static async Task Run(OverlayWindow overlay, Action<string, bool> check)
    {
        Example[] examples =
        [
            new("Google", "translate.google.com", "The green bicycle is under the wooden bridge.", ["vélo", "pont"]),
            new("Yandex", "translate.yandex.ru", "My purple umbrella is next to the window.", ["parapluie", "fenêtre"])
        ];
        ComboBox Provider() => Diagnostics.Descendants(overlay).OfType<ComboBox>()
            .Single(c => c.IsVisible && UI.Identity(c) == "Translation service");

        async Task<CoreWebView2> Ready(Example example)
        {
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(35))
            {
                var web = Diagnostics.Descendants(overlay).OfType<WebView2CompositionControl>()
                    .FirstOrDefault(w => w.IsVisible && w.IsHitTestVisible &&
                        w.CoreWebView2 is { } c && Uri.TryCreate(c.Source, UriKind.Absolute, out var u) &&
                        u.Host == example.Host && u.AbsolutePath == "/");
                if (web?.CoreWebView2 is { } core &&
                    await core.ExecuteScriptAsync("document.documentElement.dataset.sentobarTranslator === 'compact'") == "true")
                    return core;
                await Task.Delay(150);
            }
            throw new TimeoutException("The selected provider did not present its translation form.");
        }

        async Task Seed(Example example)
        {
            Provider().SelectedValue = example.Provider;
            var core = await Ready(example);
            await TranslatorWebsiteChecks.ChooseLanguage(core, example.Provider, true, "en");
            await TranslatorWebsiteChecks.ChooseLanguage(core, example.Provider, false, "fr");
            string selector = example.Provider == "Google" ? "[role=main] textarea" : "#textarea";
            if (await core.ExecuteScriptAsync($$"""
                (() => {
                    const input = document.querySelector({{JsonSerializer.Serialize(selector)}});
                    if (!input) return false;
                    input.focus(); input.select();
                    return document.activeElement === input;
                })()
                """) != "true") throw new InvalidOperationException("The provider's editor is not ready.");
            await core.CallDevToolsProtocolMethodAsync("Input.insertText", JsonSerializer.Serialize(new { text = example.Text }));
            if (!await HasTranslation(core, example, TimeSpan.FromSeconds(35)))
                throw new TimeoutException("The provider did not produce the initial English-to-French translation.");
        }

        // Give each provider a different real translation before returning to it.
        foreach (var example in examples) await Seed(example);
        foreach (var example in examples)
        {
            Provider().SelectedValue = example.Provider;
            async Task Verify(string action, bool reseed)
            {
                bool selected = (string?)Provider().SelectedValue == example.Provider;
                bool retained = selected && await HasTranslation(await Ready(example), example, TimeSpan.FromSeconds(8));
                check($"{example.Provider} retains its service, English-to-French languages, source text and translated result after {action}", retained);
                // A failed step must not leave the following reproduction starting with an empty form.
                if (!retained && reseed) await Seed(example);
            }
            await Verify("switching between providers", true);
            Provider().SelectedValue = "Offline";
            await Task.Delay(100);
            if (Diagnostics.Descendants(overlay).OfType<WebView2CompositionControl>().Any(w => w.IsVisible))
                throw new InvalidOperationException("The website remained visible in offline mode.");
            Provider().SelectedValue = example.Provider;
            await Verify("switching to offline translation and back", true);
            overlay.SelectPage("media", false);
            await Task.Delay(300);
            if (overlay.ActivePage != "media") throw new InvalidOperationException("Did not leave the translator tab.");
            overlay.SelectPage("translator", false);
            await Verify("leaving the translator tab and returning", true);
            overlay.ShowCommands(false);
            var back = Diagnostics.Descendants(overlay).OfType<Button>().Single(b =>
                b.IsVisible && b.Content?.ToString() == Localization.Text("Back"));
            back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Verify("rebuilding the widget tree through the command bar", true);
            overlay.Collapse();
            var wait = Stopwatch.StartNew();
            while (wait.Elapsed < TimeSpan.FromSeconds(4) &&
                Diagnostics.Descendants(overlay).OfType<TranslatorView>().Any(v => v.IsVisible))
                await Task.Delay(50);
            if (overlay.IsExpanded || Diagnostics.Descendants(overlay).OfType<TranslatorView>().Any(v => v.IsVisible))
                throw new InvalidOperationException("The translator panel did not finish closing.");
            overlay.Reveal(false);
            await Verify("fully closing and reopening the island", false);
        }
    }

    private static async Task<bool> HasTranslation(CoreWebView2 core, Example example, TimeSpan timeout)
    {
        string script = $$"""
            (() => {
                const params = new URLSearchParams(location.search);
                const google = location.hostname === 'translate.google.com';
                const text = document.querySelector(google ? '[role=main] textarea' : '#textarea')?.value;
                const yandexPair = (params.get('lang') || '').split('-');
                const from = google ? params.get('sl') : params.get('source_lang') || yandexPair[0];
                const to = google ? params.get('tl') : params.get('target_lang') || yandexPair[1];
                const words = {{JsonSerializer.Serialize(example.FrenchWords)}};
                const hasOutput = document.body.innerText.toLowerCase().split(/\n+/).some(line =>
                    words.every(word => line.includes(word)));
                return text === {{JsonSerializer.Serialize(example.Text)}} && from === 'en' && to === 'fr' && hasOutput;
            })()
            """;
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < timeout)
        {
            if (await core.ExecuteScriptAsync(script) == "true") return true;
            await Task.Delay(200);
        }
        return false;
    }
}
