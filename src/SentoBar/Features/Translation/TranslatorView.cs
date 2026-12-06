using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace SentoBar;

internal sealed class TranslatorView : StackPanel, IDisposable
{
    internal static readonly string[] ProviderIds = ["Offline", "Google", "Yandex"];
    internal static readonly string[] ProviderLabels = ["Offline translation", "Google Translate", "Yandex Translate"];
    private static readonly string[] OnlineLanguages =
        ["ar", "zh", "cs", "nl", "en", "fr", "de", "hi", "id", "it", "ja", "ko", "pl", "pt", "ru", "es", "tr", "uk"];

    private sealed record Choice(string Id, string Label)
    {
        public override string ToString() => Label;
    }
    private readonly App app;
    private readonly Action resize;
    private readonly OfflineTranslation offline;
    private readonly TranslationCredentialStore credentials;
    private readonly ComboBox provider = new(), source = new(), target = new();
    private readonly TextBox input = Editor("Text to translate"), result = Editor("Translation result", readOnly: true);
    private readonly TextBlock notice = UI.Caption("", 12);
    private readonly StackPanel nativeEditor = new();
    private readonly Dictionary<string, TranslatorBrowser> websites = new();
    private TranslatorBrowser? browser;
    internal FrameworkElement? BrowserViewport => browser;
    private readonly Button swap, submit, copy, download;
    private CancellationTokenSource? active;
    private string defaultProvider;

