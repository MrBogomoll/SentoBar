using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

public sealed partial class SettingsWindow
{
    private bool profileSyncBusy;

    private void ProfileSyncSection()
    {
        var state=app.Store.Load<ProfileSyncState>("profile-sync");
        state.Folder??="";
        state.Marks??=new();
        var path=UI.Caption(state.Folder.Length>0?state.Folder:Localization.Text("Choose a mirrored Google Drive folder"),12,UI.Muted);
        path.Margin=new(0,8,0,4);
        var scope=new ComboBox
        {
            ItemsSource=new[]{Localization.Text("Panel appearance and widgets"),Localization.Text("Notes and tasks")},
            SelectedIndex=0,
            Margin=new(0,8,0,4),
            HorizontalAlignment=HorizontalAlignment.Left,
            MinWidth=220
        };
        UI.LocalizedName(scope,"Data to sync");
        var result=UI.Text("",12,UI.Muted);
        result.Margin=new(0,8,0,0);
        Accessibility.Live(result);

        Button sync=null!,select=null!;
        sync=UI.CaptionButton("Sync now",async()=>await Synchronize());
        sync.IsEnabled=state.Folder.Length>0;
        select=UI.CaptionButton("Choose sync folder…",()=>
        {
            if(profileSyncBusy)return;
            var picker=new Microsoft.Win32.OpenFolderDialog{Title=Localization.Text("Choose a mirrored Google Drive folder")};
            if(picker.ShowDialog(this)!=true)return;
            try
            {
                string selected=Path.TrimEndingDirectorySeparator(Path.GetFullPath(picker.FolderName));
                string ownProfile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(app.Store.DirectoryPath));
                if(string.Equals(selected,ownProfile,StringComparison.OrdinalIgnoreCase) ||
                    selected.StartsWith(ownProfile+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Localization.Text("Choose a sync folder outside the SentoBar profile."));
                if(!string.Equals(state.Folder,selected,StringComparison.OrdinalIgnoreCase))
                {
                    var updated=new ProfileSyncState{Folder=selected};
                    app.Store.Save("profile-sync",updated);
                    state=updated;
                }
                path.Text=state.Folder;
                sync.IsEnabled=true;
                Accessibility.Announce(result,Localization.Text("Folder selected. Choose what to sync, then press Sync now."));
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Accessibility.Announce(result,ex is InvalidDataException?ex.Message:Localization.Text("The sync folder could not be saved."));
            }
        });
        page.Children.Add(Section("Sync with Google Drive",
            UI.Caption("Choose the same mirrored Drive folder on each PC. Sync runs when you press the button.",12),
            SettingsNote("Drive sync stores the selected data in files readable by people who have access to that folder. Clipboard, accounts and chats stay on this PC.",11,UI.Muted),
            path,scope,UI.Row(select,sync),result));

        async Task Synchronize()
        {
            if(profileSyncBusy || state.Folder.Length==0)return;
            profileSyncBusy=true;
            select.IsEnabled=sync.IsEnabled=scope.IsEnabled=false;
            Accessibility.Announce(result,Localization.Text("Checking the sync folder…"));
            string group=scope.SelectedIndex==0?"appearance":"notes";
            string Capture()=>group=="appearance"?ProfileSyncSettings.Capture(app.Settings):app.Productivity.CaptureForSync();
            try
            {
                FlushPendingSettings();
                var document=group=="appearance"?"settings":"productivity";
                if(app.Store.LoadedFallback(document) || group=="appearance" && app.SettingsNeedSave)
                    throw new InvalidDataException(Localization.Text("Save or recover the local data before syncing."));
                string local=Capture(),hash=ProfileSyncFolder.Hash(local);
                state.Marks.TryGetValue(group,out var mark);
                var folder=new ProfileSyncFolder(state.Folder,group);
                var cloud=await Task.Run(()=>folder.Read(mark));
                if(!cloud.HasBaseline)
                    throw new InvalidDataException(Localization.Text("Wait for Google Drive to finish syncing, then try again."));

                ProfileSyncRevision? latest=cloud.Heads.FirstOrDefault();
                if(latest==null || (cloud.Heads.Length==1 && latest.Id==mark?.Id && latest.ContentHash!=hash))
                    latest=await Task.Run(()=>folder.Write(local,cloud.Heads.Select(item=>item.Id)));
                else if(cloud.Heads.Length!=1 || latest.ContentHash!=hash)
                {
                    bool confirm=cloud.Heads.Length>1 || mark==null || hash!=mark.ContentHash;
                    bool useCloud=true;
                    if(confirm)
                    {
                        if(!IsLoaded || Capture()!=local)
                            throw new InvalidDataException(Localization.Text("Local data changed during sync. Try again."));
                        string message=Localization.Format("There are different copies of this data. Apply the latest Drive copy ({0})? Choose No to keep the copy from this PC. Previous versions stay in the sync folder.",latest.SavedAt.ToLocalTime().ToString("g"));
                        var choice=MessageBox.Show(this,message,Localization.Text("Resolve sync versions"),MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                        if(choice==MessageBoxResult.Cancel){Accessibility.Announce(result,Localization.Text("Sync cancelled."));return;}
                        useCloud=choice==MessageBoxResult.Yes;
                    }
                    var parents=cloud.Heads.Select(item=>item.Id).ToList();
                    string chosen=useCloud?await Task.Run(()=>folder.ReadContent(latest)):local;
                    if(Capture()!=local || !IsLoaded)
                        throw new InvalidDataException(Localization.Text("Local data changed during sync. Try again."));
                    if(useCloud && confirm && hash!=mark?.ContentHash)
                    {
                        // Preserve local changes before replacing them, even on a first connection.
                        var localVersion=await Task.Run(()=>folder.Write(local,mark==null?Array.Empty<string>():new[]{mark.Id}));
                        parents.Add(localVersion.Id);
                    }
                    if(useCloud && chosen!=local)
                    {
                        if(Capture()!=local || !IsLoaded)
                            throw new InvalidDataException(Localization.Text("Local data changed during sync. Try again."));
                        Apply(chosen);
                    }
                    if(confirm)latest=await Task.Run(()=>folder.Write(chosen,parents));
                }

                var acceptedHash=latest.ContentHash;
                // Updates during a write remain a pending local change for the next sync.
                state.Marks[group]=new(latest.Id,acceptedHash);
                try{app.Store.Save("profile-sync",state);}
                catch
                {
                    if(mark==null)state.Marks.Remove(group);
                    else state.Marks[group]=mark;
                    throw;
                }
                Accessibility.Announce(result,Localization.Text("Synced with the selected folder. Google Drive handles transfer to the other PC."));
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
            {
                Accessibility.Announce(result,ex is InvalidDataException?ex.Message:Localization.Text("Sync failed. Check the selected folder and local storage, then try again."));
            }
            finally
            {
                profileSyncBusy=false;
                select.IsEnabled=sync.IsEnabled=scope.IsEnabled=true;
            }

            void Apply(string content)
            {
                if(group=="appearance")
                {
                    ProfileSyncSettings.Apply(app.Store,app.Settings,content);
                    app.ChangeSettings();
                }
                else if(!app.Productivity.ApplyFromSync(content))
                    throw new IOException();
            }
        }
    }
}
