using System;
using System.Collections.Generic;
using System.Linq;

namespace Studio;

internal sealed record EditState(Cut[] Saved,int Index,Cut Draft,bool Dirty,bool DefaultMarkOut=false);

// A label belongs to the action, not the snapshot. Carry it to the
// opposite stack only after persistence succeeds.
internal sealed class NamedHistory<T>(int capacity=int.MaxValue)
{
    private readonly List<(T State,string Label)> past=new(),future=new();
    public string? UndoLabel=>past.Count==0?null:past[^1].Label;
    public string? RedoLabel=>future.Count==0?null:future[^1].Label;
    public bool CanUndo=>UndoLabel!=null;
    public bool CanRedo=>RedoLabel!=null;
    public void Clear(){past.Clear();future.Clear();}
    public void Remember(T before,string label)
    {
        if(past.Count==capacity)past.RemoveAt(0);
        past.Add((before,label));future.Clear();
    }
    public T Peek(bool redo)=>(redo?future:past)[^1].State;
    public T Move(bool redo,T current,Action<T> persist)
    {
        var from=redo?future:past;
        var to=redo?past:future;
        var entry=from[^1];
        persist(entry.State);
        from.RemoveAt(from.Count-1);
        to.Add((current,entry.Label));
        return entry.State;
    }
}

internal sealed class EditorHistory
{
    private readonly NamedHistory<EditState> entries=new(10);
    public bool CanUndo=>entries.CanUndo;
    public bool CanRedo=>entries.CanRedo;
    public string? UndoLabel=>entries.UndoLabel;
    public string? RedoLabel=>entries.RedoLabel;
    public void Clear()=>entries.Clear();
    public void Remember(EditState before,string label="Edit range")=>entries.Remember(before,label);
    public EditState Move(bool redo,EditState current,Action<List<Cut>> persist)=>
        entries.Move(redo,current,result=>{if(!result.Saved.SequenceEqual(current.Saved))persist(result.Saved.ToList());});
}

internal sealed record ClipOrder(string Column,bool Descending) : System.Collections.IComparer
{
    public int Compare(object? left,object? right)
    {
        var a=(Clip)left!;
        var b=(Clip)right!;
        if(Column=="Length" && (a.Seconds>0)!=(b.Seconds>0))return a.Seconds>0?-1:1;
        int n=Column switch
        {
            "Size"=>a.Bytes.CompareTo(b.Bytes),
            "Modified"=>a.Modified.CompareTo(b.Modified),
            "Length"=>a.Seconds.CompareTo(b.Seconds),
            _=>StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name)
        };
        return n==0?StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name):Descending?-n:n;
    }
}