    internal TranslatorView(App app, Action resize)
    {
        this.app = app;
        this.resize = resize;
        offline = new(app.Store.DirectoryPath);
        credentials = new(app.Store);
        defaultProvider = app.Settings.TranslationProvider;

        var heading = new DockPanel { Margin = new(0, 0, 0, 8) };
        var settings = Icons.Button("settings", Localization.Text("Translator settings"), () => app.ShowSettings("Translator"), false, 28);
        settings.Margin = new(0);
        DockPanel.SetDock(settings, Dock.Right);
        heading.Children.Add(settings);
        heading.Children.Add(UI.Heading(Localization.Text("Translator"), 17));
        Children.Add(heading);

        Configure(provider, "Translation service");
        provider.ItemsSource = ProviderIds.Select((id, i) => new Choice(id, Localization.Text(ProviderLabels[i]))).ToArray();
        provider.SelectedValue = defaultProvider;
        provider.Margin = new(0, 0, 0, 8);
        Children.Add(provider);
        Children.Add(nativeEditor);
        Configure(source, "Source language");
        Configure(target, "Target language");
        swap = UI.CaptionButton("Swap languages", SwapLanguages);
        swap.Content = "⇄";
        swap.ToolTip = Localization.Text("Swap languages");
        swap.Margin = new(6, 0, 6, 0);
        swap.Padding = new(8, 0, 8, 0);
        var languages = new Grid { Margin = new(0, 0, 0, 8) };
        languages.ColumnDefinitions.Add(new());
        languages.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        languages.ColumnDefinitions.Add(new());
        Grid.SetColumn(swap, 1);
        Grid.SetColumn(target, 2);
        languages.Children.Add(source);
        languages.Children.Add(swap);
        languages.Children.Add(target);
        nativeEditor.Children.Add(languages);

        input.MaxLength = CloudTranslationClient.MaximumTextLength;
        var inputLabel = UI.Caption("Text to translate", 12, UI.Muted);
        inputLabel.Margin = new(0, 0, 0, 4);
        nativeEditor.Children.Add(inputLabel);
        nativeEditor.Children.Add(input);
        submit = UI.CaptionButton("Translate", () =>
        {
            if (active is not null) active.Cancel();
            else _ = TranslateAsync();
        });
        copy = UI.CaptionButton("Copy translation", CopyResult);
        download = UI.CaptionButton("Download language package", () => _ = DownloadAsync());
        var actions = new WrapPanel { Margin = new(0, 7, 0, 4) };
        foreach (var button in new[] { submit, copy, download })
        {
            button.Margin = new(0, 0, 6, 4);
            button.MinHeight = 28;
            actions.Children.Add(button);
        }
        nativeEditor.Children.Add(actions);
        result.Visibility = Visibility.Collapsed;
        nativeEditor.Children.Add(result);
        notice.Margin = new(0, 4, 0, 0);
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        nativeEditor.Children.Add(notice);

        ConfigureLanguages(IsOffline ? "en" : "auto", "ru");
        provider.SelectionChanged += (_, _) =>
        {
            result.Clear();
            result.Visibility = Visibility.Collapsed;
            ConfigureLanguages(Source, Target);
            UpdateProviderView();
        };
        source.SelectionChanged += (_, _) => Refresh();
        target.SelectionChanged += (_, _) => Refresh();
        input.TextChanged += (_, _) => UpdateControls();
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            if (active is null && CanTranslate) _ = TranslateAsync();
        };
        Loaded += (_, _) =>
        {
            app.SettingsChanged += ApplyDefault;
            ApplyDefault();
        };
        Unloaded += (_, _) =>
        {
            app.SettingsChanged -= ApplyDefault;
            active?.Cancel();
        };
        GlassDockAppearance.ApplyControls(this);
        Refresh();
        UpdateProviderView();
    }

    private bool IsOffline => (string?)provider.SelectedValue == "Offline";
    private CloudTranslationProvider CloudProvider => (string?)provider.SelectedValue == "Yandex" ? CloudTranslationProvider.Yandex : CloudTranslationProvider.Google;
    private string Source => (string?)source.SelectedValue ?? "";
    private string Target => (string?)target.SelectedValue ?? "";
    private bool HasPair => Target.Length > 0 && Source != Target;
    private bool CanTranslate => HasPair && !string.IsNullOrWhiteSpace(input.Text) &&
        (!IsOffline || OfflineTranslation.IsSupported && offline.IsInstalled(Source, Target));

    private static TextBox Editor(string name, bool readOnly = false)
    {
        var editor = UI.CaptionInput(name, "");
        editor.AcceptsReturn = true;
        editor.IsReadOnly = readOnly;
        editor.TextWrapping = TextWrapping.Wrap;
        editor.VerticalContentAlignment = VerticalAlignment.Top;
        editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        editor.MinHeight = 52;
        editor.MaxHeight = 124;
        editor.Margin = new(0);
        return editor;
    }

    private static void Configure(ComboBox selector, string name)
    {
        UI.LocalizedName(selector, name);
        selector.DisplayMemberPath = nameof(Choice.Label);
        selector.SelectedValuePath = nameof(Choice.Id);
        selector.MinHeight = 30;
    }

    private static Choice LanguageChoice(string code) =>
        new(code, CultureInfo.GetCultureInfo(code).NativeName);

    private void ConfigureLanguages(string oldSource, string oldTarget)
    {
        string[] codes = IsOffline
            ? OfflineTranslation.Packages.Select(p => p.SourceLanguage).Distinct().ToArray()
            : OnlineLanguages;
        var languages = codes.Select(LanguageChoice).OrderBy(l => l.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
        source.ItemsSource = IsOffline ? languages : [new Choice("auto", Localization.Text("Detect language")), .. languages];
        target.ItemsSource = languages;
        source.SelectedValue = codes.Contains(oldSource) || oldSource == "auto" && !IsOffline ? oldSource : IsOffline ? "en" : "auto";
        target.SelectedValue = codes.Contains(oldTarget) ? oldTarget : "ru";
        if (Source == Target && IsOffline) target.SelectedValue = Source == "ru" ? "en" : "ru";
        Refresh();
    }

    private void SwapLanguages()
    {
        string oldSource = Source;
        source.SelectedValue = Target;
        target.SelectedValue = oldSource;
    }

    private void ApplyDefault()
    {
        if (active is not null) return;
        if (defaultProvider != app.Settings.TranslationProvider)
        {
            defaultProvider = app.Settings.TranslationProvider;
            provider.SelectedValue = defaultProvider;
        }
        UpdateProviderView();
    }

    private void UpdateProviderView()
    {
        string? selected = provider.SelectedValue as string;
        bool useWebsite = selected switch
        {
            "Google" => !app.Settings.GoogleTranslationUseApi,
            "Yandex" => !app.Settings.YandexTranslationUseApi,
            _ => false
        };
        TranslatorBrowser? next = null;
        if (useWebsite && !websites.TryGetValue(selected!, out next))
        {
            next = new TranslatorBrowser(app, selected!) { Visibility = Visibility.Collapsed };
            websites.Add(selected!, next);
            Children.Add(next);
        }
        if (next == browser) return;
        if (browser is not null) browser.Visibility = Visibility.Collapsed;
        browser = next;
        nativeEditor.Visibility = useWebsite ? Visibility.Collapsed : Visibility.Visible;
        if (browser is not null) browser.Visibility = Visibility.Visible;
        RequestResize();
    }

    public void Dispose()
    {
        app.SettingsChanged -= ApplyDefault;
        active?.Cancel();
        foreach (var website in websites.Values) website.Dispose();
    }

    private void Refresh()
    {
        if (active is not null) return;
        UpdateControls();
        string text = "";
        if (IsOffline && !OfflineTranslation.IsSupported) text = Localization.Text("Offline translation is available on Windows x64.");
        else if (IsOffline && HasPair && !offline.IsInstalled(Source, Target))
        {
            long bytes = offline.DownloadBytes(Source, Target);
            if (bytes > 0) text = Localization.Format("Download for this direction: {0:0.#} MB", bytes / 1_000_000d);
        }
        else if (Source.Length > 0 && Source == Target) text = Localization.Text("Choose two different languages.");
        SetNotice(text);
    }

    private void UpdateControls()
    {
        bool busy = active is not null;
        provider.IsEnabled = source.IsEnabled = target.IsEnabled = !busy;
        input.IsReadOnly = busy;
        swap.IsEnabled = !busy && HasPair && Source != "auto";
        submit.IsEnabled = busy || CanTranslate;
        string caption = busy ? "Cancel" : "Translate";
        submit.Content = Localization.Text(caption);
        UI.LocalizedName(submit, caption);
        copy.IsEnabled = !busy && result.Text.Length > 0;
        copy.Visibility = result.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool packageNeeded = IsOffline && HasPair && OfflineTranslation.IsSupported &&
            !offline.IsInstalled(Source, Target) && offline.DownloadBytes(Source, Target) > 0;
        download.Visibility = packageNeeded ? Visibility.Visible : Visibility.Collapsed;
        download.IsEnabled = !busy;
    }

    private async Task DownloadAsync()
    {
        string from = Source, to = Target;
        await RunAsync("Downloading translation files…", async token =>
        {
            var progress = new Progress<string>(text => { if (!token.IsCancellationRequested) SetNotice(text); });
            await offline.InstallAsync(from, to, progress, token);
            return Localization.Text("Language package installed.");
        });
    }

    private async Task TranslateAsync()
    {
        string from = Source, to = Target, text = input.Text;
        await RunAsync("Translating…", async token =>
        {
            result.Clear();
            result.Visibility = Visibility.Collapsed;
            string translated;
            if (IsOffline) translated = await offline.TranslateAsync(text, from, to, token);
            else
            {
                var saved = credentials.Load(CloudProvider);
                if (saved is null) return Localization.Text("Add an API key in Translator settings.");
                var response = await CloudTranslationClient.TranslateAsync(CloudProvider, saved, text, from, to, token);
                translated = response.Text;
            }
            token.ThrowIfCancellationRequested();
            result.Text = translated;
            result.Visibility = Visibility.Visible;
            RequestResize();
            return "";
        });
    }

    private async Task RunAsync(string activity, Func<CancellationToken, Task<string>> action)
    {
        if (active is not null) return;
        using var operation = new CancellationTokenSource();
        active = operation;
        UpdateControls();
        SetNotice(Localization.Text(activity));
        try { SetNotice(await action(operation.Token)); }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { SetNotice(Localization.Text("Cancelled.")); }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException)
        {
            SetNotice(ex.Message, error: true);
        }
        catch (Exception)
        {
            SetNotice(Localization.Text("Translation could not finish. Try again."), error: true);
        }
        finally
        {
            active = null;
            ApplyDefault();
            UpdateControls();
        }
    }

    private void CopyResult()
    {
        try { Clipboard.SetText(result.Text); SetNotice(Localization.Text("Translation copied.")); }
        catch (System.Runtime.InteropServices.ExternalException)
        { SetNotice(Localization.Text("The clipboard is busy. Try again."), error: true); }
    }

    private void SetNotice(string text, bool error = false)
    {
        var visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (notice.Text == text && notice.Visibility == visibility) return;
        UI.SetStatusForeground(notice, error);
        notice.Visibility = visibility;
        Accessibility.Announce(notice, text);
        RequestResize();
    }

    private void RequestResize()
    {
        if (IsLoaded && IsVisible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (IsLoaded && IsVisible) resize();
        }));
    }
}
