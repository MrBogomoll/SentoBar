using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SentoBar;

internal static class CustomizationProfile
{
    internal const int MaximumDocumentLength=8*1024*1024;
    private const int MaximumPreferencesLength=262144;
    internal static readonly string[] CustomizationKeys={"HoverFollowsWidgets","FollowMonitorAnimation","FollowMonitorDuration","DockUnlocked","PanelAutoHeight","BrowserMediaPreviews","WaveformSource","WaveformSensitivity","LyricsAnimation","LyricsTextMode","LyricsOffset","HideFullscreen","HideMaximized","AlwaysTucked","TuckEdge","Preset","Width","Height","Radius","Top","Horizontal","DockEdge","DockVertical","DockInset","Monitor","DisplayMode","Background","PanelBackdrop","UseClosedBackgroundOpacity","ClosedBackgroundOpacity","Accent","Opacity","WindowTheme","WindowGlass","WindowLargeCorners","WindowEffects","WindowCompact","WindowHoverAccents","SettingsMaterial","GlassStyle","GlassStrength","CoverAmbient","ClosedAmbient","ClosedLightColor","ClosedLightFollowsMusic","ClosedLightKeepsLastCover","AmbientStrength","AmbientSpread","AmbientMotion","AmbientScope","AmbientWidgets","AmbientColorSource","AmbientCustomColor","AmbientSecondaryColor","AmbientPalette","AmbientDirection","AmbientHeight","AmbientBalance","AmbientSoftness","AmbientAudioResponse","AmbientSensitivity","InteractionMotion","AlbumAccent","PanelWidth","PanelMaxHeight","PanelPadding","PanelScale","SectionGap","HoverWidth","HoverHeight","HoverDelayMs","HoverDetailDelayMs","SwipeDistance","HoverViews","Widgets","CompactLayout","HoverPeek","TwoStageHover","AnimationMs","ReduceMotion","LiveActivity","ClosedMediaIcon","ClosedMediaContent","ClosedIdleContent","Performance","WheelAction","MiddleAction","VolumeStep","Clock24Hour","ClockSeconds","ShowDate","MonitorNetwork","MonitorStorage","MonitorProcesses","CategoryStyle","PanelNavigationStyle","LaunchStyle","BoldMediaTitle","BoldHeadings","WaveformIdleMotion","VolumeFeedback","BrightnessFeedback"};
    internal static string Export(Settings settings,string? directory=null)
    {
        var values=CustomizationKeys.Concat(new[]{"DropReveal","DetachablePreviews","CoverGestures","ControlFill","ControlBorder","SelectionFill","PanelSwipe","Tools"}).ToDictionary(key=>key,key=>typeof(Settings).GetProperty(key)!.GetValue(settings));
        var settingsPicture=directory!=null && settings.PanelBackdrop.Image=="Custom picture"
            ?PanelBackdropRenderer.ReadStoredPicture(directory):null;
        var jsonOptions=new JsonSerializerOptions{WriteIndented=true};
        return settingsPicture==null?JsonSerializer.Serialize(new{format="luma.layout.v1",values},jsonOptions):
            JsonSerializer.Serialize(new{format="luma.layout.v1",values,backgroundPicture=settingsPicture},jsonOptions);
    }
    internal static void Import(string source,Settings target)=>Import(source,target,null,out _);

    internal static bool Import(string source,Settings target,string? directory,out byte[]? previousPicture)
    {
        previousPicture=null;
        if(source.Length>MaximumDocumentLength)throw new InvalidDataException(Localization.Text("Layout file is too large."));
        using var document=JsonDocument.Parse(source);
        var root=document.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("format",out var format) || format.GetString()!="luma.layout.v1" || !root.TryGetProperty("values",out var values) || values.ValueKind!=JsonValueKind.Object)throw new InvalidDataException(Localization.Text("Choose a SentoBar layout file."));
        var allKeys=CustomizationKeys.Concat(new[]{"DropReveal","DetachablePreviews","CoverGestures","ControlFill","ControlBorder","SelectionFill","PanelSwipe","Tools"}).ToArray();
        var keys=allKeys.Where(key=>values.TryGetProperty(key,out _)).ToArray();if(keys.Length==0)throw new InvalidDataException(Localization.Text("The layout has no customization values."));
        var preferences=values.GetRawText();
        if(preferences.Length>MaximumPreferencesLength)throw new InvalidDataException(Localization.Text("Layout file is too large."));
        var incoming=JsonSerializer.Deserialize<Settings>(preferences)??throw new InvalidDataException(Localization.Text("Layout is empty."));
        var candidate=JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(target))!;
        foreach(string key in keys){var property=typeof(Settings).GetProperty(key)!;property.SetValue(candidate,property.GetValue(incoming));}
        if(values.TryGetProperty("Monitor",out _) && !values.TryGetProperty("DisplayMode",out _))candidate.DisplayMode=string.IsNullOrEmpty(incoming.Monitor)?"Primary":"Selected";
        if(values.TryGetProperty("Monitor",out _))candidate.MonitorIdentity="";
        candidate.Normalize();
        bool hasPicture=root.TryGetProperty("backgroundPicture",out var encoded);
        if(hasPicture)
        {
            if(directory==null || candidate.PanelBackdrop.Image!="Custom picture" || encoded.ValueKind!=JsonValueKind.String ||
               !encoded.TryGetBytesFromBase64(out var picture) || picture.Length>PanelBackdropRenderer.MaximumStoredPictureBytes)
                throw new InvalidDataException(Localization.Text("The layout background picture is invalid."));
            previousPicture=PanelBackdropRenderer.ReadStoredPicture(directory);
            using var input=new MemoryStream(picture,writable:false);
            PanelBackdropRenderer.ImportPicture(directory,input);
        }
        target.MonitorIdentity=candidate.MonitorIdentity;
        foreach(string key in allKeys){var property=typeof(Settings).GetProperty(key)!;property.SetValue(target,property.GetValue(candidate));}
        return hasPicture;
    }
}
