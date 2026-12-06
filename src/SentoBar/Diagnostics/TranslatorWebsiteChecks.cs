using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SentoBar;

internal static class TranslatorWebsiteChecks
{
    // Explicit, isolated live test. Interact with the site's own text field and wait
    // for the translation to appear on screen; no translation endpoint is called here.
    internal static async Task Run(OverlayWindow overlay, ComboBox provider, string directory,
        Action<string, bool> check, Action<string> capturePanel)
    {
        await Verify("Google", "translate.google.com", "The green bicycle is under the wooden bridge.",
            ["велосипед", "деревянн", "мост"]);
        await Verify("Yandex", "translate.yandex.ru", "My purple umbrella is next to the window.",
            ["фиолетов", "зонт", "окн"]);

        async Task Verify(string id, string host, string sample, string[] expectedRoots)
        {
            WebView2CompositionControl? browser = null;
            string stage = "opening the embedded website";
            try
            {
                provider.SelectedValue = id;
                await Until(async () =>
                {
                    browser = Diagnostics.Descendants(overlay).OfType<WebView2CompositionControl>()
                        .FirstOrDefault(web => web.IsVisible && web.ActualWidth >= 100 && web.ActualHeight >= 80);
                    if (browser?.CoreWebView2 is not { } core || !Uri.TryCreate(core.Source, UriKind.Absolute, out var url))
                        return false;
                    if (url.Host == "consent.google.com" || url.AbsolutePath.Contains("captcha", StringComparison.OrdinalIgnoreCase))
                    {
                        stage = "waiting for the provider's verification or consent screen to finish; no input is sent to that screen";
                        return false;
                    }
                    return browser.IsHitTestVisible && browser.Opacity > 0 && url.Host == host
                        && await core.ExecuteScriptAsync("document.documentElement.dataset.sentobarTranslator === 'compact'") == "true";
                });
                var core = browser!.CoreWebView2;
                if (Window.GetWindow(browser) != overlay || overlay.ActivePage != "translator")
                    throw new InvalidOperationException("The website is not attached to the active translator panel.");
                if (overlay.RoutePanelWheel(-120, false, browser) || overlay.ActivePage != "translator")
                    throw new InvalidOperationException("SentoBar consumed the website's wheel event.");

                stage = "checking that the site chrome is hidden";
                string chrome = id == "Google" ? "header[role=banner],header#gb,nav[role=navigation]"
                    : "body > header.header,#footer,footer";
                bool chromeHidden = await core.ExecuteScriptAsync($$"""
                    [...document.querySelectorAll({{JsonSerializer.Serialize(chrome)}})].every(e => {
                        const box = e.getBoundingClientRect();
                        return box.width === 0 || box.height === 0 || getComputedStyle(e).visibility === 'hidden';
                    })
                    """) == "true";
                check(id + " displays the compact form without the site's header or footer", chromeHidden);

                if (TranslatorKeyboardChecks.Enabled)
                {
                    stage = "clicking the website's field and typing through Windows";
                    await TranslatorKeyboardChecks.TypeAsync(overlay, browser, sample);
                    check(id + " accepts physical-key input, Backspace and Cyrillic through the Windows keyboard route", true);
                }
                else
                {
                    stage = "focusing the website's input";
                    const string focusInput = """
                        (() => {
                            const field = [...document.querySelectorAll('textarea, [contenteditable=true], input[type=text]')]
                                .find(e => !e.readOnly && !e.disabled && e.getBoundingClientRect().width > 30 &&
                                    e.getBoundingClientRect().height > 10 && getComputedStyle(e).visibility === 'visible');
                            if (!field) return false;
                            field.focus();
                            if (field.select) field.select();
                            return document.activeElement === field;
                        })()
                        """;
                    await Until(async () => await core.ExecuteScriptAsync(focusInput) == "true");
                    stage = "typing the sample into the website";
                    await core.CallDevToolsProtocolMethodAsync("Input.insertText", JsonSerializer.Serialize(new { text = sample }));
                }
                string readInput = "document.activeElement?.value ?? document.activeElement?.textContent ?? ''";
                await Until(async () => ReadString(await core.ExecuteScriptAsync(readInput)).Contains(sample, StringComparison.Ordinal));

                stage = "waiting for Russian output";
                string readTranslation = $$"""
                    (() => {
                        const roots = {{JsonSerializer.Serialize(expectedRoots)}};
                        const lines = document.body.innerText.split(/\n+/).map(s => s.trim());
                        return lines.find(line => line.length < 200 && roots.every(root => line.toLowerCase().includes(root))) || '';
                    })()
                    """;
                string translated = "";
                await Until(async () =>
                {
                    translated = ReadString(await core.ExecuteScriptAsync(readTranslation));
                    return translated.Length > 0;
                });
                stage = "scrolling the translated result into view";
                int wheelEvents = await RevealResult(core, translated);
                check(id + " shows the short translated line immediately without scrolling the surrounding site", wheelEvents == 0);
                check($"{id} translated in the visible panel ({browser.ActualWidth:0} × {browser.ActualHeight:0}, {wheelEvents} wheel events): {sample} → {translated}", true);
                await Task.Delay(350);
                capturePanel("translator-" + id.ToLowerInvariant() + "-panel");

                stage = "checking the narrow translator layout";
                double normalWidth = browser.Width;
                try
                {
                    // The fixture uses a 520 DIP island. Exercise the same live document
                    // at the editor width available inside a 360 DIP island.
                    browser.Width = Math.Max(160, browser.ActualWidth - (520 - 360));
                    browser.UpdateLayout();
                    await Until(async () => await core.ExecuteScriptAsync("window.innerWidth < 430") == "true");
                    string sourcePicker = Picker(id, true);
                    string targetPicker = Picker(id, false);
                    // The site can finish laying out its narrow toolbar after WebView reports the new width.
                    await Until(async () => await core.ExecuteScriptAsync($$"""
                        (() => {
                            const reachable = selector => [...document.querySelectorAll(selector)].some(e => {
                                const b = e.getBoundingClientRect();
                                return b.width > 8 && b.height > 8 && b.left >= -1 && b.right <= innerWidth+1 &&
                                    getComputedStyle(e).visibility === 'visible';
                            });
                            return document.documentElement.scrollWidth <= innerWidth+1 &&
                                reachable({{JsonSerializer.Serialize(sourcePicker)}}) &&
                                reachable({{JsonSerializer.Serialize(targetPicker)}}) && reachable('textarea');
                        })()
                        """) == "true");
                    await RevealResult(core, translated);
                    check($"{id} narrow editor ({browser.ActualWidth:0} DIP) keeps both language pickers, input and translation accessible without horizontal page scroll", true);
                    await using var narrow = File.Create(Path.Combine(directory, "translator-" + id.ToLowerInvariant() + "-narrow.png"));
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, narrow);
                }
                finally
                {
                    browser.Width = normalWidth;
                    browser.UpdateLayout();
                }
                stage = "selecting English in the source language list";
                await ChooseLanguage(core, id, true, "en");
                stage = "selecting French in the output language list";
                await ChooseLanguage(core, id, false, "fr");
                string[] frenchWords = id == "Google" ? ["vélo", "pont"] : ["parapluie", "fenêtre"];
                await Until(async () => await core.ExecuteScriptAsync($$"""
                    document.body.innerText.split(/\n+/).some(line =>
                        {{JsonSerializer.Serialize(frenchWords)}}.every(word => line.toLowerCase().includes(word)))
                    """) == "true");
                stage = "selecting Russian in the output language list";
                await ChooseLanguage(core, id, false, "ru");
                await Until(async () => ReadString(await core.ExecuteScriptAsync(readTranslation)).Length > 0);
                check(id + " can select English and switch the output from French back to Russian", true);
            }
            catch (Exception ex)
            {
                check($"{id} live translation failed while {stage}: {ex.Message}", false);
            }
            finally
            {
                if (browser?.CoreWebView2 is { } core)
                {
                    // This test uses a newly created diagnostic profile and synthetic text only.
                    string prefix = Path.Combine(directory, "translator-" + id.ToLowerInvariant());
                    try
                    {
                        string page = await core.ExecuteScriptAsync("({url:location.href,title:document.title,content:(document.body?.innerText??'').slice(0,6000)})");
                        await File.WriteAllTextAsync(prefix + "-page.json", page);
                        await using var file = File.Create(prefix + "-web.png");
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
                    }
                    catch (Exception ex) { check(id + " evidence capture: " + ex.Message, false); }
                }
            }
        }
    }

    private static string ReadString(string json) => JsonSerializer.Deserialize<string>(json) ?? "";

    private static string Picker(string provider, bool source) => provider == "Google"
        ? source ? "[role=main] [jsname=k0o5Tb]" : "[role=main] [jsname=SDXlTc]"
        : source ? "#srcLangButton" : "#dstLangButton";

    internal static async Task ChooseLanguage(CoreWebView2 core, string provider, bool source, string code)
    {
        string picker = Picker(provider, source);
        string option = provider == "Google" ? $"[role=listbox] [role=option][data-language-code='{code}']"
            : $"{(source ? "#srcLangSelect" : "#dstLangSelect")}[aria-hidden=false] [data-lang-element][data-value='{code}']";
        // A pending translation can return focus to the editor and close a just-opened
        // language picker. Allow its transition to settle, then reopen it if needed.
        var lastOpen = new Stopwatch();
        await Until(async () =>
        {
            if (await TryClick(option, true)) return true;
            if ((!lastOpen.IsRunning || lastOpen.ElapsedMilliseconds > 1500) && await TryClick(picker, false))
                lastOpen.Restart();
            return false;
        });
        string selected = code switch { "en" => "английск", "fr" => "французск", _ => "русск" };
        // Website selectors expose the selected name or encode it in their public,
        // shareable URL. Wait for the list to close before using the next selector.
        await Until(async () => await core.ExecuteScriptAsync($$"""
            (() => {
                const picker = {{JsonSerializer.Serialize(picker)}};
                const url = new URL(location.href);
                const selection = url.searchParams.get({{JsonSerializer.Serialize(provider == "Google" ? source ? "sl" : "tl" : source ? "source_lang" : "target_lang")}});
                const menuOpen = [...document.querySelectorAll({{JsonSerializer.Serialize(option)}})].some(e =>
                    e.getBoundingClientRect().height > 0 && getComputedStyle(e).visibility === 'visible');
                return !menuOpen && (selection === {{JsonSerializer.Serialize(code)}} || !selection &&
                    [...document.querySelectorAll(picker)].some(e =>
                        e.getBoundingClientRect().width > 0 && ((e.innerText || '') + ' ' + (e.getAttribute('aria-label') || ''))
                        .toLowerCase().includes({{JsonSerializer.Serialize(selected)}})));
            })()
            """) == "true");

        async Task<bool> TryClick(string selector, bool inList)
        {
            string click = $$"""
                (() => {
                    for (const e of document.querySelectorAll({{JsonSerializer.Serialize(selector)}})) {
                        if (!e.offsetWidth || !e.offsetHeight || getComputedStyle(e).visibility !== 'visible') continue;
                        if ({{(inList ? "true" : "false")}}) e.scrollIntoView({block:'nearest',inline:'nearest'});
                        const b = e.getBoundingClientRect();
                        const hit = document.elementFromPoint(b.left+b.width/2,b.top+b.height/2);
                        if (!hit || !e.contains(hit)) continue;
                        e.click();
                        return true;
                    }
                    return false;
                })()
                """;
            return await core.ExecuteScriptAsync(click) == "true";
        }
    }

    private sealed record ResultPosition(bool Visible, double X, double Y, double DeltaY);

    private static async Task<int> RevealResult(CoreWebView2 core, string translation)
    {
        string measure = $$"""
            (() => {
                const normalize = s => s.replace(/\s+/g,' ').trim();
                const wanted = normalize({{JsonSerializer.Serialize(translation)}});
                const match = [...document.querySelectorAll('span,div,p,output')]
                    .filter(e => e.childElementCount < 15 && normalize(e.innerText || '') === wanted)
                    .filter(e => e.getBoundingClientRect().width > 0 && e.getBoundingClientRect().height > 0)
                    .sort((a,b) => a.getBoundingClientRect().height - b.getBoundingClientRect().height)[0];
                if (!match) return null;
                const rect = match.getBoundingClientRect();
                // Use a point on real text, rather than the center of a wrapped inline
                // element's bounding box which can lie in the gap between its lines.
                const range = document.createRange();
                range.selectNodeContents(match);
                const line = [...range.getClientRects()].find(r => r.width > 4 && r.height > 4) || rect;
                const x = Math.max(4, Math.min(innerWidth - 8, line.x + line.width/2));
                const y = line.y + line.height/2;
                const hit = document.elementFromPoint(x,y);
                const visible = rect.top >= -1 && rect.bottom <= innerHeight+1 && !!hit &&
                    (match.contains(hit) || hit.contains(match));
                const delta = rect.bottom > innerHeight || (rect.top >= innerHeight/2 && !visible) ? 135 : -100;
                return {Visible:visible,X:x,Y:Math.round(innerHeight*.72),DeltaY:delta};
            })()
            """;
        for (int count = 0; count <= 16; count++)
        {
            var position = JsonSerializer.Deserialize<ResultPosition>(await core.ExecuteScriptAsync(measure));
            if (position == null) throw new InvalidOperationException("Translated line could not be located on the page.");
            if (position.Visible) return count;
            if (count == 16) break;
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", JsonSerializer.Serialize(new
            {
                type = "mouseWheel", x = position.X, y = position.Y, deltaX = 0, deltaY = position.DeltaY
            }));
            await Task.Delay(180);
        }
        throw new InvalidOperationException("The website's translated line could not be exposed with the wheel.");
    }

    private static async Task Until(Func<Task<bool>> condition)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(35))
        {
            if (await condition()) return;
            await Task.Delay(250);
        }
        throw new TimeoutException("Timed out after 35 seconds.");
    }
}
