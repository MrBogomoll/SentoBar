using System;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private void MediaExperienceSettings()
    {
        var s=app.Settings;var mode=new ComboBox{ItemsSource=new[]{"Frequency spectrum","Amplitude history"},SelectedIndex=s.WaveformSource=="Spectrum"?0:1};UI.LocalizedName(mode,"Visualizer input");
        mode.SelectionChanged+=(_,_)=>{s.WaveformSource=mode.SelectedIndex==0?"Spectrum":"Envelope";Save();};
        var sensitivity=new StackPanel();AddSlider(sensitivity,"Visualizer sensitivity",s.WaveformSensitivity,.5,3,v=>s.WaveformSensitivity=v,"×",.05);
        page.Children.Add(Section("Visualizer",mode,sensitivity,UI.Caption("Spectrum separates real bass, midrange and treble from the selected media app's active output. Other apps sharing that output can influence the bands. Muting the selected app silences the display. Output samples stay in memory; microphone capture is never used. Amplitude history remains the fallback for unsupported output formats.",11,UI.Muted)));
        var sample=new SettingsLyricsSample(app,settingsScroll);
        string[] styles={"Slide","Focus","Karaoke"};
        var presets=new ComboBox
        {
            ItemsSource=new[]{"Slide · flowing lines","Focus · soft emphasis","Karaoke · word timing when available"},
            SelectedIndex=Array.IndexOf(styles,s.LyricsAnimation)
        };
        UI.LocalizedName(presets,"Lyrics animation preset");
        presets.SelectionChanged+=(_,_)=>
        {
            if(presets.SelectedIndex<0 || s.LyricsAnimation==styles[presets.SelectedIndex])return;
            s.LyricsAnimation=styles[presets.SelectedIndex];
            sample.Restart();
            Save();
        };
        void SyncPreset()=>presets.SelectedIndex=Array.IndexOf(styles,s.LyricsAnimation);
        presets.Loaded+=(_,_)=>{app.SettingsChanged+=SyncPreset;SyncPreset();};
        presets.Unloaded+=(_,_)=>app.SettingsChanged-=SyncPreset;
        var timing=new StackPanel();AddSlider(timing,"Lyrics timing offset",s.LyricsOffset,-10,10,v=>s.LyricsOffset=v," s",.1);var local=UI.Caption("Local LRC files can supply timings when the service is unavailable. Imports last for this app session.",11,UI.Muted);timing.Children.Add(UI.CaptionButton("Load local timed lyrics…",()=>local.Text=LyricsFiles.Import(app,this)));timing.Children.Add(local);
        var textMode=new ComboBox{ItemsSource=new[]{"Original script","Japanese Romaji · Latin letters"},SelectedIndex=s.LyricsTextMode=="Romaji"?1:0};UI.LocalizedName(textMode,"Lyrics writing system");
        textMode.SelectionChanged+=(_,_)=>{s.LyricsTextMode=textMode.SelectedIndex==1?"Romaji":"Original";app.Lyrics.SetTextMode(s.LyricsTextMode);Save();};
        timing.Children.Insert(0,UI.Caption("Lyric text",11,UI.Muted));timing.Children.Insert(1,textMode);
        var sources=new LyricsSourcesControl(app,()=>app.Lyrics.Retry(),()=>local.Text=LyricsFiles.Import(app,this)){Margin=new(0,0,0,8)};
        page.Children.Add(Section("Lyrics",Check("Show synced lyrics in the media panel",s.LyricsEnabled,v=>s.LyricsEnabled=v),
            UI.Caption("Automatic finds timed lyrics across public catalogues using the current title, artist and duration. Choose a source from the Lyrics menu. Romaji is generated offline; availability varies by track.",11,UI.Muted),
            presets,sample,sources,timing,UI.Caption("Karaoke fills words or syllables at their published timings. For line-synced lyrics, it sweeps across the line. Reduce Motion keeps the text static.",11,UI.Muted)));
    }
    private FrameworkElement DockEditingSettings()
    {
        return PanelDisclosure("Move & resize","Position editor",PanelRows(new DockPositionEditor(app,Save),
            LineToggle("Show island move and resize handles","Show island move and resize handles",app.Settings.DockUnlocked,v=>app.Settings.DockUnlocked=v),
            UI.Caption("Enable the handles, then drag the top grip to move the dock or a lower corner to resize it. Alt shows the handles temporarily. Esc cancels a drag.",11,UI.Muted)));
    }
    private void CompletionSoundSettings()
    {
        var s=app.Settings;
        var path=UI.Text(s.CountdownSoundFile.Length>0?System.IO.Path.GetFileName(s.CountdownSoundFile):Localization.Text("No custom sound chosen"),11,UI.Muted);
        var feedback=UI.Text("",11,UI.Muted);
        var choose=UI.CaptionButton("Choose WAV…",()=>
        {
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter=Localization.Text("Wave audio (*.wav)|*.wav"),Title=Localization.Text("Choose a completion sound (up to 15 seconds)")};
            if(dialog.ShowDialog(this)!=true)return;
            s.CountdownSoundFile=dialog.FileName;
            path.Text=System.IO.Path.GetFileName(dialog.FileName);
            Save();
        });
        var custom=PanelRows(path,choose,UI.Caption("Custom WAV: up to 10 MB and 15 seconds.",11,UI.Muted));
        custom.Visibility=ShowWhen(s.CountdownSound=="Custom");
        string[] choices={"Chime","Bell","Custom","Off"};
        var preview=UI.CaptionButton("Preview sound",()=>{
            app.CountdownAudio.Play(s);
            feedback.Text=app.CountdownAudio.LastError??Localization.Text("Played through your Windows output. Sound does not depend on Windows notifications.");
        });
        var sound=LineChoice("Timer and Focus completion sound","Sound",s.CountdownSound,choices,choices,v=>
        {
            s.CountdownSound=v;
            custom.Visibility=ShowWhen(v=="Custom");
            preview.IsEnabled=v!="Off";
        });
        preview.IsEnabled=s.CountdownSound!="Off";
        var details=PanelRows(sound,PanelSlider("Completion sound volume","Volume",s.CountdownSoundVolume*100,0,100,v=>s.CountdownSoundVolume=v/100,"%"),
            custom,UI.Row(preview),feedback);
        page.Children.Add(PanelCard("Completion sound","Timer & focus sound",
            PanelDisclosure("Sound options","Sound and volume",details,()=>Localization.Text(s.CountdownSound))));
    }
}
