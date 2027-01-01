using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Studio;

// Working copies keep project edits isolated from path-keyed legacy edits.
internal static class ProjectWorkspace
{
    internal static Clip Resolve(ProjectMedia media,string projectPath)
    {
        string? relative=media.RelativePath==null?null:
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectPath))!,media.RelativePath));
        foreach(var path in new[]{relative,media.LastKnownPath}.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                // A relative location can resolve automatically after the whole
                // project folder moves. Never silently accept weaker identity.
                return Match(media,path,verifyHash:!string.Equals(path,media.LastKnownPath,StringComparison.OrdinalIgnoreCase));
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
        }
        throw new IOException($"Missing or changed {media.Role}: {media.Name}\nLast known path: {media.LastKnownPath}");
    }

    internal static Clip Match(ProjectMedia expected,string path,bool verifyHash=true)
    {
        var f=new FileInfo(path);
        if(!f.Exists)throw new IOException("The selected file is unavailable.");
        if(!string.Equals(f.Extension,Path.GetExtension(expected.Name),StringComparison.OrdinalIgnoreCase))
            throw new IOException("The selected file has the wrong media type.");
        if(f.Length!=expected.Bytes)
            throw new IOException($"File size differs. Expected {expected.Bytes:N0} bytes, found {f.Length:N0}.");
        var modified=f.LastWriteTimeUtc;
        var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
        bool timestampMatches=modified==expected.ModifiedUtc.UtcDateTime;
        if(!timestampMatches && expected.Sha256==null)
            throw new IOException("The last-modified timestamp differs and the project has no saved content hash to confirm identity. Locate the original file or a copy that preserves its timestamp.");
        if(expected.Sha256!=null && (verifyHash || !timestampMatches))
        {
            using var stream=File.OpenRead(f.FullName);
            string digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
            if(!digest.Equals(expected.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new IOException("The selected file does not match the saved SHA-256.");
        }
        Edits.CheckSource(clip);
        if(expected.Duration is double seconds)clip.SetDuration(seconds);
        return clip;
    }

    // Match is performed before calling this method. Keep stable media ID,
    // duration and any verified hash while refreshing path/metadata hints.
    internal static ProjectMedia Rebind(ProjectMedia expected,Clip matched,string projectPath)
    {
        Edits.CheckSource(matched);
        var media=ProjectMedia.FromClip(matched,expected.Role,projectPath) with
        {
            Id=expected.Id,Duration=expected.Duration,Sha256=expected.Sha256
        };
        media.Validate();
        return media;
    }

    internal static ProjectRecording StageLegacy(string folder,Clip clip,string legacyFolder,string vcsVersion)
    {
        var project=ProjectImport.FromLegacy("Untitled project",[clip],legacyFolder,
            Path.Combine(folder,"Untitled"+ProjectFile.Extension),vcsVersion);
        var record=project.Recordings[0];
        Stage(folder,clip,record);
        return record;
    }

    internal static void StageAll(string folder,PortableProject project,IReadOnlyDictionary<Guid,Clip> resolved)
    {
        project.Validate();
        foreach(var record in project.Recordings)
        {
            var clip=resolved[record.MediaId];
            Edits.CheckSource(clip);
            Stage(folder,clip,record);
        }
    }

    internal static RecordingSession RestoreSession(PortableProject project,IReadOnlyDictionary<Guid,Clip> resolved)
    {
        project.Validate();
        var session=new RecordingSession(project.Recordings.Select(r=>resolved[r.MediaId]));
        for(int i=0;i<project.Recordings.Length;i++)
        {
            var v=project.Recordings[i].View??new ProjectView();
            var clip=session.Sources[i];
            double position=clip.Seconds>0 && v.Position>=clip.Seconds?Math.Max(0,clip.Seconds-.05):v.Position;
            session.Remember(i,new RecordingViewState(position,v.SelectedName,v.ExcludedNames));
        }
        var indices=project.Recordings.Select((r,i)=>(r.MediaId,i)).ToDictionary(x=>x.MediaId,x=>x.i);
        session.Assembly.Restore((project.Assembly??[]).Select(e=>
            new AssemblyEntry(indices[e.MediaId],session.Sources[indices[e.MediaId]],e.Range,e.Look)));
        return session;
    }

    internal static ProjectAssemblyEntry[] CaptureAssembly(PortableProject project,SessionAssembly assembly)
        =>assembly.Rows().Select(r=>new ProjectAssemblyEntry(project.Recordings[r.Entry.SourceIndex].MediaId,
            r.Entry.Range,r.Entry.Look)).ToArray();

    internal static PortableProject UpdateRecording(PortableProject project,int index,ProjectRecording record,
        IEnumerable<ProjectMedia> captured)
    {
        var recordings=project.Recordings.ToArray();
        if(index<0 || index>=recordings.Length || recordings[index].MediaId!=record.MediaId)
            throw new InvalidDataException("Project recording identity changed.");
        recordings[index]=record;
        var media=project.Media.ToDictionary(m=>m.Id);
        foreach(var m in captured)media[m.Id]=m;
        var used=recordings.Select(r=>r.MediaId).Concat(recordings.Where(r=>r.Audio.ReplacementMediaId.HasValue)
            .Select(r=>r.Audio.ReplacementMediaId!.Value)).ToHashSet();
        return project with{Recordings=recordings,Media=media.Values.Where(m=>used.Contains(m.Id)).ToArray()};
    }

    // Rebase every saved media reference on Save As, including inactive sources
    // and replacement WAVs. Never silently follow a different last-known file.
    internal static PortableProject Rebase(PortableProject project,string path)
    {
        var media=project.Media.Select(m=>Rebind(m,Match(m,m.LastKnownPath??throw new IOException("Missing media path."),verifyHash:false),path)).ToArray();
        var result=project with{Media=media};
        result.Validate();
        return result;
    }

    internal static string EditPath(string folder,Clip clip)=>Path.Combine(folder,Edits.Key(clip)+".json");

    internal static void Stage(string folder,Clip clip,ProjectRecording record)
    {
        string path=EditPath(folder,clip);
        Edits.Save(path,record.Ranges.Select(r=>r.Cut).ToList());
        Restoration.Save(Path.ChangeExtension(path,"restore.json"),new(){{"Recording",record.Defaults}});
        File.WriteAllText(path+".audio.json",JsonSerializer.Serialize(new LegacyAudioPlan(record.Sections,record.Global)));
    }

    internal static ProjectMedia Reference(Clip clip,ProjectMediaRole role,string path,ProjectMedia? prior=null)
    {
        Edits.CheckSource(clip);
        var media=ProjectMedia.FromClip(clip,role,path);
        if(prior!=null && prior.Role==role && string.Equals(prior.Name,media.Name,StringComparison.OrdinalIgnoreCase) && prior.Bytes==media.Bytes && prior.ModifiedUtc==media.ModifiedUtc)
            media=media with{Id=prior.Id,Sha256=prior.Sha256,Duration=media.Duration??prior.Duration};
        return media;
    }

    internal static ProjectRange[] Ranges(IEnumerable<Cut> cuts,ProjectRecording? prior)
    {
        var old=prior?.Ranges.ToDictionary(r=>r.Cut.Name,StringComparer.OrdinalIgnoreCase);
        return cuts.Select(c=>new ProjectRange(old!=null && old.TryGetValue(c.Name,out var r)?r.Id:Guid.NewGuid(),c)).ToArray();
    }
}
