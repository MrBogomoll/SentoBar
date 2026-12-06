using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SentoBar;

internal static class ProfileSyncTests
{
    internal static void Run(Action<string,Action> test)
    {
        test("Sync keeps both offline edits and can resolve their history",()=>
        {
            using var folder=new Sandbox();
            var first=new ProfileSyncFolder(folder.Path,"notes");
            var second=new ProfileSyncFolder(folder.Path,"notes");
            var original=first.Write("original",Array.Empty<string>());
            var old=new ProfileSyncMark(original.Id,original.ContentHash);
            Assert(second.Read(old).Heads.Single().Id==original.Id);
            var desktop=first.Write("desktop edit",new[]{original.Id});
            var laptop=second.Write("laptop edit",new[]{original.Id});
            var heads=first.Read(old).Heads;
            Assert(heads.Select(item=>item.Id).ToHashSet().SetEquals(new[]{desktop.Id,laptop.Id}));
            var resolved=first.Write(first.ReadContent(laptop),heads.Select(item=>item.Id));
            Assert(second.Read(old).Heads.Single().Id==resolved.Id && second.ReadContent(desktop)=="desktop edit");
            Assert(!second.Read(new(Guid.NewGuid().ToString("N"),original.ContentHash)).HasBaseline);
        });
        test("Sync rejects a corrupt body without discarding the previous revision",()=>
        {
            using var folder=new Sandbox();
            var exchange=new ProfileSyncFolder(folder.Path,"notes");
            var previous=exchange.Write("keep me",Array.Empty<string>());
            var current=exchange.Write("original",new[]{previous.Id});
            var file=Directory.EnumerateFiles(folder.Path,current.Id+".sentobar-sync",SearchOption.AllDirectories).Single();
            File.AppendAllText(file,"damaged");
            bool rejected=false;
            try{exchange.ReadContent(current);}catch(InvalidDataException){rejected=true;}
            Assert(rejected && exchange.ReadContent(previous)=="keep me");
        });
        test("Synced appearance preserves machine-specific and privacy settings",()=>
        {
            using var folder=new Sandbox();
            var store=new Store(folder.Path);
            var source=new Settings{PanelNavigationStyle="Icons",WindowTheme="Dark",Monitor="source-display",ClipboardHistory=true};
            var target=new Settings{PanelNavigationStyle="Dots",WindowTheme="Light",Monitor="target-display",DisplayMode="Selected",ClipboardHistory=false};
            var payload=ProfileSyncSettings.Capture(source);
            Assert(!payload.Contains("source-display") && !payload.Contains("ClipboardHistory"));
            ProfileSyncSettings.Apply(store,target,payload);
            var saved=store.Load<Settings>("settings");
            Assert(saved.PanelNavigationStyle=="Icons" && saved.WindowTheme=="Dark" &&
                saved.Monitor=="target-display" && !saved.ClipboardHistory);
        });
        test("Synced notes and tasks preserve the local clipboard history and file shelf",()=>
        {
            using var folder=new Sandbox();
            var store=new Store(folder.Path);
            using var local=new ProductivityService(store,_=>{},false);
            local.SetClipboardEnabled(true);
            local.IngestText("private clip");
            string shelf=System.IO.Path.Combine(folder.Path,"local.txt");
            File.WriteAllText(shelf,"local");
            local.Shelf.Add(new(){Path=shelf});
            var copy=new ProductivitySyncSnapshot("draft","title",new(){new(){Text="library"}},new(){new(){Text="task",Done=true}});
            var payload=JsonSerializer.Serialize(copy);
            Assert(local.ApplyFromSync(payload));
            var saved=store.Load<ProductivityData>("productivity");
            Assert(saved.Note=="draft" && saved.NoteTitle=="title" && saved.Notes.Single().Text=="library" &&
                saved.Tasks.Single().Done && saved.Clips.Single().Text=="private clip" && saved.Shelf.Single().Path==shelf);
        });
    }

    private static void Assert(bool result)
    {
        if(!result)throw new InvalidOperationException("Profile sync assertion failed.");
    }

    private sealed class Sandbox : IDisposable
    {
        public string Path {get;}=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"SentoBar-sync-"+Guid.NewGuid().ToString("N"));
        internal Sandbox()=>Directory.CreateDirectory(Path);
        public void Dispose()=>Directory.Delete(Path,recursive:true);
    }
}
