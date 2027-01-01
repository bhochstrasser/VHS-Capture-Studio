using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Studio;

// Project references are independent of the path-derived legacy edit key.
// A known duration and full SHA-256 are optional; absent values are unknown.
internal enum ProjectMediaRole { Recording, ReplacementWave }
internal enum ProjectAudioPrimary { OriginalWithVideoEdits, ReplacementWave, SavedRestoration }

internal sealed record ProjectMedia(Guid Id,ProjectMediaRole Role,string Name,string? RelativePath,
    string? LastKnownPath,long Bytes,DateTimeOffset ModifiedUtc,double? Duration=null,
    string? Sha256=null)
{
    internal static ProjectMedia FromClip(Clip clip,ProjectMediaRole role,string projectPath)
    {
        string full=Path.GetFullPath(clip.FullPath);
        string relative=Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(projectPath))!,full);
        return new(Guid.NewGuid(),role,Path.GetFileName(full),
            Path.IsPathRooted(relative)?null:relative.Replace('\\','/'),
            full,clip.Bytes,clip.Modified.ToUniversalTime(),clip.Seconds>0?clip.Seconds:null);
    }

    internal void Validate()
    {
        if(Id==Guid.Empty || !Enum.IsDefined(Role) || string.IsNullOrWhiteSpace(Name) ||
            Name.Contains('/') || Name.Contains('\\') || Bytes<=0 || ModifiedUtc==default ||
            (string.IsNullOrWhiteSpace(RelativePath) && string.IsNullOrWhiteSpace(LastKnownPath)) ||
            Duration is double d && (!double.IsFinite(d) || d<=0))
            throw new InvalidDataException("Invalid project media reference.");
        string ext=Path.GetExtension(Name);
        if(Role==ProjectMediaRole.Recording && !Workspace.SupportsVideo(ext) ||
            Role==ProjectMediaRole.ReplacementWave && !ext.Equals(".wav",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unsupported project media type.");
        // Permit relative references outside the project folder for working
        // projects. Archive staging will enforce its own package boundaries.
        if(RelativePath is string r && (string.IsNullOrWhiteSpace(r) || r.StartsWith('/') ||
            r.StartsWith('\\') || r.Contains(':') || r.Contains('\0')))
            throw new InvalidDataException("Expected a path relative to the project.");
        if(LastKnownPath?.Contains('\0')==true)
            throw new InvalidDataException("Invalid media path.");
        if(Sha256!=null && (Sha256.Length!=64 || !Sha256.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Invalid media SHA-256.");
    }
}

internal sealed record ProjectRange(Guid Id,Cut Cut);

// A persisted reference is a selection, not proof that the file exists or
// matches. Dev02/03 will populate and use these values when opening projects.
internal sealed record ProjectAudio(Guid? ReplacementMediaId=null,int WaveOffsetMs=0,
    bool UseWaveForSections=false,ProjectAudioPrimary Primary=ProjectAudioPrimary.OriginalWithVideoEdits,
    bool KeepOriginalMp4=false,AudioPatch? Patch=null,bool ReplaceCurrentRange=false,bool SilenceOutside=false)
{
    internal void Validate(IReadOnlyDictionary<Guid,ProjectMedia> media,double duration)
    {
        if(!Enum.IsDefined(Primary) || Math.Abs((long)WaveOffsetMs)>60000)
            throw new InvalidDataException("Invalid project audio choices.");
        if(ReplacementMediaId is Guid id &&
            (!media.TryGetValue(id,out var wave) || wave.Role!=ProjectMediaRole.ReplacementWave))
            throw new InvalidDataException("Replacement WAV reference is invalid.");
        if((UseWaveForSections || Primary==ProjectAudioPrimary.ReplacementWave || Patch!=null) && ReplacementMediaId==null)
            throw new InvalidDataException("Project audio choices require a WAV reference.");
        if(Patch is AudioPatch p && (!double.IsFinite(p.In) || !double.IsFinite(p.Out) ||
            p.In<0 || p.Out<=p.In || p.Out>duration+.001))
            throw new InvalidDataException("Invalid audio replacement interval.");
    }
}

internal sealed record ProjectView(double Position=0,string? SelectedName=null,string[]? ExcludedNames=null)
{
    internal void Validate(double duration)
    {
        if(!double.IsFinite(Position) || Position<0 || Position>duration+.3)
            throw new InvalidDataException("Invalid saved playhead.");
    }
}

internal sealed record ProjectOutput(OutputKind Kind,OutputSettings Settings,bool Nvdec,
    Finishing Separate,Finishing Join,string JoinName,bool KeepOriginalSection=false,bool KeepOriginalWave=false)
{
    internal void Validate()
    {
        if(!Enum.IsDefined(Kind) || Settings==null || Separate==null || Join==null || JoinName==null)
            throw new InvalidDataException("Invalid project output settings.");
        if(Kind!=OutputKind.Working)Settings.Validate(Kind);
        foreach(var f in new[]{Separate,Join})
            if(f.Offset is <-5000 or >5000 || !double.IsFinite(f.InSeconds) || f.InSeconds<1 || f.InSeconds>3 ||
                !double.IsFinite(f.OutSeconds) || f.OutSeconds<1 || f.OutSeconds>3 ||
                !double.IsFinite(f.Between) || f.Between<0 || f.Between>3)
                throw new InvalidDataException("Invalid project finishing settings.");
    }
}

internal sealed record ProjectRecording(Guid MediaId,ProjectRange[] Ranges,Restoration Defaults,
    SoundSection[] Sections,SoundSection? Global,ProjectAudio Audio,ProjectView? View=null,ProjectOutput? Output=null);

// Persist the original assembly's immutable range/effective-restoration
// snapshots, even when a later edit makes an entry stale.
internal sealed record ProjectAssemblyEntry(Guid MediaId,Cut Range,Restoration Look);

internal sealed record PortableProject(string Format,int SchemaVersion,Guid ProjectId,string Title,
    DateTimeOffset CreatedUtc,DateTimeOffset ModifiedUtc,string VcsVersion,long Revision,
    ProjectMedia[] Media,ProjectRecording[] Recordings,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ProjectAssemblyEntry[]? Assembly=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] Guid? ActiveRecordingId=null)
{
    internal const string FormatName="VHS Capture Studio Project";
    internal const int CurrentSchema=1;

    internal void Validate()
    {
        if(Format!=FormatName || SchemaVersion!=CurrentSchema)
            throw new InvalidDataException("This VCS project format or schema is unsupported.");
        if(ProjectId==Guid.Empty || string.IsNullOrWhiteSpace(Title) ||
            string.IsNullOrWhiteSpace(VcsVersion) || Revision<0 || CreatedUtc==default || ModifiedUtc<CreatedUtc ||
            Media==null || Recordings==null || Recordings.Length==0)
            throw new InvalidDataException("Invalid project header.");
        var ids=new HashSet<Guid>{ProjectId};
        var media=new Dictionary<Guid,ProjectMedia>();
        foreach(var m in Media)
        {
            if(m==null)throw new InvalidDataException("Missing media reference.");
            m.Validate();
            if(!ids.Add(m.Id))throw new InvalidDataException("Duplicate project identifier.");
            media.Add(m.Id,m);
        }
        var recordings=new HashSet<Guid>();
        foreach(var recording in Recordings)
        {
            if(recording==null || !media.TryGetValue(recording.MediaId,out var source) ||
                source.Role!=ProjectMediaRole.Recording || !recordings.Add(recording.MediaId) ||
                recording.Ranges==null || recording.Defaults==null || recording.Sections==null || recording.Audio==null)
                throw new InvalidDataException("Invalid project recording.");
            double duration=source.Duration??double.MaxValue;
            recording.Defaults.Validate();
            foreach(var range in recording.Ranges)
                if(range==null || range.Id==Guid.Empty || range.Cut==null || !ids.Add(range.Id))
                    throw new InvalidDataException("Invalid or duplicate project range identifier.");
            Edits.Validate(recording.Ranges.Select(r=>r.Cut).ToArray(),duration);
            SoundSection.Validate(recording.Sections,duration);
            if(recording.Global is SoundSection global)SoundSection.Validate([global],duration);
            recording.Audio.Validate(media,duration);
            recording.View?.Validate(duration);
            recording.Output?.Validate();
        }
        if(media.Values.Any(m=>m.Role==ProjectMediaRole.Recording && !recordings.Contains(m.Id)))
            throw new InvalidDataException("A recording has no saved edit state.");
        if(ActiveRecordingId is Guid active && !recordings.Contains(active))
            throw new InvalidDataException("Invalid active project recording.");
        if(Assembly is {Length:>0} && Recordings.Length<2)
            throw new InvalidDataException("An assembly requires multiple recordings.");
        var assemblyNames=new Dictionary<Guid,HashSet<string>>();
        foreach(var entry in Assembly??[])
        {
            if(entry==null || !recordings.Contains(entry.MediaId) || entry.Range==null || entry.Look==null)
                throw new InvalidDataException("Invalid project assembly entry.");
            entry.Range.Validate(media[entry.MediaId].Duration??double.MaxValue);
            entry.Look.Validate();
            if(!assemblyNames.TryGetValue(entry.MediaId,out var names))
                assemblyNames[entry.MediaId]=names=new(StringComparer.OrdinalIgnoreCase);
            if(!names.Add(entry.Range.Name))throw new InvalidDataException("Duplicate project assembly entry.");
        }
    }
}

// Read both generations of the existing audio sidecar without changing them.
internal sealed record LegacyAudioPlan(SoundSection[] Sections,SoundSection? Global)
{
    internal static LegacyAudioPlan Read(string path)
    {
        if(!File.Exists(path))return new([],null);
        string json=File.ReadAllText(path);
        LegacyAudioPlan? plan=json.TrimStart().StartsWith("[",StringComparison.Ordinal)
            ?new(JsonSerializer.Deserialize<SoundSection[]>(json)
                ??throw new InvalidDataException("Empty audio plan."),null)
            :JsonSerializer.Deserialize<LegacyAudioPlan>(json);
        if(plan?.Sections==null)throw new InvalidDataException("Empty audio plan.");
        return plan;
    }
}

internal static class ProjectImport
{
    // Snapshot existing applied edits. The legacy files remain untouched.
    internal static PortableProject FromLegacy(string title,IEnumerable<Clip> clips,string editFolder,
        string projectPath,string vcsVersion)
    {
        var sources=clips.ToArray();
        if(sources.Length==0 || sources.Select(c=>Path.GetFullPath(c.FullPath))
            .Distinct(StringComparer.OrdinalIgnoreCase).Count()!=sources.Length)
            throw new InvalidDataException("Choose one or more distinct recordings.");
        var media=new List<ProjectMedia>();
        var recordings=new List<ProjectRecording>();
        foreach(var clip in sources)
        {
            Edits.CheckSource(clip);
            var source=ProjectMedia.FromClip(clip,ProjectMediaRole.Recording,projectPath);
            string path=Path.Combine(editFolder,Edits.Key(clip)+".json");
            var ranges=Edits.Read(path).Select(c=>new ProjectRange(Guid.NewGuid(),c)).ToArray();
            var defaults=Restoration.Read(Path.ChangeExtension(path,"restore.json")).GetValueOrDefault("Recording")??new();
            var plan=LegacyAudioPlan.Read(path+".audio.json");
            Edits.CheckSource(clip);
            media.Add(source);
            recordings.Add(new(source.Id,ranges,defaults,plan.Sections,plan.Global,new()));
        }
        var now=DateTimeOffset.UtcNow;
        var project=new PortableProject(PortableProject.FormatName,PortableProject.CurrentSchema,
            Guid.NewGuid(),title,now,now,vcsVersion,0,media.ToArray(),recordings.ToArray());
        project.Validate();
        return project;
    }
}
