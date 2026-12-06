using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace SentoBar;
public sealed partial class SettingsWindow
{
    private TextBlock? featureUsageSummary;
    private void RefreshFeatureUsage(){if(featureUsageSummary!=null)featureUsageSummary.Text=Localization.Format("{0} widgets enabled · choose only what you use",app.Settings.Widgets.Count(w=>w.Enabled));}
    private void FeatureResourceSettings()
    {
        var s=app.Settings;var body=new StackPanel();
        var summary=UI.Text(Localization.Format("{0} widgets enabled · choose only what you use",s.Widgets.Count(w=>w.Enabled)),14);featureUsageSummary=summary;body.Children.Add(summary);
        var essentials=new StackPanel();
        essentials.Children.Add(SettingsNote("Essentials shows music, clock, timer and focus. Other widgets stay off until you enable them. Animation quality stays the same.",12,UI.Muted));
        var apply=UI.CaptionButton("Use essentials",()=>
        {
            string[] keep={"media","clock","timer","focus"};
            foreach(var widget in s.Widgets)widget.Enabled=keep.Contains(widget.Id);
            foreach(var view in s.HoverViews)view.Enabled=keep.Contains(view.Id);
            s.HoverFollowsWidgets=true;Save();Navigate("Widgets");SetSaveFeedback("Essentials selected · music, clock, timer and focus. Saved content and running sessions are preserved.");
        });
        apply.HorizontalAlignment=HorizontalAlignment.Left;
        apply.Margin=new(0,6,0,0);
        essentials.Children.Add(apply);
        body.Children.Add(PanelDisclosure("Essential widgets","Essential widgets",essentials));
        page.Children.Add(PanelCard("Feature usage","Feature usage",body));
    }
}
