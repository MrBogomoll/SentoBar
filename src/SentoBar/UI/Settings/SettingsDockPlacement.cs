using System.Windows;
using System.Windows.Controls;
namespace SentoBar;
public sealed partial class SettingsWindow
{
    private FrameworkElement DockPlacementSettings()
    {
        var s=app.Settings;
        var horizontal=PanelSlider("Horizontal position","Position along edge",s.Horizontal,0,100,v=>s.Horizontal=v,"%",currentValue:()=>s.Horizontal);
        var vertical=PanelSlider("Vertical alignment","Position along edge",s.DockVertical,0,100,v=>s.DockVertical=v,"%",currentValue:()=>s.DockVertical);
        var inset=PanelSlider("Side / bottom inset","Edge inset",s.DockInset,0,200,v=>s.DockInset=v,"px",currentValue:()=>s.DockInset);
        var floating=PanelSlider("Floating top offset","Top offset",s.Top,0,3000,v=>s.Top=v,"px",currentValue:()=>s.Top);
        void UpdateEdge()
        {
            bool side=s.DockEdge is "Left" or "Right";
            horizontal.Visibility=ShowWhen(!side);vertical.Visibility=ShowWhen(side);
            inset.Visibility=ShowWhen(side || s.DockEdge=="Bottom");
            floating.Visibility=ShowWhen(s.DockEdge=="Floating" || s.DockEdge=="Top" && s.Preset!="Mac");
        }
        string[] edges={"Top","Bottom","Left","Right","Floating"};
        var edge=LineChoice("Dock side","Screen edge",s.DockEdge,edges,edges,v=>{s.DockEdge=v;UpdateEdge();});
        UpdateEdge();
        return PanelRows(edge,PanelDisclosure("Dock placement","Alignment and offsets",PanelRows(horizontal,vertical,inset,floating)),DockEditingSettings());
    }
}
