using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private FrameworkElement BackdropChoice(string key,string label,string currentValue,string[] options,Action<string> change)
        =>LineChoice(key,label,currentValue,options,options,change);

    private FrameworkElement GradientSettings()
    {
        var options=app.Settings.PanelBackdrop;
        var details=new StackPanel();
        var first=new StackPanel();
        var second=new StackPanel();
        AppearanceNeeds(first,"Panel gradient type","Choose a gradient type to edit its colors.");
        AppearanceNeeds(second,"Panel gradient type","Select a linear gradient or two lights to use a second color.");
        details.Children.Add(BackdropChoice("Panel gradient type","Gradient type",options.Gradient,PanelBackdropPreferences.Gradients,value=>
        {
            options.Gradient=value;
            ShowGradientFields();
        }));
        AddSlider(first,"Panel gradient intensity",options.Strength*100,0,100,value=>options.Strength=value/100,"%");
        ColorControl(first,"First gradient color",options.FirstColor,value=>options.FirstColor=value,new[]{"#345F9E","#6773B8","#40968E","#AD8930"});
        first.Children.Add(BackdropChoice("First gradient position","First gradient position",options.FirstPosition,PanelBackdropPreferences.Positions,value=>options.FirstPosition=value));
        ColorControl(second,"Second gradient color",options.SecondColor,value=>options.SecondColor=value,new[]{"#AD8930","#B45C85","#5665AA","#3D8F9F"});
        second.Children.Add(BackdropChoice("Second gradient position","Second gradient position",options.SecondPosition,PanelBackdropPreferences.Positions,value=>options.SecondPosition=value));
        details.Children.Add(first);details.Children.Add(second);
        void ShowGradientFields()
        {
            first.Visibility=options.Gradient=="No gradient"?Visibility.Collapsed:Visibility.Visible;
            second.Visibility=options.Gradient is "Linear gradient" or "Two soft lights"?Visibility.Visible:Visibility.Collapsed;
        }
        ShowGradientFields();
        return PanelDisclosure("Gradient","Gradient",details,()=>
            Localization.Text(options.Enabled?options.Gradient:"Off"));
    }

    private (Expander Section,Action<bool> SetBackgroundEnabled) BackgroundImageSettings()
    {
        var options=app.Settings.PanelBackdrop;
        var details=new StackPanel();
        var imageControls=new StackPanel();
        var pictureControls=new StackPanel();
        AppearanceNeeds(imageControls,"Panel background image","Choose a background image source first.");
        AppearanceNeeds(pictureControls,"Panel background image","Choose Custom picture to select an image file.");
        var pictureStatus=UI.Caption("",11,UI.Muted);
        Accessibility.Live(pictureStatus);
        Button? deletePicture=null;
        void EditPicture(Action change)
        {
            FlushPendingSettings();
            if(preferenceSaveError!=null)return;
            try
            {
                string directory=app.Store.DirectoryPath;
                var before=PanelBackdropRenderer.ReadStoredPicture(directory);
                change();
                RememberPictureChange(before);
                Save();
                UpdatePictureStatus();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
            {
                UI.SetStatusForeground(pictureStatus,true);
                Accessibility.Announce(pictureStatus,Localization.Text("Could not change the saved background picture."));
                app.Store.Log(ex);
            }
        }
        void UpdatePictureStatus()
        {
            bool exists=PanelBackdropRenderer.HasPicture(app.Store.DirectoryPath);
            if(deletePicture!=null)deletePicture.Visibility=ShowWhen(exists);
            UI.SetStatusForeground(pictureStatus);
            Accessibility.Announce(pictureStatus,Localization.Text(exists?"Background picture saved":"No background picture selected"));
        }
        pictureControls.Children.Add(UI.CaptionButton("Choose background picture…",()=>
        {
            var picker=new OpenFileDialog
            {
                Title=Localization.Text("Choose background picture…"),
                Filter=Localization.Text("Pictures (*.png, *.jpg, *.bmp)|*.png;*.jpg;*.jpeg;*.bmp"),
                CheckFileExists=true
            };
            if(picker.ShowDialog(this)==true)EditPicture(()=>PanelBackdropRenderer.ImportPicture(app.Store.DirectoryPath,picker.FileName));
        }));
        deletePicture=UI.CaptionButton("Delete saved background picture",()=>
        {
            if(MessageBox.Show(this,Localization.Text("Delete the picture saved by SentoBar? The original file stays on your device."),
                Localization.Text("Delete saved background picture"),MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
            EditPicture(()=>PanelBackdropRenderer.WriteStoredPicture(app.Store.DirectoryPath,null));
        });
        UpdatePictureStatus();
        var appearanceOptions=PanelRows(BackdropChoice("Panel background image","Image source",options.Image,PanelBackdropPreferences.Images,value=>
        {
            options.Image=value;
            ShowImageFields();
        }),pictureControls);
        AppearanceNeeds(appearanceOptions,"Custom panel background","Turn on the custom background to edit this setting.");
        AddSlider(imageControls,"Background image opacity",options.ImageOpacity*100,0,100,value=>options.ImageOpacity=value/100,"%");
        AddSlider(imageControls,"Background image blur",options.Blur,0,32,value=>options.Blur=value,"px",1);
        appearanceOptions.Children.Add(imageControls);
        var disabled=UI.Caption("Turn on the custom background to edit this setting.",11,UI.Muted);
        details.Children.Add(disabled);
        details.Children.Add(appearanceOptions);
        details.Children.Add(UI.Row(deletePicture));
        details.Children.Add(pictureStatus);
        void SetBackgroundEnabled(bool enabled)
        {
            appearanceOptions.IsEnabled=enabled;
            disabled.Visibility=ShowWhen(!enabled);
        }
        void ShowImageFields()
        {
            pictureControls.Visibility=options.Image=="Custom picture"?Visibility.Visible:Visibility.Collapsed;
            imageControls.Visibility=options.Image=="No image"?Visibility.Collapsed:Visibility.Visible;
        }
        ShowImageFields();
        var section=PanelDisclosure("Background picture","Background picture",details,()=>
            Localization.Text(!options.Enabled || options.Image=="No image"?"Off":options.Image));
        return(section,SetBackgroundEnabled);
    }
}
