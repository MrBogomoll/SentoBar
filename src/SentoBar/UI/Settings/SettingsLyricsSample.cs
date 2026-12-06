using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SentoBar;

internal sealed class SettingsLyricsSample : Border
{
    private const double LineSeconds=2.4;
    private readonly App app;
    private readonly ScrollViewer viewport;
    private readonly LyricsView view;
    private readonly LyricResult lyrics;
    private readonly Stopwatch clock=new();
    private readonly DispatcherTimer timer=new();
    private Window? host;

    internal SettingsLyricsSample(App app,ScrollViewer viewport)
    {
        this.app=app;
        this.viewport=viewport;
        lyrics=BuildLyrics();
        SetValue(SettingsPalette.PreserveProperty,true);
        UI.LocalizedName(this,"Lyrics animation preview");
        CornerRadius=new(12);
        Padding=new(14,6,14,6);
        Margin=new(0,6,0,10);
        Child=view=new LyricsView(app,sample:true){Height=142*Accessibility.TextScale,Margin=new(0)};

        timer.Tick+=(_,_)=>RenderFrame();
        Loaded+=(_,_)=>
        {
            host=Window.GetWindow(this);
            if(host!=null)host.StateChanged+=HostChanged;
            viewport.ScrollChanged+=ViewportChanged;
            app.SettingsChanged+=SettingsChanged;
            SettingsChanged();
        };
        Unloaded+=(_,_)=>
        {
            app.SettingsChanged-=SettingsChanged;
            viewport.ScrollChanged-=ViewportChanged;
            if(host!=null)host.StateChanged-=HostChanged;
            host=null;
            timer.Stop();
            clock.Reset();
        };
        SizeChanged+=(_,_)=>Refresh();
        IsVisibleChanged+=(_,_)=>Refresh();
    }

    private static LyricResult BuildLyrics()
    {
        string[] phrases={"A little closer to the music","One line, right on time","Let the next moment arrive"};
        // Repeat the first two lines so the loop always has a previous and a next line.
        var lines=Enumerable.Range(0,phrases.Length+2).Select(index=>
        {
            double start=index*LineSeconds;
            string text=Localization.Text(phrases[index%phrases.Length]);
            var words=Regex.Matches(text,@"[\p{L}\p{N}]+");
            var parts=words.Select((word,i)=>new LyricPart(word.Index,word.Length,
                start+LineSeconds*i/words.Count,start+LineSeconds*(i+1)/words.Count)).ToArray();
            return new LyricLine(start,text,parts);
        }).ToArray();
        return new LyricResult(lines,"");
    }

    internal void Restart()
    {
        clock.Reset();
        Refresh();
    }

    private void SettingsChanged()
    {
        Resources=SettingsTheme.PreviewResources();
        Background=Accessibility.HighContrast?SystemColors.WindowBrush:UI.Brush(app.Settings.Background);
        Refresh();
    }

    private void HostChanged(object? sender,EventArgs e)=>Refresh();
    private void ViewportChanged(object sender,ScrollChangedEventArgs e)=>Refresh();

    private void Refresh()
    {
        if(!ElementVisibility.InViewport(this))
        {
            timer.Stop();
            clock.Stop();
            return;
        }
        bool animate=Motion.Enabled && !app.Settings.ReduceMotion && !Accessibility.HighContrast;
        if(animate)
        {
            timer.Interval=TimeSpan.FromMilliseconds(app.Settings.LyricsAnimation=="Karaoke"?40:120);
            clock.Start();
            timer.Start();
        }
        else
        {
            timer.Stop();
            clock.Reset();
        }
        RenderFrame();
    }

    private void RenderFrame()
    {
        double cycle=(lyrics.Lines.Length-2)*LineSeconds;
        double at=LineSeconds+((LineSeconds*.55+clock.Elapsed.TotalSeconds)%cycle);
        view.SetFixture(lyrics,at,lyrics.Lines.Length*LineSeconds);
    }
}
