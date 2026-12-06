using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SentoBar;

internal static class ProfileSyncDiagnostics
{
    internal static async Task Run(App app,OverlayWindow overlay,string directory,Action<string,bool> check)
    {
        overlay.Hide();
        string shared=Path.Combine(directory,"drive-fixture");
        Directory.CreateDirectory(shared);
        app.Store.Save("profile-sync",new ProfileSyncState{Folder=shared});
        app.Productivity.Note="Desktop draft";
        app.Productivity.SetClipboardEnabled(true);
        app.Productivity.IngestText("Local clipboard fixture");
        var dialog=new SettingsWindow(app){ShowActivated=false};
        try
        {
            dialog.Show();
            dialog.OpenCategory("Application");
            await Task.Delay(150);
            var scope=Diagnostics.LogicalDescendants(dialog).OfType<ComboBox>().Single(control=>UI.Identity(control)=="Data to sync");
            scope.SelectedIndex=1;
            var sync=Diagnostics.LogicalDescendants(dialog).OfType<Button>().Single(control=>UI.Identity(control)=="Sync now");
            check("Sync control is visible and ready with a chosen folder",sync.IsVisible && sync.IsEnabled);
            await Click();
            var exchange=new ProfileSyncFolder(shared,"notes");
            var initial=exchange.Read(null).Heads.Single();
            var source=JsonSerializer.Deserialize<ProductivitySyncSnapshot>(exchange.ReadContent(initial))!;
            check("First sync shares a draft and leaves the clipboard on this PC",
                source.Note=="Desktop draft" && !exchange.ReadContent(initial).Contains("Local clipboard fixture"));

            var remote=source with
            {
                Note="Laptop draft",
                Notes=new List<NoteItem>{new(){Text="Note from laptop"}},
                Tasks=new List<TaskItem>{new(){Text="Task from laptop",Done=true}}
            };
            var newer=exchange.Write(JsonSerializer.Serialize(remote),new[]{initial.Id});
            await Click();
            var persisted=app.Store.Load<ProductivityData>("productivity");
            check("An unchanged local profile pulls the newer revision from another device",
                persisted.Note=="Laptop draft" && persisted.Notes.Single().Text=="Note from laptop" && persisted.Tasks.Single().Done);
            check("Local clipboard survives the import and the base revision is advanced",
                app.Productivity.Clips.Single().Text=="Local clipboard fixture" &&
                app.Store.Load<ProfileSyncState>("profile-sync").Marks["notes"].Id==newer.Id);

            async Task Click()
            {
                sync.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int attempt=0;attempt<150 && !sync.IsEnabled;attempt++)await Task.Delay(20);
                if(!sync.IsEnabled)throw new TimeoutException("Profile sync did not finish.");
            }
        }
        finally{dialog.Close();}
    }
}
