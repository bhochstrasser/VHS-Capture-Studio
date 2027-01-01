using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Studio;

// Immutable saved-range and effective-restoration snapshot. No media or
// sidecar is written by the assembly; reordering changes only this list.
internal sealed record AssemblyEntry(int SourceIndex,Clip Source,Cut Range,Restoration Look)
{
    internal string StaleReason(IReadOnlyList<Cut> current,Restoration defaults)
    {
        var saved=current.FirstOrDefault(c=>string.Equals(c.Name,Range.Name,StringComparison.OrdinalIgnoreCase));
        if(saved==null)return "Saved range no longer exists.";
        if(saved!=Range || saved.Effective(defaults)!=Look)return "Saved range or restoration changed.";
        return "";
    }
}

internal sealed record AssemblyRow(AssemblyEntry Entry,int Index,double Start,double End);

internal sealed class SessionAssembly
{
    private readonly IReadOnlyList<Clip> sources;
    private readonly List<AssemblyEntry> entries=new();
    internal SessionAssembly(IReadOnlyList<Clip> sources)=>this.sources=sources;
    internal int Count=>entries.Count;
    internal double Total=>entries.Sum(e=>e.Range.End-e.Range.Start);
    internal int Add(int sourceIndex,IEnumerable<Cut> saved,Restoration defaults,double duration)
    {
        if(sourceIndex<0 || sourceIndex>=sources.Count)throw new ArgumentOutOfRangeException(nameof(sourceIndex));
        if(!double.IsFinite(duration) || duration<=0)throw new InvalidDataException("Source duration is unavailable.");
        var batch=saved.ToArray();
        Edits.Validate(batch,duration);
        defaults.Validate();
        var additions=batch.Where(c=>!entries.Any(e=>e.SourceIndex==sourceIndex &&
            string.Equals(e.Range.Name,c.Name,StringComparison.OrdinalIgnoreCase)))
            .Select(c=>new AssemblyEntry(sourceIndex,sources[sourceIndex],c,c.Effective(defaults))).ToArray();
        entries.AddRange(additions);
        return additions.Length;
    }
    internal void Restore(IEnumerable<AssemblyEntry> snapshots)
    {
        var restored=snapshots.ToArray();
        var names=new HashSet<(int,string)>();
        foreach(var entry in restored)
        {
            if(entry.SourceIndex<0 || entry.SourceIndex>=sources.Count ||
                !ReferenceEquals(entry.Source,sources[entry.SourceIndex]))
                throw new InvalidDataException("Assembly entry does not match its source.");
            entry.Range.Validate(entry.Source.Seconds>0?entry.Source.Seconds:double.MaxValue);
            entry.Look.Validate();
            if(!names.Add((entry.SourceIndex,entry.Range.Name.ToUpperInvariant())))
                throw new InvalidDataException("Duplicate assembly entry.");
        }
        entries.Clear();
        entries.AddRange(restored);
    }
    internal AssemblyRow[] Rows()
    {
        var rows=new AssemblyRow[entries.Count];
        double elapsed=0;
        for(int i=0;i<entries.Count;i++)
        {
            var entry=entries[i];
            double end=elapsed+(entry.Range.End-entry.Range.Start);
            rows[i]=new(entry,i,elapsed,end);
            elapsed=end;
        }
        return rows;
    }
    internal bool Move(int from,int to)
    {
        if(from<0 || to<0 || from>=Count || to>=Count || from==to)return false;
        var entry=entries[from];
        entries.RemoveAt(from);
        entries.Insert(to,entry);
        return true;
    }
    internal bool RemoveAt(int index)
    {
        if(index<0 || index>=Count)return false;
        entries.RemoveAt(index);
        return true;
    }
    internal void Clear()=>entries.Clear();
}
