using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace SentoBar;

internal sealed class LyricsView : Grid
{
    internal const double StackedHeight=190;
    private const double ActiveLineSize=20;
    private const double AdjacentLineSize=ActiveLineSize*.9;
    private const double LineGap=6;
    private readonly App app;
    private readonly bool sample;
    private readonly TextBlock previous=UI.Text("",AdjacentLineSize),next=UI.Text("",AdjacentLineSize);
    private readonly TextBlock current=UI.Text("",ActiveLineSize),highlight=UI.Text("",ActiveLineSize),credit=UI.Text("",9,UI.Muted);
    private readonly Grid line=new(){ClipToBounds=true};
    private readonly ScrollViewer reader=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    private readonly RectangleGeometry sweep=new();
    private readonly GeometryGroup sweepClip=new();
    private readonly List<(Rect Bounds,bool RightToLeft,RectangleGeometry Clip)> sweepRows=new();
    private double sweepLength;
    private double lineProgress;
    private readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(100)};
    private readonly List<TimedRun> timedRuns=new();
    private SolidColorBrush? sung,upcoming;
    private Color bodyColor;
    private string accent="";
    private int index=int.MinValue;
    private LyricResult? last;
    private bool attached;
    private ScrollViewer? viewport;
    private Window? host;
    private string style="";
    private (bool Animated,bool HighContrast,double Scale) presentation;
    private (LyricResult Result,double At,double Duration)? fixture;
    private sealed class TimedRun(Run text,LyricPart part,LinearGradientBrush fade)
    {
        internal Run Text {get;}=text;
        internal LyricPart Part {get;}=part;
        internal LinearGradientBrush Fade {get;}=fade;
    }
    internal void SetFixture(LyricResult result,double seconds,double duration)
    {
        bool release=fixture==null && attached && !sample;
        fixture=(result,seconds,duration);
        if(release)app.Lyrics.Release(this);
        tick.Stop();Paint();
    }
    internal LyricsView(App app,bool sample=false)
    {
        this.app=app;this.sample=sample;Height=StackedHeight;Margin=new(0,6,0,12);ClipToBounds=true;
        RowDefinitions.Add(new());RowDefinitions.Add(new(){Height=GridLength.Auto});
        foreach(var text in new[]{previous,next})
        {
            text.FontWeight=FontWeights.SemiBold;
            text.TextTrimming=TextTrimming.CharacterEllipsis;
            text.TextWrapping=TextWrapping.Wrap;
            text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            text.Visibility=Visibility.Collapsed;
        }
        previous.Margin=new(0,0,0,LineGap);
        next.Margin=new(0,LineGap,0,0);
        foreach(var text in new[]{current,highlight}){text.FontWeight=FontWeights.SemiBold;text.VerticalAlignment=VerticalAlignment.Center;text.TextWrapping=TextWrapping.Wrap;}
        highlight.IsHitTestVisible=false;line.Children.Add(current);line.Children.Add(highlight);
        highlight.SizeChanged+=(_,_)=>{if(highlight.Clip==sweepClip){sweepRows.Clear();ApplyLineFill();}};
        var verse=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        verse.Children.Add(previous);verse.Children.Add(line);verse.Children.Add(next);
        var reading=new Grid();reading.Children.Add(verse);
        reader.Content=reading;Children.Add(reader);
        if(!sample)
        {
            var footer=new StackPanel{Margin=new(0,8,0,0)};
            var sources=new LyricsSourcesControl(app,()=>{app.Lyrics.Retry();Refresh();},()=>{credit.Text=LyricsFiles.Import(app,Window.GetWindow(this));});
            credit.FontSize=11;credit.TextWrapping=TextWrapping.Wrap;credit.Margin=new(0,7,0,0);footer.Children.Add(sources);footer.Children.Add(credit);SetRow(footer,1);Children.Add(footer);
        }
        Loaded+=(_,_)=>Attach();Unloaded+=(_,_)=>Detach();IsVisibleChanged+=(_,_)=>{if(IsVisible)Attach();else Detach();};
        tick.Tick+=(_,_)=>Paint();
    }
    private void Attach()
    {
        if(attached || !IsLoaded || !IsVisible)return;attached=true;
        if(!sample){app.Updated+=Updated;app.Lyrics.Changed+=Paint;}
        for(var parent=VisualTreeHelper.GetParent(this);parent!=null;parent=VisualTreeHelper.GetParent(parent))if(parent is ScrollViewer viewer){viewport=viewer;viewport.ScrollChanged+=ViewportChanged;break;}
        host=Window.GetWindow(this);if(host!=null)host.StateChanged+=HostChanged;Refresh();
    }
    private void Detach(){if(!attached)return;attached=false;app.Updated-=Updated;app.Lyrics.Changed-=Paint;if(viewport!=null)viewport.ScrollChanged-=ViewportChanged;if(host!=null)host.StateChanged-=HostChanged;viewport=null;host=null;tick.Stop();if(fixture==null && !sample)app.Lyrics.Release(this);}
    private void ViewportChanged(object sender,ScrollChangedEventArgs e)=>Refresh();
    private void HostChanged(object? sender,EventArgs e)=>Refresh();
    private void Updated(){if((app.CurrentUpdate&(RuntimeChange.Media|RuntimeChange.Settings))!=0)Refresh();}
    private void Refresh()
    {
        if(!attached)return;if(!ElementVisibility.InViewport(this)){tick.Stop();if(fixture==null && !sample)app.Lyrics.Release(this);return;}
        if(sample || fixture!=null){Paint();return;}
        app.Lyrics.SetTextMode(app.Settings.LyricsTextMode);app.Lyrics.Acquire(this);_=app.Lyrics.Load(app.Media.Title,app.Media.Artist,app.Media.Timeline().duration,app.Settings.LyricsEnabled,LyricTiming.CanUse(app.Media),app.Media.Selected?.SourceAppUserModelId,app.Settings.LyricsAnimation=="Karaoke");
        Paint();if(app.Media.Playing && app.Settings.LyricsEnabled && LyricTiming.CanUse(app.Media))tick.Start();else tick.Stop();
    }
    private void Paint()
    {
        if(!attached || !ElementVisibility.InViewport(this) || sample && fixture==null){tick.Stop();return;}
        var result=fixture?.Result??app.Lyrics.Result;
        var lines=result.Lines;
        var (elapsed,duration)=fixture is { } demo?(demo.At,demo.Duration):app.Media.Timeline();
        double at=elapsed+(sample?0:app.Settings.LyricsOffset);
        int now=LyricTiming.Index(lines,at);
        int direction=!sample && ReferenceEquals(last,result) && now<index?-1:1;
        bool change=now!=index || !ReferenceEquals(last,result) || style!=app.Settings.LyricsAnimation;
        index=now;last=result;style=app.Settings.LyricsAnimation;
        bool karaoke=style=="Karaoke" && now>=0;
        bool animated=Motion.Enabled && !app.Settings.ReduceMotion && !Accessibility.HighContrast;
        bool wordFill=karaoke && animated && lines[now].Parts is {Length:>0};
        var foreground=(current.Foreground as SolidColorBrush)?.Color??Colors.White;
        var appearance=(animated,Accessibility.HighContrast,Accessibility.TextScale);
        change|=appearance!=presentation || karaoke && (foreground!=bodyColor || accent!=app.Settings.Accent);
        if(karaoke && (sung==null || foreground!=bodyColor || accent!=app.Settings.Accent))
            SetKaraokeColors(foreground,app.Settings.Accent);
        presentation=appearance;
        var interval=TimeSpan.FromMilliseconds(karaoke && animated?40:100);
        if(tick.Interval!=interval)tick.Interval=interval;
        credit.Text=result.Status;credit.Visibility=lines.Length==0 && result.Plain.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(change)
        {
            previous.Text=now>0?lines[now-1].Text:"";next.Text=now+1<lines.Length?lines[now+1].Text:"";
            var active=result.Plain.Length>0?result.Plain:now>=0?lines[now].Text:lines.Length>0?"♪":Localization.Text("No lyrics yet");
            timedRuns.Clear();
            current.Inlines.Clear();
            if(wordFill)BuildWordFill(lines[now]);
            else current.Text=active;
            bool overlay=karaoke && !wordFill && !Accessibility.HighContrast;
            highlight.Text=overlay?active:"";
            highlight.Foreground=sung;
            highlight.Clip=overlay && animated?sweepClip:null;
            sweepRows.Clear();
            previous.Visibility=previous.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            next.Visibility=next.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            current.Opacity=overlay && animated?.62:1;
            highlight.Visibility=overlay?Visibility.Visible:Visibility.Collapsed;
            PresentLines(animated && lines.Length>0,direction);
        }
        if(!karaoke || !animated)return;
        double end=now+1<lines.Length?lines[now+1].At:duration;
        if(wordFill)
        {
            foreach(var run in timedRuns)
            {
                double progress=run.Part.Progress(at,end);
                if(progress>0 && progress<1)
                {
                    run.Fade.GradientStops[1].Offset=progress;
                    run.Fade.GradientStops[2].Offset=progress;
                    run.Text.Foreground=run.Fade;
                }
                else run.Text.Foreground=progress==0?upcoming:sung;
            }
        }
        else
        {
            lineProgress=Math.Clamp((at-lines[now].At)/Math.Max(.1,end-lines[now].At),0,1);
            if(change)highlight.UpdateLayout();
            ApplyLineFill();
        }
    }

    private void PresentLines(bool animated,int direction)
    {
        bool focus=style=="Focus";
        var alignment=focus?TextAlignment.Center:TextAlignment.Left;
        foreach(var text in new[]{previous,next})
        {
            Accessibility.SetFontSize(text,focus?16:AdjacentLineSize);
            text.LineHeight=text.FontSize*1.2;
            text.MaxHeight=text.LineHeight*2;
            text.TextAlignment=alignment;
            text.Opacity=Accessibility.HighContrast?1:focus?.54:.78;
            text.RenderTransform=Transform.Identity;
        }
        foreach(var text in new[]{current,highlight})
        {
            Accessibility.SetFontSize(text,focus?24:ActiveLineSize);
            text.FontWeight=focus || style=="Karaoke"?FontWeights.Bold:FontWeights.SemiBold;
            text.TextAlignment=alignment;
        }
        line.BeginAnimation(OpacityProperty,null);
        line.Opacity=1;
        line.RenderTransform=Transform.Identity;
        if(!animated)return;
        if(style=="Slide")
        {
            var move=new TranslateTransform(0,direction*(previous.LineHeight+LineGap));
            previous.RenderTransform=line.RenderTransform=next.RenderTransform=move;
            Motion.To(move,TranslateTransform.YProperty,0,350);
        }
        else if(focus)
        {
            var zoom=new ScaleTransform(.94,.94);
            line.RenderTransformOrigin=new(.5,.5);
            line.RenderTransform=zoom;
            Motion.To(zoom,ScaleTransform.ScaleXProperty,1,260);
            Motion.To(zoom,ScaleTransform.ScaleYProperty,1,260);
            line.Opacity=.55;Motion.Fade(line,1,240);
        }
    }

    private void SetKaraokeColors(Color foreground,string setting)
    {
        bodyColor=foreground;accent=setting;
        var tint=UI.Brush(setting).Color;
        int chroma=Math.Max(tint.R,Math.Max(tint.G,tint.B))-Math.Min(tint.R,Math.Min(tint.G,tint.B));
        if(chroma<36)tint=foreground.R*.21+foreground.G*.72+foreground.B*.07>150
            ?Color.FromRgb(62,222,193):Color.FromRgb(0,108,97);
        byte Mix(byte ink,byte color)=>(byte)Math.Round(ink*.32+color*.68);
        sung=new SolidColorBrush(Color.FromRgb(Mix(foreground.R,tint.R),Mix(foreground.G,tint.G),Mix(foreground.B,tint.B)));
        upcoming=new SolidColorBrush(Color.FromArgb((byte)(foreground.A*.62),foreground.R,foreground.G,foreground.B));
        sung.Freeze();upcoming.Freeze();
    }

    private void ApplyLineFill()
    {
        if(!highlight.IsArrangeValid || highlight.ActualWidth<=0 || highlight.Inlines.FirstInline is not Run run)return;
        if(sweepRows.Count==0)
        {
            sweepClip.Children.Clear();
            sweepLength=0;
            // WPF's line boundaries include wrapping, explicit newlines and font shaping.
            for(TextPointer? start=run.ContentStart;start!=null && start.CompareTo(run.ContentEnd)<0;)
            {
                var nextStart=start.GetLineStartPosition(1);
                var first=start.GetCharacterRect(LogicalDirection.Forward);
                var last=(nextStart??run.ContentEnd).GetCharacterRect(LogicalDirection.Backward);
                if(!first.IsEmpty && !last.IsEmpty && Math.Abs(last.X-first.X)>.01)
                {
                    var bounds=new Rect(Math.Min(first.X,last.X),first.Y,Math.Abs(last.X-first.X),first.Height);
                    var clip=sweepRows.Count==0?sweep:new RectangleGeometry();
                    sweepRows.Add((bounds,first.X>last.X,clip));
                    sweepClip.Children.Add(clip);sweepLength+=bounds.Width;
                }
                if(nextStart==null || nextStart.CompareTo(start)<=0)break;
                start=nextStart;
            }
        }
        double remaining=lineProgress*sweepLength;
        foreach(var (bounds,rightToLeft,clip) in sweepRows)
        {
            double width=Math.Clamp(remaining,0,bounds.Width);
            var rect=new Rect(rightToLeft?bounds.Right-width:bounds.Left,bounds.Top,width,bounds.Height);
            if(clip.Rect!=rect)clip.Rect=rect;
            remaining-=width;
        }
    }

    private void BuildWordFill(LyricLine active)
    {
        var color=sung!.Color;
        var dim=upcoming!.Color;
        int offset=0;
        foreach(var part in active.Parts!)
        {
            if(offset<part.Offset)current.Inlines.Add(new Run(active.Text[offset..part.Offset]));
            int end=part.Offset+part.Length;
            string text=active.Text[part.Offset..end];
            bool rtl=text.FirstOrDefault(char.IsLetter) is >= '\u0590' and <= '\u08ff' or >= '\ufb1d' and <= '\ufdff' or >= '\ufe70' and <= '\ufeff';
            var brush=new LinearGradientBrush
            {
                StartPoint=new Point(rtl?1:0,.5),EndPoint=new Point(rtl?0:1,.5),
                GradientStops=new GradientStopCollection{new(color,0),new(color,0),new(dim,0),new(dim,1)}
            };
            var run=new Run(text){Foreground=upcoming};
            current.Inlines.Add(run);
            timedRuns.Add(new TimedRun(run,part,brush));
            offset=end;
        }
        if(offset<active.Text.Length)current.Inlines.Add(new Run(active.Text[offset..]));
    }
}

