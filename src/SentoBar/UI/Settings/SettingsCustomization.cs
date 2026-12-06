using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private ScrollViewer settingsScroll=null!;
    private int? previewTemplateKey;
    private StackPanel? previewLayout;
    private Border? previewMaterial;
    private string previewMode="Closed",previewContent="Music";
    private readonly Dictionary<string,Button> previewModeButtons=new();
    private TextBlock? previewClockLabel,previewSummaryLabel;
    private readonly TextBlock previewDimensions=UI.Caption("",11,UI.Muted);
    private void ColorControl(StackPanel parent,string name,string value,Action<string> changed,string[] palette,string? label=null)
    {
        ColorPicker? picker=null;
        picker=new ColorPicker(name,value,palette,app.Settings.RecentColors,color=>{changed(color);Save();},color=>
        {
            app.Settings.RecentColors.RemoveAll(c=>c.Equals(color,StringComparison.OrdinalIgnoreCase));
            app.Settings.RecentColors.Insert(0,color);
            app.Settings.RecentColors=app.Settings.RecentColors.Take(8).ToList();
            picker?.SetRecent(name,app.Settings.RecentColors);
            Save();
        },label??name);
        parent.Children.Add(picker);
    }

    private void LayoutSettings()
    {
        var s=app.Settings;
        page.Children.Add(PanelCard("Display","Placement",DisplaySettings(),DockPlacementSettings()));
        var closed=PanelRows(
            PanelSlider("Closed width","Closed width",s.Width,180,400,v=>s.Width=v,"px",currentValue:()=>s.Width),
            PanelSlider("Closed height","Closed height",s.Height,28,72,v=>s.Height=v,"px",currentValue:()=>s.Height),
            PanelSlider("Corner radius","Corner radius",s.Radius,0,40,v=>s.Radius=v,"px"));
        var mini=PanelRows(
            PanelSlider("Preview width","Mini panel width",s.HoverWidth,300,760,v=>s.HoverWidth=v,"px",currentValue:()=>s.HoverWidth),
            PanelSlider("Preview height","Mini panel height",s.HoverHeight,184,440,v=>s.HoverHeight=v,"px",currentValue:()=>s.HoverHeight));
        var fitHeight=LineToggle("Fit panel height to content","Fit panel height to content",s.PanelAutoHeight,v=>s.PanelAutoHeight=v);
        fitHeight.IsEnabled=s.CompactLayout;
        var expanded=PanelRows(
            PanelSlider("Panel width","Panel width",s.PanelWidth,300,960,v=>s.PanelWidth=v,"px",currentValue:()=>s.PanelWidth),
            PanelSlider("Maximum panel height","Maximum panel height",s.PanelMaxHeight,240,1100,v=>s.PanelMaxHeight=v,"px",currentValue:()=>s.PanelMaxHeight),
            fitHeight,
            PanelSlider("Content inset","Content inset",s.PanelPadding,16,40,v=>s.PanelPadding=v,"px"),
            PanelSlider("Content size","Content size",s.PanelScale*100,85,125,v=>s.PanelScale=v/100,"%"),
            PanelSlider("Section spacing","Section spacing",s.SectionGap,8,28,v=>s.SectionGap=v,"px"),
            PanelDisclosure("Advanced layout","Advanced layout",PanelRows(
                LineToggle("Compact panel with tabs","Tabbed layout",s.CompactLayout,v=>{s.CompactLayout=v;fitHeight.IsEnabled=v;}),
                UI.Caption("Turn this off to show all widget cards together. Swipe to switch tabs and normal hover preview require the tabbed layout.",11,UI.Muted))));
        page.Children.Add(PanelCard("Closed island","Dimensions",
            PanelDisclosure("Closed island","Closed notch",closed,()=>$"{s.Width:0} × {s.Height:0}"),
            PanelDisclosure("Hover preview","Mini panel",mini,()=>$"{s.HoverWidth:0} × {s.HoverHeight:0}"),
            PanelDisclosure("Open panel","Expanded dock",expanded,()=>$"{s.PanelWidth:0} × {s.PanelMaxHeight:0}")));
        page.Children.Add(PanelDisclosure("Layout profile","Import and export layout",PanelRows(
            UI.Row(UI.CaptionButton("Export layout",ExportCustomization),UI.CaptionButton("Import layout",ImportCustomization)),
            UI.Caption("Includes appearance, layout, widgets, gestures and the selected custom picture. Windows wallpaper, notes, shortcuts and startup settings are excluded.",11,UI.Muted))));
    }
    private void AudioSettings()
    {
        SpotifySettings();MediaExperienceSettings();AudioFeedbackSettings();
        page.Children.Add(Section("Music on the dock",
            LineToggle("Connect to music apps","Connect to music apps",app.Settings.MediaIntegrationEnabled,v=>app.Settings.MediaIntegrationEnabled=v),
            LineToggle("Control playback from album cover","Control playback from album cover",app.Settings.CoverGestures,v=>app.Settings.CoverGestures=v),
            UI.CaptionButton("Set dock content",()=>Navigate("ClosedDock"))));
        page.Children.Add(Section("Volume mixer",UI.Caption("In the compact media panel, choose the speaker button for volume and mute. The mixer icon opens Apps or Outputs; the chevron opens devices and microphone controls. Choose the media source button to switch playing apps. Tab to a button and press Enter or Space; Esc closes its popover.",12,UI.Muted),UI.CaptionButton("Open volume mixer",()=>app.OpenMixer())));
        var signal=new StackPanel();audioSignalWave=new ActivityVisual{WaveOnly=true,Width=96,Height=16,HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,4,0,12)};signal.Children.Add(new Border{Child=audioSignalWave,Background=UI.Brush("#303030"),BorderBrush=UI.Brush("#777777"),BorderThickness=new(1),CornerRadius=new(9),Padding=new(12,8,12,0),HorizontalAlignment=HorizontalAlignment.Left,Margin=new(0,5,0,8)});audioSignalState=UI.Caption("Reading selected app…",11,UI.Muted);signal.Children.Add(audioSignalState);
        page.Children.Add(Section("Live signal",UI.Caption("Follows the selected app across its active outputs. If it cannot be matched, the waveform follows the Windows default output.",11,UI.Muted),signal,UI.Caption("Spectrum shows 25 real frequency bands from low to high. If output capture is unavailable, the waveform uses measured amplitude history. Sensitivity changes the visible range without adding artificial beats.",11,UI.Muted)));
        page.Children.Add(Section("Audio behavior",UI.Caption("Output selection changes the Windows default device. Microphone mute is available from the audio menu.",12,UI.Muted),UI.CaptionButton("Windows sound settings",()=>ShortcutService.Open(new(){Target="ms-settings:sound"}))));

    }
    private void SystemSettings()
    {
        var s=app.Settings;
        page.Children.Add(Section("Monitor details",
            UI.CaptionButton("System display settings",()=>app.OpenSystemDisplaySettings(this)),
            Check("Processes by memory",s.MonitorProcesses,v=>s.MonitorProcesses=v)));
        page.Children.Add(Section("Clock",Check("24-hour clock",s.Clock24Hour,v=>s.Clock24Hour=v),Check("Show seconds in Clock",s.ClockSeconds,v=>s.ClockSeconds=v),Check("Show date",s.ShowDate,v=>s.ShowDate=v)));
    }
    private void HoverControls()
    {
        var s=app.Settings;
        var second=PanelSlider("Detail delay","Until second stage",s.HoverDetailDelayMs,200,1200,v=>s.HoverDetailDelayMs=(int)v,"ms",10);
        second.Visibility=ShowWhen(s.TwoStageHover);
        var hoverDelay=PanelSlider("Hover delay","Reveal delay",s.HoverDelayMs,80,900,v=>s.HoverDelayMs=(int)v,"ms",10);
        hoverDelay.IsEnabled=s.CompactLayout;
        var timing=PanelRows(
            LineToggle("Two-stage reveal","Two-stage reveal",s.TwoStageHover,v=>{s.TwoStageHover=v;second.Visibility=ShowWhen(v);}),
            hoverDelay,second);
        var delays=PanelDisclosure("Hover timing","Reveal and delays",timing,
            ()=>Localization.Text(s.TwoStageHover?"Two stages":"One stage"));
        delays.Visibility=ShowWhen(s.HoverPeek);
        var hover=LineToggle("Preview on hover","Open on hover",s.HoverPeek,v=>{s.HoverPeek=v;delays.Visibility=ShowWhen(v);});
        hover.IsEnabled=s.CompactLayout;
        page.Children.Add(PanelCard("Hover & swipe","Mini panel",hover,delays));
    }
    private void HoverPageSettings()
    {
        var s=app.Settings;
        var views=WidgetOrder(true);
        views.Visibility=s.HoverFollowsWidgets?Visibility.Collapsed:Visibility.Visible;
        var follow=LineToggle("Show all active widgets in hover","Use the expanded panel's widgets and order",s.HoverFollowsWidgets,value=>
        {
            s.HoverFollowsWidgets=value;
            views.Visibility=value?Visibility.Collapsed:Visibility.Visible;
        });
        page.Children.Add(PanelCard("Hover pages","Mini panel",follow,views));
    }

    private void RenderSettingsPreview()
    {
        if(preview==null)return;
        if(previewExamples!=null && previewExamples.Items.Contains(previewContent) && previewExamples.SelectedItem?.ToString()!=previewContent)
        {
            updatingPreviewChoice=true;
            try{previewExamples.SelectedItem=previewContent;}
            finally{updatingPreviewChoice=false;}
        }
        var s=app.Settings;bool closed=previewMode=="Closed",hover=previewMode=="Hover";double width=closed?s.Width:hover?Math.Min(s.HoverWidth,s.PanelWidth):s.PanelWidth;double height=closed?s.Height:hover?s.HoverHeight:s.PanelMaxHeight;
        string timedKind=CompactDockPresentation.TimedKind(s,app.Session,DateTimeOffset.UtcNow);
        bool closedMusic=closed && previewContent=="Music";
        bool musicActive=s.Widgets.Any(w=>w.Id=="media" && w.Enabled) && app.Media.Available && app.Media.Playing && s.ClosedMediaContent!="None";
        bool previewAssistantExample=closed && previewContent=="AI";
        bool previewIdle=previewAssistantExample || closedMusic && !musicActive && timedKind.Length==0;
        bool previewAskSento=previewIdle && (previewAssistantExample || s.ClosedIdleContent=="Assistant");
        bool clockEnabled=s.Widgets.Any(w=>w.Id=="clock" && w.Enabled);
        bool detailExample=!closed && ((!hover && current!="Layout") || previewContent is "Control colors" or "Typography" or "Panel navigation" or "Drop zone" or "Detached preview" or "Cover gestures" or "Smart clipboard" or "Shelf" or "Visibility");
        if(detailExample){closed=false;hover=false;width=300;height=previewContent switch{"Control colors"=>330,"Smart clipboard"=>320,"Detached preview"=>260,"Typography"=>220,"Shelf"=>260,"Music"=>250,"System"=>210,"Navigation"=>160,_=>230};}
        var custom=app.PanelBackground.Get(s,app.Store.DirectoryPath);
        bool separateFill=s.DockBackgroundOpacity(closed).HasValue && !Accessibility.HighContrast;
        AnimatePreviewSize(width,height);preview.Opacity=Accessibility.HighContrast || custom!=null || separateFill?1:s.Opacity;
        preview.Background=custom!=null || separateFill?Brushes.Transparent:Accessibility.HighContrast?SystemColors.WindowBrush:closed && !previewIdle?Brushes.Black:UI.Brush(s.Background);
        void PreviewSurface(Border material)
        {
            material.Visibility=custom==null && !separateFill && s.GlassStyle?Visibility.Visible:Visibility.Collapsed;
            if(custom==null)material.Background=IslandSurface.Material(s.Background);
            material.Opacity=(closed?.45:1)*s.GlassStrength;
        }
        RefreshPreviewClip();preview.Margin=new(0,s.UsesTopNotch?0:Math.Clamp(s.Top,0,12),0,0);
        var inset=new Thickness(closed?(previewIdle?14:18):hover?32:s.PanelPadding,closed?0:15,closed?(previewIdle?14:18):hover?32:s.PanelPadding,0);
        previewDimensions.Text=detailExample?Localization.Text("Detail preview · your current appearance"):Localization.Format("{0:0} × {1:0} px · {2}",width,height,Localization.Text(s.UsesTopNotch?"Notch":"Pill"));
        int settingsKey=previewContent is "Music" or "Timer" or "Focus" or "System"?HashCode.Combine(HashCode.Combine(s.ClosedMediaContent,s.ClosedIdleContent),s.ClosedMediaIcon,s.LiveActivity,s.BoldMediaTitle,s.BoldHeadings,s.FocusSeconds,s.BreakSeconds,s.TimerDurationSeconds):previewRevision;
        int template=HashCode.Combine(HashCode.Combine(current,previewMode,previewContent,settingsKey,app.Media.Title,app.Media.Artist,app.Media.Artwork,s.UsesTopNotch),app.Media.Playing,timedKind,clockEnabled,s.ShowDate,app.Assistant.Options.IslandCharacter);
        if(previewTemplateKey==template && previewLayout!=null && previewMaterial!=null)
        {previewLayout.Margin=previewIdle?new Thickness(0):inset;PreviewSurface(previewMaterial);return;}
        previewTemplateKey=template;previewFrames.Clear();previewRealtimeFrames.Clear();hasPreviewWave=false;
        var content=new StackPanel{Margin=inset};previewLayout=content;var header=new DockPanel{Height=closed?height:23};var time=UI.Text(DateTime.Now.ToString(s.Clock24Hour?"HH:mm":"h:mm tt"),11);time.FontWeight=FontWeights.Bold;DockPanel.SetDock(time,Dock.Right);header.Children.Add(time);previewFrames.Add(_=>time.Text=DateTime.Now.ToString(s.Clock24Hour?"HH:mm":"h:mm tt"));var appName=UI.Text(closed && previewContent=="Music"?(app.Media.Available?app.Media.Title:""):Localization.Text(previewContent),11);appName.TextWrapping=TextWrapping.NoWrap;appName.TextTrimming=TextTrimming.CharacterEllipsis;appName.FontWeight=s.BoldHeadings?FontWeights.SemiBold:FontWeights.Normal;header.Children.Add(appName);if(closed || hover)content.Children.Add(header);
        previewClockLabel=time;previewSummaryLabel=appName;
        if(closedMusic || previewAssistantExample)
        {
            time.Visibility=CompactDockPresentation.ShowClock(clockEnabled,previewIdle,false)?Visibility.Visible:Visibility.Collapsed;
            if(previewIdle)
            {
                appName.Text=previewAskSento?Localization.Text("Ask Sento"):"";time.FontWeight=FontWeights.Medium;time.FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");
                double innerWidth=CompactDockPresentation.ContentWidth(width,s.PanelWidth,s.UsesTopNotch);
                bool companionVisible=previewAssistantExample || app.Assistant.Options.IslandCharacter || app.Assistant.WakeListening;
                double size=Math.Clamp(s.Height-4,24,32);double companionSpace=companionVisible?size+9:0;
                content.Children.Remove(header);content.Margin=new Thickness(0);
                var idleHeader=new Grid{Width=innerWidth,Height=height,HorizontalAlignment=HorizontalAlignment.Center};
                header.Children.Remove(time);time.HorizontalAlignment=HorizontalAlignment.Right;time.VerticalAlignment=VerticalAlignment.Center;time.Margin=new(0,0,14+companionSpace,0);idleHeader.Children.Add(time);
                if(companionVisible)idleHeader.Children.Add(new AssistantOrb{Width=size,Height=size,ReduceMotion=s.ReduceMotion,Margin=new(0,0,9,0),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center});
                time.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));double dateRoom=CompactDockPresentation.DateRoom(innerWidth,time.DesiredSize.Width);
                if(previewAskSento)
                {
                    header.Children.Remove(appName);
                    appName.HorizontalAlignment=HorizontalAlignment.Left;
                    appName.VerticalAlignment=VerticalAlignment.Center;
                    appName.Margin=new(14,0,0,0);
                    appName.MaxWidth=Math.Max(0,innerWidth-time.DesiredSize.Width-companionSpace-34);
                    idleHeader.Children.Add(appName);
                }
                else if(clockEnabled && s.ShowDate && dateRoom>=80)
                {
                    var date=new TextBlock{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Left,Margin=new(14,0,0,0),TextWrapping=TextWrapping.NoWrap,ClipToBounds=true,IsHitTestVisible=false,MaxWidth=dateRoom};
                    DateTime day=DateTime.Today;CompactDockPresentation.FillDate(date,day);idleHeader.Children.Add(date);
                    previewFrames.Add(_=>{if(day!=DateTime.Today){day=DateTime.Today;CompactDockPresentation.FillDate(date,day);}});
                }
                content.Children.Add(idleHeader);
            }
            else if(timedKind.Length>0)
            {
                appName.Text=CompactDockPresentation.TimedText(s,app.Session,DateTimeOffset.UtcNow);
                previewFrames.Add(_=>appName.Text=CompactDockPresentation.TimedText(s,app.Session,DateTimeOffset.UtcNow));
            }
        }
        if(closedMusic && musicActive && timedKind.Length==0)
        {
            FrameworkElement? icon=s.ClosedMediaIcon=="Artwork" && app.Media.Artwork!=null?new Border{Width=20,Height=20,CornerRadius=new(5),Clip=new RectangleGeometry(new Rect(0,0,20,20),5,5),Margin=new(0,0,8,0),VerticalAlignment=VerticalAlignment.Center,Child=new Image{Source=app.Media.Artwork,Stretch=Stretch.UniformToFill}}:s.ClosedMediaIcon=="Waveform"?PreviewWave(icon:true):null;
            if(icon!=null){DockPanel.SetDock(icon,Dock.Left);header.Children.Insert(0,icon);}
        }
        int vocalAt=LyricTiming.CanUse(app.Media)?LyricTiming.VocalIndex(app.Lyrics.Result.Lines,app.Media.Timeline().elapsed+s.LyricsOffset):-1;
        bool lyricWave=s.ClosedMediaContent=="Lyrics" && vocalAt<0;
        if(closedMusic && musicActive && timedKind.Length==0 && (s.ClosedMediaContent=="Waveform" || lyricWave))
        {
            appName.Visibility=Visibility.Collapsed;var waveform=PreviewWave(true);waveform.Width=double.NaN;waveform.MaxWidth=72;waveform.Margin=new(0,0,8,0);waveform.HorizontalAlignment=HorizontalAlignment.Stretch;header.Children.Add(waveform);
        }
        if(closedMusic && !previewIdle && s.ClosedMediaContent=="None" && timedKind.Length==0)appName.Text=Localization.Text("");
        if(closedMusic && musicActive && timedKind.Length==0 && s.ClosedMediaContent=="Lyrics" && vocalAt>=0 && !lyricWave)
        {
            appName.Text=app.Lyrics.Result.Lines[vocalAt].Text;
        }
        if(closed && previewContent=="Volume feedback")
        {
            header.Children.Clear();var level=UI.Text(Localization.Format("Volume {0:0}%",app.Audio.Volume*100),11);header.Children.Add(level);var bar=new ProgressBar{Value=app.Audio.Volume*100,Height=3,Width=64,Margin=new(10,0,0,0)};header.Children.Add(bar);previewFrames.Add(_=>{level.Text=Localization.Format("Volume {0:0}%",app.Audio.Volume*100);bar.Value=app.Audio.Volume*100;});
        }
        if(!closed)
        {
            var detail=new StackPanel{Margin=new(0,hover?12:s.SectionGap,0,0),LayoutTransform=new ScaleTransform(s.PanelScale,s.PanelScale)};
            if(previewContent=="AI"){detail.Children.Add(new AssistantOrb{Width=64,Height=64,ReduceMotion=s.ReduceMotion});detail.Children.Add(UI.Heading(Localization.Text("Ask Sento"),17));detail.Children.Add(UI.Caption(hover?"Chat here · Talk":"Chat and voice in your island",12,UI.Muted));detail.Children.Add(UI.Caption("Mic and screen start only when you choose.",11,UI.Muted));}
            else if(previewContent=="Stopwatch")detail.Children.Add(new StopwatchView(app));
            else if(previewContent=="Visibility")detail.Children.Add(VisibilityExample());
            else if(previewContent is "Drop zone" or "Detached preview" or "Cover gestures" or "Smart clipboard" or "Control colors" or "Typography" or "Panel navigation")detail.Children.Add(FeaturePreview(previewContent));
            else if(previewContent=="Music"){var title=UI.Text(app.Media.Available?app.Media.Title:Localization.Text("Nothing playing"),15);title.FontWeight=s.BoldMediaTitle?FontWeights.SemiBold:FontWeights.Normal;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;detail.Children.Add(title);var artist=UI.Text(app.Media.Available?app.Media.Artist:Localization.Text("Windows media"),11,UI.Muted);artist.Margin=new(0,5,0,14);detail.Children.Add(artist);var transport=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};foreach(string icon in new[]{"previous","play","next"}){var shape=Icons.Create(icon,icon=="play"?25:16,UI.Brush(s.Accent));shape.Margin=new(15,0,15,0);transport.Children.Add(shape);}detail.Children.Add(transport);var progress=new ProgressBar{Minimum=0,Maximum=1,Height=3,Margin=new(0,14,0,0)};detail.Children.Add(progress);detail.Children.Add(PreviewWave());previewRealtimeFrames.Add(_=>{var t=app.Media.Timeline();progress.Value=t.Item2>0?t.Item1/t.Item2:0;});}
            else if(previewContent is "Timer" or "Focus"){var countdown=previewContent=="Focus"?app.Session.Focus:app.Session.Timer;var digits=UI.Text(countdown.Remaining(DateTimeOffset.UtcNow)>0?countdown.Display(DateTimeOffset.UtcNow):Countdown.FormatSeconds(previewContent=="Focus"?s.FocusSeconds:s.TimerDurationSeconds),32);detail.Children.Add(digits);previewFrames.Add(_=>{if(countdown.Remaining(DateTimeOffset.UtcNow)>0)digits.Text=countdown.Display(DateTimeOffset.UtcNow);});var start=UI.Caption(previewContent=="Timer"?"+1 min   −1 min   +1 sec   −1 sec":"Start     +5 min",11,UI.Muted);start.Margin=new(0,18,0,0);detail.Children.Add(start);}
            else if(previewContent=="Tasks"){detail.Children.Add(UI.Heading(Localization.Text("Tasks"),16));foreach(var task in app.Productivity.Tasks.Take(3)){var line=UI.Text((task.Done?"✓  ":"○  ")+task.Text,12);line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;line.Margin=new(0,6,0,0);detail.Children.Add(line);}if(app.Productivity.Tasks.Count==0)detail.Children.Add(UI.Caption("Add tasks in Widgets → Tasks or directly in the dock.",12,UI.Muted));}
            else if(previewContent=="Calendar"){detail.Children.Add(UI.Text(DateTime.Now.ToString("ddd, d MMM",Localization.Culture),11,UI.Muted));var next=app.Calendar.Events.Where(e=>e.End>DateTimeOffset.UtcNow).OrderBy(e=>e.Start).FirstOrDefault();var title=UI.Text(next?.Title??Localization.Text("No upcoming events"),15);title.Margin=new(0,12,0,0);detail.Children.Add(title);}
            else if(previewContent=="Note"){detail.Children.Add(UI.Caption("Quick note",11,UI.Muted));detail.Children.Add(new Border{Background=UI.Brush("#24262B"),CornerRadius=new(8),Padding=new(10),Margin=new(0,10,0,0),Child=UI.Text(app.Productivity.Note.Length>0?app.Productivity.Note[..Math.Min(90,app.Productivity.Note.Length)]:Localization.Text("Capture a thought…"),12)});}
            else if(previewContent=="Shelf")
            {
                detail.Children.Add(UI.Heading(Localization.Text("File shelf"),16));detail.Children.Add(UI.Caption("Select files, then drag them out together",11,UI.Muted));
                foreach(string file in new[]{"Design notes.pdf","Wallpaper.png"}){var row=new DockPanel{Margin=new(0,10,0,0)};var select=new CheckBox{IsChecked=false,Style=(Style)app.FindResource("TaskToggle"),Width=30};row.Children.Add(select);var icon=Icons.Create("file-text",24);icon.Margin=new(0,0,10,0);row.Children.Add(icon);row.Children.Add(UI.Text(file,12));detail.Children.Add(row);}
                detail.Children.Add(UI.Caption("Example files · nothing is added to your shelf",10,UI.Muted));
            }
            else if(previewContent=="Tools"){foreach(string tool in new[]{"File shelf","Notes","Clipboard","Calendar","Keep awake"})detail.Children.Add(new Border{Height=30,Child=UI.Caption(tool,12)});}
            else if(previewContent=="Navigation")detail.Children.Add(ControlExample("Panel navigation"));
            else if(previewContent=="Launch")
            {
                string style=s.LaunchStyle;
                var rows=new WrapPanel();
                foreach(var shortcut in s.Shortcuts.Take(4))
                {
                    var entry=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(0,0,12,14)};
                    if(style!="Text")entry.Children.Add(Icons.Create("arrow",16,UI.Brush(s.Accent)));
                    if(style!="Icons")
                    {
                        var label=UI.Text(shortcut.Name,11);
                        label.Margin=new(style=="Text"?0:7,0,0,0);
                        label.FontWeight=s.BoldHeadings?FontWeights.SemiBold:FontWeights.Normal;
                        label.MaxWidth=96;label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
                        entry.Children.Add(label);
                    }
                    rows.Children.Add(entry);
                }
                detail.Children.Add(rows);
            }
            else if(previewContent=="Startup"){detail.Children.Add(UI.Heading(Localization.Text("Start with Windows"),16));detail.Children.Add(new CheckBox{Content=Localization.Text(s.AutoStart?"Enabled":"Off"),IsChecked=s.AutoStart,IsHitTestVisible=false,Focusable=false});detail.Children.Add(UI.Caption("Closing Settings keeps SentoBar running. Quit from the tray.",11,UI.Muted));}
            else if(previewContent=="Volume feedback"){detail.Children.Add(Icons.Create("volume",24));detail.Children.Add(UI.Text($"{app.Audio.Volume*100:0}%",24));detail.Children.Add(new ProgressBar{Value=app.Audio.Volume*100,Height=4,Margin=new(0,14,0,0)});}
            else{var cpu=UI.Text(Localization.Format("CPU   {0:0}%",app.Usage.cpu),14);var memory=UI.Text(Localization.Format("Memory   {0:0.0} / {1:0.0} GB",app.Usage.used,app.Usage.total),12);var bar=new ProgressBar{Value=app.Usage.cpu,Maximum=100,Height=3,Margin=new(0,10,0,18),Foreground=Brushes.White,Background=UI.Brush("#40434B")};detail.Children.Add(cpu);detail.Children.Add(bar);detail.Children.Add(memory);previewFrames.Add(_=>{cpu.Text=Localization.Format("CPU   {0:0}%",app.Usage.cpu);bar.Value=app.Usage.cpu;memory.Text=Localization.Format("Memory   {0:0.0} / {1:0.0} GB",app.Usage.used,app.Usage.total);});}
            content.Children.Add(detail);
        }
        content.ClipToBounds=true;var layers=new Grid{ClipToBounds=true};previewMaterial=new Border();PreviewSurface(previewMaterial);layers.Children.Add(previewMaterial);if(ambientPreview.Parent is Panel previousAmbientHost)previousAmbientHost.Children.Remove(ambientPreview);layers.Children.Add(ambientPreview);layers.Children.Add(content);preview.Child=layers;previewDimensions.Text=detailExample?Localization.Text("Detail preview · your current appearance"):Localization.Format("{0:0} × {1:0} px · {2}",width,height,Localization.Text(s.UsesTopNotch?"Notch":"Pill"));foreach(var entry in previewModeButtons){if(entry.Key==previewMode)entry.Value.SetResourceReference(Control.BackgroundProperty,"Accent");else entry.Value.Background=Brushes.Transparent;entry.Value.SetResourceReference(Control.ForegroundProperty,entry.Key==previewMode?"AccentText":"SettingsQuiet");}
    }
    private void ExportCustomization()
    {
        var dialog=new Microsoft.Win32.SaveFileDialog{Title=Localization.Text("Export SentoBar layout"),
            Filter=Localization.Text("SentoBar layout|*.json"),FileName="SentoBar-layout.json"};
        if(dialog.ShowDialog(this)!=true)return;
        FlushPendingSettings();
        if(preferenceSaveError!=null)return;
        try
        {
            File.WriteAllText(dialog.FileName,CustomizationProfile.Export(app.Settings,app.Store.DirectoryPath));
            SetSaveFeedback("Layout exported",success:true);
        }
        catch(Exception ex)
        {
            SetSaveFeedback(Localization.Format("Could not export layout. {0}",ex.Message),error:true);
            app.Store.Log(ex);
        }
    }

    private void ImportCustomization()
    {
        var dialog=new Microsoft.Win32.OpenFileDialog{Title=Localization.Text("Import SentoBar layout"),Filter=Localization.Text("SentoBar layout|*.json")};
        if(dialog.ShowDialog(this)!=true)return;
        ImportCustomizationFile(dialog.FileName);
    }

    internal void ImportCustomizationFile(string file)
    {
        FlushPendingSettings();
        if(preferenceSaveError!=null)return;
        try
        {
            if(new FileInfo(file).Length>CustomizationProfile.MaximumDocumentLength)
                throw new InvalidDataException(Localization.Text("Layout file is too large."));
            if(CustomizationProfile.Import(File.ReadAllText(file),app.Settings,app.Store.DirectoryPath,out var previous))
                RememberPictureChange(previous);
            Save();
            CommitSettings();
            Navigate(current);
            if(preferenceSaveError==null)SetSaveFeedback("Layout imported",success:true);
        }
        catch(Exception ex)
        {
            SetSaveFeedback(Localization.Format("Could not import layout. {0}",ex.Message),error:true);
            app.Store.Log(ex);
        }
    }
}
