using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace SentoBar;
public sealed partial class SettingsWindow
{
    private readonly Button undoSettings=UI.CaptionButton("Undo",()=>{});
    private readonly Dictionary<string,JsonElement> undoValues=new();
    private bool pendingPictureChange,hasUndoPicture;
    private byte[]? pendingPreviousPicture,undoPicture;
    private void RememberPictureChange(byte[]? previous)
    {
        if(!pendingPictureChange)pendingPreviousPicture=previous;
        pendingPictureChange=true;
        app.PanelBackground.InvalidatePicture();
    }
    private static readonly HashSet<string> UndoKeys=new(("Preset Width Height Radius Top Horizontal DockEdge DockVertical DockInset Monitor MonitorIdentity DisplayMode Background PanelBackdrop UseClosedBackgroundOpacity ClosedBackgroundOpacity Accent Opacity WindowTheme WindowLargeCorners WindowEffects WindowHoverAccents GlassStyle GlassStrength CoverAmbient ClosedAmbient ClosedLightColor ClosedLightFollowsMusic ClosedLightKeepsLastCover AmbientStrength AmbientSpread AmbientMotion AmbientScope AmbientWidgets AmbientColorSource AmbientCustomColor AmbientSecondaryColor AmbientPalette AmbientDirection AmbientHeight AmbientBalance AmbientSoftness AmbientAudioResponse AmbientSensitivity AlbumAccent ControlFill ControlBorder SelectionFill PanelWidth PanelMaxHeight PanelAutoHeight PanelPadding PanelScale SectionGap HoverWidth HoverHeight AnimationMs ReduceMotion LiveActivity ClosedMediaIcon ClosedMediaContent ClosedIdleContent Performance CategoryStyle PanelNavigationStyle LaunchStyle BoldMediaTitle BoldHeadings Widgets Tools HoverViews HoverFollowsWidgets TranslationProvider").Split(' '));
    private void CaptureSettingsUndo(JsonElement before)
    {
        var after=JsonSerializer.SerializeToElement(app.Settings);var changes=new Dictionary<string,JsonElement>();
        foreach(string key in UndoKeys)
            if(before.TryGetProperty(key,out var old) && after.TryGetProperty(key,out var next) && old.GetRawText()!=next.GetRawText())changes[key]=old.Clone();
        // Window placement and other unrelated saves must not erase the last visual Undo.
        if(changes.Count==0 && !pendingPictureChange)return;
        hasUndoPicture=pendingPictureChange;
        undoPicture=pendingPreviousPicture;
        pendingPictureChange=false;
        pendingPreviousPicture=null;
        undoValues.Clear();foreach(var item in changes)undoValues[item.Key]=item.Value;
        undoSettings.Visibility=Visibility.Visible;undoSettings.ToolTip=Localization.Text("Undo the last saved appearance, layout or widget change. Saved content, connections and background permissions are preserved.");
    }
    private void UndoSettings()
    {
        if(saveTimer.IsEnabled || preferenceSaveError!=null)CommitSettings();
        if(preferenceSaveError!=null || undoValues.Count==0 && !hasUndoPicture)return;
        try
        {
            applyingSettings=true;
            if(hasUndoPicture)
            {
                PanelBackdropRenderer.WriteStoredPicture(app.Store.DirectoryPath,undoPicture);
                app.PanelBackground.InvalidatePicture();
            }
            foreach(var item in undoValues)
            {
                var property=typeof(Settings).GetProperty(item.Key);
                if(property?.CanWrite==true)property.SetValue(app.Settings,JsonSerializer.Deserialize(item.Value.GetRawText(),property.PropertyType));
            }
            app.ChangeSettings();
            if(!app.SettingsSaveSucceeded){preferenceSaveError="Undo is active for this session but could not be saved. Choose Retry save.";SetSaveFeedback(preferenceSaveError,true);return;}
            preferenceSaveError=null;
            savedSettings=JsonSerializer.SerializeToElement(app.Settings);undoValues.Clear();hasUndoPicture=false;undoPicture=null;undoSettings.Visibility=Visibility.Collapsed;
            if(current!="AI")Navigate(current);SetSaveFeedback("Undone · your previous appearance, layout or widget choices are saved.");
        }
        catch(Exception ex){app.Store.Log(ex);SetSaveFeedback("Could not undo this change. Try again.",error:true);}
        finally{applyingSettings=false;}
    }
}
