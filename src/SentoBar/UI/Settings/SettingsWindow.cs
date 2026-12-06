using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace SentoBar;

public sealed partial class SettingsWindow : Window
{
    private readonly App app;
    private readonly StackPanel page=new(){Margin=new(28,20,28,28)};
    private readonly TextBlock status=UI.Caption("",11,UI.Muted);
    private readonly DockPanel settingsFeedback=new(){Visibility=Visibility.Collapsed,Margin=new(0,4,8,4),HorizontalAlignment=HorizontalAlignment.Center};
    private readonly Border preview;
    private readonly Border previewStage;
    private readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(180)};
    private readonly System.Collections.Generic.Dictionary<string,Button> navigationButtons=new();
    private readonly Border sectionIndexHost=new(){Margin=new(28,12,28,8)};
    private int navigationRevision,previewRevision;
    private int? previewBuildKey;
    private bool applyingSettings;
    private const string PreferenceSaveFailure="Not saved · changes are active for this session only. Choose Retry save.";
    private string? preferenceSaveError;
    private string? chosenPreviewMode,chosenPreviewContent;
    private bool updatingPreviewChoice;
    private readonly Button retrySave=UI.CaptionButton("Retry save",()=>{});
    private System.Text.Json.JsonElement savedSettings;
    private Action? refreshSettingsLayout;
    private readonly System.Collections.Generic.List<SettingsScene> settingExamples=new();
    private string current="Home";
    private readonly TextBlock categoryHeading=UI.Caption("",30),categoryDescription=UI.Caption("",13,UI.Muted),categoryEyebrow=UI.Caption("",11);
    private readonly TextBlock previewHelp=UI.Caption("",11,UI.Muted);
    private ComboBox? categorySelector;
    private AssistantProviderSettings? aiSettings;
    internal void OpenCategory(string id)=>Navigate(id);
    internal void OpenAiSettings(){Navigate("AI");aiSettings?.OpenSetupOverview();}
    internal void OpenAiHermesSettings(){Navigate("AI");Dispatcher.BeginInvoke(()=>aiSettings?.OpenHermesSetup());}
    internal void OpenAiVoiceSettings(){Navigate("AI");Dispatcher.BeginInvoke(()=>aiSettings?.OpenVoiceSetup());}
    internal void OpenAiChatSettings(){Navigate("AI");Dispatcher.BeginInvoke(()=>aiSettings?.OpenChatSetup());}
    internal void OpenAiPersonalization(){Navigate("AI");Dispatcher.BeginInvoke(()=>aiSettings?.OpenPersonalization());}
    private void AiSettings(){if(aiSettings==null){aiSettings=new(app);aiSettings.FeedbackChanged+=SetSaveFeedback;}page.Children.Add(aiSettings);}

    private readonly TextBlock frameStatus=UI.Caption("",11,UI.Muted);
    private readonly TextBlock hotkeyState=UI.Caption("",11,UI.Muted);
    public SettingsWindow(App app)
    {
        this.app=app;preferenceSaveError=app.SettingsNeedSave?PreferenceSaveFailure:null;savedSettings=System.Text.Json.JsonSerializer.SerializeToElement(app.Settings);UI.LocalizedName(status,"Settings status");Accessibility.Live(status);Title=Localization.Text("SentoBar · Settings");Width=1100;Height=780;MinWidth=480;MinHeight=300;WindowStartupLocation=WindowStartupLocation.Manual;
        InitializeWindowAppearance();Background=Brushes.Transparent;Foreground=Accessibility.HighContrast?SystemColors.WindowTextBrush:SettingsTheme.Bone;FontFamily=SettingsTheme.Body;FontSize=13;
        Icon=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/island.ico"));
        Resources[typeof(CheckBox)]=FindResource("SettingsSwitch");
        InitializeSettingsBounds();InitializeMaterial();
        // Shell: a full-height sidebar (brand, search, navigation) beside one scrolling column
        // that holds the page header, the preview stage and the settings themselves.
        var root=new Grid();root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.ColumnDefinitions.Add(new(){Width=new GridLength(SidebarWidth)});root.ColumnDefinitions.Add(new());
        var chromeResources=new ResourceDictionary();
        var sidebar=new DockPanel{LastChildFill=true};
        var sidebarSearchHost=new Border{Visibility=Visibility.Collapsed};DockPanel.SetDock(sidebarSearchHost,Dock.Bottom);sidebar.Children.Add(sidebarSearchHost);
        var navigation=new StackPanel{Orientation=Orientation.Vertical,Margin=new(12,0,12,16)};
        BuildNavigation(navigation);
        var navigationScroll=UI.Scroll(navigation);UI.LocalizedName(navigationScroll,"Settings category viewport");sidebar.Children.Add(navigationScroll);
        var navBorder=new Border{Background=Accessibility.HighContrast?SystemColors.WindowBrush:SettingsTheme.Sidebar,BorderBrush=SettingsTheme.LineSoft,BorderThickness=new(1),CornerRadius=new(24),Margin=new(12,8,0,14),Padding=new(0,12,0,0),Child=sidebar,Resources=chromeResources};sidebarSurface=navBorder;root.Children.Add(navBorder);
        var compactBar=new Grid{Margin=new(16,50,16,8),Visibility=Visibility.Collapsed};compactBar.ColumnDefinitions.Add(new());
        var categories=new ComboBox{Margin=new(0,0,8,0),ItemsSource=SettingsCategories.Select(c=>Localization.Text(c.Title)).ToArray(),SelectedItem=CategoryTitle(current)};categorySelector=categories;UI.LocalizedName(categories,"Settings category");compactBar.Children.Add(categories);
        categories.SelectionChanged+=(_,_)=>{if(categories.SelectedItem is string name && CategoryId(name)!=current)Navigate(CategoryId(name));};RefreshNavigationMode();Grid.SetColumnSpan(compactBar,2);compactBar.Resources=chromeResources;root.Children.Add(compactBar);
        var main=new Grid{Resources=chromeResources};Grid.SetColumn(main,1);Grid.SetRowSpan(main,2);Grid.SetRowSpan(navBorder,2);root.Children.Add(main);main.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        var workspace=new Grid();Grid.SetRow(workspace,0);main.Children.Add(workspace);
        var form=new Grid();
        form.RowDefinitions.Add(new(){Height=GridLength.Auto});
        form.RowDefinitions.Add(new(){Height=GridLength.Auto});
        form.RowDefinitions.Add(new());
        workspace.Children.Add(form);
        var column=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
        var pageHeader=new StackPanel{Margin=new(0,0,0,20)};categoryEyebrow.FontFamily=SettingsTheme.Display;categoryEyebrow.FontWeight=FontWeights.Bold;categoryEyebrow.FontSize=11;categoryEyebrow.Foreground=SettingsTheme.Lime;categoryEyebrow.Margin=new(0,0,0,6);pageHeader.Children.Add(categoryEyebrow);
        categoryHeading.FontFamily=SettingsTheme.Body;categoryHeading.FontWeight=FontWeights.Normal;categoryHeading.Foreground=SettingsTheme.Bone;pageHeader.Children.Add(categoryHeading);categoryDescription.Foreground=SettingsTheme.Quiet;categoryDescription.Margin=new(0,6,0,0);pageHeader.Children.Add(categoryDescription);var headingDeck=new Grid();
        Grid.SetIsSharedSizeScope(headingDeck,true);
        // The title and the preview use the same header row, including when a long title wraps.
        var titleGrid=new Grid{VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
        titleGrid.RowDefinitions.Add(new(){Height=GridLength.Auto,SharedSizeGroup="SettingsHeading"});
        titleGrid.ColumnDefinitions.Add(new());titleGrid.ColumnDefinitions.Add(new(){Width=GridLength.Auto,SharedSizeGroup="PreviewButton"});
        titleGrid.Children.Add(pageHeader);headingDeck.Children.Add(titleGrid);column.Children.Add(headingDeck);
        var scroll=UI.Scroll(column);scroll.Padding=new(0,0,8,0);form.Children.Add(scroll);Grid.SetRow(scroll,2);settingsScroll=scroll;
        InitializeSettingsSearch(main,workspace,sidebarSearchHost);
        preview=new Border{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top};preview.SetValue(SettingsPalette.PreserveProperty,true);preview.Resources=SettingsTheme.PreviewResources();
        var previewColumn=new StackPanel{Margin=new(4,12,12,12),VerticalAlignment=VerticalAlignment.Center};
        var modes=new Grid();for(int i=0;i<3;i++)modes.RowDefinitions.Add(new(){Height=GridLength.Auto});int modeColumn=0;foreach(string mode in new[]{"Closed","Hover","Panel"}){var button=UI.CaptionButton(mode,()=>{previewMode=chosenPreviewMode=mode;RefreshPreview();});var modeLabel=UI.Caption(mode,10);modeLabel.ClearValue(TextBlock.ForegroundProperty);modeLabel.TextAlignment=TextAlignment.Center;button.Content=modeLabel;button.FontSize=10;button.Padding=new(0,6,0,6);button.Margin=new(0,4,0,4);button.MinHeight=32;button.Tag=new CornerRadius(15);UI.LocalizedName(button,"Preview "+mode);Grid.SetRow(button,modeColumn++);modes.Children.Add(button);previewModeButtons[mode]=button;}previewColumn.Children.Add(modes);
        previewStage=new Border{Height=StageHeight,Background=Brushes.Transparent,ClipToBounds=true,Child=new System.Windows.Controls.Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=preview,VerticalAlignment=VerticalAlignment.Top,Margin=new(16,3,16,10)}};
        var previewAdvancedContent=new StackPanel{Margin=new(0,8,0,4)};
        previewDimensions.Margin=new(0,0,0,12);previewAdvancedContent.Children.Add(previewDimensions);var sample=UI.Caption("Preview content",11,UI.Muted);sample.Margin=new(0,0,0,5);previewAdvancedContent.Children.Add(sample);var examples=new ComboBox();previewExamples=examples;UI.LocalizeOptions(examples);foreach(string item in new[]{"Music","Timer","Focus","Stopwatch","Calendar","Note","Shelf","Tools","System","Launch","Navigation","Volume feedback","Drop zone","Detached preview","Cover gestures","Smart clipboard","Control colors","Typography","Panel navigation","Visibility","Tasks","Startup","AI"})examples.Items.Add(item);examples.SelectedIndex=0;UI.LocalizedName(examples,"Preview content");examples.SelectionChanged+=(_,_)=>{if(updatingPreviewChoice)return;chosenPreviewContent=examples.SelectedItem?.ToString();RefreshPreview();};previewAdvancedContent.Children.Add(examples);
        var dockContentLink=UI.CaptionButton("Set dock content",()=>Navigate("ClosedDock"));
        dockContentLink.HorizontalAlignment=HorizontalAlignment.Left;
        previewAdvancedContent.Children.Add(dockContentLink);
        var hint=previewHelp;hint.Margin=new(0,10,0,0);previewAdvancedContent.Children.Add(hint);
        var previewAdvanced=new Expander{Header=UI.Caption("Advanced",11,UI.Muted),Content=previewAdvancedContent,IsExpanded=false,Margin=new(16,0,16,10)};
        UI.LocalizedName(previewAdvanced,"Preview advanced options");ControlFeedback.SetEnabled(previewAdvanced,false);
        var stage=StageFrame(previewStage,previewColumn,previewAdvanced);
        var previewLabel=UI.Caption("Live preview",12);
        previewLabel.FontWeight=FontWeights.SemiBold;
        var previewBadge=new Border{Child=previewLabel,HorizontalAlignment=HorizontalAlignment.Left,Padding=new(10,5,10,5),CornerRadius=new(9),BorderThickness=new(1)};
        previewBadge.SetResourceReference(Border.BackgroundProperty,"SettingsAccentWash");
        previewBadge.SetResourceReference(Border.BorderBrushProperty,"SettingsLine");
        var previewExpander=new Expander{Header=previewBadge,Foreground=UI.Muted,Content=stage,Style=(Style)FindResource("SettingsPreviewDisclosure")};
        ControlFeedback.SetEnabled(previewExpander,false);
        var rail=new Border{Child=previewExpander,VerticalAlignment=VerticalAlignment.Top};
        headingDeck.Children.Add(rail);
        sectionIndexHost.Visibility=Visibility.Collapsed;column.Children.Add(sectionIndexHost);column.Children.Add(page);
        undoSettings.Visibility=Visibility.Collapsed;
        undoSettings.Click+=(_,_)=>UndoSettings();
        retrySave.Visibility=Visibility.Collapsed;
        retrySave.Click+=(_,_)=>CommitSettings();
        DockPanel.SetDock(retrySave,Dock.Right);
        settingsFeedback.Children.Add(retrySave);
        status.VerticalAlignment=VerticalAlignment.Center;
        status.Margin=new(0,4,8,4);
        UI.SetStatusForeground(status);
        settingsFeedback.Children.Add(status);
        Grid.SetRow(settingsFeedback,1);
        form.Children.Add(settingsFeedback);
        void Responsive()
        {
            bool narrow=ActualWidth<1100,compactNav=ActualWidth<760,shortScreen=ActualHeight<600,veryShort=ActualHeight<340;
            compactBar.Margin=new Thickness(16,veryShort?4:10,16,veryShort?3:8);
            root.ColumnDefinitions[0].Width=compactNav?new GridLength(0):new GridLength(SidebarWidth);
            navBorder.Visibility=compactNav?Visibility.Collapsed:Visibility.Visible;compactBar.Visibility=compactNav?Visibility.Visible:Visibility.Collapsed;categories.Visibility=compactBar.Visibility;
            if(settingsSearchHeader!=null && titleSearchHost!=null){var host=titleSearchHost;if(settingsSearchHeader.Parent!=host){if(settingsSearchHeader.Parent is Border old)old.Child=null;host.Child=settingsSearchHeader;}}
            if(categories.SelectedItem?.ToString()!=CategoryTitle(current))categories.SelectedItem=CategoryTitle(current);
            Grid.SetRow(main,compactNav?1:0);Grid.SetRowSpan(main,compactNav?1:2);Grid.SetColumn(main,compactNav?0:1);Grid.SetColumnSpan(main,compactNav?2:1);
            rail.Visibility=current=="WindowAppearance"?Visibility.Collapsed:Visibility.Visible;
            UpdatePreviewStageHeight();
            categoryEyebrow.Visibility=Visibility.Collapsed;
            categoryDescription.Visibility=Visibility.Collapsed;
            categoryHeading.FontSize=shortScreen?20:30;
            pageHeader.Margin=new Thickness(0,0,rail.Visibility==Visibility.Visible?10:0,0);pageHeader.Visibility=current=="Home"?Visibility.Collapsed:Visibility.Visible;
            headingDeck.Margin=new Thickness(0,0,0,shortScreen?8:12);
            double side=compactNav?18:narrow?22:30;
            column.Margin=new Thickness(side,compactNav?(veryShort?4:12):(shortScreen?8:16),side,28);
            // Leave room for the vertical scrollbar so card borders are never clipped.
            double available=workspace.ActualWidth-side*2-28;
            column.Width=Math.Max(240,Math.Min(MaxContentWidth,available));
            settingsFeedback.Width=column.Width;
            page.Width=column.Width;page.Margin=new Thickness(0);
        }
        refreshSettingsLayout=Responsive;
        UI.LocalizedName(previewExpander,"Settings live preview");UI.LocalizedName(scroll,"Settings form viewport");UI.LocalizedName(rail,"Settings preview rail");UI.LocalizedName(navBorder,"Settings navigation");
        SizeChanged+=(_,_)=>Responsive();workspace.SizeChanged+=(_,_)=>Responsive();Loaded+=(_,_)=>Responsive();
        page.HorizontalAlignment=HorizontalAlignment.Left;
        Content=SettingsFrame(root);InitializePreviewMotion(previewAdvancedContent);InitializeAmbientPreview();
        saveTimer.Tick+=(_,_)=>CommitSettings();
        app.Updates.Changed+=UpdateControls;
        app.SettingsChanged+=SettingsApplied;app.Updated+=UpdateFrameStatus;
        bool closeApproved=false,closePrompt=false;
        Closing+=async(_,e)=>
        {
            if(app.Quitting)return;
            if(closeApproved || aiSettings?.HasProviderDraft!=true){FlushPendingSettings();return;}
            e.Cancel=true;
            if(closePrompt)return;
            closePrompt=true;
            try
            {
                if(await aiSettings.ConfirmProviderChanges())
                {
                    closeApproved=true;
                    _=Dispatcher.BeginInvoke(new Action(()=>{if(IsLoaded)Close();}));
                }
            }
            finally{closePrompt=false;}
        };
        Closed+=(_,_)=>{aiSettings?.ClearSecrets();saveTimer.Stop();app.Updates.Changed-=UpdateControls;app.SettingsChanged-=SettingsApplied;app.Updated-=UpdateFrameStatus;};InitializeHomeStatuses();Navigate("Home");RefreshPreview();appearanceKey=null;ApplyWindowAppearance();
    }
    internal void FlushPendingSettings()
    {
        if(IsKeyboardFocusWithin)System.Windows.Input.Keyboard.ClearFocus();
        if(saveTimer.IsEnabled || app.SettingsNeedSave || preferenceSaveError!=null)CommitSettings();
    }
    private void CommitSettings()
    {
        saveTimer.Stop();
        try
        {
            applyingSettings=true;app.ChangeSettings();
            ReportPreferenceSave();
        }
        catch(Exception ex){preferenceSaveError="Could not save changes. Choose Retry save.";SetSaveFeedback(preferenceSaveError,true);app.Store.Log(ex);}
        finally{applyingSettings=false;}
    }
    private void ReportPreferenceSave()
    {
        if(!app.SettingsSaveSucceeded)
        {
            preferenceSaveError=PreferenceSaveFailure;
            SetSaveFeedback(preferenceSaveError,true);
            return;
        }
        preferenceSaveError=null;
        CaptureSettingsUndo(savedSettings);
        string summary=SettingsChangeFeedback.Describe(savedSettings,app.Settings);
        savedSettings=System.Text.Json.JsonSerializer.SerializeToElement(app.Settings);
        settingsFeedback.Visibility=retrySave.Visibility=Visibility.Collapsed;
        Accessibility.Announce(status,summary);
    }
    private void SetSaveFeedback(string text,bool error=false,bool success=false)
    {
        settingsFeedback.Visibility=string.IsNullOrWhiteSpace(text)?Visibility.Collapsed:Visibility.Visible;
        retrySave.Visibility=error && preferenceSaveError!=null?Visibility.Visible:Visibility.Collapsed;
        UI.SetStatusForeground(status,error,success);
        Accessibility.Announce(status,Localization.Text(text));status.ToolTip=Localization.Text(text);
    }
    private void Save() {previewRevision++;InvalidateExamples(System.Windows.Input.Keyboard.FocusedElement as DependencyObject??System.Windows.Input.Mouse.DirectlyOver as DependencyObject);RefreshPreview();UI.SetStatusForeground(status);Accessibility.Announce(status,Localization.Text("Saving changes…"));saveTimer.Stop();saveTimer.Start();}
    private void SettingsApplied(){ApplyWindowAppearance();ApplyMaterial();preview.Resources=SettingsTheme.PreviewResources();if(applyingSettings)return;ReportPreferenceSave();previewRevision++;InvalidateExamples(null);RefreshPreview();}
    private void InvalidateExamples(DependencyObject? source)
    {
        for(var node=source;node!=null;node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node))
            if(node is Border {Tag:string title}){var example=settingExamples.FirstOrDefault(e=>e.Section==title);if(example!=null){example.InvalidateVisual();return;}}
        foreach(var example in settingExamples)example.InvalidateVisual();
    }
    private void RefreshPreview()
    {
        var (mode,content)=current switch
        {
            "Launch"=>("Panel","Launch"),
            "Widgets"=>("Panel","Navigation"),
            "Layout"=>("Panel","Music"),
            "Controls"=>("Hover","Music"),
            "System"=>("Panel","System"),
            "Audio"=>("Panel","Music"),
            "AI"=>("Panel","AI"),
            "Application"=>("Panel","Startup"),
            _=>("Closed","Music")
        };
        previewContent=chosenPreviewContent??content;
        if(!previewReplaying)previewMode=chosenPreviewMode??mode;
        UpdatePreviewStageHeight();

        RefreshAmbientPreview();
        int key=HashCode.Combine(HashCode.Combine(current,previewMode,previewContent,previewRevision),app.Media.Title,app.Media.Artist,app.Media.Playing,app.Media.Artwork,app.Audio.Volume,app.Audio.Muted,CompactDockPresentation.TimedKind(app.Settings,app.Session,DateTimeOffset.UtcNow));
        if(previewBuildKey!=key){previewBuildKey=key;RenderSettingsPreview();}SyncPreviewRendering();
    }
    private static string DisclosureKey(Expander expander)=>expander.Tag as string ?? (UI.Identity(expander) is { Length: > 0 } id ? id : expander.Header is TextBlock label ? label.Text : expander.Header?.ToString() ?? "");
    private void Navigate(string name)
    {
        bool lightingLink=name=="Ambience";
        name=CanonicalCategory(name);
        if(searchResultsHost!=null)searchResultsHost.Visibility=Visibility.Collapsed;
        UI.SetStatusForeground(status);
        settingsFeedback.Visibility=retrySave.Visibility=Visibility.Collapsed;previewHelp.Text=Localization.Text(name=="AI"?"Preview only. Apply connection edits with Save provider.":"Changes apply automatically. The preview uses your current shape, size and colors.");
        bool same=name==current && page.Children.Count>0;double offset=settingsScroll.VerticalOffset;int revision=++navigationRevision;
        var expanded=SettingTree(page).OfType<Expander>().Where(e=>e.IsExpanded).Select(e=>DisclosureKey(e)).ToHashSet();
        string focused=System.Windows.Input.Keyboard.FocusedElement is DependencyObject oldFocus?UI.Identity(oldFocus):"";
        previewRevision++;settingExamples.Clear();current=name;
        if(preferenceSaveError!=null)SetSaveFeedback(preferenceSaveError,true);
        else if(saveTimer.IsEnabled)Accessibility.Announce(status,Localization.Text("Saving changes…"));
        categoryHeading.Text=CategoryTitle(name);categoryEyebrow.Text=CategoryEyebrow(name);categoryDescription.Text=Localization.Text(Category(name).Description);if(categorySelector!=null && categorySelector.SelectedItem?.ToString()!=CategoryTitle(name))categorySelector.SelectedItem=CategoryTitle(name);if(!same)settingsScroll.ScrollToTop();page.Children.Clear();
        StyleNavigationSelection(name);
        switch(name){case "Home":SettingsHome();break;case "Widgets":WidgetsSettings();break;case "Notes":NotesSettings();break;case "Tasks":TasksSettings();break;case "Timers":TimersSettings();break;case "Weather":WeatherSettingsPage();break;case "Translator":TranslatorSettings();break;case "Appearance":PanelAppearanceSettings();break;case "ClosedDock":ClosedDockSettings();break;case "WindowAppearance":WindowThemeControls();break;case "Motion":MotionSettings();break;case "Visibility":VisibilitySettings();break;case "Layout":LayoutSettings();break;case "Clipboard":ClipboardCaptureSettings();break;case "Shelf":ShelfSettings();break;case "Notifications":NotificationSettings();break;case "Launch":LaunchSettings();break;case "Controls":Interactions();break;case "Audio":AudioSettings();break;case "System":SystemSettings();break;case "AI":AiSettings();break;default:General();break;}RefreshNavigationMode();OrganizeSettings();if(same){foreach(var group in SettingTree(page).OfType<Expander>())group.IsExpanded=expanded.Contains(DisclosureKey(group));page.UpdateLayout();settingsScroll.ScrollToVerticalOffset(offset);Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{if(revision!=navigationRevision)return;var replacement=SettingTree(page).OfType<Control>().FirstOrDefault(c=>focused.Length>0 && UI.Identity(c)==focused);replacement?.Focus();settingsScroll.ScrollToVerticalOffset(offset);});}refreshSettingsLayout?.Invoke();RefreshPreview();SettingsPalette.BindTree(this);
        if(lightingLink)RevealAppearanceLighting();
    }
    private static TextBlock SettingsNote(string text,double size,Brush color)
    {
        var note=UI.Caption(text,size,color);
        note.Uid="SettingsHelpParagraph";
        return note;
    }
    private Border Section(string title,params UIElement[] children)
    {
        var content=new StackPanel();var label=UI.Caption(FriendlySection(title),15);label.FontFamily=SettingsTheme.Display;label.FontWeight=FontWeights.Bold;label.Foreground=SettingsTheme.Bone;label.Margin=new(0,0,0,12);content.Children.Add(label);
        // The dedicated preview rail already shows visual changes; avoid duplicate preview drawers.
        var details=new StackPanel();
        foreach(var child in children)
        {
            if(child is Button action){action.HorizontalAlignment=HorizontalAlignment.Left;action.Margin=new(0,8,0,0);}
            if(child is FrameworkElement element && element.Parent is Panel old)old.Children.Remove(child);else if(child is FrameworkElement owned && owned.Parent is Expander expander)expander.Content=null;
            if (child is TextBlock paragraph && paragraph.Text.Length > 220 && title != "Clipboard history")
                details.Children.Add(paragraph);
            else
                content.Children.Add(child);
        }
        foreach(var note in SettingTree(content).OfType<TextBlock>().Where(x=>x.Uid=="SettingsHelpParagraph").ToArray())
        {
            if(note.Parent is not Panel parent)continue;
            parent.Children.Remove(note);
            note.Margin=new Thickness(0,4,0,4);
            details.Children.Add(note);
        }
        if(details.Children.Count>0)content.Children.Add(PanelDisclosure(title+" help","Settings help",details));
        var section=new Border{Tag=title,Background=Accessibility.HighContrast?SystemColors.WindowBrush:SettingsTheme.Card,BorderBrush=SettingsTheme.LineSoft,BorderThickness=new(1),CornerRadius=new(22),Padding=new(20,17,20,13),Margin=new(0,0,0,14),Child=content};section.SetResourceReference(Border.CornerRadiusProperty,"SettingsCardRadius");return section;
    }
    private static Expander Advanced(string title,UIElement content)
    {
        if(content is FrameworkElement element && element.Parent is Expander previous)previous.Content=null;
        return new(){Header=Localization.Text("Advanced")+" · "+Localization.Text(title),Content=content,Foreground=Brushes.White,Margin=new(0,8,0,0)};
    }
    private void AddSlider(StackPanel target,string label,double value,double min,double max,Action<double> change,string unit="",double step=1,string? compactLabel=null,Func<double>? currentValue=null)
    {
        var row=new Grid{Margin=new(0,5,0,5)};row.ColumnDefinitions.Add(new());row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new GridLength(64)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.RowDefinitions.Add(new(){Height=GridLength.Auto});row.RowDefinitions.Add(new(){Height=GridLength.Auto});var name=UI.Caption(compactLabel??label,compactLabel==null?12:14);name.VerticalAlignment=VerticalAlignment.Center;name.Margin=new(0,0,12,0);row.Children.Add(name);var number=UI.Input(label+" value",FormatSettingNumber(value));UI.LocalizedName(number,label+" value");number.Padding=new(6,4,6,4);number.Margin=new(0);number.HorizontalContentAlignment=HorizontalAlignment.Right;number.ToolTip=Localization.Format("{0:0.##} to {1:0.##} {2}",min,max,Localization.Text(unit.Trim()));Grid.SetColumn(number,2);row.Children.Add(number);var suffix=UI.Caption(unit.Trim(),10,UI.Muted);suffix.Margin=new(7,0,0,0);suffix.MinWidth=unit.Trim().Length>0?22:0;Grid.SetColumn(suffix,3);row.Children.Add(suffix);target.Children.Add(row);
        if(compactLabel!=null){number.Background=Brushes.Transparent;number.BorderThickness=new(0);row.ColumnDefinitions[2].Width=new GridLength(44);}
        var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(slider);
        bool? inline=null;
        void Arrange(){bool fits=row.ActualWidth<=0 || row.ActualWidth>=380;if(inline==fits)return;inline=fits;Grid.SetRow(slider,fits?0:1);Grid.SetColumn(slider,fits?1:0);Grid.SetColumnSpan(slider,fits?1:4);slider.Width=fits?(compactLabel==null?190:125):double.NaN;slider.Margin=fits?new Thickness(0,0,12,0):new Thickness(0,8,0,4);}
        bool syncing=false;
        Arrange();row.SizeChanged+=(_,_)=>Arrange();UI.LocalizedName(slider,label);slider.ValueChanged+=(_,_)=>{if(!number.IsKeyboardFocusWithin)number.Text=FormatSettingNumber(slider.Value);if(!syncing){change(slider.Value);Save();}};
        if(currentValue!=null)
        {
            void RefreshValue(){syncing=true;try{slider.Value=currentValue();}finally{syncing=false;}}
            row.Loaded+=(_,_)=>{app.SettingsChanged+=RefreshValue;RefreshValue();};
            row.Unloaded+=(_,_)=>app.SettingsChanged-=RefreshValue;
        }

        void Commit(){if(TrySettingNumber(number.Text,out double n)){slider.Value=Math.Clamp(Math.Round(n/step)*step,min,max);number.Text=FormatSettingNumber(slider.Value);}else{number.Text=FormatSettingNumber(slider.Value);SetSaveFeedback(Localization.Format("Enter a number from {0} to {1} {2}.",FormatSettingNumber(min),FormatSettingNumber(max),Localization.Text(unit.Trim())),true);}}
        number.LostKeyboardFocus+=(_,_)=>Commit();number.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){Commit();e.Handled=true;}};string help=SettingDescription(label);if(help.Length>0)System.Windows.Automation.AutomationProperties.SetHelpText(slider,Localization.Text(help));
    }
    private CheckBox Check(string name,bool value,Action<bool> change)
    {
        // The switch itself shows On/Off; the label stays a plain name so rows scan quickly.
        var label=new StackPanel{Margin=new(0,7,0,7)};var stateLabel=UI.Text(Localization.Text(name),12);label.Children.Add(stateLabel);
        string help=SettingDescription(name);
        var check=new CheckBox{Content=label,IsChecked=value};UI.LocalizedName(check,name);if(help.Length>0)System.Windows.Automation.AutomationProperties.SetHelpText(check,Localization.Text(help));
        check.Click+=(_,_)=> {change(check.IsChecked==true);Save();};return check;
    }
    private void MotionSettings()
    {
        var s=app.Settings;
        page.Children.Add(PanelCard("Motion","Panel animation",
            LineChoice("Interaction feedback","Hover and press feedback",s.InteractionMotion,
                new[]{"Off","Subtle","Expressive"},new[]{"Off","Subtle","Expressive"},v=>s.InteractionMotion=v),
            PanelSlider("Animation duration","Transition duration",s.AnimationMs,0,600,v=>s.AnimationMs=v,"ms",10),
            LineToggle("Reduce motion","Reduce motion",s.ReduceMotion,v=>s.ReduceMotion=v)));
        UpdateFrameStatus();
        page.Children.Add(PanelCard("Animation performance","Performance",
            LineChoice("Performance profile","Smoothness profile",s.Performance,
                new[]{"Auto","Hemat","Maksimal"},new[]{"Auto (recommended)","Save power","Smoother motion"},v=>s.Performance=v),
            PanelDisclosure("Render statistics","Activity and frame statistics",PanelRows(
                LineToggle("Live activity · audio, progress & focus breathing","Live activity · audio, progress & focus breathing",s.LiveActivity,v=>s.LiveActivity=v),frameStatus))));
    }
    private void UpdateFrameStatus(){if(interactiveBounds)return;if(!IsVisible || WindowState==WindowState.Minimized)return;if(frameStatus.IsVisible)Motion.Text(frameStatus,FrameTelemetry.Status);if((app.CurrentUpdate&RuntimeChange.Settings)!=0){Motion.Text(hotkeyState,app.HotkeyStatus+"\n"+app.VisibilityHotkeyStatus+"\n"+app.TuckHotkeyStatus);Motion.Text(brightnessState,app.BrightnessStatus);}if((app.CurrentUpdate&(RuntimeChange.Media|RuntimeChange.Audio|RuntimeChange.Countdown|RuntimeChange.Clock))!=0)RefreshLivePreviewData();if(IsVisible && WindowState!=WindowState.Minimized && (app.CurrentUpdate&(RuntimeChange.Clock|RuntimeChange.Audio|RuntimeChange.System|RuntimeChange.Countdown))!=0)foreach(var frame in previewFrames)frame(previewClock.Elapsed.TotalSeconds);SyncPreviewRendering();}
    private void Interactions()
    {
        var s = app.Settings;
        var swipe=LineToggle("Switch expanded tabs with wheel or drag", "Browse expanded tabs with the wheel or by dragging", s.PanelSwipe, v => s.PanelSwipe = v);
        swipe.IsEnabled=s.CompactLayout;
        var classicHint=PanelRows(UI.Caption("The all-widgets layout has no tab swiping or normal hover preview.",12,UI.Muted),
            UI.Row(UI.CaptionButton("Open layout settings",()=>OpenSettingsSearchResult(new("Compact panel with tabs","Layout","Advanced layout","Compact panel with tabs","")))));
        classicHint.Visibility=ShowWhen(!s.CompactLayout);
        page.Children.Add(PanelCard("Panel navigation", "Tabs", classicHint,
            LineChoice("Panel navigation style", "Tab appearance", s.PanelNavigationStyle,
                new[]{"Dots","Icons","Labels"}, new[]{"Dots","Icons","Labels"}, v => s.PanelNavigationStyle = v),
            swipe,
            LineToggle("Wrap tabs when scrolling", "Cycle through tabs", s.WheelWrapTabs, v => s.WheelWrapTabs = v)));
        HoverControls();

        var step = PanelSlider("Volume step","Volume step",s.VolumeStep,1,10,v=>s.VolumeStep=(int)v,"%");
        step.Visibility = ShowWhen(s.WheelAction=="volume");
        var gestures = PanelRows(
            LineChoice("Wheel action","Wheel on the closed dock",s.WheelAction,
                new[]{"volume","pages","none"},new[]{"Volume","Switch tabs","Off"},v=>{s.WheelAction=v;step.Visibility=ShowWhen(v=="volume");}),
            step,
            LineChoice("Middle-click action","Middle click",s.MiddleAction,
                new[]{"toggle","microphone","none"},new[]{"Play / pause","Mute microphone","Off"},v=>s.MiddleAction=v),
            PanelSlider("Swipe distance","Swipe distance",s.SwipeDistance,24,100,v=>s.SwipeDistance=v,"px"),
            UI.Caption("Ctrl + wheel scrolls widget content or adjusts a timer field.",11,UI.Muted));

        string[] modifiers={"Ctrl+Alt","Ctrl+Shift","Alt+Shift"};
        string[] keys=Enumerable.Range('A',26).Select(c=>((char)c).ToString()).ToArray();
        var keyOptions=PanelRows(
            LineChoice("Hotkey modifiers","Modifiers",s.HotkeyModifiers,modifiers,modifiers,v=>s.HotkeyModifiers=v),
            LineChoice("Hotkey key","Key",s.HotkeyKey,keys,keys,v=>s.HotkeyKey=v));
        keyOptions.Visibility=ShowWhen(s.HotkeyEnabled);
        UpdateFrameStatus();
        var shortcut=PanelRows(
            LineToggle("Enable open / close hotkey","Enable shortcut",s.HotkeyEnabled,v=>{s.HotkeyEnabled=v;keyOptions.Visibility=ShowWhen(v);}),
            keyOptions,hotkeyState);
        page.Children.Add(PanelCard("Notch gestures","Mouse and keyboard",
            PanelDisclosure("Notch gestures","Mouse gestures",gestures),
            PanelDisclosure("Global hotkey","Shortcut to open the dock",shortcut,
                ()=>s.HotkeyEnabled?s.HotkeyModifiers+"+"+s.HotkeyKey:Localization.Text("Off"))));
    }
    private void LaunchSettings()
    {
        var s=app.Settings;
        page.Children.Add(Section("Launch display",StyleChoice("Launch appearance",s.LaunchStyle,v=>s.LaunchStyle=v)));
        var shortcuts=new StackPanel();
        shortcuts.Children.Add(UI.Caption("Drop a file or folder on the Shortcuts tab to add a shortcut.",12,UI.Muted));
        shortcuts.Children.Add(UI.CaptionButton("Add installed app",()=>new AppPicker(this,shortcut=>
        {
            if(s.Shortcuts.Count>=ShortcutService.MaximumShortcuts){SetSaveFeedback("You can add up to 40 shortcuts.",true);return;}
            s.Shortcuts.Add(shortcut);Save();Navigate(current);
        }).ShowDialog()));
        shortcuts.Children.Add(ShortcutOrder());
        var name=UI.Input("Shortcut name","",Localization.Text("e.g. Browser"));var targetInput=UI.Input("Shortcut destination","",Localization.Text("Application path, folder, or https:// URL"));UI.LocalizedName(name,"Shortcut name");UI.LocalizedName(targetInput,"Shortcut destination");
        shortcuts.Children.Add(UI.Caption("Shortcut name",12,UI.Muted));shortcuts.Children.Add(name);shortcuts.Children.Add(UI.Caption("Application, folder, or URL",12,UI.Muted));shortcuts.Children.Add(targetInput);
        shortcuts.Children.Add(UI.Row(UI.CaptionButton("Choose file",()=> {var dialog=new Microsoft.Win32.OpenFileDialog{Filter=Localization.Text("Applications & files|*.*")};if(dialog.ShowDialog(this)==true){targetInput.Text=dialog.FileName;if(string.IsNullOrWhiteSpace(name.Text))name.Text=System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);}}),UI.CaptionButton("Choose folder",()=> {var dialog=new Microsoft.Win32.OpenFolderDialog();if(dialog.ShowDialog(this)==true){targetInput.Text=dialog.FolderName;if(string.IsNullOrWhiteSpace(name.Text))name.Text=System.IO.Path.GetFileName(dialog.FolderName);}})));
        shortcuts.Children.Add(UI.CaptionButton("Add shortcut",()=>
        {
            if(string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(targetInput.Text)){SetSaveFeedback("Enter a name and destination first.",true);return;}
            if(s.Shortcuts.Count>=ShortcutService.MaximumShortcuts){SetSaveFeedback("You can add up to 40 shortcuts.",true);return;}
            s.Shortcuts.Add(new(){Name=name.Text.Trim(),Target=targetInput.Text.Trim()});Save();Navigate(current);
        },true));page.Children.Add(Section("Shortcuts",shortcuts));
    }
    private void ClosedDockSettings()
    {
        var s=app.Settings;
        void PreviewMedia()
        {
            chosenPreviewMode="Closed";
            chosenPreviewContent="Music";
        }
        var lyricsPrivacy=UI.Caption("Track details are sent to LRCLIB while live lyrics are visible.",11,UI.Muted);
        lyricsPrivacy.Visibility=ShowWhen(s.ClosedMediaContent=="Lyrics");
        page.Children.Add(PanelCard("When idle","What the dock shows",
            LineChoice("Idle dock content","When idle",s.ClosedIdleContent,
                new[]{"Clock","Assistant"},new[]{"Clock and date","Ask Sento"},v=>{s.ClosedIdleContent=v;PreviewMedia();}),
            LineChoice("Closed media content","While music plays",s.ClosedMediaContent,
                new[]{"Title","Lyrics","Waveform","None"},new[]{"Song title","Live lyrics","Waveform","Idle content"},
                v=>{s.ClosedMediaContent=v;lyricsPrivacy.Visibility=ShowWhen(v=="Lyrics");PreviewMedia();}),
            lyricsPrivacy,
            LineChoice("Closed media icon","Music icon",s.ClosedMediaIcon,
                new[]{"Artwork","Waveform","None"},new[]{"Album artwork","Waveform","None"},v=>{s.ClosedMediaIcon=v;PreviewMedia();})));
    }




    private FrameworkElement DisplaySettings()
    {
        var s=app.Settings;
        var displays=Native.Displays;
        var monitors=new ComboBox();
        monitors.Items.Add(Localization.Text("Primary display (automatic)"));
        foreach(var display in displays)
        {
            var screen=display.Screen;
            monitors.Items.Add(screen.DeviceName+" · "+screen.Bounds.Width+" × "+screen.Bounds.Height);
        }
        var preferred=Native.SelectedDisplay(s);
        monitors.SelectedIndex=preferred==null && (s.Monitor.Length>0 || s.MonitorIdentity.Length>0)?-1:Array.IndexOf(displays,preferred)+1;
        UI.LocalizedName(monitors,"Island display");
        var selected=SettingRow(UI.Caption("Selected display",12),monitors,190);
        var followTime=PanelSlider("Monitor slide duration","Monitor slide duration",s.FollowMonitorDuration,180,700,v=>s.FollowMonitorDuration=v,"ms",10);
        followTime.Visibility=ShowWhen(s.FollowMonitorAnimation);
        var follow=PanelDisclosure("Monitor movement","Movement between monitors",PanelRows(
            LineToggle("Slide smoothly between monitors","Slide smoothly between monitors",s.FollowMonitorAnimation,v=>{s.FollowMonitorAnimation=v;followTime.Visibility=ShowWhen(v);}),followTime));
        var fallback=UI.Caption("Saved display unavailable · using the primary display",11,UI.Muted);
        void UpdateMode()
        {
            selected.Visibility=ShowWhen(s.DisplayMode=="Selected");
            follow.Visibility=ShowWhen(s.DisplayMode=="Follow");
            fallback.Visibility=ShowWhen(s.DisplayMode=="Selected" && (s.Monitor.Length>0 || s.MonitorIdentity.Length>0) && Native.SelectedDisplay(s)==null);
        }
        var mode=LineChoice("Display mode","Panel monitor",s.DisplayMode,new[]{"Primary","Selected","Follow"},new[]{"Primary monitor","Specific monitor","Follow the pointer"},v=>{s.DisplayMode=v;UpdateMode();});
        var modeBox=mode.Children.OfType<ComboBox>().Single();
        monitors.SelectionChanged+=(_,_)=>{
            Native.SelectMonitor(s,monitors.SelectedIndex>0?displays[monitors.SelectedIndex-1].Screen:null);
            if(s.Monitor.Length==0)modeBox.SelectedIndex=0;
            UpdateMode();Save();
        };
        UpdateMode();
        return PanelRows(mode,selected,fallback,follow);
    }
    private void General()
    {
        LanguageAndAccessibilitySettings();
        var s=app.Settings;
        UpdatesSection();DiagnosticsSection();
        var startup=new CheckBox{Content=Localization.Text("Start automatically when signing in to Windows"),IsChecked=s.AutoStart};
        UI.LocalizedName(startup,"Start automatically when signing in to Windows");        startup.Click+=(_,_)=>
        {
            try {StartupService.Set(startup.IsChecked==true);s.AutoStart=startup.IsChecked==true;Save();}
            catch(Exception ex) {startup.IsChecked=s.AutoStart;SetSaveFeedback(Localization.Format("Could not change startup: {0}",ex.Message),error:true);app.Store.Log(ex);}
        };
        page.Children.Add(Section("Behavior",UI.CaptionButton("Open setup guide",app.ShowWelcome),startup,SettingsNote("Launch SentoBar for this Windows user when you sign in. You can turn this off at any time.",11,UI.Muted),SettingsNote("SentoBar keeps running when you close Settings. Quit from the system tray.",12,UI.Muted)));
        page.Children.Add(Section("Local storage",SettingsNote("Preferences and timers stay on this device. No account required.",12,UI.Muted),UI.CaptionButton("Open settings folder",()=>ShortcutService.Open(new(){Target=app.Store.DirectoryPath})),UI.CaptionButton("Uninstall SentoBar…",()=>{try{Installer.OpenUninstaller();}catch(Exception ex){app.Notify("Uninstall SentoBar",ex.Message);}}),UI.Caption("Uninstall can remove downloaded speech models, caches, history and saved connections too.",11,UI.Muted),UI.CaptionButton("Quit SentoBar",app.Quit)));
        ProfileSyncSection();
        var resetCategory=new ComboBox{ItemsSource=PreferenceReset.Categories.Where(pair=>pair.Value.Length>0).Select(pair=>CategoryTitle(pair.Key)).ToArray(),SelectedIndex=0};UI.LocalizedName(resetCategory,"Preference reset category");
        page.Children.Add(Section("Reset preferences",UI.Text(PreferenceReset.Summary(null),11,UI.Muted),SettingsNote("Choose a category to restore its default settings.",11,UI.Muted),resetCategory,UI.CaptionButton("Reset this category",()=>ResetPreferences(CategoryId(resetCategory.SelectedItem?.ToString()??CategoryTitle("Appearance")))),UI.CaptionButton("Reset all preferences",()=>ResetPreferences(null)),UI.CaptionButton("Restore last preference backup",RestorePreferences)));
        page.Children.Add(Section("About SentoBar",UI.Text(Localization.Format("Version {0} · Windows · {1}",AppVersion.Display,RuntimePlatform.Rid),14),SettingsNote("Media controls depend on support from your media app. Battery appears on devices with a battery. Transparency controls opacity; glass uses a dark gradient and reflections.",12,UI.Muted),SettingsNote("Focus sessions run in SentoBar and do not change Windows Do Not Disturb.",12,UI.Muted)));
    }
}
