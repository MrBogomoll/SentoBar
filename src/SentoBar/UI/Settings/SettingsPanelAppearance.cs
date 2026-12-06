using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private sealed record AppearanceGate(string Control,string Message);
    private static readonly DependencyProperty AppearanceGateProperty=DependencyProperty.RegisterAttached(
        "AppearanceGate",typeof(AppearanceGate),typeof(SettingsWindow));

    private static void AppearanceNeeds(FrameworkElement element,string control,string message)
        =>element.SetValue(AppearanceGateProperty,new AppearanceGate(control,message));

    private (string Control,string Message)? AppearanceRequirement(string id)
    {
        var target=SettingTree(page).OfType<Control>().FirstOrDefault(control=>UI.Identity(control)==id);
        AppearanceGate? gate=null;
        // An outer switch can also hide the inner prerequisite. Go straight to the
        // first setting the user can operate, without changing any preference.
        for(DependencyObject? node=target;node!=null;node=LogicalTreeHelper.GetParent(node))
            if(node is FrameworkElement element && (element.Visibility!=Visibility.Visible || !element.IsEnabled) &&
                element.GetValue(AppearanceGateProperty) is AppearanceGate condition)gate=condition;
        return gate==null?null:(gate.Control,gate.Message);
    }

    private void RevealAppearanceLighting()
    {
        if(current!="Appearance")return;
        var lighting=SettingTree(page).OfType<Expander>().FirstOrDefault(row=>row.Tag as string=="Music lighting");
        if(lighting==null)return;
        lighting.IsExpanded=true;
        lighting.ApplyTemplate();
        lighting.UpdateLayout();
        if(lighting.Template?.FindName("HeaderSite",lighting) is FrameworkElement header)header.BringIntoView();
        else lighting.BringIntoView(new Rect(0,0,Math.Max(1,lighting.ActualWidth),36));
    }

    private void PanelAppearanceSettings()
    {
        var s=app.Settings;
        var backdrop=s.PanelBackdrop;
        var shape=LineChoice("Shape","Shape",s.UsesTopNotch?"Mac":"iPhone",
            new[]{"Mac","iPhone"},new[]{"Notch","Pill"},value=>
            {
                s.Preset=value;
                if(value=="Mac"){s.DockEdge="Top";s.Top=0;}
                else s.Top=Math.Max(8,s.Top);
            });
        var colors=new StackPanel();
        ColorControl(colors,"Island color",s.Background,value=>s.Background=value,
            new[]{"#000000","#101114","#182028","#25221E"},"Background color");

        // The original glass material changes opacity for the whole window. A custom
        // backdrop has its own alpha and keeps text opaque. Preserve both saved values.
        var glassOpacity=PanelSlider("Opacity","Dock opacity",s.Opacity*100,65,100,value=>s.Opacity=value/100,"%");
        var backdropOpacity=PanelSlider("Panel background opacity","Background opacity",backdrop.Opacity*100,0,100,value=>backdrop.Opacity=value/100,"%");

        page.Children.Add(PanelCard("Color & material","Panel appearance",shape,colors,glassOpacity,backdropOpacity));

        var gradient=GradientSettings();
        var (image,setImageEnabled)=BackgroundImageSettings();
        const string customRequired="Turn on the custom background to edit this setting.";
        AppearanceNeeds(gradient,"Custom panel background",customRequired);
        AppearanceNeeds(backdropOpacity,"Custom panel background",customRequired);
        AppearanceNeeds(glassOpacity,"Custom panel background","Turn off the custom background to change whole-panel opacity.");
        void RefreshBackground(bool enabled)
        {
            glassOpacity.Visibility=enabled?Visibility.Collapsed:Visibility.Visible;
            backdropOpacity.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            gradient.IsEnabled=enabled;
            setImageEnabled(enabled);
        }
        RefreshBackground(backdrop.Enabled);
        var custom=LineToggle("Custom panel background","Custom panel background",backdrop.Enabled,enabled=>
        {
            backdrop.Enabled=enabled;
            RefreshBackground(enabled);
        });
        page.Children.Add(PanelCard("Surface","Background and lighting",custom,gradient,image,
            MusicLightingSettings(),PanelFinishSettings()));
    }

    private FrameworkElement PanelFinishSettings()
    {
        var s=app.Settings;
        var body=new StackPanel();
        var closedOpacity=new StackPanel{Visibility=s.UseClosedBackgroundOpacity?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(closedOpacity,"Separate opacity for closed dock","Turn on separate opacity for the closed dock.");
        body.Children.Add(LineToggle("Separate opacity for closed dock","Separate opacity for closed dock",s.UseClosedBackgroundOpacity,enabled=>
        {
            s.UseClosedBackgroundOpacity=enabled;
            closedOpacity.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        }));
        AddSlider(closedOpacity,"Closed dock background opacity",s.ClosedBackgroundOpacity*100,0,100,value=>s.ClosedBackgroundOpacity=value/100,"%");
        body.Children.Add(closedOpacity);
        var reflection=new StackPanel{Visibility=s.GlassStyle?Visibility.Visible:Visibility.Collapsed};
        AppearanceNeeds(reflection,"Dock reflections","Turn on reflections to change their strength.");
        body.Children.Add(LineToggle("Dock reflections","Dock reflections",s.GlassStyle,enabled=>
        {
            s.GlassStyle=enabled;
            reflection.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
        }));
        AddSlider(reflection,"Reflection strength",s.GlassStrength*100,0,100,value=>s.GlassStrength=value/100,"%");
        body.Children.Add(reflection);
        ColorControl(body,"Accent color",s.Accent,value=>s.Accent=value,new[]{"#FFFFFF","#E3D2AF","#A8C6F2","#B7D6BC"});
        AddControlColors(body);
        body.Children.Add(LineToggle("Bold media titles","Bold media titles",s.BoldMediaTitle,value=>s.BoldMediaTitle=value));
        body.Children.Add(LineToggle("Bold panel and tool headings","Bold panel and tool headings",s.BoldHeadings,value=>s.BoldHeadings=value));
        return PanelDisclosure("Controls & outlines","Glass, controls and text",body);
    }
}
