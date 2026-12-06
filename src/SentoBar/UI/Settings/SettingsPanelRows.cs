using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private static StackPanel PanelRows(params UIElement[] elements)
    {
        var stack = new StackPanel();
        foreach (var element in elements)
        {
            if (element is FrameworkElement { Parent: Panel parent }) parent.Children.Remove(element);
            else if (element is FrameworkElement { Parent: Expander disclosure }) disclosure.Content = null;
            stack.Children.Add(element);
        }
        return stack;
    }

    private Border PanelCard(string key, string title, params UIElement[] children)
    {
        var label = UI.Caption(title, 15);
        label.FontFamily = SettingsTheme.Display;
        label.FontWeight = FontWeights.SemiBold;
        label.Margin = new Thickness(0, 1, 0, 6);
        var content = PanelRows(label);
        foreach (var child in children) content.Children.Add(child);
        var card = new Border
        {
            Uid = "CompactSettingsCard", Tag = key, Child = content,
            Background = Accessibility.HighContrast ? SystemColors.WindowBrush : SettingsTheme.Card,
            BorderBrush = SettingsTheme.LineSoft, BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 13, 18, 13), Margin = new Thickness(0, 0, 0, 11)
        };
        card.SetResourceReference(Border.CornerRadiusProperty, "SettingsCardRadius");
        return card;
    }

    private Expander PanelDisclosure(string key, string title, UIElement body, Func<string>? summary = null)
    {
        if (body is FrameworkElement { Parent: Expander old }) old.Content = null;
        else if (body is FrameworkElement { Parent: Panel parent }) parent.Children.Remove(body);
        var header = new DockPanel();
        var disclosure = new Expander { Tag = key, Header = header, Content = body };
        disclosure.SetResourceReference(StyleProperty, "PanelSettingsDisclosure");
        UI.LocalizedName(disclosure, key);
        if (summary != null)
        {
            var value = UI.Text(summary(), 13, UI.Muted);
            value.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(value, Dock.Right);
            header.Children.Add(value);
            void Refresh() => value.Text = summary();
            disclosure.Loaded += (_, _) => { app.SettingsChanged += Refresh; Refresh(); };
            disclosure.Unloaded += (_, _) => app.SettingsChanged -= Refresh;
            disclosure.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => Refresh()));
            disclosure.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => Refresh()));
            disclosure.AddHandler(RangeBase.ValueChangedEvent, new RoutedPropertyChangedEventHandler<double>((_, _) => Refresh()));
        }
        header.Children.Add(UI.Caption(title, 14));
        return disclosure;
    }

    private Grid LineChoice(string key, string label, string value, string[] values, string[] labels, Action<string> changed)
    {
        var box = new ComboBox { ItemsSource = labels, FontSize = 14, MinHeight = 30, SelectedIndex = Math.Max(0, Array.IndexOf(values, value)) };
        UI.LocalizedName(box, key);
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0) return;
            changed(values[box.SelectedIndex]);
            Save();
        };
        var measure = new TextBlock { FontFamily = FontFamily, FontSize = 14 * Accessibility.TextScale };
        double width = 94;
        foreach (string option in labels)
        {
            measure.Text = Localization.Text(option);
            measure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(width, Math.Ceiling(measure.DesiredSize.Width) + 48);
        }
        var row = SettingRow(UI.Caption(label, 14), box, Math.Min(width, 280));
        row.MinHeight = 36;
        row.Margin = new Thickness(0);
        return row;
    }

    private CheckBox LineToggle(string key, string label, bool value, Action<bool> changed)
    {
        var toggle = new CheckBox { Content = UI.Caption(label, 14), IsChecked = value, MinHeight = 36, Margin = new Thickness(0) };
        UI.LocalizedName(toggle, key);
        System.Windows.Automation.AutomationProperties.SetHelpText(toggle, Localization.Text(SettingDescription(key)));
        toggle.Click += (_, _) => { changed(toggle.IsChecked == true); Save(); };
        return toggle;
    }

    private StackPanel PanelSlider(string key, string label, double value, double min, double max, Action<double> change, string unit, double step = 1, Func<double>? currentValue = null)
    {
        var body = new StackPanel();
        AddSlider(body, key, value, min, max, change, unit, step, label, currentValue);
        return body;
    }

    private static Visibility ShowWhen(bool active) => active ? Visibility.Visible : Visibility.Collapsed;
}
