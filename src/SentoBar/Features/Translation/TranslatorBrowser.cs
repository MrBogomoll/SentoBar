using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SentoBar;

internal sealed class TranslatorBrowser : Grid, IDisposable
{
    private static readonly Lazy<string> CompactLayoutScript = new(BuildCompactLayoutScript);
    private readonly Store store;
    private readonly Grid viewport = new();
    private readonly StackPanel feedback;
    private readonly TextBlock message = UI.Caption("", 13);
    private readonly Button retry;
    private WebView2CompositionControl? browser;
    private CoreWebView2? readyCore;
    private readonly string provider;
    private bool disposed;
    private ulong navigationId;

    internal TranslatorBrowser(App app, string provider)
    {
        if (provider is not ("Google" or "Yandex")) throw new ArgumentOutOfRangeException(nameof(provider));
        this.provider = provider;
        store = app.Store;
        Height = 320;
        ClipToBounds = true;
        feedback = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new(12)
        };
        Accessibility.Live(message);
        feedback.Children.Add(message);
        retry = UI.CaptionButton("Retry", () =>
        {
            ReleaseBrowser();
            UpdateVisibility();
        });
        retry.HorizontalAlignment = HorizontalAlignment.Center;
        retry.Margin = new(0, 8, 0, 0);
        feedback.Children.Add(retry);
        // The WebView forwards the click to the site first. Keep the outer ScrollViewer from taking keyboard focus afterwards.
        viewport.MouseLeftButtonDown += (_, args) => args.Handled = true;
        Children.Add(viewport);
        Children.Add(feedback);
        Loaded += (_, _) => UpdateVisibility();
        IsVisibleChanged += (_, _) => UpdateVisibility();
        Unloaded += (_, _) => UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        if (disposed) return;
        if (IsLoaded && IsVisible)
        {
            if (browser is null) _ = OpenAsync();
        }
        else if (readyCore is { } core)
            _ = SuspendWhenHiddenAsync(core);
    }

    private async Task SuspendWhenHiddenAsync(CoreWebView2 core)
    {
        // Let the composition control update its native visibility first. Showing it wakes the same document.
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (core != readyCore || IsVisible && IsLoaded) return;
        try { await core.TrySuspendAsync(); }
        catch (InvalidOperationException) { } // The controller can close during the transition.
        catch (COMException) { } // Suspension is best effort, including when a tab is reopened immediately.
    }

    private async Task OpenAsync()
    {
        var view = new WebView2CompositionControl
        {
            CreationProperties = new() { UserDataFolder = Path.Combine(store.DirectoryPath, "translator-browser") },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            AllowExternalDrop = false,
            ZoomFactor = 0.85
        };
        browser = view;
        viewport.Children.Add(view);
        ShowFeedback("Loading translator…", false);
        try
        {
            await view.EnsureCoreWebView2Async();
            if (browser != view) return;
            var core = view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(CompactLayoutScript.Value);
            if (browser != view) return;
            core.NavigationStarting += NavigationStarting;
            core.NavigationCompleted += NavigationCompleted;
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (browser == view && IsAllowed(args.Uri)) core.Navigate(args.Uri);
            };
            core.LaunchingExternalUriScheme += (_, args) => args.Cancel = true;
            core.ProcessFailed += (_, args) =>
            {
                if (browser == view && args.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                    or CoreWebView2ProcessFailedKind.RenderProcessExited)
                    ShowFeedback("Web translation is unavailable. Try again.", true);
            };
            readyCore = core;
            Navigate(core);
        }
        catch (Exception ex)
        {
            if (browser != view) return;
            store.Log(ex);
            ShowFeedback(ex is WebView2RuntimeNotFoundException
                ? "Install Microsoft Edge WebView2 Runtime to use web translation."
                : "Web translation is unavailable. Try again.", true);
        }
    }

    private static string BuildCompactLayoutScript()
    {
        static string ReadLayout(string name)
        {
            using var stream = typeof(TranslatorBrowser).Assembly.GetManifestResourceStream("SentoBar." + name)
                ?? throw new InvalidOperationException("Missing translator layout: " + name);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        // Keep consent, verification and embedded frames under the provider's control.
        return $$"""
            (() => {
                if (window !== window.top || location.protocol !== 'https:' || location.pathname !== '/') return;
                document.addEventListener('DOMContentLoaded', () => {
                    switch (location.hostname) {
                        case 'translate.google.com': {
                            {{ReadLayout("GoogleTranslatorLayout.js")}}
                            break;
                        }
                        case 'translate.yandex.ru':
                        case 'translate.yandex.com': {
                            {{ReadLayout("YandexTranslatorLayout.js")}}
                            break;
                        }
                    }
                }, {once: true});
            })();
            """;
    }

    private void Navigate(CoreWebView2 core)
    {
        navigationId = 0;
        string target = Localization.Language;
        string source = target == "en" ? "ru" : "en";
        ShowFeedback("Loading translator…", false);
        string url = provider == "Google"
            ? $"https://translate.google.com/?sl=auto&tl={target}&op=translate&hl={target}"
            : $"https://{(target == "ru" ? "translate.yandex.ru" : "translate.yandex.com")}/?lang={source}-{target}";
        core.Navigate(url);
    }

    private bool IsAllowed(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        if (provider == "Google") return uri.IdnHost is "translate.google.com" or "consent.google.com";
        if (uri.IdnHost is "translate.yandex.ru" or "translate.yandex.com") return true;
        return (uri.IdnHost is "yandex.ru" or "yandex.com" or "ya.ru")
            && (uri.AbsolutePath.StartsWith("/showcaptcha", StringComparison.Ordinal)
                || uri.AbsolutePath.StartsWith("/checkcaptcha", StringComparison.Ordinal));
    }

    private void NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
    {
        if (!IsAllowed(args.Uri))
        {
            args.Cancel = true;
            return;
        }
        navigationId = args.NavigationId;
    }

    private void NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (browser is null || args.NavigationId != navigationId) return;
        if (!args.IsSuccess)
        {
            if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                ShowFeedback("Could not load the translator. Check your connection and try again.", true);
            return;
        }
        feedback.Visibility = Visibility.Collapsed;
        viewport.Opacity = 1;
        browser.IsHitTestVisible = true;
        if (!IsVisible || !IsLoaded) UpdateVisibility();
    }

    private void ShowFeedback(string caption, bool failed)
    {
        if (browser is { } view)
        {
            viewport.Opacity = 0;
            view.IsHitTestVisible = false;
        }
        feedback.Visibility = Visibility.Visible;
        retry.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        UI.SetStatusForeground(message, failed);
        Accessibility.Announce(message, Localization.Text(caption));
    }

    private void ReleaseBrowser()
    {
        if (browser is not { } view) return;
        browser = null;
        readyCore = null;
        navigationId = 0;
        view.Dispose();
        viewport.Children.Remove(view);
    }

    public void Dispose()
    {
        disposed = true;
        ReleaseBrowser();
    }
}
