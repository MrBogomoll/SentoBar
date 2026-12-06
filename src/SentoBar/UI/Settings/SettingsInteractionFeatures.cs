using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private void VisibilitySettings()
    {
        var s=app.Settings;
        page.Children.Add(PanelCard("Automatic tucking","Auto-hide",
            LineToggle("Tuck above fullscreen apps","Tuck above fullscreen apps",s.HideFullscreen,v=>s.HideFullscreen=v),
            LineToggle("Tuck above maximized apps","Tuck above maximized apps",s.HideMaximized,v=>s.HideMaximized=v),
            PanelDisclosure("Tucked edge","Visible strip at the edge",PanelRows(
                PanelSlider("Tucked edge height","Edge height",s.TuckEdge,0,12,v=>s.TuckEdge=v,"px"),
                LineToggle("Always tucked","Always tucked",s.AlwaysTucked,v=>s.AlwaysTucked=v),
                UI.Caption("0 hides the dock completely. Use the tuck shortcut or hover the screen edge to reveal it.",11,UI.Muted)),
                ()=>s.TuckEdge.ToString("0")+" "+Localization.Text("px"))));
        page.Children.Add(PanelCard("Automatic activity","Visibility options",
            HideExceptionSettings(),VisibilityControls(),
            PanelDisclosure("Automatic activity","Automatic previews",PanelRows(
                LineToggle("Preview new tracks & sessions ending soon","Preview new tracks & sessions ending soon",s.SmartActivities,v=>s.SmartActivities=v),
                LineToggle("Automatic browser media previews","Automatic browser media previews",s.BrowserMediaPreviews,v=>s.BrowserMediaPreviews=v)))));
    }

    private FrameworkElement FeaturePreview(string kind)
    {
        var panel=new StackPanel();
        var s=app.Settings;
        if(kind=="Smart clipboard")return ClipboardExample();
        if(kind is "Control colors" or "Typography" or "Panel navigation")return ControlExample(kind);
        string? inactive=kind switch
        {
            "Drop zone" when !s.DropReveal=>"Drop reveal is off. Open the shelf to add files.",
            "Detached preview" when !s.DetachablePreviews=>"Detachable previews are off.",
            "Cover gestures" when !s.CoverGestures=>"Cover gestures are off. Click to open the panel.",
            "Cover gestures" when s.ClosedMediaIcon!="Artwork"=>"Choose album artwork in Music & sound to use cover controls.",
            _=>null
        };
        if(inactive!=null){panel.Children.Add(UI.Caption(inactive,12,UI.Muted));return panel;}
        if(kind=="Drop zone")
        {
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            for(int i=0;i<3;i++){var icon=Icons.Create(i==1?"music":"nav-tools",26);icon.Margin=new(9,0,9,0);var move=new TranslateTransform();icon.RenderTransform=move;row.Children.Add(icon);int index=i;previewRealtimeFrames.Add(t=>move.Y=app.Settings.ReduceMotion?0:Math.Sin(t*2+index)*3);}
            panel.Children.Add(row);panel.Children.Add(UI.Caption("3 files · drop to stage",12));
        }
        else if(kind=="Detached preview")return DetachedExample();
        else if(kind=="Cover gestures")
        {
            bool playing=false;var state=UI.Caption("Click cover to play",12);var cover=UI.CaptionButton("Album cover",()=>{playing=!playing;state.Text=Localization.Text(playing?"Music is playing":"Playback paused");});cover.Content=Icons.Create("music",24);cover.Width=44;cover.Height=44;cover.HorizontalAlignment=HorizontalAlignment.Left;panel.Children.Add(cover);panel.Children.Add(state);
        }
        else
        {panel.Children.Add(new Border{Height=28,Background=UI.Brush("#8E9AAF"),CornerRadius=new(4)});panel.Children.Add(UI.Caption("#8E9AAF · rgb(142, 154, 175)",12));panel.Children.Add(UI.Caption("Copy HEX    Copy RGB",11,UI.Muted));}
        return panel;
    }
}
