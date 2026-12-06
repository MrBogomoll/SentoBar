using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace SentoBar;
public sealed partial class SettingsWindow
{
    private readonly IslandSurface ambientPreview=new(){Fill=System.Windows.Media.Brushes.Transparent,Notch=false,IsHitTestVisible=false,UseGlassDock=true};
    private void InitializeAmbientPreview()
    {
        ambientPreview.SizeChanged+=(_,_)=>{ambientPreview.BeginUpdate();ambientPreview.SurfaceWidth=ambientPreview.ActualWidth;ambientPreview.SurfaceHeight=ambientPreview.ActualHeight;ambientPreview.EndUpdate();};
        IsVisibleChanged+=(_,_)=>RefreshAmbientPreview();StateChanged+=(_,_)=>RefreshAmbientPreview();previewStage.IsVisibleChanged+=(_,_)=>RefreshAmbientPreview();
        Closed+=(_,_)=>app.AmbientAudio.Remove(ambientPreview);
    }
    private void RefreshAmbientPreview()
    {
        var s=app.Settings;
        bool compactLighting=previewMode is "Closed" or "Hover";
        string widget=compactLighting?"closed":previewContent switch{"Music"=>"media","Timer"=>"timer","Focus"=>"focus","Stopwatch"=>"stopwatch","System"=>"system","Note"=>"notes","Tasks"=>"tasks","Calendar"=>"calendar","Shelf"=>"files","Smart clipboard"=>"clips","AI"=>"ai","Launch"=>"shortcuts",_=>"preview"};
        bool idle=previewMode=="Closed" && previewContent=="Music" && !(app.Media.Available && app.Media.Playing && s.ClosedMediaContent!="None" && s.Widgets.Any(w=>w.Id=="media" && w.Enabled)) && CompactDockPresentation.TimedKind(s,app.Session,DateTimeOffset.UtcNow).Length==0;
        bool playing=app.Media.Available && app.Media.Playing && !app.Media.SourceDisabled;
        bool live=!idle && playing && IsVisible && WindowState!=WindowState.Minimized && previewStage.IsVisible;
        bool moving=live && s.LiveActivity && (!compactLighting || s.ClosedLightFollowsMusic);
        bool reacting=AmbientPolicy.ReactsToAudio(s,live) && (previewMode!="Closed" || s.ClosedLightFollowsMusic);
        bool allowed=AmbientPolicy.Includes(s,widget,app.Media.SourceDisabled,reacting);
        var cover=app.AmbientAudio.CoverColors;
        if(compactLighting && !playing && s.ClosedLightKeepsLastCover)cover=app.AmbientAudio.LastCoverColors;
        var colors=compactLighting?AmbientPolicy.ClosedColors(s,cover,playing):AmbientPolicy.ColorsFor(s,cover);
        ambientPreview.Radius=s.Radius;
        ambientPreview.GlassStyle=s.GlassStyle;
        ambientPreview.GlassStrength=s.GlassStrength;
        ambientPreview.SetBackgroundOpacity(s.DockBackgroundOpacity(previewMode=="Closed"));
        ambientPreview.SetPanelBackdrop(app.PanelBackground.Get(s,app.Store.DirectoryPath));
        ambientPreview.SetGlassDockPalette(UI.Brush(s.Background).Color,allowed?colors.Primary:System.Windows.Media.Colors.Transparent);
        ambientPreview.Refresh();
        ambientPreview.SetAmbient(colors,allowed?s.AmbientStrength:0,s.AmbientSpread,s.AmbientMotion,moving,AmbientLook.From(s));
        app.AmbientAudio.Set(ambientPreview,allowed && reacting);
    }
    private FrameworkElement PremiumChoice(string name,string value,string[] values,Action<string> change)
    {
        var choice=new ComboBox{ItemsSource=values,SelectedItem=value,MinHeight=32,Margin=new(0,4,0,10)};UI.LocalizedName(choice,name);
        choice.SelectionChanged+=(_,_)=>{if(choice.SelectedItem is string selected){change(selected);Save();}};
        if(name.StartsWith("Quiet hours"))return choice;
        string label=name switch{"Ambient scope"=>"Where the light appears","Ambient color source"=>"Color source","Cover palette"=>"Album colors","Ambient audio response"=>"React to music","Ambient movement"=>"Light movement","Interaction feedback"=>"Hover & click feedback","Dock side"=>"Dock position",_=>name};
        var field=new StackPanel();var caption=UI.Caption(label,11,UI.Muted);caption.Margin=new(0,4,0,0);field.Children.Add(caption);field.Children.Add(choice);return field;
    }
    private FrameworkElement MusicLightingSettings()
    {
        var s=app.Settings;
        var panel=new StackPanel();
        panel.Children.Add(LineToggle("Tint with album artwork","Tint with album artwork",s.AlbumAccent,value=>s.AlbumAccent=value));

        var controls=new StackPanel{Visibility=s.CoverAmbient?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(controls,"Ambient light","Turn on the ambient light first.");
        panel.Children.Add(LineToggle("Ambient light","Ambient light",s.CoverAmbient,enabled=>
        {
            s.CoverAmbient=enabled;
            controls.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        }));
        panel.Children.Add(controls);
        controls.Children.Add(BackdropChoice("Ambient audio response","React to music",s.AmbientAudioResponse,
            new[]{"Off","Soft","Responsive","Punchy"},value=>s.AmbientAudioResponse=value));
        var closed=new StackPanel{Visibility=s.ClosedAmbient?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(closed,"Show ambience on closed dock","Turn on lighting for the closed dock first.");
        controls.Children.Add(LineToggle("Show ambience on closed dock","Show ambience on closed dock",s.ClosedAmbient,enabled=>
        {
            s.ClosedAmbient=enabled;
            closed.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        }));
        closed.Children.Add(LineToggle("Follow album artwork during playback","Follow album artwork during playback",s.ClosedLightFollowsMusic,value=>s.ClosedLightFollowsMusic=value));
        closed.Children.Add(LineToggle("Keep the last album color when idle","Keep the last album color when idle",s.ClosedLightKeepsLastCover,value=>s.ClosedLightKeepsLastCover=value));
        ColorControl(closed,"Closed dock light color",s.ClosedLightColor,value=>s.ClosedLightColor=value,new[]{"#7AA8DC","#D9A46D","#B4A0DC","#73BFA6"});
        controls.Children.Add(closed);
        var widgets=new StackPanel();
        foreach(var pair in Settings.Names.Where(p=>p.Key!="tools").Append(new System.Collections.Generic.KeyValuePair<string,string>("ai","AI companion")))
        {
            string id=pair.Key;
            widgets.Children.Add(LineToggle(pair.Value+" ambient",pair.Value,s.AmbientWidgets.Contains(id),enabled=>
            {
                if(enabled){if(!s.AmbientWidgets.Contains(id))s.AmbientWidgets.Add(id);}
                else s.AmbientWidgets.Remove(id);
            }));
        }
        var selected=PanelDisclosure("Choose widgets","Choose widgets",widgets);
        AppearanceNeeds(selected,"Ambient scope","Select individual widgets under Where the light appears.");
        selected.Visibility=s.AmbientScope=="Selected widgets"?Visibility.Visible:Visibility.Collapsed;
        controls.Children.Add(BackdropChoice("Ambient scope","Where the light appears",s.AmbientScope,
            new[]{"All widgets","Music only","Selected widgets"},value=>
            {
                s.AmbientScope=value;
                selected.Visibility=value=="Selected widgets"?Visibility.Visible:Visibility.Collapsed;
            }));
        controls.Children.Add(selected);
        var custom=new StackPanel{Visibility=s.AmbientColorSource.StartsWith("Custom")?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(custom,"Ambient color source","Choose a custom color source first.");
        ColorControl(custom,"Ambient custom color",s.AmbientCustomColor,value=>s.AmbientCustomColor=value,new[]{"#7AA8DC","#D9A46D","#B4A0DC","#73BFA6"});
        var second=new StackPanel{Visibility=s.AmbientColorSource=="Custom blend"?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(second,"Ambient color source","Choose Custom blend to use a second light color.");
        ColorControl(second,"Second ambient color",s.AmbientSecondaryColor,value=>s.AmbientSecondaryColor=value,new[]{"#CB72D9","#50BBD7","#E6AF62","#76C18E"});
        custom.Children.Add(second);
        controls.Children.Add(BackdropChoice("Ambient color source","Color source",s.AmbientColorSource,
            new[]{"Album cover","Accent color","Custom color","Custom blend"},value=>
            {
                s.AmbientColorSource=value;
                custom.Visibility=value.StartsWith("Custom")?Visibility.Visible:Visibility.Collapsed;
                second.Visibility=value=="Custom blend"?Visibility.Visible:Visibility.Collapsed;
            }));
        controls.Children.Add(custom);
        controls.Children.Add(BackdropChoice("Cover palette","Album colors",s.AmbientPalette,new[]{"Single color","Cover blend"},value=>s.AmbientPalette=value));
        AddSlider(controls,"Ambient intensity",s.AmbientStrength*100,0,100,value=>s.AmbientStrength=value/100,"%");
        var fine=new StackPanel();
        fine.Children.Add(BackdropChoice("Ambient movement","Light movement",s.AmbientMotion,new[]{"Still","Breathe","Drift"},value=>s.AmbientMotion=value));
        fine.Children.Add(BackdropChoice("Light direction","Light direction",s.AmbientDirection,new[]{"Bottom","Top","Left","Right","Surround"},value=>s.AmbientDirection=value));
        AddSlider(fine,"Color balance",s.AmbientBalance*100,0,100,value=>s.AmbientBalance=value/100,"%");
        AddSlider(fine,"Light reach",s.AmbientHeight*100,25,200,value=>s.AmbientHeight=value/100,"%");
        AddSlider(fine,"Ambient softness",s.AmbientSoftness*100,0,100,value=>s.AmbientSoftness=value/100,"%");
        AddSlider(fine,"Ambient spread",s.AmbientSpread*100,25,250,value=>s.AmbientSpread=value/100,"%");
        AddSlider(fine,"Ambient sensitivity",s.AmbientSensitivity*100,50,300,value=>s.AmbientSensitivity=value/100,"%",5);
        controls.Children.Add(PanelDisclosure("Fine-tune light","Fine-tune light",fine));
        return PanelDisclosure("Music lighting","Music lighting",panel,()=>Localization.Text(s.CoverAmbient?"On":"Off"));
    }
    private void NotificationPresentationSettings()
    {
        var s=app.Settings;
        var delivery=LineChoice("Notification delivery","Show notifications in",s.NotificationDelivery,
            new[]{"Notch","Windows","Both","Off"},new[]{"On the panel","In Windows","Panel and Windows","Off"},value=>s.NotificationDelivery=value);
        string[] animations={"Lift","Fade","Soft scale"};
        var preview=UI.CaptionButton("Preview notch notification",()=>
        {
            app.Notifications.Post(new Settings{NotificationDelivery="Notch"},new("preview","A little update, right here","This is a preview. Your files and running sessions stay as they are."),false,_=>{},DateTimeOffset.UtcNow);
            app.OpenNotifications();
        });
        var detail=PanelRows(LineChoice("Notification animation","Animation",s.NotificationAnimation,animations,animations,v=>s.NotificationAnimation=v),
            PanelSlider("Notification lifetime","Display duration",s.NotificationSeconds,4,30,v=>s.NotificationSeconds=v,"s",1),
            new Expander{Header=Localization.Text("When does the countdown pause?"),Content=UI.Caption("Compact indicators expire after this time. Open details and active interactions keep the current notification available.",12,UI.Muted)},
            UI.Row(preview));
        page.Children.Add(PanelCard("Notification presentation","Notification display",delivery,
            PanelDisclosure("Notification appearance","Notification appearance",detail,
                ()=>Localization.Text(s.NotificationAnimation)+" · "+s.NotificationSeconds.ToString("0")+" "+Localization.Text("s"))));

        string[] hours=Enumerable.Range(0,24).Select(h=>h.ToString("00")+":00").ToArray();
        var equalHours=UI.Caption("Choose different start and end times for quiet hours to take effect.",12,UI.Muted);
        void UpdateHours()=>equalHours.Visibility=ShowWhen(s.QuietStart==s.QuietEnd);
        var schedule=PanelRows(
            LineChoice("Quiet hours start","From · local time",hours[s.QuietStart],hours,hours,v=>{s.QuietStart=Array.IndexOf(hours,v);UpdateHours();}),
            LineChoice("Quiet hours end","Until",hours[s.QuietEnd],hours,hours,v=>{s.QuietEnd=Array.IndexOf(hours,v);UpdateHours();}),
            LineToggle("Play countdown sounds during quiet hours","Allow timer and focus sounds",s.CountdownSoundDuringQuietHours,v=>s.CountdownSoundDuringQuietHours=v),
            equalHours);
        UpdateHours();
        schedule.Visibility=ShowWhen(s.QuietHours);
        var quiet=LineToggle("Scheduled quiet hours","Quiet hours",s.QuietHours,v=>{s.QuietHours=v;schedule.Visibility=ShowWhen(v);});
        page.Children.Add(PanelCard("Quiet mode","Quiet mode",quiet,schedule,NotificationSnoozeSettings()));
    }

    private StackPanel NotificationSnoozeSettings()
    {
        var s=app.Settings;
        int[] durations={0,15,30,60};
        var selector=new ComboBox{ItemsSource=new[]{"For a while…","15 minutes","30 minutes","1 hour"},SelectedIndex=0};
        UI.LocalizedName(selector,"Snooze notifications");
        var pick=SettingRow(UI.Caption("Pause notifications",12),selector,190);
        var until=UI.Text("",12);
        var resume=UI.CaptionButton("Resume notifications",()=>{s.NotificationsSnoozedUntil=null;Save();});
        var paused=SettingRow(until,resume,150);
        var notice=UI.Caption("Timer and focus sounds are paused too.",11,UI.Muted);
        var body=PanelRows(pick,paused,notice);
        var expiry=new System.Windows.Threading.DispatcherTimer();
        void Refresh()
        {
            expiry.Stop();
            var now=DateTimeOffset.UtcNow;
            bool active=s.NotificationsSnoozedUntil is {} end && end>now;
            paused.Visibility=notice.Visibility=ShowWhen(active);
            pick.Visibility=ShowWhen(!active);
            if(active && s.NotificationsSnoozedUntil is {} target)
            {
                until.Text=Localization.Format("Snoozed until {0}",target.ToLocalTime().ToString("HH:mm"));
                expiry.Interval=TimeSpan.FromMilliseconds(Math.Min((target-now).TotalMilliseconds+200,TimeSpan.FromDays(1).TotalMilliseconds));
                if(body.IsLoaded)expiry.Start();
            }
        }
        selector.SelectionChanged+=(_,_)=>{
            int option=selector.SelectedIndex;
            if(option<=0)return;
            s.NotificationsSnoozedUntil=DateTimeOffset.UtcNow.AddMinutes(durations[option]);
            app.Notifications.Clear();
            selector.SelectedIndex=0;
            Save();
            Refresh();
        };
        resume.Click+=(_,_)=>Refresh();
        expiry.Tick+=(_,_)=>Refresh();
        body.Loaded+=(_,_)=>{app.SettingsChanged+=Refresh;Refresh();};
        body.Unloaded+=(_,_)=>{app.SettingsChanged-=Refresh;expiry.Stop();};
        Refresh();
        return body;
    }
}
