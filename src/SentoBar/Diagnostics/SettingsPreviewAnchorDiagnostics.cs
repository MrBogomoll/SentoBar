using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SentoBar;

internal static class SettingsPreviewAnchorDiagnostics
{
    internal static async Task Run(App app, Action<string, bool> check, Action<FrameworkElement, string> capture)
    {
        app.Settings.UiLanguage = "ru";
        app.Settings.ReduceMotion = true;
        app.ChangeSettings();
        var window = new SettingsWindow(app) { ShowActivated = false };
        try
        {
            window.Show();
            var title = Field<TextBlock>("categoryHeading");
            var page = Field<StackPanel>("page");
            foreach (var (category, width, height) in new[] { ("Translator", 1180, 680), ("Translator", 640, 430), ("Layout", 900, 600) })
            {
                window.Width = width;
                window.Height = height;
                window.OpenCategory(category);
                await Settle();
                var expander = Diagnostics.Descendants(window).OfType<Expander>()
                    .Single(e => UI.Identity(e) == "Settings live preview");
                expander.IsExpanded = false;
                await Settle();
                var badge = (FrameworkElement)expander.Header;
                var toggle = Diagnostics.Descendants(expander).OfType<ToggleButton>().Single(button => button.IsAncestorOf(badge));
                var stage = (FrameworkElement)expander.Content;
                var closedButton = Bounds(toggle);
                var closedBadge = Bounds(badge);
                var closedTitle = Bounds(title);
                string label = $"{category} at {width} DIP";
                check($"{label}: preview starts closed with its button beside the title", !stage.IsVisible && toggle.IsVisible &&
                    closedButton.Right >= Bounds(page).Right - 6 && closedButton.Top < closedTitle.Bottom &&
                    closedButton.Bottom > closedTitle.Top && closedButton.Width < 220);
                if (width == 1180) capture(window, "settings-preview-closed");

                var action = (IToggleProvider)new ToggleButtonAutomationPeer(toggle);
                action.Toggle();
                await Settle();
                check($"{label}: preview button stayed at {closedButton} when opened (now {Bounds(toggle)})",
                    Same(closedButton, Bounds(toggle)) && Same(closedBadge, Bounds(badge)));
                check($"{label}: title stays in place and full-width content opens underneath", expander.IsExpanded &&
                    stage.IsVisible && Same(closedTitle, Bounds(title)) && Bounds(stage).Top >= closedButton.Bottom - 1 &&
                    Bounds(stage).Width >= Bounds(page).Width - 4);
                if (width == 1180) capture(window, "settings-preview-open");

                action.Toggle();
                await Settle();
                check($"{label}: second click collapses the preview at the same location", !expander.IsExpanded && !stage.IsVisible &&
                    Same(closedButton, Bounds(toggle)) && Same(closedBadge, Bounds(badge)));
            }
        }
        finally { window.Close(); }

        T Field<T>(string name) => (T)typeof(SettingsWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        async Task Settle()
        {
            await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), DispatcherPriority.ContextIdle);
        }
    }

    private static bool Same(Rect a, Rect b) => Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1 &&
        Math.Abs(a.Width - b.Width) <= 1 && Math.Abs(a.Height - b.Height) <= 1;
}