internal static class LyricsFiles
{
    internal static string Import(App app,Window? owner)
    {
        if(!LyricTiming.CanUse(app.Media))return Localization.Text("Select a music session with track details and a playback timeline first.");
        var dialog=new Microsoft.Win32.OpenFileDialog{Title=Localization.Text("Timed lyrics for the current track"),Filter=Localization.Text("Timed lyrics (*.lrc)|*.lrc")};if(dialog.ShowDialog(owner)!=true)return Localization.Text("No file chosen.");
        try
        {
            if(new System.IO.FileInfo(dialog.FileName).Length>512*1024)return Localization.Text("Choose an LRC file under 512 KB.");
            app.Lyrics.Import(app.Media.Title,app.Media.Artist,app.Media.Timeline().duration,System.IO.File.ReadAllText(dialog.FileName));app.Settings.LyricsEnabled=true;app.ChangeSettings();return Localization.Text("Local timed lyrics loaded for this session.");
        }
        catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException){return Localization.Text("Could not load this timed lyric file.");}
    }
}

public sealed partial class OverlayWindow
{
    private LyricsView? mediaLyrics;
    private Button? lyricsButton;
    private void ToggleLyrics(){app.Settings.LyricsEnabled=!app.Settings.LyricsEnabled;app.ChangeSettings();}
    private void SyncLyrics()
    {
        bool compatible=LyricTiming.CanUse(app.Media);
        bool changed=false;
        if(mediaLyrics!=null){var visible=app.Settings.LyricsEnabled && compatible?Visibility.Visible:Visibility.Collapsed;changed=mediaLyrics.Visibility!=visible;mediaLyrics.Visibility=visible;}
        if(lyricsButton!=null)
        {
            lyricsButton.Visibility=compatible?Visibility.Visible:Visibility.Collapsed;
            bool enabled=app.Settings.LyricsEnabled;
            string state=Localization.Text(enabled?"On":"Off");
            if(System.Windows.Automation.AutomationProperties.GetItemStatus(lyricsButton)!=state)
            {
                if(enabled)GlassDockAppearance.Emphasize(lyricsButton);
                else
                {
                    lyricsButton.Background=Brushes.Transparent;
                    lyricsButton.ClearValue(Control.ForegroundProperty);
                    lyricsButton.ClearValue(Control.BorderBrushProperty);
                }
                lyricsButton.ToolTip=Localization.Text(enabled?"Hide lyrics":"Show synced lyrics · looks up track details with LRCLIB");
                System.Windows.Automation.AutomationProperties.SetItemStatus(lyricsButton,state);
            }
        }
        if(changed && mediaLyricsLayout?.IsLoaded==true)ResizeToolPanel();
    }
}
