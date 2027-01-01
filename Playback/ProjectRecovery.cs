using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Studio;

// Recovery is deliberately not a normal project save. The original project
// and its .bak/revision are never replaced by the recovery timer.
internal sealed record ProjectRecoverySnapshot(int Version,DateTimeOffset SavedUtc,string ResolutionPath,
    string? OriginalPath,PortableProject Project)
{
    internal void Validate()
    {
        if(Version!=1 || SavedUtc==default || string.IsNullOrWhiteSpace(ResolutionPath) ||
            !Path.IsPathFullyQualified(ResolutionPath) || !ProjectFile.IsProjectPath(ResolutionPath) ||
            OriginalPath!=null && (!Path.IsPathFullyQualified(OriginalPath) || !ProjectFile.IsProjectPath(OriginalPath)) ||
            Project==null)throw new InvalidDataException("Invalid recovery snapshot.");
        Project.Validate();
    }
}

// One unique directory per open dirty session. An exclusive lease prevents
// another running instance from offering or discarding its live recovery.
internal sealed class ProjectRecovery : IDisposable
{
    private const string SnapshotName="snapshot.json",LeaseName="lease";
    private readonly string folder;
    private FileStream? lease;
    private ProjectRecovery(string folder,FileStream lease){this.folder=folder;this.lease=lease;}
    internal string Folder=>folder;
    internal static ProjectRecovery Create(string root)
    {
        string dir=Path.Combine(root,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return new(dir,new FileStream(Path.Combine(dir,LeaseName),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None));
    }
    internal static ProjectRecovery Open(string folder)
        =>new(folder,new FileStream(Path.Combine(folder,LeaseName),FileMode.Open,FileAccess.ReadWrite,FileShare.None));
    private void EnsureOpen(){if(lease==null)throw new ObjectDisposedException(nameof(ProjectRecovery));}
    internal ProjectRecoverySnapshot Read()
    {
        EnsureOpen();
        using var stream=File.OpenRead(Path.Combine(folder,SnapshotName));
        var snapshot=JsonSerializer.Deserialize<ProjectRecoverySnapshot>(stream,ProjectFile.Options)
            ??throw new InvalidDataException("Empty recovery snapshot.");
        snapshot.Validate();
        return snapshot;
    }
    internal void Write(ProjectRecoverySnapshot snapshot)
    {
        EnsureOpen();snapshot.Validate();
        string path=Path.Combine(folder,SnapshotName),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,snapshot,ProjectFile.Options);
                stream.Flush(flushToDisk:true);
            }
            File.Move(temp,path,true);
        }
        finally{File.Delete(temp);}
    }
    // Discovery never opens an active writer's snapshot and never removes
    // invalid or incomplete data. Discard requires an explicit acquired lease.
    internal static (string Folder,ProjectRecoverySnapshot Snapshot)[] Find(string root,Action<string>? report=null)
    {
        var found=new List<(string Folder,ProjectRecoverySnapshot Snapshot)>();
        if(!Directory.Exists(root))return [];
        foreach(string dir in Directory.EnumerateDirectories(root))
        {
            if(!Guid.TryParseExact(Path.GetFileName(dir),"N",out _) ||
                !File.Exists(Path.Combine(dir,SnapshotName)))continue;
            ProjectRecovery? entry=null;
            try{entry=Open(dir);}
            catch(IOException){continue;}
            catch(UnauthorizedAccessException){continue;}
            using(entry)
            {
                try{found.Add((dir,entry.Read()));}
                catch(Exception ex){report?.Invoke("Could not read recovery snapshot "+dir+": "+ex.Message);}
            }
        }
        return found.OrderByDescending(x=>x.Snapshot.SavedUtc).ToArray();
    }
    // Delete only our own completed snapshot, under its lease. Other files
    // (including interrupted temporary writes) are never treated as projects.
    internal void Discard()
    {
        EnsureOpen();
        File.Delete(Path.Combine(folder,SnapshotName));
        Dispose();
        // Unique directories are not reused. Don't recursively delete anything.
        try{File.Delete(Path.Combine(folder,LeaseName));Directory.Delete(folder);}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    public void Dispose(){lease?.Dispose();lease=null;}
}
