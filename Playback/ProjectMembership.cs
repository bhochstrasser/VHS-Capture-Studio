using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Studio;

// Membership edits change the project model, never the recording files.
// Removed records keep their exact IDs, applied recipes and original assembly
// positions so they can be restored without rolling back other source edits.
internal sealed record RemovedProjectSource(int Index,ProjectRecording Recording,ProjectMedia[] Media,
    (int Index,ProjectAssemblyEntry Entry)[] Assembly);

internal static class ProjectMembership
{
    // Explicit fresh re-add: do not read project or older legacy sidecars.
    internal static PortableProject Fresh(Clip clip,string path,string version)
    {
        Edits.CheckSource(clip);
        var media=ProjectMedia.FromClip(clip,ProjectMediaRole.Recording,path);
        var now=DateTimeOffset.UtcNow;
        var project=new PortableProject(PortableProject.FormatName,PortableProject.CurrentSchema,Guid.NewGuid(),
            "Added recording",now,now,version,0,[media],[new(media.Id,[],new(),[],null,new())]);
        project.Validate();
        return project;
    }

    internal static PortableProject Add(PortableProject project,PortableProject additions)
    {
        project.Validate();additions.Validate();
        var combined=project with
        {
            Media=[..project.Media,..additions.Media],
            Recordings=[..project.Recordings,..additions.Recordings],
            ActiveRecordingId=project.ActiveRecordingId??project.Recordings[0].MediaId
        };
        ValidatePaths(combined);
        combined.Validate();
        return combined;
    }

    internal static (PortableProject Project,RemovedProjectSource Removed) Remove(PortableProject project,int index)
    {
        project.Validate();
        if(project.Recordings.Length<=1 || index<0 || index>=project.Recordings.Length)
            throw new InvalidDataException("Keep at least one recording in the project.");
        var removed=project.Recordings[index];
        var recordings=project.Recordings.Where((_,i)=>i!=index).ToArray();
        var used=UsedMedia(recordings);
        var entries=(project.Assembly??[]).Select((entry,i)=>(Index:i,Entry:entry)).ToArray();
        var removedEntries=entries.Where(x=>recordings.Length==1 || x.Entry.MediaId==removed.MediaId).ToArray();
        var next=project with
        {
            Recordings=recordings,Media=project.Media.Where(m=>used.Contains(m.Id)).ToArray(),
            Assembly=entries.Except(removedEntries).Select(x=>x.Entry).ToArray(),
            ActiveRecordingId=project.ActiveRecordingId==removed.MediaId || project.ActiveRecordingId==null
                ?recordings[Math.Min(index,recordings.Length-1)].MediaId:project.ActiveRecordingId
        };
        next.Validate();
        return (next,new(index,removed,project.Media.Where(m=>m.Id==removed.MediaId ||
            m.Id==removed.Audio.ReplacementMediaId).ToArray(),removedEntries));
    }

    internal static PortableProject Restore(PortableProject project,RemovedProjectSource removed)
        =>Restore(project,removed,out _);

    internal static PortableProject Restore(PortableProject project,RemovedProjectSource removed,out int skipped)
    {
        project.Validate();
        skipped=0;
        var recordings=project.Recordings.ToList();
        recordings.Insert(Math.Min(removed.Index,recordings.Count),removed.Recording);
        var media=project.Media.ToDictionary(m=>m.Id);
        foreach(var m in removed.Media)
        {
            // A shared WAV still referenced by another source must not be
            // silently redirected to the earlier location/identity.
            if(media.TryGetValue(m.Id,out var existing) && (existing with{RelativePath=m.RelativePath})!=m)
                throw new IOException("A shared media reference changed. Cannot safely restore this source.");
            media.TryAdd(m.Id,m);
        }
        var assembly=(project.Assembly??[]).ToList();
        foreach(var (index,entry) in removed.Assembly.OrderBy(x=>x.Index))
        {
            // A non-LIFO re-add can refer to another still-removed source;
            // never recreate a dangling reference or overwrite a newer entry.
            if(!recordings.Any(r=>r.MediaId==entry.MediaId) || assembly.Any(e=>e.MediaId==entry.MediaId &&
                string.Equals(e.Range.Name,entry.Range.Name,StringComparison.OrdinalIgnoreCase)))
            {skipped++;continue;}
            assembly.Insert(Math.Min(index,assembly.Count),entry);
        }
        var next=project with{Media=media.Values.ToArray(),Recordings=recordings.ToArray(),Assembly=assembly.ToArray(),
            ActiveRecordingId=project.ActiveRecordingId??project.Recordings[0].MediaId};
        ValidatePaths(next);next.Validate();
        return next;
    }

    internal static int[] OldIndices(PortableProject before,PortableProject after)
        =>after.Recordings.Select(r=>Array.FindIndex(before.Recordings,old=>old.MediaId==r.MediaId)).ToArray();

    private static HashSet<Guid> UsedMedia(IEnumerable<ProjectRecording> recordings)
        =>recordings.SelectMany(r=>r.Audio.ReplacementMediaId is Guid wave?new[]{r.MediaId,wave}:new[]{r.MediaId}).ToHashSet();

    private static void ValidatePaths(PortableProject project)
    {
        var paths=project.Media.Where(m=>m.Role==ProjectMediaRole.Recording).Select(m=>
            Path.GetFullPath(m.LastKnownPath??throw new InvalidDataException("Recording path is unavailable."))).ToArray();
        if(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)
            throw new InvalidDataException("A selected recording is already in this project.");
        if(paths.Length>1 && paths.Any(p=>!RecordingSession.SupportedContainer(p)))
            throw new InvalidDataException("Multi-source projects support MKV, MP4 and standalone VOB recordings.");
    }
}
