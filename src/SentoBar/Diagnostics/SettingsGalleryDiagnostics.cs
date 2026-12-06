using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SentoBar;

// Renders every Settings category of an isolated profile so layout reviews compare real pages.
internal static class SettingsGalleryDiagnostics
{
    internal static async Task Run(App app,OverlayWindow island,string directory,Action<string,bool> check)
    {
        island.Hide();app.Settings.SettingsMaterial="Solid";app.Settings.ReduceMotion=true;app.ChangeSettings();
        var window=new SettingsWindow(app){Width=1100,Height=780};window.Show();await Task.Delay(300);
        var navigate=typeof(SettingsWindow).GetMethod("Navigate",BindingFlags.Instance|BindingFlags.NonPublic)!;
        var categories=(System.Collections.IEnumerable)typeof(SettingsWindow).GetField("SettingsCategories",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
        // Freeze monitor containment so tall full-page captures are not clipped to the screen.
        var fitting=typeof(SettingsWindow).GetField("fittingBounds",BindingFlags.Instance|BindingFlags.NonPublic)!;fitting.SetValue(window,true);window.MaxHeight=double.PositiveInfinity;
        try
        {
            bool hoverTipsSuppressed=true;
            foreach(var category in categories)
            {
                string id=(string)category.GetType().GetProperty("Id")!.GetValue(category)!;
                navigate.Invoke(window,new object[]{id});await Task.Delay(120);window.UpdateLayout();
                hoverTipsSuppressed&=Diagnostics.LogicalDescendants(window).OfType<FrameworkElement>()
                    .Where(element=>element.ToolTip!=null).All(element=>!ToolTipService.GetIsEnabled(element));
                Save(window,window.ActualWidth,window.ActualHeight,Path.Combine(directory,"settings-page-"+id+".png"));
                var page=(FrameworkElement)typeof(SettingsWindow).GetField("page",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                Save(page,page.ActualWidth,page.ActualHeight,Path.Combine(directory,"settings-form-"+id+".png"),true);
                var form=Diagnostics.Descendants(window).OfType<ScrollViewer>().Single(v=>UI.Identity(v)=="Settings form viewport");var origin=page.TransformToAncestor(form).Transform(new Point());
                check($"Settings gallery {id}: page {origin.X:0}+{page.ActualWidth:0}+{page.Margin.Right:0} within viewport {form.ViewportWidth:0} of {form.ActualWidth:0}",origin.X+page.ActualWidth<=form.ViewportWidth+.5);
            }
            check("Hover tooltips are disabled throughout Settings",hoverTipsSuppressed);
            // Narrow window: the sidebar becomes a category chooser above the page.
            foreach(var size in new[]{(640d,700d),(480d,420d)})
            {
                window.Width=size.Item1;window.Height=size.Item2;await Task.Delay(120);navigate.Invoke(window,new object[]{"Appearance"});await Task.Delay(80);window.UpdateLayout();
                Save(window,window.ActualWidth,window.ActualHeight,Path.Combine(directory,$"settings-narrow-{size.Item1:0}.png"));
                var narrowPage=(FrameworkElement)typeof(SettingsWindow).GetField("page",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
                var chooser=Diagnostics.Descendants(window).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Settings category");
                check($"Narrow {size.Item1:0}: chooser visible and page laid out (page {narrowPage.ActualWidth:0}, window {window.ActualWidth:0})",chooser.IsVisible && narrowPage.ActualWidth>0);
            }
            navigate.Invoke(window,new object[]{"Controls"});window.UpdateLayout();
            Save(window,window.ActualWidth,window.ActualHeight,Path.Combine(directory,"settings-tabs-narrow.png"));
            window.Width=1100;window.Height=780;await Task.Delay(80);
            string savedTheme=app.Settings.WindowTheme;
            foreach(var theme in new[]{"Light","Dark"})
            {
                app.Settings.WindowTheme=theme;window.ApplyWindowAppearance();window.UpdateLayout();
                Save(window,window.ActualWidth,window.ActualHeight,Path.Combine(directory,"settings-tabs-"+theme+".png"));
            }
            app.Settings.WindowTheme=savedTheme;window.ApplyWindowAppearance();
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var settingsPage=(Panel)typeof(SettingsWindow).GetField("page",flags)!.GetValue(window)!;
            string[] Sections()=>settingsPage.Children.OfType<Border>().Select(b=>b.Tag as string).Where(t=>t!=null).Distinct().ToArray()!;
            Button Nav(string id)=>((System.Collections.Generic.Dictionary<string,Button>)typeof(SettingsWindow).GetField("navigationButtons",flags)!.GetValue(window)!)[id];
            navigate.Invoke(window,new object[]{"Appearance"});window.UpdateLayout();
            check("Appearance groups controls into two cards with optional details",
                Sections().SequenceEqual(new[]{"Color & material","Surface"}) &&
                Diagnostics.LogicalDescendants(settingsPage).OfType<Expander>()
                    .Any(e=>e.Tag as string=="Controls & outlines" && !e.IsExpanded));
            check("Essentials: dock color, tab controls and window theme stay reachable",
                Nav("Motion").IsVisible && Nav("ClosedDock").IsVisible && Nav("Controls").IsVisible && Nav("Appearance").IsVisible && Nav("WindowAppearance").IsVisible);
            window.Width=790;
            window.UpdateLayout();
            var appearanceNav=Nav("Appearance");
            var beforeHeight=appearanceNav.ActualHeight;
            var beforeLabelWidth=Diagnostics.LogicalDescendants(appearanceNav).OfType<TextBlock>().Single().ActualWidth;
            window.OpenCategory("Controls");
            window.UpdateLayout();
            check("The first sidebar row has a stable height and label width when selected",
                appearanceNav.IsVisible && appearanceNav.ActualHeight==beforeHeight &&
                Diagnostics.LogicalDescendants(appearanceNav).OfType<TextBlock>().Single().ActualWidth==beforeLabelWidth);
            window.Width=1100;
            var openSearchResult=typeof(SettingsWindow).GetMethod("OpenSettingsSearchResult",flags)!;
            openSearchResult.Invoke(window,new object[]{new SettingsSearchItem("Voice input","AI","Voice","Voice input","")});
            await Task.Delay(100);
            var ai=app.Assistant;
            var voiceToggle=Diagnostics.LogicalDescendants(settingsPage).OfType<CheckBox>().Single(c=>UI.Identity(c)=="Voice input");
            bool audioCheckCancelled=false;
            ai.BeginSpeechCheck(()=>audioCheckCancelled=true);
            ai.Conversation.Record("user","Preserve this message");
            voiceToggle.IsChecked=false;
            voiceToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ai.EndSpeechCheck();
            await ai.StartVoice();
            var dictated=await ai.StartDictation();
            bool checkBlocked=false;
            try{ai.BeginSpeechCheck(()=>{});}catch(InvalidOperationException){checkBlocked=true;}
            check("Voice input switch is visible, persists and blocks all microphone entry points without clearing chat",
                voiceToggle.IsVisible && !app.Store.Load<AssistantOptions>("assistant").VoiceInputEnabled &&
                audioCheckCancelled && !ai.WakeArmed && !ai.VoiceActive && dictated==null && checkBlocked &&
                ai.Options.Enabled && ai.Conversation.Messages.Any(m=>m.Text=="Preserve this message"));
            voiceToggle.IsChecked=true;
            voiceToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check("Voice input can be enabled again",app.Store.Load<AssistantOptions>("assistant").VoiceInputEnabled);
            navigate.Invoke(window,new object[]{"Appearance"});window.UpdateLayout();
            check("The old visibility control is absent from the whole window",
                !Diagnostics.LogicalDescendants(window).OfType<Control>().Any(c=>UI.Identity(c) is "Show all settings" or "Show essentials only"));
            var settings=app.Settings;
            settings.Preset="iPhone";
            settings.DockEdge="Floating";
            settings.Top=24;
            island.Show();
            island.Collapse();
            app.ChangeSettings();
            var surface=(IslandSurface)typeof(OverlayWindow).GetField("surface",flags)!.GetValue(island)!;
            navigate.Invoke(window,new object[]{"Appearance"});window.UpdateLayout();
            var shape=Diagnostics.LogicalDescendants(settingsPage).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Shape");
            shape.SelectedIndex=0;
            await Task.Delay(380);
            var persisted=app.Store.Load<Settings>("settings");
            var painted=surface.Contour.Bounds;
            check("Choosing the notch from a floating dock attaches it to the top and paints real shoulders",
                persisted.Preset=="Mac" && persisted.DockEdge=="Top" && persisted.Top==0 && surface.Notch &&
                surface.Contour.FillContains(new Point(painted.Left+2,.1)) &&
                !surface.Contour.FillContains(new Point(painted.Left+2,painted.Height/2)));
            island.Hide();
            var livePreview=Diagnostics.LogicalDescendants(window).OfType<Expander>().Single(e=>UI.Identity(e)=="Settings live preview");
            check("The live preview has a rounded, accented header",livePreview.Header is Border {Background:not null});
            navigate.Invoke(window,new object[]{"Home"});window.UpdateLayout();
            var dockContentTile=Diagnostics.LogicalDescendants(settingsPage).OfType<Button>().Single(b=>UI.Identity(b)=="Dock content");
            dockContentTile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            check("The Home tile opens dock content directly",Sections().SequenceEqual(new[]{"When idle"}));
            navigate.Invoke(window,new object[]{"WindowAppearance"});window.UpdateLayout();
            check("The settings-window page has theme controls and no dock preview",
                Sections().SequenceEqual(new[]{"Window theme","Window appearance"}) &&
                !Diagnostics.LogicalDescendants(window).OfType<Expander>().Single(e=>UI.Identity(e)=="Settings live preview").IsVisible);
            navigate.Invoke(window,new object[]{"Controls"});window.UpdateLayout();
            var tabStyle=Diagnostics.LogicalDescendants(settingsPage).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Panel navigation style");
            check("Tabs, mini panel and gestures are presented as three compact cards",
                Sections().SequenceEqual(new[]{"Panel navigation","Hover & swipe","Notch gestures"}) &&
                tabStyle.IsVisible && tabStyle.Items.Cast<string>().SequenceEqual(new[]{"Dots","Icons","Labels"}));
            var delays=Diagnostics.LogicalDescendants(settingsPage).OfType<Expander>().Single(e=>UI.Identity(e)=="Hover timing");
            var hover=Diagnostics.LogicalDescendants(settingsPage).OfType<CheckBox>().Single(c=>UI.Identity(c)=="Preview on hover");
            bool wasEnabled=hover.IsChecked==true;
            void SetHover(bool on){hover.IsChecked=on;hover.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();}
            SetHover(true);delays.IsExpanded=true;window.UpdateLayout();
            var firstDelay=Diagnostics.LogicalDescendants(delays).OfType<Slider>().Single(c=>UI.Identity(c)=="Hover delay");
            bool visibleWhenEnabled=delays.IsVisible && firstDelay.IsVisible;
            SetHover(false);
            check("Hover timing opens on demand and is hidden when hover is disabled",visibleWhenEnabled && !delays.IsVisible);
            SetHover(wasEnabled);
            navigate.Invoke(window,new object[]{"Clipboard"});window.UpdateLayout();
            check("Essentials: clipboard capture stays reachable from widgets",Sections().Contains("Clipboard history"));
            var open=typeof(SettingsWindow).GetMethod("OpenSettingsSearchResult",flags)!;
            var delayResult=new SettingsSearchItem("Until second stage","Controls","Hover timing","Detail delay","задержка");
            bool initialPeek=settings.HoverPeek,initialStages=settings.TwoStageHover;
            settings.HoverPeek=settings.TwoStageHover=true;
            open.Invoke(window,new object[]{delayResult});await Task.Delay(80);window.UpdateLayout();
            var timing=Diagnostics.LogicalDescendants(settingsPage).OfType<Expander>().Single(e=>UI.Identity(e)=="Hover timing");
            var secondDelay=Diagnostics.LogicalDescendants(timing).OfType<Slider>().Single(slider=>UI.Identity(slider)=="Detail delay");
            check("Search reveals the second hover delay inside its disclosure",timing.IsExpanded && secondDelay.IsVisible);
            settings.HoverPeek=false;
            open.Invoke(window,new object[]{delayResult});await Task.Delay(80);window.UpdateLayout();
            hover=Diagnostics.LogicalDescendants(settingsPage).OfType<CheckBox>().Single(c=>UI.Identity(c)=="Preview on hover");
            await Task.Delay(320);window.UpdateLayout();
            var guidance=Diagnostics.LogicalDescendants(settingsPage).OfType<TextBlock>().SingleOrDefault(text=>text.Uid=="SearchPrerequisiteHint");
            check("Searching a disabled hover setting shows guidance beside its prerequisite and preserves the preference",
                hover.IsVisible && hover.IsChecked==false && !settings.HoverPeek && guidance is { IsVisible:true } &&
                guidance.Parent==hover.Parent && guidance.Text==Localization.Text("Turn on hover to adjust its timing."));
            SetHover(true);
            check("Enabling the prerequisite removes the search guidance",guidance?.Parent==null);
            settings.HoverPeek=initialPeek;settings.TwoStageHover=initialStages;
            open.Invoke(window,new object[]{new SettingsSearchItem("Quiet hours","Notifications","Notification presentation","","quiet")});window.UpdateLayout();
            check("Search still opens a section directly",Sections().Contains("Notification presentation"));
            var searchIndex=(SettingsSearchItem[])typeof(SettingsWindow)
                .GetMethod("BuildSettingsSearchIndex",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null)!;
            check("Settings search has one destination for notifications from other apps",
                searchIndex.Count(item=>item.Category=="Notifications" && item.Section=="Other apps")==1);
            string malformedLayout=Path.Combine(directory,"malformed-layout.json");
            File.WriteAllText(malformedLayout,"{ malformed");
            window.ImportCustomizationFile(malformedLayout);
            window.UpdateLayout();
            var visibleFeedback=Diagnostics.LogicalDescendants(window).OfType<TextBlock>()
                .Single(t=>UI.Identity(t)=="Settings status");
            check("A failed layout import shows its error in Settings",
                visibleFeedback.IsVisible && visibleFeedback.Text.Length>0);

            bool tabbed=settings.CompactLayout;
            settings.CompactLayout=false;
            navigate.Invoke(window,new object[]{"Controls"});window.UpdateLayout();
            var classicControls=Diagnostics.LogicalDescendants(settingsPage).OfType<CheckBox>();
            check("Classic layout explains and disables the controls it cannot use",
                !classicControls.Single(c=>UI.Identity(c)=="Preview on hover").IsEnabled &&
                !classicControls.Single(c=>UI.Identity(c)=="Switch expanded tabs with wheel or drag").IsEnabled &&
                Diagnostics.LogicalDescendants(settingsPage).OfType<Button>().Any(b=>b.IsVisible && UI.Identity(b)=="Open layout settings"));
            settings.CompactLayout=tabbed;

            navigate.Invoke(window,new object[]{"Application"});window.UpdateLayout();
            foreach(string caption in new[]{"Interface language","Text size"})
                check("Accessibility shows a single visible "+caption+" label",
                    Diagnostics.LogicalDescendants(settingsPage).OfType<TextBlock>()
                        .Count(t=>t.IsVisible && t.Text==Localization.Text(caption))==1);
            var details=Diagnostics.LogicalDescendants(settingsPage).OfType<Expander>().Single(e=>UI.Identity(e)=="Private diagnostics");
            var report=Diagnostics.LogicalDescendants(details).OfType<TextBox>().Single();
            check("Private diagnostics starts collapsed with no generated report",!details.IsExpanded && !report.IsVisible && report.Text.Length==0);
            open.Invoke(window,new object[]{new SettingsSearchItem("Private diagnostics","Application","Private diagnostics","","diagnostics")});
            await Task.Delay(80);window.UpdateLayout();
            details=Diagnostics.LogicalDescendants(settingsPage).OfType<Expander>().Single(e=>UI.Identity(e)=="Private diagnostics");
            report=Diagnostics.LogicalDescendants(details).OfType<TextBox>().Single();
            check("Finding diagnostics opens and generates the existing report",details.IsExpanded && report.IsVisible && report.Text.Contains("ReportSchemaVersion"));

            navigate.Invoke(window,new object[]{"ClosedDock"});window.UpdateLayout();
            var idle=Diagnostics.LogicalDescendants(settingsPage).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Idle dock content");
            var mediaIcon=Diagnostics.LogicalDescendants(settingsPage).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Closed media icon");
            check("The media icon selector has accessible help without hover tooltips",
                mediaIcon.ToolTip==null && AutomationProperties.GetHelpText(mediaIcon).Length>0);
            var track=Diagnostics.LogicalDescendants(settingsPage).OfType<ComboBox>().Single(c=>UI.Identity(c)=="Closed media content");
            check("Dock content shows the three choices together",Sections().SequenceEqual(new[]{"When idle"}) &&
                idle.Items.Cast<string>().SequenceEqual(new[]{"Clock and date","Ask Sento"}) &&
                idle.IsVisible && mediaIcon.IsVisible && track.IsVisible && track.Items.Count==4);
            island.Show();island.Collapse();app.Media.DiagnosticPlayback(false);
            idle.SelectedIndex=1;
            await Task.Delay(420);
            var prompt=(Button)typeof(OverlayWindow).GetField("idlePrompt",flags)!.GetValue(island)!;
            check("Choosing Ask Sento saves and displays the idle action on the actual dock",
                app.Store.Load<Settings>("settings").ClosedIdleContent=="Assistant" && prompt.IsVisible);
            livePreview.IsExpanded=true;window.UpdateLayout();
            var previewLabel=(TextBlock)typeof(SettingsWindow).GetField("previewSummaryLabel",flags)!.GetValue(window)!;
            check("The closed preview follows the saved idle choice",previewLabel.Text==Localization.Text("Ask Sento") && previewLabel.IsVisible);
            prompt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check("The idle dock action opens the assistant",island.AssistantOpen);
            island.Collapse();
            idle.SelectedIndex=0;await Task.Delay(420);
            check("Choosing clocks restores the normal idle dock",app.Settings.ClosedIdleContent=="Clock" && !prompt.IsVisible);
            island.Hide();
        }
        finally{fitting.SetValue(window,false);window.Close();}
    }
    private static void Save(Visual visual,double width,double height,string path,bool brush=false)
    {
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(width),(int)Math.Ceiling(Math.Min(height,8000)),96,96,PixelFormats.Pbgra32);
        if(brush)
        {
            var drawing=new DrawingVisual();using(var context=drawing.RenderOpen()){context.DrawRectangle(UI.Brush("#111214"),null,new Rect(0,0,width,height));context.DrawRectangle(new VisualBrush(visual){Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top},null,new Rect(0,0,width,height));}
            bitmap.Render(drawing);
        }
        else bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(path);encoder.Save(file);
    }
}
