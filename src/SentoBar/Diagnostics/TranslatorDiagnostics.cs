using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

internal static class TranslatorDiagnostics
{
    internal static async Task Run(App app, OverlayWindow overlay, Action<string, bool> check,
        Action<string> capturePanel, Action<FrameworkElement,string> capture)
    {
        app.Settings.UiLanguage = "ru";
        app.Settings.ReduceMotion = true;
        app.Settings.CompactLayout = true;
        app.Settings.PanelWidth = 520;
        app.Settings.PanelMaxHeight = 520;
        if (TranslatorKeyboardChecks.Enabled) app.Settings.Horizontal = 14;
        app.Settings.TranslationProvider = "Offline";
        app.Settings.Normalize();
        app.ChangeSettings();
        overlay.Reveal(false);
        overlay.SelectPage("translator", false);
        await Task.Delay(150);

        var view = Diagnostics.Descendants(overlay).OfType<TranslatorView>().Single(v => v.IsVisible);
        T Find<T>(DependencyObject root, string id) where T : Control =>
            Diagnostics.LogicalDescendants(root).OfType<T>().Single(element => UI.Identity(element) == id);
        var selector = Find<ComboBox>(view, "Translation service");
        var download = Find<Button>(view, "Download language package");
        check("Translator opens through the actual dock tab", overlay.ActivePage == "translator" && selector.Items.Count == 3);
        bool packInstalled = new OfflineTranslation(app.Store.DirectoryPath).IsInstalled("en", "ru");
        check("Download is offered when this PC supports an uninstalled language pair",
            download.IsVisible == (OfflineTranslation.IsSupported && !packInstalled));
        capturePanel("translator-widget");

        check("Google and Yandex use websites by default", !app.Settings.GoogleTranslationUseApi && !app.Settings.YandexTranslationUseApi);
        string[] args = Environment.GetCommandLineArgs();
        if (packInstalled)
        {
            Find<TextBox>(view, "Text to translate").Text = "The red bicycle is near the house.";
            var output = Find<TextBox>(view, "Translation result");
            Find<Button>(view, "Translate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var timer = Stopwatch.StartNew();
            while (output.Text.Length == 0 && timer.Elapsed < TimeSpan.FromSeconds(90)) await Task.Delay(200);
            check("Offline language package translated in the native widget: " + output.Text,
                output.IsVisible && output.Text.Contains("велосипед", StringComparison.OrdinalIgnoreCase));
            capturePanel("translator-offline-result");
        }
        else if (args.Contains("--translator-offline-live"))
            check("English-to-Russian offline runtime and language pack installed in fixture", false);
        if (args.Contains("--translator-web-live") && args.Contains("--isolated-diagnostics"))
        {
            if (args.Contains("--translator-session-live"))
            {
                await TranslatorSessionChecks.Run(overlay, check);
                return;
            }
            string directory = args[Array.IndexOf(args, "--diagnostics") + 1];
            await TranslatorWebsiteChecks.Run(overlay, selector, directory, check, capturePanel);
            selector.SelectedValue = "Offline";
        }
        app.Settings.GoogleTranslationUseApi = true;
        app.Settings.YandexTranslationUseApi = true;
        selector.SelectedValue = "Yandex";
        var input = Find<TextBox>(view, "Text to translate");
        input.Text = "Проверка перевода";
        var submit = Find<Button>(view, "Translate");
        submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check("Optional API mode requests a key without sending text", Diagnostics.LogicalDescendants(view).OfType<TextBlock>()
            .Any(text => text.Text == Localization.Text("Add an API key in Translator settings.")));
        check("Temporary provider changes leave the default unchanged", app.Settings.TranslationProvider == "Offline");

        var settings = new SettingsWindow(app) { ShowActivated = false };
        try
        {
            settings.Show();
            settings.OpenCategory("Translator");
            await Task.Delay(100);
            var keys = Diagnostics.LogicalDescendants(settings).OfType<PasswordBox>().ToList();
            var advanced = Find<Expander>(settings, "Advanced");
            check("API keys are hidden when opening settings", !advanced.IsExpanded && keys.Count == 2 && keys.All(key => !key.IsVisible));
            advanced.IsExpanded = true;
            settings.UpdateLayout();
            check("Advanced reveals both providers' API keys", keys.Count == 2 && keys.All(key => key.IsVisible));
            advanced.IsExpanded = false;
            var preferred = Find<ComboBox>(settings, "Default translator");
            preferred.SelectedIndex = Array.IndexOf(TranslatorView.ProviderIds, "Google");
            settings.FlushPendingSettings();
            check("Settings persists the chosen default translator", app.Store.Load<Settings>("settings").TranslationProvider == "Google");
            capture(settings,"translator-settings");
        }
        finally { settings.Close(); }
        overlay.OpenFeaturePage("translator");
        await Task.Delay(100);
        view = Diagnostics.Descendants(overlay).OfType<TranslatorView>().Single(v => v.IsVisible);
        check("Translator uses the new default when reopened", (string?)Find<ComboBox>(view, "Translation service").SelectedValue == "Google");
    }
}
