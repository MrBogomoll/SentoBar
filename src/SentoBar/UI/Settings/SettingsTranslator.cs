using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private void TranslatorSettings()
    {
        page.Children.Add(PanelCard("Default translator", "Default translator",
            LineChoice("Default translator", "Translation service", app.Settings.TranslationProvider,
                TranslatorView.ProviderIds, TranslatorView.ProviderLabels, value => app.Settings.TranslationProvider = value)));

        var credentials = new TranslationCredentialStore(app.Store);
        var connections = PanelRows(SettingsNote("API requests use your own cloud account and may incur charges.", 12, UI.Muted));
        var advanced = PanelDisclosure("Advanced", "Advanced", connections);
        AddConnection(CloudTranslationProvider.Google, "Google Translate", "Use Google Cloud Translation API",
            "https://docs.cloud.google.com/translate/docs/setup", app.Settings.GoogleTranslationUseApi,
            value => app.Settings.GoogleTranslationUseApi = value);
        AddConnection(CloudTranslationProvider.Yandex, "Yandex Translate", "Use Yandex Cloud Translate API",
            "https://aistudio.yandex.ru/ru/docs/translate/quickstart", app.Settings.YandexTranslationUseApi,
            value => app.Settings.YandexTranslationUseApi = value);
        page.Children.Add(advanced);

        void AddConnection(CloudTranslationProvider provider, string title, string toggleLabel, string helpUrl,
            bool useApi, Action<bool> setUseApi)
        {
            var feedback = UI.Text("", 12);
            Accessibility.Live(feedback);
            var key = new PasswordBox { MaxLength = 1024, MinHeight = 32, Margin = new(0, 0, 0, 8) };
            key.SetResourceReference(StyleProperty, "GlassPanelPassword");
            key.SetResourceReference(Control.BackgroundProperty, "ControlFill");
            key.SetResourceReference(Control.BorderBrushProperty, "ControlBorder");
            key.SetResourceReference(Control.ForegroundProperty, "ControlText");
            key.SetResourceReference(PasswordBox.CaretBrushProperty, "ControlText");
            UI.LocalizedName(key, "Translation API key");
            var mode = LineToggle(toggleLabel, toggleLabel, useApi, setUseApi);
            Button remove = null!;
            var save = UI.CaptionButton("Save API key", SaveKey);
            remove = UI.CaptionButton("Remove API key", RemoveKey);
            var actions = new WrapPanel();
            actions.Children.Add(save);
            actions.Children.Add(remove);
            actions.Children.Add(UI.CaptionButton("API setup", () => OpenLink(helpUrl)));
            connections.Children.Add(PanelCard(title, title,
                UI.Caption("Translation API key", 12), key, actions, feedback, mode));
            advanced.Expanded += (_, _) => UpdateStatus();
            key.PasswordChanged += (_, _) =>
            {
                using var masked = key.SecurePassword;
                save.IsEnabled = masked.Length > 0;
            };
            save.IsEnabled = false;

            void SaveKey()
            {
                try
                {
                    credentials.Save(provider, new(key.Password));
                    key.Clear();
                    UpdateStatus();
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException)
                { Report(ex.Message, error: true); }
            }

            void RemoveKey()
            {
                try
                {
                    credentials.Delete(provider);
                    key.Clear();
                    if (mode.IsChecked == true)
                    {
                        mode.IsChecked = false;
                        setUseApi(false);
                        Save();
                    }
                    UpdateStatus();
                }
                catch (IOException ex) { Report(ex.Message, error: true); }
            }

            void UpdateStatus()
            {
                try
                {
                    remove.IsEnabled = credentials.Load(provider) is not null;
                    mode.IsEnabled = remove.IsEnabled || mode.IsChecked == true;
                    Report(Localization.Text(remove.IsEnabled ? "API key saved on this device." : "API key not configured."));
                }
                catch (IOException ex)
                {
                    remove.IsEnabled = true;
                    mode.IsEnabled = mode.IsChecked == true;
                    Report(ex.Message, error: true);
                }
            }

            void OpenLink(string url)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                { Report(Localization.Text("Could not open the link."), error: true); }
            }

            void Report(string message, bool error = false)
            {
                UI.SetStatusForeground(feedback, error);
                Accessibility.Announce(feedback, message);
            }
        }
    }
}
