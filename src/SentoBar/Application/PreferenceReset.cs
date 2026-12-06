using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SentoBar;

internal static class PreferenceReset
{
    internal static readonly Dictionary<string,string[]> Categories=new()
    {
        ["Motion"]="InteractionMotion AnimationMs ReduceMotion LiveActivity Performance".Split(' '),
        ["Clipboard"]=Array.Empty<string>(),
        ["Weather"]="WeatherCity WeatherLatitude WeatherLongitude WeatherUnits".Split(' '),
        ["Translator"]=new[]{nameof(Settings.TranslationProvider),nameof(Settings.GoogleTranslationUseApi),nameof(Settings.YandexTranslationUseApi)},
        ["Visibility"]="HideFullscreen HideMaximized HideAppExceptions AlwaysTucked TuckEdge TuckHotkeyEnabled TuckHotkeyKey TuckHotkeyModifiers VisibilityHotkeyEnabled VisibilityHotkeyKey VisibilityHotkeyModifiers SmartActivities BrowserMediaPreviews".Split(' '),
        ["Notifications"]="ExternalNotifications ExternalNotificationPopup ExternalNotificationText ExternalNotificationQuietHours ExternalNotificationMuted CountdownSound CountdownSoundVolume CountdownSoundFile CountdownSoundDuringQuietHours NotificationSeconds NotificationAnimation QuietHours QuietStart QuietEnd NotificationsSnoozedUntil NotificationDelivery NotifyTimer NotifyFocus NotifyDownloads NotifyUpdates NotifyFailures DownloadsEnabled DownloadsFolder".Split(' '),
        ["Appearance"]="CoverAmbient ClosedAmbient ClosedLightColor ClosedLightFollowsMusic ClosedLightKeepsLastCover AmbientStrength AmbientSpread AmbientMotion AmbientScope AmbientWidgets AmbientColorSource AmbientCustomColor AmbientSecondaryColor AmbientPalette AmbientDirection AmbientHeight AmbientBalance AmbientSoftness AmbientAudioResponse AmbientSensitivity Preset Radius Background PanelBackdrop UseClosedBackgroundOpacity ClosedBackgroundOpacity Accent Opacity GlassStyle GlassStrength AlbumAccent ControlFill ControlBorder SelectionFill CategoryStyle BoldMediaTitle BoldHeadings RecentColors".Split(' '),
        ["WindowAppearance"]="WindowTheme WindowGlass WindowLargeCorners WindowEffects WindowCompact WindowHoverAccents SettingsMaterial".Split(' '),
        ["Layout"]="FollowMonitorAnimation FollowMonitorDuration DockUnlocked PanelAutoHeight Width Height Horizontal DockEdge DockVertical DockInset Top Monitor MonitorIdentity DisplayMode CompactLayout PanelWidth PanelMaxHeight PanelPadding PanelScale SectionGap HoverWidth HoverHeight".Split(' '),
        ["Shelf"]="DropReveal".Split(' '),
        ["Widgets"]="DetachablePreviews HoverFollowsWidgets Widgets Tools HoverViews".Split(' '),
        ["Timers"]="FocusMinutes BreakMinutes TimerDurationSeconds FocusDurationSeconds BreakDurationSeconds".Split(' '),
        ["Controls"]="PanelNavigationStyle HoverPeek TwoStageHover HoverDelayMs HoverDetailDelayMs SwipeDistance PanelSwipe WheelAction WheelWrapTabs MiddleAction VolumeStep HotkeyEnabled HotkeyKey HotkeyModifiers".Split(' '),
        ["ClosedDock"]="ClosedIdleContent ClosedMediaIcon ClosedMediaContent".Split(' '),
        ["Audio"]="CoverGestures MediaIntegrationEnabled WaveformSource WaveformSensitivity LyricsEnabled LyricsAnimation LyricsTextMode LyricsOffset ReactiveFeedback WaveformIdleMotion VolumeFeedback BrightnessFeedback".Split(' '),
        ["System"]="Clock24Hour ClockSeconds ShowDate MonitorNetwork MonitorStorage MonitorProcesses SystemDisplay".Split(' '),
        ["Launch"]="LaunchStyle".Split(' '),
        ["AI"]=Array.Empty<string>(),
        ["Application"]="AutoCheckUpdates AutoDownloadUpdates UiLanguage AccessibilityTextScale AccessibilityHighContrast".Split(' ')
    };
    internal static string Summary(string? category)
    {
        string Detail(string name)=>name switch
        {
            "Appearance"=>Localization.Text("dock shape, colors and text style")+", "+Localization.Text("ambient colors, light shape, audio response and closed-dock glow"),
            "Shelf"=>Localization.Text("Reveal shelf when dragging files"),
            "Motion"=>Localization.Text("animation, reduced motion and performance preferences"),
            "Weather"=>Localization.Text("weather city and temperature units"),
            "Translator"=>Localization.Text("Default translator and API modes"),
            "Visibility"=>Localization.Text("hide, tuck, automatic previews and visibility shortcuts"),
            "Notifications"=>Localization.Text("notification delivery, sounds, quiet hours and download alerts"),
            "WindowAppearance"=>Localization.Text("settings window theme, corners and effects"),
            "Layout"=>Localization.Text("island position, display and panel sizes"),
            "Widgets"=>Localization.Text("widget order and mini panel selection"),
            "Timers"=>Localization.Text("timer, focus and break duration"),
            "Controls"=>Localization.Text("tab style, hover timing, mouse gestures and shortcuts"),
            "ClosedDock"=>Localization.Text("idle and music content in the closed dock"),
            "Audio"=>Localization.Text("waveform, lyrics and audio feedback"),
            "System"=>Localization.Text("clock format and monitor readings"),
            "Launch"=>Localization.Text("launch appearance"),
            "Application"=>Localization.Text("update checks and automatic downloads, interface language, text size and contrast"),
            _=>Localization.Text("update checks, notification delivery and download monitoring")
        };
        string detail=category==null?string.Join("; ",Categories.Where(pair=>pair.Value.Length>0).Select(pair=>Localization.Text(pair.Key)+": "+Detail(pair.Key))):Detail(category);
        return Localization.Format("Reset {0} to defaults ({1} preferences): {2}. Startup, clipboard capture/history, shortcuts, Notes, Tasks, shelf, calendar and activity targets are kept. A preference backup is saved first.",Localization.Text(category??"all preferences"),Keys(category).Length,detail);
    }
    private static string[] Keys(string? category)=>category==null?Categories.Values.SelectMany(v=>v).Distinct().ToArray():Categories[category];
    internal static void Reset(Store store,Settings target,string? category)
    {
        var candidate=Clone(target);var defaults=FactoryDefaults.Create();
        var keys=Keys(category);
        if(keys.Length==0)return;
        foreach(string key in keys)Copy(defaults,candidate,key);
        candidate.Normalize();
        // Backup must succeed before either persisted or live preferences change.
        store.Save("preference-backup",target);
        Commit(store,target,candidate);
    }
    internal static void Restore(Store store,Settings target)
    {
        string file=Path.Combine(store.DirectoryPath,"preference-backup.json");
        using var json=JsonDocument.Parse(File.ReadAllText(file));
        if(json.RootElement.ValueKind!=JsonValueKind.Object || !json.RootElement.TryGetProperty(nameof(Settings.Width),out _))throw new InvalidDataException(Localization.Text("The preference backup is invalid."));
        foreach(string key in Keys(null))
        {
            if(PremiumPreferences.Keys.Contains(key) || key is "DisplayMode" or "MonitorIdentity" or "ClosedIdleContent" or "CountdownSoundDuringQuietHours" or "SettingsMaterial" or "HideAppExceptions" or "WheelWrapTabs" or "WindowTheme" or "WindowGlass" or "WindowLargeCorners" or "WindowEffects" or "WindowCompact" or "WindowHoverAccents" || Categories["Application"].Contains(key))continue;
            // Backups made before exact durations use their original minute values.
            if(((key is "TimerDurationSeconds" or "FocusDurationSeconds" or "BreakDurationSeconds" or "SystemDisplay") || Categories["Translator"].Contains(key)) && !json.RootElement.TryGetProperty(key,out _))continue;
            bool nullable=Nullable.GetUnderlyingType(typeof(Settings).GetProperty(key)!.PropertyType)!=null;
            if(!json.RootElement.TryGetProperty(key,out var value) || value.ValueKind==JsonValueKind.Null && !nullable)
                throw new InvalidDataException(Localization.Text("The preference backup is incomplete: ")+key);
        }
        var restored=json.RootElement.Deserialize<Settings>()??throw new InvalidDataException(Localization.Text("The preference backup is empty."));
        var candidate=Clone(target);
        foreach(string key in Keys(null))
            if((!Settings.WindowPreferenceKeys.Contains(key) && !Categories["Translator"].Contains(key)) || json.RootElement.TryGetProperty(key,out _))
                Copy(restored,candidate,key);
        candidate.Normalize();Commit(store,target,candidate);
    }
    private static Settings Clone(Settings value)=>JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(value))!;
    private static void Copy(Settings source,Settings target,string key){var property=typeof(Settings).GetProperty(key)!;property.SetValue(target,property.GetValue(source));}
    private static void Commit(Store store,Settings target,Settings candidate)
    {
        store.Save("settings",candidate);
        foreach(var property in typeof(Settings).GetProperties().Where(p=>p.CanWrite))property.SetValue(target,property.GetValue(candidate));
    }
}

internal static class HotkeyPolicy
{
    internal static string Conflict(Settings s,string action)
    {
        var shortcuts=new[]{("Panel",s.HotkeyEnabled,s.HotkeyModifiers,s.HotkeyKey),("Visibility",s.VisibilityHotkeyEnabled,s.VisibilityHotkeyModifiers,s.VisibilityHotkeyKey),("Tuck",s.TuckHotkeyEnabled,s.TuckHotkeyModifiers,s.TuckHotkeyKey)};
        var own=shortcuts.First(v=>v.Item1==action);
        var other=shortcuts.FirstOrDefault(v=>v.Item1!=action && own.Item2 && v.Item2 && v.Item3==own.Item3 && v.Item4==own.Item4);
        return other.Item1==null?"":Localization.Format("{0} shortcut conflicts with {1}. Choose a different key or modifiers.",Localization.Text(action),Localization.Text(other.Item1));
    }
}
