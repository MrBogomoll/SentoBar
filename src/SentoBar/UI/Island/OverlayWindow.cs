using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace SentoBar;

public sealed partial class OverlayWindow : Window
{
    private readonly App app;
    private readonly IslandSurface surface=new(){UseGlassDock=true};
    private readonly SurfaceMotion motion=new();
    private readonly Grid root=new(),visuals=new(),dockHost=new();
    private readonly RectangleGeometry dockBoundary=new();
    private readonly Button compact;
    private readonly TextBlock summary=UI.Text("",12),compactClock=UI.Text("",12);
    private readonly StackPanel body=new();
    private readonly WrapPanel widgets=new();
    private readonly ScrollViewer scroll;
    private readonly TranslateTransform bodySlide=new(0,-8);
    private readonly TextBlock title=UI.Text("",20),artist=UI.Text("",12,UI.Muted),clock=UI.Text("",32),date=UI.Text("",11,UI.Muted);
    private readonly TextBlock cpu=UI.Text("",11),ram=UI.Text("",11),battery=UI.Text(""),volumeText=UI.Text("",11,UI.Muted);
    private readonly Image artwork=new(){Width=64,Height=64,Stretch=Stretch.UniformToFill};
    private readonly ComboBox sessions=new();
    private readonly Slider volume=new(){Minimum=0,Maximum=100,Height=22};
    private readonly ProgressBar cpuBar=new(){Maximum=100,Height=4,Margin=new(0,7,0,12)},ramBar=new(){Maximum=100,Height=4,Margin=new(0,7,0,0)};
    private Button play=null!,next=null!,previous=null!,mute=null!;
    private Border? batteryCard;
    private OutsideClick? outside;
    private bool expanded,userHidden,environmentHidden,updating,positioning;
    private const double PanelScrollGutter=14;
    private double expandedWidth=452,expandedHeight=634,bodyWidth=388;
    private (string Page,double Width,double Scale,double Height)? fittedExtent;
    private bool fitQueued;
    private string sessionKey="",playIcon="",muteIcon="";
    private IntPtr hwnd;
    internal double PaintedWidth=>surface.SurfaceWidth;
    internal double PaintedHeight=>surface.SurfaceHeight;
    internal bool IsAnimating=>motion.Active;
    internal bool IsExpanded=>expanded;
    internal Geometry Contour=>surface.Contour;
    internal TextBlock HeaderLabel=>summary;
    internal double PeekOpacity=>peekPanel.Opacity;
    internal bool ContentFits=>scroll.ExtentHeight<=scroll.ViewportHeight+1;
    internal bool DiagnosticRun {get;set;}
    public OverlayWindow(App app)
    {
        this.app=app;GlassDockAppearance.ApplyControls(this);Title="SentoBar";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true;Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;ShowActivated=false;
        FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");FontSize=13;UseLayoutRounding=false;SnapsToDevicePixels=false;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var header=new Grid();header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        activity.Margin=new(0,0,9,0);var mediaMarker=new Grid();mediaMarker.Children.Add(activity);closedCover.Child=WrapArtwork(closedCoverImage);mediaMarker.Children.Add(closedCover);
        feedbackLeft.Children.Add(feedbackIcon);feedbackLeft.Children.Add(feedbackInlineValue);var markers=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};markers.Children.Add(mediaMarker);markers.Children.Add(feedbackLeft);header.Children.Add(markers);
        header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});Grid.SetColumn(feedbackLevel,3);header.Children.Add(feedbackLevel);
        summary.TextWrapping=TextWrapping.NoWrap;summary.TextTrimming=TextTrimming.CharacterEllipsis;summary.FontWeight=FontWeights.Medium;
        closedSummaryHost.Child=summary;Grid.SetColumn(closedSummaryHost,1);header.Children.Add(closedSummaryHost);Grid.SetColumn(closedTitleWave,1);header.Children.Add(closedTitleWave);Grid.SetColumn(awakeMark,2);awakeMark.Margin=new(8,0,0,0);awakeMark.ToolTip=Localization.Text("Keep awake is active");UI.Named(awakeMark,Localization.Text("Keep awake is active"));awakeMark.Visibility=Visibility.Collapsed;header.Children.Add(awakeMark);Grid.SetColumn(compactClock,4);compactClock.Margin=new(12,0,0,0);compactClock.FontWeight=FontWeights.SemiBold;header.Children.Add(compactClock);
        compact=new Button{Content=header,Padding=new(14,0,14,0),Margin=new(0),Background=Brushes.Transparent,BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top};
        UI.Named(compact,Localization.Text("Open or close island"));compact.ToolTip=Localization.Text("Click to open · Esc to close");
        Motion.Button(compact);
        compact.Click+=(_,_)=> {if(app.Notifications.Current!=null && !expanded){OpenNotice();return;}if(expanded)Collapse();else{LeaveAssistantPanel();Reveal();}};
        scroll=UI.Scroll(body);scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;scroll.VerticalAlignment=VerticalAlignment.Top;scroll.HorizontalAlignment=HorizontalAlignment.Center;scroll.Visibility=Visibility.Collapsed;scroll.Opacity=0;scroll.RenderTransform=bodySlide;
        scroll.ScrollChanged+=ObserveExpandedExtent;
        root.RenderTransform=tuckSlide;root.MouseLeftButtonDown+=(_,e)=>{if(TuckRequested && !expanded && e.OriginalSource==surface){Reveal();e.Handled=true;}};root.Children.Add(surface);root.Children.Add(visuals);visuals.Children.Add(compact);visuals.Children.Add(scroll);dockHost.Children.Add(root);dockHost.Clip=dockBoundary;Content=dockHost;
        InitializeAssistantIsland(header);Grid.SetColumnSpan(idleDate,header.ColumnDefinitions.Count);header.Children.Add(idleDate);idleDockReady=true;InitializeDockEditing();
        surface.ContourChanged+=()=>{visuals.Clip=surface.Contour;PositionCore(true);};
        foreach(var number in new[]{clock,compactClock,idleDate,cpu,ram})Typography.SetNumeralAlignment(number,FontNumeralAlignment.Tabular);
        title.FontWeight=FontWeights.SemiBold;clock.FontWeight=compactClock.FontWeight=FontWeights.Bold;
        Typography.SetNumeralAlignment(compactClock,FontNumeralAlignment.Tabular);
        SourceInitialized+=(_,_)=>
        {
            hwnd=new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd,-20,Native.GetWindowLong(hwnd,-20)|0x80);
            HwndSource.FromHwnd(hwnd)?.AddHook(WindowMessage);
            ConfigureHotkey();
            ApplySettings();
        };
        SizeChanged+=(_,_)=>Position();
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)InvalidateSystemMonitor();};
        PreviewKeyDown+=(_,e)=> {if(e.Key==Key.Escape && mediaControls?.Close()==true){e.Handled=true;return;}if(dockEditing){if(e.Key==Key.Escape){foreach(var grip in new[]{moveGrip,resizeLeft,resizeRight})if(grip.IsDragging)grip.CancelDrag();e.Handled=true;}return;}if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){ShowCommands();e.Handled=true;}else if(e.Key==Key.Escape){if(assistantOpen || assistantPeeking){app.Assistant.StopSession();CloseAssistant();}else if(commandOpen)CloseCommands();else Collapse();e.Handled=true;}};
        PreviewMouseDown+=(_,e)=>{if(mediaControls?.IsOpen==true && !mediaControls.ContainsControl(e.OriginalSource as DependencyObject))mediaControls.Close(false);};
        Closing+=(_,e)=> {if(!app.Quitting){e.Cancel=true;SetVisibility(false);}};
        Deactivated+=(_,_)=>HandlePanelDeactivated();
        app.SettingsChanged+=ApplySettings;app.SettingsChanged+=ApplySystemDisplaySettings;app.Updated+=Update;Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
        volume.ValueChanged+=(_,_)=> {if(!updating){app.Audio.SetVolume(volume.Value/100);volumeText.Text=$"{volume.Value:0}%";mediaControls?.Refresh(volume.Value,app.Audio.Muted,app.Audio.Available,false);}};
        sessions.SelectionChanged+=(_,_)=> {if(!updating && sessions.SelectedIndex>=0 && sessions.SelectedIndex<app.Media.Sessions.Count)app.Media.Select(app.Media.Sessions[sessions.SelectedIndex]);};
        InitializeDisplayFollow();InitializeEnvironmentWatch();InitializeCompactInteraction();InitializeLiveActivity();InitializeEnhancements();InitializeInteractionFeatures();ApplySettings();
    }
    private bool revealedByShortcut;

    private IntPtr WindowMessage(IntPtr handle,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
    {if(message==0x84){var packed=lparam.ToInt64();var point=PointFromScreen(new Point((short)(packed & 0xffff),(short)((packed>>16)&0xffff)));if(!VisiblePoint(point)){handled=true;return new IntPtr(-1);}}if(message==0x20E && (peeking || expanded) && PointerInside()){int delta=(short)((wparam.ToInt64()>>16)&0xffff);if(peeking)RoutePeekWheel(delta,true,InputHitTest(Mouse.GetPosition(this)) as DependencyObject);else if(!RoutePanelWheel(delta,true,InputHitTest(Mouse.GetPosition(this)) as DependencyObject))return IntPtr.Zero;handled=true;return IntPtr.Zero;}if(message==0x312 && wparam.ToInt32()==TuckHotkeyId){if(!DiagnosticRun)ToggleTuck();handled=true;return IntPtr.Zero;}if(message==0x312 && wparam.ToInt32()==VisibilityHotkeyId){if(DiagnosticRun){handled=true;return IntPtr.Zero;}ToggleVisibility();handled=true;return IntPtr.Zero;}if(message==0x312 && wparam.ToInt32()==HotkeyId)
    {
        handled=true;
        if(hotkeyRegistered && (!DiagnosticRun || DiagnosticHotkeyRegistration!=null))
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(ToggleByShortcut));
        return IntPtr.Zero;
    }if(message==0x21 && !expanded){handled=true;return new IntPtr(3);}if(message==0x2E0)Dispatcher.BeginInvoke(ReflowDisplay);return IntPtr.Zero;}
    private bool displayRefreshQueued,displayRecoveryDisposed;
    private void DisplayChanged(object? sender,EventArgs e)=>Dispatcher.BeginInvoke(()=>
    {
        if(DiagnosticRun || displayRecoveryDisposed || displayRefreshQueued)return;displayRefreshQueued=true;
        Dispatcher.BeginInvoke(()=>{displayRefreshQueued=false;if(DiagnosticRun || displayRecoveryDisposed || app.Dispatcher.HasShutdownStarted)return;RefreshRuntimeDisplay();app.RuntimeDisplayChanged();});
    });
    internal void RefreshRuntimeDisplay(){if(DiagnosticRun || displayRecoveryDisposed)return;Native.RefreshDisplays();ApplySettings();ReflowDisplay();ConfigureDisplayFollow();CheckEnvironment();}
    private double PanelFramePadding=>app.Settings.CompactLayout && !assistantOpen && !commandOpen?44:26;
    private bool VoiceRoomOpen=>app.Settings.CompactLayout && !assistantOpen && !commandOpen && activePage=="voice";
    private bool FitExpandedContent=>!assistantOpen && !commandOpen &&
        (activePage is "timer" or "focus" or "power" or "awake" or "tasks" || activePage=="status" && monitorTab=="overview");

    private void ObserveExpandedExtent(object sender,ScrollChangedEventArgs e)
    {
        if(!ReferenceEquals(e.OriginalSource,scroll) || !expanded || !app.Settings.CompactLayout || !FitExpandedContent ||
           !scroll.IsVisible || e.ExtentHeightChange==0)return;
        // A new monitor row can be laid out after a synchronous measure of the page.
        // Reconcile the contour with the actual measured extent of the outer viewport.
        fittedExtent=(activePage,scroll.Width,app.Settings.PanelScale,e.ExtentHeight);
        if(fitQueued || e.ExtentHeight<=e.ViewportHeight+1)return;
        fitQueued=true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>
        {
            fitQueued=false;
            if(!expanded || !FitExpandedContent)return;
            double previous=expandedHeight;
            Dimensions();
            if(expandedHeight>previous+.5)
                motion.Go(surface,IslandSurface.SurfaceHeightProperty,expandedHeight,Math.Min(300,app.Settings.AnimationMs));
        }));
    }

    private double RemainingPanelHeight(FrameworkElement viewport,double panelHeight)
    {
        double remaining=(panelHeight-PanelFramePadding)/app.Settings.PanelScale;
        var constraint=new Size(bodyWidth,double.PositiveInfinity);
        // Reserve room for the title and controls above or below the scrollable area.
        for(FrameworkElement child=viewport;child!=body && child.Parent is Panel parent;child=parent)
        {
            if(parent is not StackPanel {Orientation:Orientation.Vertical})continue;
            foreach(FrameworkElement sibling in parent.Children)
            {
                if(sibling==child || sibling.Visibility==Visibility.Collapsed)continue;
                sibling.Measure(constraint);
                remaining-=sibling.DesiredSize.Height;
            }
        }
        return remaining-2;
    }

    private void Dimensions(bool contentChanged=false)
    {
        UpdateAmbientMotion();
        var screen=Native.ChooseScreen(app.Settings);var scale=Native.Scale(screen);
        var workArea=Native.PanelWorkArea(screen);
        expandedWidth=assistantOpen || VoiceRoomOpen?AssistantView.PanelSize(app.Settings,VoiceRoomOpen).Width:MediaLyricsLayout.Width(app.Settings,Math.Max(1,workArea.Width/scale-24),ShowLyricsLayout);
        double available=Math.Max(1,workArea.Height/scale-16);
        bodyWidth=Math.Max(140,(expandedWidth-app.Settings.PanelPadding*2)/app.Settings.PanelScale);
        body.Width=bodyWidth;
        ArrangeMediaLyrics();SizeClipboardViewport();SizeWeatherViewport();
        SizeTaskViewport(Math.Min(app.Settings.PanelMaxHeight,available));
        if(activePage=="translator" && !assistantOpen && !commandOpen)
        {
            compactPages.TryGetValue(activePage,out var pageView);
            var translator=app.Settings.CompactLayout ? pageView as TranslatorView : body.Children.OfType<TranslatorView>().FirstOrDefault();
            if(translator?.BrowserViewport is {} web)
                web.Height=Math.Clamp(RemainingPanelHeight(web,Math.Min(available,app.Settings.PanelMaxHeight)),100,720);
        }
        if(activePage=="status")sizeMonitorViewport?.Invoke();
        // Keep room for the expanding lyric column; shrinking the contour does not
        // resize its layered host in the middle of the return animation.
        if(expanded){if(Width<WindowHostWidth)Width=WindowHostWidth;if(Height<HostHeight)Height=HostHeight;}
        if(body.LayoutTransform is ScaleTransform scaling){scaling.ScaleX=scaling.ScaleY=app.Settings.PanelScale;}else body.LayoutTransform=new ScaleTransform(app.Settings.PanelScale,app.Settings.PanelScale);
        double viewportWidth=Math.Max(0,expandedWidth-app.Settings.PanelPadding*2+PanelScrollGutter);
        double desired=assistantOpen || VoiceRoomOpen?AssistantView.PanelSize(app.Settings,VoiceRoomOpen).Height:app.Settings.PanelMaxHeight;
        bool fitPage=FitExpandedContent;
        if(!assistantOpen && !VoiceRoomOpen && app.Settings.CompactLayout && (app.Settings.PanelAutoHeight || fitPage))
        {
            double contentHeight=0;var constraint=new Size(bodyWidth,double.PositiveInfinity);
            // Measure the selected page directly: the collapsed ScrollViewer and stretched
            // page host can otherwise report zero or the previous tab's arranged height.
            foreach(FrameworkElement child in body.Children)
            {
                FrameworkElement measured=child;
                if(child==compactPageHost){if(!compactPages.TryGetValue(activePage,out var page))continue;measured=page;}
                if(contentChanged)measured.InvalidateMeasure();measured.Measure(constraint);contentHeight+=measured.DesiredSize.Height;
            }
            double measuredHeight=contentHeight*app.Settings.PanelScale+PanelFramePadding;
            if(fitPage)
            {
                if(fittedExtent is {} last && last.Page==activePage &&
                   Math.Abs(last.Width-viewportWidth)<.5 && last.Scale==app.Settings.PanelScale)
                    measuredHeight=Math.Max(measuredHeight,last.Height+PanelFramePadding);
                desired=Math.Max(app.Settings.PanelAutoHeight?184:desired,Math.Ceiling(measuredHeight)+1);
            }
            else desired=Math.Clamp(measuredHeight,184,app.Settings.PanelMaxHeight);
        }
        expandedHeight=Math.Max(app.Settings.Height,Math.Min(desired,available));
        if(expanded && Height<expandedHeight)Height=expandedHeight;
        scroll.Width=viewportWidth;scroll.Height=Math.Max(0,expandedHeight-PanelFramePadding);scroll.Margin=new(0,PanelFramePadding==44?20:10,-PanelScrollGutter,0);
        SizeVoiceViewport();
    }
    private void ApplySettings()
    {
        var editorState=CaptureEditorState();
        if(ApplyIncrementalSettings(OverlaySettingsState.Capture(app.Settings))){RestoreEditorState(editorState);return;}
        classicMixerOpen=false;if(activePage=="mixer")activePage="media";
        FlushNotes();ConfigureHotkey();var s=app.Settings;refreshHz=Native.RefreshRate(Native.ChooseScreen(s));Motion.Configure(s);var backdrop=app.PanelBackground.Get(s,app.Store.DirectoryPath);surface.SetPanelBackdrop(backdrop);
        ApplyDockOpacity(!expanded && !peeking);surface.Fill=UI.Brush(s.Background);surface.GlassStyle=s.GlassStyle;surface.SetMaterial(s.Background,s.GlassStrength);surface.Notch=s.UsesTopNotch;surface.Radius=s.Radius;
        hoverDelay.Interval=TimeSpan.FromMilliseconds(app.Settings.HoverDelayMs);detailDelay.Interval=TimeSpan.FromMilliseconds(app.Settings.HoverDetailDelayMs);
        HideNotice();ClearPeekClockEditor();EndPeekGesture();peeking=false;peekPanel.BeginAnimation(OpacityProperty,null);peekPanel.Opacity=0;peekPanel.Visibility=Visibility.Collapsed;compact.BeginAnimation(OpacityProperty,null);compact.Opacity=1;compact.IsHitTestVisible=true;StopHoverTimers();
        compact.Width=Math.Max(120,Math.Min(s.Width,expandedWidth)-(surface.Notch?32:12));compact.Height=s.Height;compact.MinHeight=s.Height;Dimensions();if(expanded)EnsureBody();Dimensions();motion.Dispose();Width=WindowHostWidth;Height=Math.Max(HostHeight,s.Height);
        scroll.BeginAnimation(OpacityProperty,null);scroll.Opacity=expanded?1:0;scroll.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
        bodySlide.BeginAnimation(TranslateTransform.YProperty,null);bodySlide.Y=expanded?0:-8;
        motion.Snap(surface,IslandSurface.SurfaceWidthProperty,expanded?expandedWidth:ClosedSurfaceWidth);motion.Snap(surface,IslandSurface.SurfaceHeightProperty,expanded?expandedHeight:s.Height);
        motion.Snap(surface,IslandSurface.GlassLiftProperty,expanded?1:0);
        surface.Refresh();ApplyEnvironmentTuck();Position();Update();ConfigureLiveActivity();RestoreEditorState(editorState);
    }
    private void BuildBody()
    {
        mediaControls?.Close(false);mediaControls=null;bodyInitialized=true;bodyDirty=false;
        bodyReflow.Clear();pendingCompactPages.Clear();expandedDetachButtons.Clear();BodyBuilds++;
        BuildBodyContent();RefreshExpandedDetachButtons();ApplyHeadingTypography(body);
    }
    private void BuildBodyContent()
    {
        if(assistantOpen){MountAssistantView();return;}
        InvalidateSystemMonitor();
        foreach(var control in new FrameworkElement[]{title,artist,clock,date,cpu,ram,battery,volumeText,artwork,sessions,volume,cpuBar,ramBar,timelinePanel})
        {if(control.Parent is Panel p)p.Children.Remove(control);else if(control.Parent is Decorator d)d.Child=null;else if(control.Parent is ContentControl c)c.Content=null;}
        body.Children.Clear();widgets.Children.Clear();compactPages.Clear();compactTabs.Clear();compactPageHost.Children.Clear();batteryCard=null;play=null!;mute=null!;

        if(commandOpen){body.Children.Add(BuildCommandPage());return;}
        if(app.Settings.CompactLayout){BuildCompactBody();return;}
        if(classicMixerOpen){var mixer=BuildMixerPage();body.Children.Add(mixer);return;}
        if(hoverPanelWidget is {} widgetId)
        {
            if(Settings.ToolNames.ContainsKey(widgetId))
            {
                toolsMode=widgetId;
                var back=UI.Button(Localization.Text("Back to widgets"),()=>{hoverPanelWidget=null;BuildBody();ResizeToolPanel();});
                body.Children.Add(DetachedPreviewManager.Supports(widgetId)?WithExpandedDetachButton(back,widgetId):back);
                body.Children.Add(BuildToolsPage());
            }
            else
            {
                if(DetachedPreviewManager.Supports(widgetId))
                {
                    var detach=CreateExpandedDetachButton(widgetId);
                    detach.HorizontalAlignment=HorizontalAlignment.Right;
                    body.Children.Add(detach);
                }
                body.Children.Add(BuildCompactPage(PageFor(widgetId)));
            }
            return;
        }
        var heading=new DockPanel{Margin=new(2,0,4,12)};var settings=Icons.Button("settings",Localization.Text("Settings"),app.ShowSettings,false,32);settings.Margin=new(0);
        DockPanel.SetDock(settings,Dock.Right);heading.Children.Add(settings);var bell=NotificationBell(32);bell.Margin=new(0,0,6,0);DockPanel.SetDock(bell,Dock.Right);heading.Children.Add(bell);var name=UI.Heading(Localization.Text("Activity"),18);name.FontWeight=FontWeights.SemiBold;heading.Children.Add(name);body.Children.Add(heading);body.Children.Add(widgets);
        double full=bodyWidth,half=(full-10)/2;widgets.Width=full+10;
        foreach(var widget in app.Settings.Widgets.Where(w=>w.Enabled))
        {
            Border card;bool small=false;
            switch(widget.Id)
            {
                case "media":
                    var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;artist.TextWrapping=TextWrapping.NoWrap;artist.TextTrimming=TextTrimming.CharacterEllipsis;artist.Margin=new(0,4,0,0);info.Children.Add(WrapTitle(title));info.Children.Add(WrapTitle(artist));
                    var art=new Border{CornerRadius=new(13),Child=WrapArtwork(artwork),ClipToBounds=true,Margin=new(0,0,14,0)};art.SizeChanged+=(_,_)=>art.Clip=new RectangleGeometry(new Rect(0,0,art.ActualWidth,art.ActualHeight),13,13);
                    var mediaGrid=new Grid();mediaGrid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});mediaGrid.ColumnDefinitions.Add(new());mediaGrid.Children.Add(art);Grid.SetColumn(info,1);mediaGrid.Children.Add(info);
                    previous=Icons.Button("previous",Localization.Text("Previous track"),()=>_=app.Media.Command("previous"),false,42);play=Icons.Button("play",Localization.Text("Play or pause"),()=>_=app.Media.Command("toggle"),true,50);playIcon="";next=Icons.Button("next",Localization.Text("Next track"),()=>_=app.Media.Command("next"),false,42);previous.Background=next.Background=Brushes.Transparent;
                    var transport=GlassDockAppearance.ActionRow(previous,play,next);transport.HorizontalAlignment=HorizontalAlignment.Center;transport.Margin=new(0,10,0,2);UI.Named(sessions,Localization.Text("Media session"));sessions.ToolTip=Localization.Text("Choose a media app");sessions.Margin=new(0,6,0,0);
                    card=UI.Card(Localization.Text("Now playing"),mediaGrid,transport,sessions);break;
                case "volume":
                    UI.Named(volume,Localization.Text("Windows volume"));volume.ClearValue(WidthProperty);volume.Margin=new(12,0,10,0);mute=Icons.Button("volume",Localization.Text("Mute or unmute"),()=> {app.Audio.ToggleMute();Update();},false,30);mute.Background=Brushes.Transparent;mute.Padding=new(4);mute.Margin=new(0);muteIcon="";
                    var audioOutput=UI.Button("",OpenAudioMenu);audioOutput.Content=volumeText;audioOutput.MinHeight=28;audioOutput.Padding=new(5);UI.Named(audioOutput,Localization.Text("Audio devices and microphone"));var audioRow=new DockPanel();DockPanel.SetDock(mute,Dock.Left);audioRow.Children.Add(mute);DockPanel.SetDock(audioOutput,Dock.Right);audioRow.Children.Add(audioOutput);audioRow.Children.Add(volume);card=UI.Card(Localization.Text("Volume"),audioRow);break;
                case "voice":card=UI.Card(Localization.Text("Voice companion"),new AssistantVoiceView(app));break;
                case "stopwatch":card=UI.Card(Localization.Text("Stopwatch"),new StopwatchView(app));break;
                case "translator":card=UI.Card(Localization.Text("Translator"),UI.CaptionButton("Open translator",()=>OpenHoverPanel("translator",openClassicWidget:true)));break;
                case "timer":small=true;card=UI.Card(Localization.Text("Timer"),new CountdownView(app,false,false));break;
                case "focus":small=true;card=UI.Card(Localization.Text("Focus"),new CountdownView(app,true,false));break;
                case "clock":small=true;date.Margin=new(0,6,0,2);card=UI.Card(Localization.Text("Local time"),clock,date);break;
                case "system":small=true;card=BuildClassicSystemCard();break;
                case "battery":small=true;card=UI.Card(Localization.Text("Battery"),battery);batteryCard=card;break;
                case "shortcuts":
                    var shortcuts=new WrapPanel();foreach(var shortcut in app.Settings.Shortcuts){var button=LaunchButton(shortcut);shortcuts.Children.Add(button);}card=UI.Card(Localization.Text("Quick launch"),UI.CaptionButton("Add shortcut",()=>app.ShowSettings("Launch")),UI.Button(Localization.Text("Search commands  ·  Ctrl+K"),()=>ShowCommands()),shortcuts);card.Tag="shortcut-drop";break;
                case "tools":card=UI.Card(Localization.Text("Tools"),BuildToolsPage());break;
                default:if(Settings.ToolNames.ContainsKey(widget.Id)){string toolId=widget.Id;card=UI.Card(Localization.Text(Settings.ToolNames[toolId]),UI.Button(Localization.Text("Open ")+Localization.Text(Settings.ToolNames[toolId]),()=>ShowTools(toolId)));}else continue;break;
            }
            if(DetachedPreviewManager.Supports(widget.Id) && card.Child is StackPanel content && content.Children[0] is TextBlock label)
            {
                content.Children.RemoveAt(0);
                label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
                content.Children.Insert(0,WithExpandedDetachButton(label,widget.Id));
            }
            AutomationProperties.SetAutomationId(card,"Widget "+widget.Id);
            card.Width=small?half:full;card.Margin=new(0,0,small?10:0,10);
            if(small)card.MinHeight=widget.Id is "timer" or "focus"?184:120;
            widgets.Children.Add(card);bodyReflow.Add(()=>{card.Width=small?(bodyWidth-10)/2:bodyWidth;widgets.Width=bodyWidth+10;});
        }
    }
    private void ToggleByShortcut()
    {
        if(expanded){Collapse();return;}
        revealedByShortcut=true;
        Reveal();
        const uint keepPosition=0x0001|0x0002|0x0010;
        Native.SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,keepPosition);
    }

    public void Reveal(bool activate=true,bool followSelection=true)
    {
        mediaControls?.Close(false);assistantPendingReply=null;HideAssistantPeek();
        EnsureBody();
        if(!expanded && followSelection && app.Settings.CompactLayout && !assistantOpen && !commandOpen &&
            activePage!="mixer" && selectedPanelWidget is {} widget)
        {
            string page=PageFor(widget);
            if(!compactPages.ContainsKey(page) && PeekPages().Contains(widget))
            {
                hoverPanelWidget=widget;
                BuildBody();
            }
            SelectPage(page,false,false);
        }
        Dimensions();
        HideNotice();ClearPeekClockEditor();EndPeekGesture();StopHoverTimers();automaticPreview=false;activityDismiss.Stop();previewKind=activityTitle=activityDetail="";userHidden=false;app.Previews?.SetHidden(false);RememberExternalForeground();visibilityOverride=lastExternalForeground;revealOverride=visibilityOverride!=IntPtr.Zero;environmentHidden=false;SetTucked(false);Show();Position();if(expanded){if(activate)Activate();return;}expanded=true;peeking=false;RefreshNoticeEdge();peekPanel.Visibility=Visibility.Collapsed;compact.IsHitTestVisible=true;Motion.Fade(compact,1,120);Dimensions();
        // The layered HWND stays fixed across all three states; only its alpha contour changes.
        scroll.Visibility=Visibility.Visible;scroll.IsHitTestVisible=true;
        ConfigurePerformance();motion.Go(surface,IslandSurface.SurfaceWidthProperty,expandedWidth,app.Settings.AnimationMs);motion.Go(surface,IslandSurface.SurfaceHeightProperty,expandedHeight,app.Settings.AnimationMs);motion.OnComplete(()=>{});
        motion.Go(surface,IslandSurface.GlassLiftProperty,1,app.Settings.AnimationMs);WakeLiveRendering();
        Motion.Fade(scroll,1,Math.Min(260,app.Settings.AnimationMs));Motion.To(bodySlide,TranslateTransform.YProperty,0,320);
        if(activate){Activate();if(app.Settings.CompactLayout && compactTabs.TryGetValue(activePage,out var focusTab))focusTab.Focus();else scroll.Focus();}outside?.Dispose();outside=DiagnosticRun?null:new OutsideClick(this,DismissMediaOrCollapse,p=>VisiblePoint(p) || OwnedPopupOpen,WakeLiveRendering,()=>!liveRendering && app.Settings.GlassStyle && app.Settings.LiveActivity && Motion.Enabled,ChatTextInputClick);Update();
    }
    public void Collapse()
    {
        revealedByShortcut=false;
        mediaControls?.Close(false);HideAssistantPeek();ReleaseRevealOverride();
        shelfDropBrowsing=false;
        if(hoverPanelWidget!=null){hoverPanelWidget=null;bodyDirty=true;}
        InvalidateSystemMonitor();
        HideNotice();ClearPeekClockEditor();EndPeekGesture();StopHoverTimers();FlushNotes();automaticPreview=false;activityDismiss.Stop();previewKind=activityTitle=activityDetail="";foreach(var label in marqueeLabels.Values)label.Reset();if(!expanded && !peeking){ApplyEnvironmentTuck();return;}expanded=false;peeking=false;UpdateAmbientMotion();UpdateClosedMediaIcon();outside?.Dispose();outside=null;peekPanel.IsHitTestVisible=false;Motion.Fade(peekPanel,0,90);compact.IsHitTestVisible=true;Motion.Fade(compact,1,120);scroll.IsHitTestVisible=false;Motion.Fade(scroll,0,100);Motion.To(bodySlide,TranslateTransform.YProperty,-8,150);
        motion.Go(surface,IslandSurface.SurfaceWidthProperty,ClosedSurfaceWidth,Math.Max(160,app.Settings.AnimationMs*.78));motion.Go(surface,IslandSurface.SurfaceHeightProperty,app.Settings.Height,Math.Max(160,app.Settings.AnimationMs*.78));
        motion.Go(surface,IslandSurface.GlassLiftProperty,0,Math.Max(160,app.Settings.AnimationMs*.78));
        CloseMixer();
        RefreshAssistantCharacter();
        RefreshNoticeEdge();QueueNoticeBanner();
        if(TuckRequested){ApplyEnvironmentTuck();return;}
        motion.OnComplete(()=> {if(expanded || peeking)return;peekPanel.Visibility=Visibility.Collapsed;assistantPeek.Visibility=Visibility.Collapsed;scroll.Visibility=Visibility.Collapsed;SyncAssistantVisibility();});
    }
    public void ToggleVisibility()=>SetVisibility(userHidden || !IsVisible);
    private void SetVisibility(bool show)
    {
        FinishFileDrop(false);
        RememberExternalForeground();
        Collapse();userHidden=!show;
        visibilityOverride=show?lastExternalForeground:IntPtr.Zero;revealOverride=false;
        environmentHidden=false;SetTucked(false);
        app.Previews?.SetHidden(!show);if(!show)app.HideAssistant();if(show){Show();Position();}else Hide();
    }
    private IntPtr visibilityOverride,lastExternalForeground;
    private IntPtr RememberExternalForeground()
    {
        var foreground=ExternalForegroundForRules();
        if(!DiagnosticRun && ChatTextInputWindow(foreground))return IntPtr.Zero;
        lastExternalForeground=VisibilityPolicy.LatestExternalForeground(foreground,lastExternalForeground,Native.IsExternalWindow(lastExternalForeground));
        return foreground;
    }
    internal bool EnvironmentHidden=>TuckRequested;
    internal bool UserHidden=>userHidden;
    internal IntPtr VisibilityOverride=>visibilityOverride;
    private void UpdateDockBoundary()
    {
        double inset=Math.Max(0,(ActualWidth-PaintedWidth)/2),width=Math.Max(0,ActualWidth),height=Math.Max(0,ActualHeight);
        var rect=app.Settings.DockEdge switch
        {
            "Bottom"=>new Rect(0,0,width,Math.Max(0,PaintedHeight)),
            "Left"=>new Rect(inset,0,Math.Max(0,width-inset),height),
            "Right"=>new Rect(0,0,Math.Min(width,inset+PaintedWidth),height),
            _=>new Rect(0,0,width,height)
        };
        if(dockBoundary.Rect!=rect)dockBoundary.Rect=rect;
    }
    private double positionScale=1;
    private System.Drawing.Rectangle positionBounds;
    private bool positionContextReady;
    private void Position()=>PositionCore(false);
    private void PositionCore(bool contourOnly)
    {
        if(hwnd==IntPtr.Zero || positioning)return;UpdateDockBoundary();positioning=true;
        try{var s=app.Settings;
            // Contour animation changes only painted geometry. Monitor/DPI discovery
            // belongs to placement, display, settings and follow events, not each frame.
            if(!contourOnly || !positionContextReady){var screen=Native.ChooseScreen(s);positionScale=Native.Scale(screen);positionBounds=s.DockEdge=="Top"?screen.Bounds:Native.PanelWorkArea(screen);positionContextReady=true;}
            var scale=positionScale;var b=positionBounds;var width=(int)Math.Ceiling(ActualWidth*scale);var height=(int)Math.Ceiling(ActualHeight*scale);if(width<1 || height<1)return;
            var point=MonitorFollowPolicy.Place(s,b,scale,width,Math.Min(height,(int)Math.Ceiling(PaintedHeight*scale)),TuckRequested,(int)Math.Ceiling(PaintedWidth*scale));Native.GetWindowRect(hwnd,out var current);if(followMoving){followTarget=point;return;}if(current.Left!=point.X || current.Top!=point.Y)Native.SetWindowPos(hwnd,new IntPtr(-1),point.X,point.Y,0,0,0x0010|0x0001);
        }finally{positioning=false;}
    }
    public void CheckEnvironment()
    {
        if(dockEditing)return;
        if(DiagnosticRun && !diagnosticForeground.HasValue && !manualTuck && !app.Settings.AlwaysTucked){Position();return;}
        var foreground=RememberExternalForeground();
        if(userHidden)return;
        visibilityOverride=VisibilityPolicy.RetainOverride(visibilityOverride,foreground);
        // The taskbar, Start or SentoBar's own windows do not uncover a maximized app behind them.
        var ruleWindow=DiagnosticRun?foreground:VisibilityPolicy.RuleWindow(foreground,lastExternalForeground,Native.ForegroundIsTransientShellOrOwn());
        bool hide=visibilityOverride==IntPtr.Zero && Native.ShouldHideOn(Native.ChooseScreen(app.Settings),ruleWindow,app.Settings.HideFullscreen,app.Settings.HideMaximized);
        if(hide && app.Settings.HideAppExceptions.Count>0)hide=VisibilityExceptionPolicy.ShouldHide(hide,app.Settings.HideAppExceptions,Native.WindowProcessName(ruleWindow));
        environmentHidden=hide;
        if(TuckRequested)
        {
            bool engaged=fileDragActive || PointerInside() || PeekInteractionActive || IsMouseCaptureWithin ||
                (expanded && (IsKeyboardFocusWithin || revealedByShortcut || !DiagnosticRun && ChatTextInputWindow(Native.GetForegroundWindow())));
            if(AutoTuckPolicy.ShouldTuck(TuckRequested,userHidden,expanded,peeking,engaged)){Collapse();ApplyEnvironmentTuck();}
        }
        else SetTucked(false);
        Position();
    }
    private void Update()
    {
        if(!IsVisible || userHidden || IsTucked)return;
        var change=app.CurrentUpdate;if(change is RuntimeChange.Productivity or RuntimeChange.Calendar){if(peeking)UpdatePeek();if(change==RuntimeChange.Calendar)SyncAssistantVisibility();return;}var now=app.UpdateSampleTime.ToLocalTime();if((change&(RuntimeChange.Media|RuntimeChange.Countdown|RuntimeChange.Settings))!=0)CheckSmartActivities();ConfigurePerformance();UpdateAmbientMotion();UpdateAudioFeedback();bool On(string id)=>app.Settings.Widgets.Any(w=>w.Id==id && w.Enabled);
        SyncAssistantVisibility();UpdateClosedMediaIcon();if((change&(RuntimeChange.Media|RuntimeChange.Settings))!=0)RefreshAssistantVisuals();Motion.Text(compactClock,now.ToString(app.Settings.Clock24Hour?"HH:mm":"h:mm tt"));UpdateRoadmapStatus(now);
        SetClosedSummary(PrimaryFeedbackVisible?feedbackText:app.Notifications.Current is InternalNotice notice?"● "+notice.Title:CompactDockPresentation.TimedKind(app.Settings,app.Session,now)!=""?CompactDockPresentation.TimedText(app.Settings,app.Session,now):ClosedVoiceActivity?ClosedVoiceLabel:ClosedMediaActive?ClosedMediaText:"");
        if(!liveRendering && !AudioVisualDemand){var session=ActiveCountdown();activity.Sample(0,1,session?.Progress(now)??0,session!=null,session==app.Session.Focus,false,0);}
        WakeLiveRendering();ApplyTitleTypography(!PrimaryFeedbackVisible && (!(On("focus") && app.Session.Focus.Remaining(now)>0) && !(On("timer") && app.Session.Timer.Remaining(now)>0)) && On("media") && app.Media.Available);UpdatePeek();UpdateMixer();
        UpdateSystemMonitor();if(!expanded)return;updating=true;
        try{
            if((change&(RuntimeChange.Media|RuntimeChange.Settings))!=0)
            {
            SyncLyrics();SwapText(title,app.Media.Title);SwapText(artist,app.Media.Artist);SwapArtwork(artwork,app.Media.Artwork);artwork.Visibility=app.Media.Artwork==null?Visibility.Collapsed:Visibility.Visible;
            if(play!=null)
            {
                var icon=app.Media.Playing?"pause":"play";
                if(playIcon!=icon)
                {
                    playIcon=icon;play.Content=Icons.Create(icon,22,Brushes.Black);
                    System.Windows.Automation.AutomationProperties.SetName(play,Localization.Text(app.Media.Playing?"Pause":"Play"));
                }
                play.IsEnabled=app.Media.CanToggle;next.IsEnabled=app.Media.CanNext;previous.IsEnabled=app.Media.CanPrevious;
            }
            var key=string.Join("|",app.Media.Sessions.Select(s=>s.SourceAppUserModelId));bool sessionsChanged=key!=sessionKey;if(sessionsChanged){sessionKey=key;sessions.Items.Clear();foreach(var session in app.Media.Sessions)sessions.Items.Add(MediaService.SessionName(session));}sessions.SelectedIndex=app.Media.Sessions.FindIndex(s=>s.SourceAppUserModelId==app.Media.Selected?.SourceAppUserModelId);var sessionVisibility=app.Media.Sessions.Count>1?Visibility.Visible:Visibility.Collapsed;bool sessionLayoutChanged=sessions.Visibility!=sessionVisibility;sessions.Visibility=sessionVisibility;
            if((sessionsChanged || sessionLayoutChanged) && app.Settings.CompactLayout){Dimensions();motion.Go(surface,IslandSurface.SurfaceHeightProperty,expandedHeight,Math.Min(300,app.Settings.AnimationMs));motion.OnComplete(()=>{});}
            }
            Motion.Text(clock,ExpandedClockText(now.LocalDateTime));date.Visibility=app.Settings.ShowDate?Visibility.Visible:Visibility.Collapsed;Motion.Text(date,DateLabel(now.LocalDateTime));
            if(activePage=="battery")UpdateBatteryOverview();
            if((change&(RuntimeChange.System|RuntimeChange.Settings))!=0){var usage=SystemSummaryUsage();cpu.Text=double.IsFinite(usage.cpu)?$"CPU  {usage.cpu:0}%":Localization.Text("CPU unavailable");ram.Text=Localization.Format("RAM  {0:0.0}/{1:0.0} GB",usage.used,usage.total);Motion.Progress(cpuBar,double.IsFinite(usage.cpu)?usage.cpu:0);Motion.Progress(ramBar,usage.total>0?usage.used/usage.total*100:0);}
            if(!volume.IsMouseCaptureWithin && !volume.IsKeyboardFocusWithin)volume.Value=app.Audio.Volume*100;volume.IsEnabled=app.Audio.Available;volumeText.Text=app.Audio.Available?$"{app.Audio.Volume*100:0}%":"—";volume.ToolTip=app.Audio.Device;
            var currentMute=app.Audio.Muted?"muted":"volume";if(mute!=null && muteIcon!=currentMute){muteIcon=currentMute;mute.Content=Icons.Create(currentMute,18);}
            var power=Forms.SystemInformation.PowerStatus;bool hasBattery=(power.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery)==0 && power.BatteryChargeStatus!=Forms.BatteryChargeStatus.Unknown;if(batteryCard!=null)batteryCard.Visibility=hasBattery?Visibility.Visible:Visibility.Collapsed;battery.Text=$"{power.BatteryLifePercent*100:0}% · "+(power.PowerLineStatus==Forms.PowerLineStatus.Online?Localization.Text("Charging"):Localization.Text("Battery"));
            RefreshMediaControls((change&(RuntimeChange.Media|RuntimeChange.Settings))!=0);UpdateTimeline();
        }finally{updating=false;}
    }
    public void Cleanup(){translatorView?.Dispose();StopEnvironmentWatch();app.SettingsChanged-=ConfigureEnvironmentWatch;StopClosedLyrics();displayRecoveryDisposed=true;selectedMonitorRetry.Stop();StopFollowSlide();app.SettingsChanged-=InvalidateHoverDeck;CleanupAssistantIsland();pointerCheck.Stop();app.SettingsChanged-=ConfigureDisplayFollow;app.SettingsChanged-=RefreshDockHandles;shelfThumbnails.Clear();CleanupInteractionFeatures();StopFeedback();StopSystemMonitor();FlushNotes();app.Productivity.Changed-=ProductivityChanged;app.Calendar.Changed-=CalendarChanged;app.Awake.Changed-=AwakeChanged;activityDismiss.Stop();if(hotkeyRegistered)UnregisterHotKey(hwnd,HotkeyId);if(visibilityHotkeyRegistered)UnregisterHotKey(hwnd,VisibilityHotkeyId);if(tuckHotkeyRegistered)UnregisterHotKey(hwnd,TuckHotkeyId);hotkeyRegistered=visibilityHotkeyRegistered=tuckHotkeyRegistered=false;StopHoverTimers();liveTick.Stop();StopLiveRendering();tuckMotion.Dispose();motion.Dispose();outside?.Dispose();app.SettingsChanged-=ApplySettings;app.Updated-=Update;Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;}
}
