using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace SentoBar;
internal sealed record SettingsSearchItem(string Title,string Category,string Section,string Control,string Keywords);
public sealed partial class SettingsWindow
{
    private TextBox? settingsSearch;
    private Border? settingsSearchHeader;
    private Border? searchResultsHost;
    private readonly StackPanel settingsResults=new();
    private SettingsSearchItem[] settingsSearchIndex=Array.Empty<SettingsSearchItem>();
    private static string[] CategorySections(string id)=>Category(id).Sections??(id switch
    {
        "Layout"=>new[]{"Display","Dock placement","Move & resize","Closed island","Open panel","Hover preview","Layout profile"},
        "Widgets"=>new[]{"Enabled widgets & order","Hover pages","Detachable previews","Feature usage"},
        "Notes"=>new[]{"Quick draft","Saved notes"},"Tasks"=>new[]{"Tasks"},
        "Audio"=>new[]{"Spotify","Music on the dock","Visualizer","Lyrics","Volume mixer","Waveform source","Live signal","Live feedback","Audio behavior","Header wheel"},
        "System"=>new[]{"Clock","Monitor details"},"Launch"=>new[]{"Launch display","Shortcuts"},"AI"=>new[]{"AI companion"},
        "Application"=>new[]{"Language & accessibility","Updates","Behavior","Local storage","Sync with Google Drive","Private diagnostics","Reset preferences","About SentoBar"},_=>Array.Empty<string>()
    });
    private static SettingsSearchItem[] BuildSettingsSearchIndex()
    {
        var items=new List<SettingsSearchItem>();
        foreach(var category in SettingsCategories)
        {
            items.Add(new(category.Title,category.Id,"","",category.Terms+" "+category.Description));
            foreach(string section in CategorySections(category.Id))items.Add(new(FriendlySection(section),category.Id,section,"",section+" "+category.Title));
        }
        void Add(string title,string category,string section,string control,string terms)
        {
            int existing=items.FindIndex(item=>item.Title==title && item.Category==category && item.Section==section);
            if(existing<0)items.Add(new(title,category,section,control,terms));
            else items[existing]=items[existing] with {Control=control,Keywords=items[existing].Keywords+" "+terms};
        }
        Add("Panel navigation style","Controls","Panel navigation","Panel navigation style","dots labels icons tabs points точки точек подписи значки иконки переключение вкладок");
        Add("Separate widget windows","Widgets","Detachable previews","Show Detach button","detach preview window отдельное окно превью отделить");
        Add("Island color","Appearance","Color & material","Island color","background fill panel dock color цвет панели выреза фон");
        Add("Window theme","WindowAppearance","Window theme","","theme settings window menu color цвет окна настроек цвет меню светлая тёмная");
        Add("Live lyrics on closed dock","ClosedDock","When idle","Closed media content","lyrics lirik youtube apple song title none waveform");
        Add("Idle dock content","ClosedDock","When idle","Idle dock content","clock date ask sento вырез простой надпись часы дата спросить сенто");
        Add("Feature usage","Widgets","Feature usage","","resource ram essentials background disable features");
        Add("Connect to music apps","Audio","Music on the dock","Connect to music apps","enable disable music integration подключение к музыкальным приложениям");
        Add("Light on the closed dock","Appearance","Music lighting","Show ambience on closed dock","closed compact dock ambience tertutup hitam tuck glow");
        Add("Closed dock light color","Appearance","Music lighting","Closed dock light color","idle color album paused cover цвет простой обложка");
        Add("Ambient brightness","Appearance","Music lighting","Ambient intensity","intensity brightness terang cahaya warna");
        Add("Light color & cover palette","Appearance","Music lighting","Ambient color source","single satu warna color cover blend spotify album custom");
        Add("Light spread","Appearance","Music lighting","Ambient spread","spread lebar luas sebar cahaya");
        Add("Light reach","Appearance","Music lighting","Light reach","height tinggi reach full panel");
        Add("Light direction","Appearance","Music lighting","Light direction","direction arah glow atas bawah kiri kanan surround");
        Add("Light softness","Appearance","Music lighting","Ambient softness","softness lembut fade gradient");
        Add("Custom panel background","Appearance","Surface","Custom panel background","gradient wallpaper picture blur background градиент обои картинка фон размытие");
        Add("Color balance","Appearance","Music lighting","Color balance","balance campur gabungan warna blend");
        Add("Light reacts to music","Appearance","Music lighting","Ambient audio response","audio reactive react beat lagu musik responsive punchy");
        Add("Ambient movement","Appearance","Music lighting","Ambient movement","motion breathe drift gerak animasi");
        Add("Dock screen edge","Layout","Dock placement","Dock side","position posisi dock pindah kanan kiri atas bawah floating");
        Add("Precise dock position & center","Layout","Move & resize","Horizontal position percent","center tengah pixel piksel presisi precise drag drop position posisi alignment");
        Add("Smooth monitor follow","Layout","Display","Slide smoothly between monitors","monitor screen layar follow cursor kursor smooth animation slide");
        Add("Drag & reorder widgets","Widgets","Enabled widgets & order","","drag drop urutan widget reorder susun");
        Add("Hover shows active widgets","Widgets","Hover pages","Show all active widgets in hover","hover semua widget aktif active preview swipe slide");
        Add("Closed dock background opacity","Appearance","Surface","Separate opacity for closed dock","opacity transparency collapsed вырез прозрачность");
        Add("Dock size","Layout","Closed island","Closed width","width height ukuran lebar tinggi compact");
        Add("Panel size","Layout","Open panel","Panel width","resize size ukuran besar panel");
        Add("Automatic hide & tuck","Visibility","Automatic tucking","","tuck hide fullscreen fullscreen otomatis sembunyi dock");
        Add("YouTube previews","Visibility","Automatic activity","Automatic browser media previews","youtube browser hover popup preview chrome ganggu");
        Add("Keyboard shortcut","Controls","Global hotkey","","keyboard hotkey shortcut tombol pintasan buka dock");
        Add("Lyrics","Audio","Lyrics","","lyrics lirik spotify karaoke lagu");Add("Spotify Liked Songs","Audio","Spotify","Spotify Client ID","spotify heart liked favorite saved songs спотифай лайк любимые сердечко");
        Add("Audio waveform","Audio","Visualizer","","waveform visualizer spectrum gelombang audio reaktif");
        Add("Speaker & volume","Audio","Volume mixer","","speaker volume suara mixer microphone output device spotify");
        Add("Clipboard capture","Clipboard","Clipboard history","Save text & image history locally","clipboard history salin copy paste riwayat gambar capture");
        Add("Weather city","Weather","","Weather city search","cuaca kota city location lokasi weather");
        Add("Weather temperature units","Weather","","Weather temperature units","suhu temperature celsius fahrenheit derajat");
        Add("System display settings","System","Monitor details","System display settings","CPU GPU RAM disk drives network processor memory процессор видеокарта оперативная память диск сеть");
        Add("AI connection & API key","AI","AI companion","Chat provider","sento hermes gemini provider api key endpoint model voice chat");
        Add("Choose a chat model","AI","AI companion","Chat model","discover models paste manual ai model");
        Add("Voice input","AI","Voice","Voice input","enable disable microphone dictation wake word голосовой ввод микрофон отключить включить диктовка фраза активации");
        Add("Voice setup & local models","AI","AI companion","Speech connection","asr tts microphone voice speech local hardware install model");
        Add("Wake word · hands-free voice","AI","AI companion","Wake word settings","wake word hands free hey sento microphone paused resume listening");
        Add("Uninstall ASR & TTS models","AI","AI companion","Installed speech models","uninstall remove model free space storage delete tts asr download cache");
        Add("Uninstall SentoBar","Application","Local storage","Uninstall SentoBar…","uninstall remove application delete all data models cleanup fresh install hapus aplikasi");
        Add("Image input & support test","AI","AI companion","Image input","image input vision send pictures photo support test");
        Add("Test microphone and speech","AI","AI companion","Speech checks","microphone not working test transcription asr tts play sample speaker voice");
        Add("Timer & focus duration","Timers","Focus sessions","","focus timer pomodoro menit durasi break istirahat");
        Add("Notification sounds","Notifications","Completion sound","","notifikasi notif suara sound bunyi timer fokus");
        Add("Notifications from other apps","Notifications","Other apps","Show notifications from other apps","claude chatgpt telegram whatsapp discord windows toast notif aplikasi lain other apps");
        Add("Quiet hours","Notifications","Quiet mode","Scheduled quiet hours","quiet hours mute silent senyap diam jadwal malam");
        Add("Launch at Windows startup","Application","Behavior","Start automatically when signing in to Windows","startup autostart windows mulai otomatis login");
        Add("Reveal shelf when dragging files","Shelf","File shelf","Reveal shelf when dragging files","drop shelf перетащить полка файлы");
        Add("Album cover controls","Audio","Music on the dock","Control playback from album cover","cover gestures жесты на обложке");
        Add("Reveal delay","Controls","Hover timing","Hover delay","задержка появления мини-панели наведение");
        Add("Until second stage","Controls","Hover timing","Detail delay","задержка второго этапа раскрытия наведение");
        Add("Two-stage reveal","Controls","Hover timing","Two-stage reveal","два этапа наведение");
        Add("Open on hover","Controls","Hover & swipe","Preview on hover","наведение открывать");
        Add("Music icon","ClosedDock","When idle","Closed media icon","иконка обложка волна");
        void Fields(string category,string section,params string[] keys)
        {
            foreach(var key in keys)
                if(!items.Any(item=>item.Category==category && item.Control==key))Add(key,category,section,key,"");
        }
        Fields("Controls","Panel navigation","Switch expanded tabs with wheel or drag","Wrap tabs when scrolling");
        Fields("Controls","Notch gestures","Wheel action","Middle-click action","Volume step","Swipe distance");
        Fields("Controls","Global hotkey","Hotkey modifiers","Hotkey key","Enable open / close hotkey");
        Fields("Layout","Display","Display mode","Island display","Monitor slide duration");
        Fields("Layout","Hover preview","Preview width","Preview height");
        Fields("Layout","Open panel","Maximum panel height","Content size","Content inset","Fit panel height to content","Section spacing");
        Add("Tabbed layout","Layout","Advanced layout","Compact panel with tabs","classic legacy widgets вкладки классическая раскладка все виджеты");
        Fields("Layout","Closed island","Closed height","Corner radius");
        Fields("Motion","Motion","Interaction feedback","Animation duration","Reduce motion");
        Fields("Motion","Animation performance","Performance profile","Live activity · audio, progress & focus breathing");
        Fields("Appearance","Color & material","Shape","Opacity","Panel background opacity");
        Fields("Appearance","Gradient","Panel gradient type","Panel gradient intensity","First gradient color","Second gradient color","First gradient position","Second gradient position");
        Fields("Appearance","Background picture","Panel background image","Choose background picture…","Background image opacity","Background image blur");
        Fields("Appearance","Surface","Ambient light","Follow album artwork during playback","Keep the last album color when idle","Ambient color source","Show ambience on closed dock","Control outlines","Selected controls","Control background","Accent color");
        Fields("Notifications","Downloads","Download folder","Infer completed arrivals in a download folder","Downloads ready");
        Fields("Notifications","Notification appearance","Notification lifetime","Notification animation","Notification delivery");
        Fields("Notifications","Quiet mode","Quiet hours start","Quiet hours end","Snooze notifications","Play countdown sounds during quiet hours");
        Fields("Notifications","Sound options","Completion sound volume","Timer and Focus completion sound");
        Fields("Appearance","Controls & outlines","Closed dock background opacity","Reflection strength","Bold media titles","Bold panel and tool headings");
        return items.ToArray();
    }
    private void InitializeSettingsSearch(Grid main,Grid workspace,Border fieldHost)
    {
        settingsSearchIndex=BuildSettingsSearchIndex();settingsSearch=UI.Input("Search settings","");UI.LocalizedName(settingsSearch,"Search settings");settingsSearch.FocusVisualStyle=null;var searchTemplate=new ControlTemplate(typeof(TextBox));searchTemplate.VisualTree=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ContentHost");settingsSearch.Template=searchTemplate;settingsSearch.Background=Brushes.Transparent;settingsSearch.BorderThickness=new(0);settingsSearch.Margin=new(0);settingsSearch.Padding=new(0,6,0,6);settingsSearch.MinHeight=34;
        var row=new DockPanel();var glyph=Icons.Create("search",15,UI.Muted);glyph.Margin=new(0,0,10,0);DockPanel.SetDock(glyph,Dock.Left);row.Children.Add(glyph);
        var clear=Icons.Button("x","Clear settings search",()=>settingsSearch.Clear(),false,28);clear.Background=Brushes.Transparent;clear.Margin=new(5,0,0,0);clear.Visibility=Visibility.Collapsed;DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);
        var inputHost=new Grid();inputHost.Children.Add(settingsSearch);var hint=UI.Caption("Search  ·  Ctrl+F",12,UI.Muted);hint.IsHitTestVisible=false;inputHost.Children.Add(hint);row.Children.Add(inputHost);
        var field=new Border{Child=row,Background=SettingsTheme.Card,BorderBrush=SettingsTheme.Line,BorderThickness=new(1),CornerRadius=new(10),Padding=new(12,0,6,0),Margin=new(0)};settingsSearchHeader=field;fieldHost.Child=field;
        var resultsScroll=UI.Scroll(settingsResults);resultsScroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        searchResultsHost=new Border{Child=resultsScroll,Background=SettingsTheme.CardRaised,BorderBrush=SettingsTheme.Line,BorderThickness=new(1),CornerRadius=new(14),Padding=new(8),Margin=new(16,4,156,10),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Visibility=Visibility.Collapsed,Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=28,ShadowDepth=8,Opacity=.5,Color=Colors.Black}};UI.LocalizedName(searchResultsHost,"Settings search results");Grid.SetRow(searchResultsHost,0);Panel.SetZIndex(searchResultsHost,40);main.Children.Add(searchResultsHost);
        workspace.SizeChanged+=(_,_)=>{resultsScroll.MaxHeight=Math.Max(80,Math.Min(430,workspace.ActualHeight-28));searchResultsHost.Width=Math.Max(180,Math.Min(500,workspace.ActualWidth-188));};
        settingsSearch.TextChanged+=(_,_)=>{bool empty=string.IsNullOrWhiteSpace(settingsSearch.Text);hint.Visibility=empty && !settingsSearch.IsKeyboardFocusWithin?Visibility.Visible:Visibility.Collapsed;clear.Visibility=empty?Visibility.Collapsed:Visibility.Visible;ShowSettingsSearch();};
        settingsSearch.GotKeyboardFocus+=(_,_)=>{hint.Visibility=Visibility.Collapsed;field.SetResourceReference(Border.BorderBrushProperty,"Accent");ShowSettingsSearch();};
        settingsSearch.LostKeyboardFocus+=(_,_)=>{hint.Visibility=string.IsNullOrWhiteSpace(settingsSearch.Text)?Visibility.Visible:Visibility.Collapsed;field.SetResourceReference(Border.BorderBrushProperty,"SettingsLine");};
        settingsSearch.PreviewKeyDown+=(_,e)=>
        {
            if(e.Key==Key.Escape){settingsSearch.Clear();e.Handled=true;}
            else if(e.Key is Key.Down or Key.Enter && settingsResults.Children.OfType<Button>().FirstOrDefault() is {} first){if(e.Key==Key.Down)first.Focus();else first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}
        };
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){settingsSearch.Focus();settingsSearch.SelectAll();e.Handled=true;}else if(e.Key==Key.Escape && searchResultsHost.Visibility==Visibility.Visible){settingsSearch.Clear();settingsSearch.Focus();e.Handled=true;}};
        PreviewMouseDown+=(_,e)=>{if(searchResultsHost.Visibility!=Visibility.Visible)return;if(e.OriginalSource is DependencyObject source && !Inside(source,field) && !Inside(source,searchResultsHost))searchResultsHost.Visibility=Visibility.Collapsed;};
    }
    private static bool Inside(DependencyObject source,DependencyObject ancestor)
    {for(var node=source;node!=null;node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))if(node==ancestor)return true;return false;}
    private void ShowSettingsSearch()
    {
        if(settingsSearch==null || searchResultsHost==null)return;settingsResults.Children.Clear();string query=settingsSearch.Text.Trim();
        if(query.Length==0){searchResultsHost.Visibility=Visibility.Collapsed;return;}
        var tokens=query.Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(t=>t is not ("settings" or "setting" or "pengaturan" or "ubah" or "change" or "cara" or "настройки" or "настройка" or "изменить" or "как")).ToArray();if(tokens.Length==0)tokens=new[]{query};
        var matches=settingsSearchIndex.Where(item=>tokens.All(t=>(Localization.Text(item.Title)+" "+CategoryTitle(item.Category)+" "+Localization.Text(FriendlySection(item.Section))+" "+Localization.Text(item.Control)+" "+item.Title+" "+item.Keywords).Contains(t,StringComparison.OrdinalIgnoreCase))).OrderByDescending(item=>Localization.Text(item.Title).StartsWith(query,StringComparison.OrdinalIgnoreCase)).ThenByDescending(item=>Localization.Text(item.Title).Contains(query,StringComparison.OrdinalIgnoreCase)).ThenByDescending(item=>item.Control.Length>0).Take(12).ToArray();
        if(matches.Length==0){var empty=UI.Caption("No settings found. Try color, dock, lyrics, weather or notifications.",12,UI.Muted);empty.Margin=new(12);settingsResults.Children.Add(empty);}
        foreach(var item in matches)
        {
            var result=item;var button=UI.Button(Localization.Format("Open {0}",Localization.Text(result.Title)),()=>OpenSettingsSearchResult(result));button.Background=Brushes.Transparent;button.BorderThickness=new(0);button.Padding=new(12,9,12,9);button.Margin=new(0,1,0,1);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var labels=new StackPanel();labels.Children.Add(UI.Caption(result.Title,12));var path=UI.Text(CategoryTitle(result.Category)+(result.Section.Length>0?"  /  "+Localization.Text(FriendlySection(result.Section)):""),10,UI.Muted);path.Margin=new(0,3,0,0);labels.Children.Add(path);button.Content=labels;settingsResults.Children.Add(button);
        }
        searchResultsHost.Visibility=Visibility.Visible;
    }
    private void OpenSettingsSearchResult(SettingsSearchItem item)
    {
        settingsSearch?.Clear();Navigate(item.Category);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>
        {
            if(current!=item.Category)return;if(item.Category=="Weather")SettingTree(page).OfType<WeatherView>().FirstOrDefault()?.OpenLocationEditor();
            var elements=SettingTree(page).OfType<FrameworkElement>().ToArray();
            FrameworkElement? section=elements.OfType<Expander>().FirstOrDefault(e=>e.Tag as string==item.Section)
                ?? elements.FirstOrDefault(e=>e.Tag as string==item.Section);
            var controls=elements.OfType<Control>().ToArray();
            var target=controls.FirstOrDefault(c=>item.Control.Length>0 && UI.Identity(c)==item.Control);
            var required=SearchRequirement(item);
            if(required is {} gate && controls.FirstOrDefault(c=>UI.Identity(c)==gate.Control) is {} prerequisite)
            {
                target=prerequisite;
                ShowSearchRequirement(item,prerequisite,gate.Message);
            }
            if(target!=null && item.Category=="AI")aiSettings?.RevealSetupTarget(target);
            FrameworkElement? destination=target??section;
            if(destination==null)return;
            for(DependencyObject? node=destination;node!=null;node=LogicalTreeHelper.GetParent(node))
            {
                if(node is Expander parent)parent.IsExpanded=true;
                if(node==page)break;
            }
            if(section is Border {Child:Expander disclosure})disclosure.IsExpanded=true;
            page.UpdateLayout();
            if(destination.IsVisible){destination.Focus();destination.BringIntoView();}
        });
    }

    private void ShowSearchRequirement(SettingsSearchItem item,Control prerequisite,string message)
    {
        // Keep the explanation beside its switch even if a pending preference save finishes.
        FrameworkElement row=prerequisite;
        while(row.Parent is FrameworkElement parent && parent is not StackPanel)row=parent;
        if(row.Parent is not StackPanel stack)return;
        var hint=UI.Caption(message,12,UI.Muted);
        hint.Uid="SearchPrerequisiteHint";
        hint.Margin=new Thickness(0,0,0,6);
        hint.TextWrapping=TextWrapping.Wrap;
        Accessibility.Live(hint);
        stack.Children.Insert(stack.Children.IndexOf(row)+1,hint);
        string help=AutomationProperties.GetHelpText(prerequisite);
        AutomationProperties.SetHelpText(prerequisite,hint.Text);

        void DismissIfResolved()
        {
            if(SearchRequirement(item)?.Message==message)return;
            stack.Children.Remove(hint);
            AutomationProperties.SetHelpText(prerequisite,help);
            if(prerequisite is CheckBox toggle)toggle.Click-=OnClick;
            if(prerequisite is ComboBox combo)combo.SelectionChanged-=OnSelectionChanged;
        }
        void OnClick(object sender,RoutedEventArgs e)=>DismissIfResolved();
        void OnSelectionChanged(object sender,SelectionChangedEventArgs e)=>DismissIfResolved();
        if(prerequisite is CheckBox check)check.Click+=OnClick;
        if(prerequisite is ComboBox choice)choice.SelectionChanged+=OnSelectionChanged;
    }

    private (string Control,string Message)? SearchRequirement(SettingsSearchItem item)
    {
        var s=app.Settings;
        if(item.Category=="Appearance")return AppearanceRequirement(item.Control.Length>0?item.Control:item.Section);
        return (item.Category,item.Control) switch
        {
            ("Notifications","Download folder" or "Downloads ready") when !s.DownloadsEnabled =>
                ("Infer completed arrivals in a download folder","Enable folder monitoring to configure download notifications."),
            ("Notifications","Quiet hours start" or "Quiet hours end" or "Play countdown sounds during quiet hours") when !s.QuietHours =>
                ("Scheduled quiet hours","Enable quiet hours to set the schedule."),
            ("Controls","Detail delay" or "Hover delay" or "Two-stage reveal") when !s.HoverPeek =>
                ("Preview on hover","Turn on hover to adjust its timing."),
            ("Controls","Detail delay") when !s.TwoStageHover =>
                ("Two-stage reveal","Turn on two-stage reveal to set the second delay."),
            ("Controls","Volume step") when s.WheelAction!="volume" =>
                ("Wheel action","Choose Volume for the wheel to adjust its step."),
            ("Controls","Hotkey modifiers" or "Hotkey key") when !s.HotkeyEnabled =>
                ("Enable open / close hotkey","Enable the shortcut to choose its keys."),
            ("Layout","Fit panel height to content") when !s.CompactLayout =>
                ("Compact panel with tabs","Enable the tabbed layout to fit panel height to each widget."),
            ("Layout","Island display") when s.DisplayMode!="Selected" =>
                ("Display mode","Choose a specific monitor to select its screen."),
            ("Layout","Monitor slide duration" or "Slide smoothly between monitors") when s.DisplayMode!="Follow" =>
                ("Display mode","Choose Follow the pointer to adjust movement between monitors."),
            ("Layout","Monitor slide duration") when !s.FollowMonitorAnimation =>
                ("Slide smoothly between monitors","Enable smooth movement to set its duration."),
            _=>null
        };
    }
}
