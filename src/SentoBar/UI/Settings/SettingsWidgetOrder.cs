using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private FrameworkElement WidgetOrder(bool mini)
    {
        var list=new StackPanel();
        string format=mini?"SentoBar.Order.hover":"SentoBar.Order.widgets";
        List<WidgetSetting> Items()=>mini?app.Settings.HoverViews:app.Settings.Widgets;

        void MoveBefore(string id,int insertion,bool restoreFocus)
        {
            var items=Items(); // Saving settings can replace this collection while the page is open.
            int from=items.FindIndex(w=>w.Id==id);
            if(from<0)return;
            int to=Math.Clamp(insertion-(from<insertion?1:0),0,items.Count-1);
            if(from==to)return;
            var moving=items[from];
            items.RemoveAt(from);
            items.Insert(to,moving);
            Save();
            Build(restoreFocus?id:null);
        }

        void Build(string? focus=null)
        {
            list.Children.Clear();
            foreach(var item in Items())
            {
                string id=item.Id;
                string name=Settings.Names.GetValueOrDefault(id)??id;
                string label=Localization.Text(id=="media"?"Music":name);
                var row=new DockPanel{LastChildFill=true,MinHeight=34};
                var grip=UI.Button(Localization.Format("Drag to reorder {0}",Localization.Text(name)),()=>{});
                grip.Content="⠿";
                grip.FontSize=18;
                grip.Width=28;
                grip.Padding=new(0);
                grip.BorderThickness=new(0);
                grip.Background=Brushes.Transparent;
                grip.SetResourceReference(Control.ForegroundProperty,"SettingsQuiet");
                grip.Cursor=Cursors.SizeNS;
                grip.Margin=new(0,0,6,0);
                AutomationProperties.SetHelpText(grip,Localization.Text("Drag to reorder · Alt+↑ / Alt+↓ with keyboard"));
                DockPanel.SetDock(grip,Dock.Left);
                row.Children.Add(grip);

                var enabled=new CheckBox{
                    IsChecked=item.Enabled && (!mini || HoverPagePolicy.AvailableWhenIndependent(app.Settings,id)),
                    Style=(Style)FindResource("SettingsSwitch"),VerticalAlignment=VerticalAlignment.Center,Margin=new(8,0,0,0)
                };
                UI.LocalizedName(enabled,"Enable "+name);
                AutomationProperties.SetName(enabled,Localization.Format("Enable {0}",Localization.Text(name)));
                enabled.Click+=(_,_)=>{
                    var current=Items().FirstOrDefault(w=>w.Id==id);
                    if(current==null)return;
                    current.Enabled=enabled.IsChecked==true;
                    if(mini && current.Enabled && app.Settings.Tools.FirstOrDefault(t=>t.Id==id) is {} tool)tool.Enabled=true;
                    Save();
                    RefreshFeatureUsage();
                };
                DockPanel.SetDock(enabled,Dock.Right);
                row.Children.Add(enabled);

                if(WidgetDestination(id) is {} destination)
                {
                    var link=UI.Button(Localization.Format("Settings for {0}",label),()=>OpenWidgetPreferences(destination));
                    link.Content=UI.Text(label,14);
                    link.HorizontalContentAlignment=HorizontalAlignment.Left;
                    link.Background=Brushes.Transparent;
                    link.BorderThickness=new(0);
                    link.Padding=new(4,1,4,1);
                    link.Cursor=Cursors.Hand;
                    row.Children.Add(link);
                }
                else
                {
                    var caption=UI.Text(label,14);
                    caption.Margin=new(4,0,0,0);
                    row.Children.Add(caption);
                }

                var card=new Border{Child=row,Padding=new(2,0,4,0),BorderBrush=Brushes.Transparent,BorderThickness=new(0,1,0,1),Background=Brushes.Transparent,AllowDrop=true};
                list.Children.Add(card);
                Point? start=null;
                grip.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(grip);
                grip.PreviewMouseLeftButtonUp+=(_,_)=>start=null;
                grip.LostMouseCapture+=(_,_)=>start=null;
                grip.PreviewMouseMove+=(_,e)=>{
                    if(start is not Point origin || e.LeftButton!=MouseButtonState.Pressed ||
                        Math.Abs(e.GetPosition(grip).Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    start=null;
                    row.Opacity=.55;
                    try{DragDrop.DoDragDrop(grip,new DataObject(format,id),DragDropEffects.Move);}
                    finally{row.Opacity=1;}
                };
                grip.PreviewKeyDown+=(_,e)=>{
                    var key=e.Key==Key.System?e.SystemKey:e.Key;
                    if(Keyboard.Modifiers!=ModifierKeys.Alt || key is not (Key.Up or Key.Down))return;
                    int from=Items().FindIndex(w=>w.Id==id);
                    if(from>=0)MoveBefore(id,from+(key==Key.Up?-1:2),true);
                    e.Handled=true;
                };
                card.DragOver+=(_,e)=>{
                    bool valid=e.Data.GetDataPresent(format,false);
                    e.Effects=valid?DragDropEffects.Move:DragDropEffects.None;
                    e.Handled=true;
                    if(!valid)return;
                    card.SetResourceReference(Border.BorderBrushProperty,"SettingsPrimaryBorder");
                    card.BorderThickness=e.GetPosition(card).Y<card.ActualHeight/2?new(0,2,0,0):new(0,0,0,2);
                    double edge=e.GetPosition(settingsScroll).Y;
                    if(edge<40)settingsScroll.LineUp();else if(edge>settingsScroll.ActualHeight-40)settingsScroll.LineDown();
                };
                card.DragLeave+=(_,_)=>card.BorderBrush=Brushes.Transparent;
                card.Drop+=(_,e)=>{
                    card.BorderBrush=Brushes.Transparent;
                    if(!e.Data.GetDataPresent(format,false) || e.Data.GetData(format,false) is not string dragged)return;
                    int index=Items().FindIndex(w=>w.Id==id);
                    if(index>=0)MoveBefore(dragged,index+(e.GetPosition(card).Y>card.ActualHeight/2?1:0),false);
                    e.Handled=true;
                };
                if(focus==id)grip.Focus();
            }
        }
        Build();
        return list;
    }
}
