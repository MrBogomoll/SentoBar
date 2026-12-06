using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private readonly TextBlock brightnessState=UI.Caption("",11,UI.Muted);
    private FrameworkElement StyleChoice(string label,string selected,Action<string> change)
    {
        var row=new Grid{Margin=new(0,4,0,10)};row.ColumnDefinitions.Add(new());row.ColumnDefinitions.Add(new(){Width=new GridLength(152)});row.Children.Add(UI.Caption(label,12));
        var box=new ComboBox();foreach(string title in new[]{"Icons + labels","Icons only","Text only"})box.Items.Add(title);var values=new[]{"IconsLabels","Icons","Text"};box.SelectedIndex=Math.Max(0,Array.IndexOf(values,selected));UI.LocalizedName(box,label);Grid.SetColumn(box,1);row.Children.Add(box);box.SelectionChanged+=(_,_)=>{if(box.SelectedIndex>=0){change(values[box.SelectedIndex]);previewMode="Panel";previewContent="Launch";Save();}};var group=new StackPanel();group.Children.Add(row);group.Children.Add(UI.Caption("Choose how saved apps and shortcuts appear in Launch.",11,UI.Muted));group.Margin=new(0,0,0,14);return group;
    }
    private FrameworkElement VisibilityControls()
    {
        var s=app.Settings;
        string[] modifiers={"Ctrl+Alt","Ctrl+Shift","Alt+Shift"};
        var keys=Enumerable.Range('A',26).Select(c=>((char)c).ToString()).ToArray();
        var hide=PanelRows(
            LineChoice("Visibility hotkey modifiers","Modifiers",s.VisibilityHotkeyModifiers,modifiers,modifiers,v=>s.VisibilityHotkeyModifiers=v),
            LineChoice("Visibility hotkey key","Key",s.VisibilityHotkeyKey,keys,keys,v=>s.VisibilityHotkeyKey=v));
        hide.Visibility=ShowWhen(s.VisibilityHotkeyEnabled);
        var tuck=PanelRows(
            LineChoice("Tuck hotkey modifiers","Modifiers",s.TuckHotkeyModifiers,modifiers,modifiers,v=>s.TuckHotkeyModifiers=v),
            LineChoice("Tuck hotkey key","Key",s.TuckHotkeyKey,keys,keys,v=>s.TuckHotkeyKey=v));
        tuck.Visibility=ShowWhen(s.TuckHotkeyEnabled);
        return PanelRows(
            PanelDisclosure("Hide or show the island","Hide or show the island",PanelRows(
                LineToggle("Enable visibility shortcut","Enable visibility shortcut",s.VisibilityHotkeyEnabled,v=>{s.VisibilityHotkeyEnabled=v;hide.Visibility=ShowWhen(v);}),hide),
                ()=>s.VisibilityHotkeyEnabled?s.VisibilityHotkeyModifiers+"+"+s.VisibilityHotkeyKey:Localization.Text("Off")),
            PanelDisclosure("Manual tuck shortcut","Manual tuck shortcut",PanelRows(
                LineToggle("Enable tuck shortcut","Enable tuck shortcut",s.TuckHotkeyEnabled,v=>{s.TuckHotkeyEnabled=v;tuck.Visibility=ShowWhen(v);}),tuck),
                ()=>s.TuckHotkeyEnabled?s.TuckHotkeyModifiers+"+"+s.TuckHotkeyKey:Localization.Text("Off")));
    }
    private void AudioFeedbackSettings()
    {
        var s=app.Settings;
        page.Children.Add(Section("Live feedback",Check("Feedback for volume & audio device changes",s.ReactiveFeedback,v=>s.ReactiveFeedback=v),Check("Gentle waveform motion during quiet playback",s.WaveformIdleMotion,v=>s.WaveformIdleMotion=v),UI.Caption("Real audio levels drive the bars. Quiet playback can use decorative motion when no level is available.",11,UI.Muted),Check("Closed-island volume indicator",s.VolumeFeedback,v=>s.VolumeFeedback=v),Check("Closed-island brightness indicator",s.BrightnessFeedback,v=>s.BrightnessFeedback=v),brightnessState,UI.Caption("Brightness indication requires Windows display-brightness events. Unsupported displays cannot report changes; no brightness is adjusted.",11,UI.Muted)));
    }
}
