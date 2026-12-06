using System.Windows.Controls;
namespace SentoBar;
public sealed partial class SettingsWindow
{
    private void TimersSettings()
    {
        page.Children.Add(Section("Timer",new CountdownView(app,false)));
        page.Children.Add(Section("Focus sessions",new CountdownView(app,true)));
        page.Children.Add(Section("Stopwatch",new StopwatchView(app)));
    }
    private void WidgetsSettings()
    {
        var settings=app.Settings;
        page.Children.Add(PanelCard("Enabled widgets & order","Panel widget order",WidgetOrder(false)));
        HoverPageSettings();
        page.Children.Add(PanelCard("Detachable previews","Separate widget windows",
            LineToggle("Show Detach button","Show Detach button",settings.DetachablePreviews,value=>settings.DetachablePreviews=value)));
        FeatureResourceSettings();
    }

    private void ShelfSettings()
    {
        page.Children.Add(PanelCard("File shelf","Drag to Island",LineToggle("Reveal shelf when dragging files","Reveal shelf when dragging files",
            app.Settings.DropReveal,value=>app.Settings.DropReveal=value)));
    }

    private void ClipboardCaptureSettings()
    {
        page.Children.Add(PanelCard("Clipboard history","Clipboard history",
            LineToggle("Save text & image history locally","Save text & image history locally",
                app.Settings.ClipboardHistory,value=>app.Settings.ClipboardHistory=value),
            UI.Caption("Turning recording off keeps existing history.",12,UI.Muted),
            UI.CaptionButton("Clear history",()=>app.ConfirmClearClipboardHistory(this))));
    }

    private static (string Page,string Section)? WidgetDestination(string id)=>id switch
    {
        "media"=>("Audio",""), "volume"=>("Audio","Volume mixer"),
        "timer"=>("Timers","Timer"), "focus"=>("Timers","Focus sessions"), "stopwatch"=>("Timers","Stopwatch"),
        "system"=>("System","Monitor details"), "clock"=>("System","Clock"), "voice"=>("AI",""),
        "files"=>("Shelf",""), "shortcuts"=>("Launch",""), "clips"=>("Clipboard",""),
        "weather"=>("Weather",""), "notes"=>("Notes",""), "tasks"=>("Tasks",""), "translator"=>("Translator",""),
        _=>null
    };

    private void OpenWidgetPreferences((string Page,string Section) destination)
    {
        if(destination.Section.Length==0)Navigate(destination.Page);
        else OpenSettingsSearchResult(new("",destination.Page,destination.Section,"",""));
    }
}
