using System;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private void NotificationSettings()
    {
        var s=app.Settings;
        NotificationPresentationSettings();
        var actions=new WrapPanel();
        actions.Children.Add(UI.CaptionButton("Send test notification",app.SendTestNotification));
        actions.Children.Add(UI.CaptionButton("Open notification center",app.OpenNotifications));
        var events=PanelDisclosure("Notifications","SentoBar events",PanelRows(
            LineToggle("Timer finished","Timer finished",s.NotifyTimer,v=>s.NotifyTimer=v),
            LineToggle("Focus finished","Focus finished",s.NotifyFocus,v=>s.NotifyFocus=v),
            LineToggle("Update available","Update available",s.NotifyUpdates,v=>s.NotifyUpdates=v),
            LineToggle("Important app failures","Important app failures",s.NotifyFailures,v=>s.NotifyFailures=v),
            actions));
        page.Children.Add(PanelCard("Notification sources","Notification sources",events,
            DownloadNotificationOptions(),ExternalNotificationSettings()));
        CompletionSoundSettings();
    }

    private Expander DownloadNotificationOptions()
    {
        var s=app.Settings;
        var source=new ComboBox{ItemsSource=new[]{"Windows Downloads","Custom folder"},SelectedIndex=s.DownloadsFolder.Length==0?0:1};
        UI.LocalizedName(source,"Download folder");
        var path=UI.Text(s.DownloadsFolder,11,UI.Muted);
        var custom=PanelRows(path);
        custom.Children.Add(UI.Row(UI.CaptionButton("Choose folder…",()=>ChooseFolder())));
        custom.Visibility=ShowWhen(s.DownloadsFolder.Length>0);
        var options=PanelRows(SettingRow(UI.Caption("Folder",12),source,190),custom,
            LineToggle("Downloads ready","Notify about new files",s.NotifyDownloads,v=>s.NotifyDownloads=v));
        options.Visibility=ShowWhen(s.DownloadsEnabled);

        bool ChooseFolder()
        {
            var dialog=new Microsoft.Win32.OpenFolderDialog{Title=Localization.Text("Monitor folder arrivals")};
            if(dialog.ShowDialog(this)!=true)return false;
            s.DownloadsFolder=dialog.FolderName;
            path.Text=dialog.FolderName;
            custom.Visibility=Visibility.Visible;
            Save();
            return true;
        }

        bool restoring=false;
        source.SelectionChanged+=(_,_)=>{
            if(restoring)return;
            if(source.SelectedIndex==1)
            {
                if(!ChooseFolder())
                {
                    restoring=true;
                    try{source.SelectedIndex=s.DownloadsFolder.Length==0?0:1;}finally{restoring=false;}
                }
            }
            else if(source.SelectedIndex==0)
            {
                s.DownloadsFolder="";
                path.Text="";
                custom.Visibility=Visibility.Collapsed;
                Save();
            }
        };
        var watch=LineToggle("Infer completed arrivals in a download folder","Watch folder",s.DownloadsEnabled,value=>{
            s.DownloadsEnabled=value;
            options.Visibility=ShowWhen(value);
        });
        var help=new Expander{Header=Localization.Text("Which files are included?"),
            Content=UI.Caption("New readable files in this folder are detected once their size is stable for two seconds. Existing files and subfolders are skipped.",12,UI.Muted)};
        return PanelDisclosure("Downloads","Downloads",PanelRows(watch,options,help),()=>
            !s.DownloadsEnabled?Localization.Text("Off"):Localization.Text(s.DownloadsFolder.Length==0?"Windows Downloads":"Custom folder"));
    }
}
