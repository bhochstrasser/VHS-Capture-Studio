using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Studio;

// Session-local UI state only. Saved ranges and restoration are always loaded
// from the recording sidecar; we never retain an unsaved draft.
internal sealed class RecordingViewState
{
    internal double Position { get; }
    internal string? SelectedName { get; }
    private readonly HashSet<string> excluded;
    internal RecordingViewState(double position=0,string? selectedName=null,IEnumerable<string>? excludedNames=null)
    {
        Position=double.IsFinite(position)?Math.Max(0,position):0;
        SelectedName=selectedName;
        excluded=new(excludedNames??Array.Empty<string>(),StringComparer.OrdinalIgnoreCase);
    }

    internal RecordingViewState WithPosition(double position)=>new(position,SelectedName,excluded);

    internal int SelectedIndex(IReadOnlyList<Cut> cuts)
    {
        for(int i=0;i<cuts.Count;i++)
            if(string.Equals(cuts[i].Name,SelectedName,StringComparison.OrdinalIgnoreCase))return i;
        return -1;
    }

    internal IEnumerable<string> ExcludedIn(IEnumerable<Cut> cuts)=>
        cuts.Where(c=>excluded.Contains(c.Name)).Select(c=>c.Name);

    // Store the displayed frame rather than the nominal EOF timestamp. Avoid
    // requesting a position at or beyond the end on the next player launch.
    internal static double Bookmark(double position,double duration,bool atEnd,bool reverse)
    {
        if(!double.IsFinite(duration) || duration<=0)return 0;
        if(atEnd && reverse)return 0;
        if(!double.IsFinite(position) || position<0)return 0;
        return position<duration ? position : Math.Max(0,duration-.05);
    }
}

// In-memory, non-destructive source list. The existing per-recording sidecars
// remain authoritative. The assembly is session-local; independent exports are source-local.
internal sealed class RecordingSession
{
    private readonly Clip[] sources;
    private readonly RecordingViewState[] views;
    internal IReadOnlyList<Clip> Sources { get; }
    internal SessionAssembly Assembly { get; }
    internal RecordingSession(IEnumerable<Clip> selected)
    {
        sources=selected.ToArray();
        if(!Supports(sources))throw new ArgumentException("Select at least two distinct MKV, MP4 or standalone VOB recordings.");
        Sources=Array.AsReadOnly(sources);
        Assembly=new SessionAssembly(Sources);
        views=sources.Select(_=>new RecordingViewState()).ToArray();
    }
    internal RecordingViewState View(int index)=>views[index];
    internal void Remember(int index,RecordingViewState view)=>views[index]=view;

    internal static bool SupportedContainer(string path)
    {
        string extension=Path.GetExtension(path);
        return extension.Equals(".mkv",StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".mp4",StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".vob",StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Supports(IReadOnlyList<Clip> clips) =>
        clips.Count>=2 && clips.All(c=>SupportedContainer(c.FullPath))
        && clips.Select(c=>Path.GetFullPath(c.FullPath)).Distinct(StringComparer.OrdinalIgnoreCase).Count()==clips.Count;

    internal Clip? ProtectedSource(string destination)=>
        sources.FirstOrDefault(c=>RangeExport.MatchesSource(c.FullPath,destination));
}
