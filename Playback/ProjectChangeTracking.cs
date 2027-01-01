using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Studio;

// Compare actual saved edits and effective editor choices. The position,
// selected range (except a specific WAV patch), duration probes, monitor
// settings, waveform/cache and theme are deliberately not inputs.
internal static class ProjectChangeTracking
{
    internal static string Stamp(IEnumerable<Cut> ranges,Restoration defaults,LegacyAudioPlan plan,
        IEnumerable<string> excluded,object audio,object output)=>
        JsonSerializer.Serialize(new
        {
            Ranges=ranges.ToArray(),Defaults=defaults,AudioSections=plan,
            Excluded=excluded.OrderBy(s=>s,StringComparer.OrdinalIgnoreCase).ToArray(),
            Audio=audio,Output=output
        });
}

// Baselines are per recording and survive source switches. A never-visited
// recording is clean by definition; a failed state read is never clean.
internal sealed class ProjectSessionChanges
{
    private readonly Dictionary<int,string> baseline=new();
    private readonly Dictionary<int,string?> current=new();
    private string assemblyBaseline="";
    internal bool Initialized(int index)=>baseline.ContainsKey(index);
    internal void Initialize(int index,string? stamp)
    {
        if(stamp!=null)baseline.TryAdd(index,stamp);
        current[index]=stamp;
    }
    internal void Observe(int index,string? stamp)=>current[index]=stamp;
    internal bool Dirty(string assembly)=>assembly!=assemblyBaseline ||
        current.Any(kv=>kv.Value==null || !baseline.TryGetValue(kv.Key,out var previous) || previous!=kv.Value);
    internal void Accept(string assembly)
    {
        foreach(var kv in current)
            if(kv.Value!=null)baseline[kv.Key]=kv.Value;
        assemblyBaseline=assembly;
    }
    internal void Remap(int[] oldIndices)
    {
        var oldBaseline=new Dictionary<int,string>(baseline);
        var oldCurrent=new Dictionary<int,string?>(current);
        baseline.Clear();current.Clear();
        for(int i=0;i<oldIndices.Length;i++)
        {
            if(oldBaseline.TryGetValue(oldIndices[i],out var b))baseline[i]=b;
            if(oldCurrent.TryGetValue(oldIndices[i],out var c))current[i]=c;
        }
    }
    internal void Reset(string assembly="")
    {
        baseline.Clear();current.Clear();assemblyBaseline=assembly;
    }
}
