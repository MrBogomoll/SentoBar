using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace SentoBar;

internal static class ProfileSyncSettings
{
    // These values never contain local paths, screen/adapter IDs, account IDs or consent choices.
    private static readonly string[] Keys=(
        "Preset Radius Background Accent Opacity PanelBackdrop UseClosedBackgroundOpacity ClosedBackgroundOpacity "+
        "WindowTheme WindowLargeCorners WindowEffects WindowHoverAccents GlassStyle GlassStrength "+
        "ControlFill ControlBorder SelectionFill CoverAmbient ClosedAmbient ClosedLightColor "+
        "ClosedLightFollowsMusic ClosedLightKeepsLastCover AmbientStrength AmbientSpread AmbientMotion "+
        "AmbientScope AmbientWidgets AmbientColorSource AmbientCustomColor AmbientSecondaryColor AmbientPalette "+
        "AmbientDirection AmbientHeight AmbientBalance AmbientSoftness AmbientAudioResponse AmbientSensitivity "+
        "InteractionMotion AlbumAccent PanelScale SectionGap HoverDelayMs HoverDetailDelayMs PanelPadding "+
        "HoverFollowsWidgets HoverPeek TwoStageHover Widgets HoverViews PanelNavigationStyle PanelSwipe WheelWrapTabs "+
        "AnimationMs ReduceMotion LiveActivity ClosedMediaIcon ClosedMediaContent ClosedIdleContent "+
        "Performance Clock24Hour ClockSeconds ShowDate BoldMediaTitle BoldHeadings TranslationProvider").Split(' ');
    private static readonly PropertyInfo[] Properties=Array.ConvertAll(Keys,key=>typeof(Settings).GetProperty(key)!);

    internal static string Capture(Settings settings)
    {
        var data=new Dictionary<string,object?>();
        foreach(var property in Properties)
        {
            object? value=property.Name==nameof(Settings.PanelBackdrop)
                ?settings.PanelBackdrop with{Image="No image",ImageOpacity=.5,Blur=12}
                :property.GetValue(settings);
            data.Add(property.Name,value);
        }
        return JsonSerializer.Serialize(data);
    }

    internal static void Apply(Store store,Settings settings,string content)
    {
        using var source=JsonDocument.Parse(content);
        if(source.RootElement.ValueKind!=JsonValueKind.Object ||
            !source.RootElement.TryGetProperty(nameof(Settings.PanelNavigationStyle),out _))
            throw new InvalidDataException();
        var candidate=JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
        foreach(var property in Properties)
            if(source.RootElement.TryGetProperty(property.Name,out var value))
                property.SetValue(candidate,value.Deserialize(property.PropertyType));
        var localBackdrop=settings.PanelBackdrop;
        candidate.PanelBackdrop=(candidate.PanelBackdrop??new()) with
        {
            Image=localBackdrop.Image,ImageOpacity=localBackdrop.ImageOpacity,Blur=localBackdrop.Blur
        };
        candidate.Normalize();
        store.Save("settings",candidate);
        foreach(var property in Properties)
            property.SetValue(settings,property.GetValue(candidate));
    }
}
