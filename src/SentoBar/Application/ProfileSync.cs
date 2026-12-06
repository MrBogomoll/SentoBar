using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SentoBar;

internal sealed class ProfileSyncState
{
    public string Folder {get;set;}="";
    public Dictionary<string,ProfileSyncMark> Marks {get;set;}=new();
}

internal sealed record ProfileSyncMark(string Id,string ContentHash);
internal sealed record ProfileSyncRevision(int Version,string Id,string[] Parents,string ContentHash,DateTimeOffset SavedAt);
internal sealed record ProfileSyncView(ProfileSyncRevision[] Heads,bool HasBaseline)
{
    internal bool HasCloudChanges(ProfileSyncMark? mark)=>Heads.Length!=1 || Heads[0].Id!=mark?.Id;
}

// Revisions are immutable, so two offline devices can publish without overwriting either edit.
// A resolution is another revision with all of the competing versions as parents.
internal sealed class ProfileSyncFolder
{
    private const string Extension=".sentobar-sync";
    private const int MaxPayloadBytes=32*1024*1024;
    private const int MaxHeaderLength=8192;
    private static readonly UTF8Encoding Utf8=new(false,true);
    private readonly string directory;

    internal ProfileSyncFolder(string folder,string group)
    {
        if(group is not ("appearance" or "notes"))throw new ArgumentException(nameof(group));
        if(!Directory.Exists(folder))throw new IOException(Localization.Text("The sync folder is unavailable. Check Google Drive for desktop."));
        directory=Path.Combine(folder,"SentoBar Sync",group);
    }

    internal ProfileSyncView Read(ProfileSyncMark? mark)
    {
        if(!Directory.Exists(directory))return new(Array.Empty<ProfileSyncRevision>(),mark==null);
        var revisions=new Dictionary<string,ProfileSyncRevision>(StringComparer.Ordinal);
        foreach(var file in Directory.EnumerateFiles(directory,"*"+Extension))
        {
            string id=Path.GetFileNameWithoutExtension(file);
            // Keep tools' conflict copies and unrelated files outside the SentoBar history.
            if(!IsId(id))continue;
            using var fileReader=Open(file);
            var revision=ReadHeader(fileReader,id);
            revisions.Add(id,revision);
        }
        var superseded=revisions.Values.SelectMany(item=>item.Parents).ToHashSet(StringComparer.Ordinal);
        var heads=revisions.Values.Where(item=>!superseded.Contains(item.Id))
            .OrderByDescending(item=>item.SavedAt).ThenBy(item=>item.Id,StringComparer.Ordinal).ToArray();
        if(heads.Length==0 && revisions.Count!=0)
            throw new InvalidDataException(Localization.Text("The sync history could not be read."));
        return new(heads,mark==null || revisions.ContainsKey(mark.Id));
    }

    internal string ReadContent(ProfileSyncRevision revision)
    {
        string path=FilePath(revision.Id);
        using var reader=Open(path);
        var header=ReadHeader(reader,revision.Id);
        string content=reader.ReadToEnd();
        if(Hash(content)!=header.ContentHash || header.ContentHash!=revision.ContentHash)
            throw new InvalidDataException(Localization.Text("The sync version is incomplete. Wait for Google Drive and try again."));
        return content;
    }

    internal ProfileSyncRevision Write(string content,IEnumerable<string> parents)
    {
        var parentIds=parents.Distinct(StringComparer.Ordinal).ToArray();
        if(parentIds.Any(id=>!IsId(id)) || Utf8.GetByteCount(content)>MaxPayloadBytes)
            throw new InvalidDataException(Localization.Text("The sync version could not be saved."));
        var revision=new ProfileSyncRevision(1,Guid.NewGuid().ToString("N"),parentIds,Hash(content),DateTimeOffset.UtcNow);
        string header=JsonSerializer.Serialize(revision);
        if(header.Length>MaxHeaderLength)throw new InvalidDataException(Localization.Text("The sync version could not be saved."));
        Directory.CreateDirectory(directory);
        string path=FilePath(revision.Id),temporary=path+".tmp";
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                using(var writer=new StreamWriter(stream,Utf8,8192,leaveOpen:true))
                {
                    writer.WriteLine(header);
                    writer.Write(content);
                }
                stream.Flush(true);
            }
            File.Move(temporary,path);
        }
        finally
        {
            try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return revision;
    }

    internal static string Hash(string content)=>Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(content)));

    private string FilePath(string id)
    {
        if(!IsId(id))throw new InvalidDataException();
        return Path.Combine(directory,id+Extension);
    }

    private static bool IsId(string? id)=>id!=null && Guid.TryParseExact(id,"N",out _);

    private static StreamReader Open(string path)
    {
        var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length<=MaxPayloadBytes+MaxHeaderLength+4)return new(stream,Utf8,detectEncodingFromByteOrderMarks:false);
        stream.Dispose();
        throw new InvalidDataException(Localization.Text("The sync version is too large."));
    }

    private static ProfileSyncRevision ReadHeader(StreamReader reader,string id)
    {
        var header=new StringBuilder();
        int character;
        while((character=reader.Read())!='\n' && character!=-1)
        {
            if(header.Length>=MaxHeaderLength)throw new InvalidDataException(Localization.Text("The sync history could not be read."));
            header.Append((char)character);
        }
        var value=JsonSerializer.Deserialize<ProfileSyncRevision>(header.ToString());
        if(value is not { Version:1, Parents:not null, ContentHash.Length:64 } || value.Id!=id ||
            value.Parents.Any(parent=>!IsId(parent) || parent==id))
            throw new InvalidDataException(Localization.Text("The sync history could not be read."));
        return value;
    }
}
