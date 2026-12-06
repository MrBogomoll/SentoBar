using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SentoBar;

internal sealed record ProductivitySyncSnapshot(string Note,string NoteTitle,List<NoteItem> Notes,List<TaskItem> Tasks);

public sealed partial class ProductivityService
{
    internal string CaptureForSync()=>JsonSerializer.Serialize(new ProductivitySyncSnapshot(_note,_noteTitle,Notes,Tasks));

    internal bool ApplyFromSync(string content)
    {
        var next=JsonSerializer.Deserialize<ProductivitySyncSnapshot>(content);
        if(next is not { Note:not null,NoteTitle:not null,Notes:not null,Tasks:not null } || next.Notes.Count>MaxSavedNotes || next.Tasks.Count>100 ||
            next.Notes.Any(item=>item==null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Text)) ||
            next.Tasks.Any(item=>item==null || string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(item.Text)) ||
            next.Notes.Select(item=>item.Id).Distinct().Count()!=next.Notes.Count || next.Tasks.Select(item=>item.Id).Distinct().Count()!=next.Tasks.Count)
            throw new InvalidDataException();
        if(_disposed)return false;

        var previous=(Text:_note,Title:_noteTitle,Notes:Notes.ToArray(),Tasks:Tasks.ToArray());
        _note=Bound(next.Note,50000);
        _noteTitle=BoundDraftTitle(next.NoteTitle);
        Notes.Clear();Notes.AddRange(next.Notes);
        Tasks.Clear();Tasks.AddRange(next.Tasks);
        if(!Save())
        {
            _note=previous.Text;_noteTitle=previous.Title;
            Notes.Clear();Notes.AddRange(previous.Notes);
            Tasks.Clear();Tasks.AddRange(previous.Tasks);
            return false;
        }
        Changed?.Invoke();
        return true;
    }
}
