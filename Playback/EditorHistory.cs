using System;
using System.Collections.Generic;
using System.Linq;

namespace Studio;

internal sealed record EditState(Cut[] Saved,int Index,Cut Draft,bool Dirty,bool DefaultMarkOut=false);

internal sealed class EditorHistory
{
    private readonly List<EditState> past=new(), future=new();
    public bool CanUndo=>past.Count>0;
    public bool CanRedo=>future.Count>0;
    public void Clear(){past.Clear();future.Clear();}
    public void Remember(EditState before)
    {
        if(past.Count==10)past.RemoveAt(0);
        past.Add(before);
        future.Clear();
    }

    // Commit the restored list before changing history so a failed write is retryable.
    public EditState Move(bool redo, EditState current,Action<List<Cut>> persist)
    {
        var from=redo?future:past;
        var to=redo?past:future;
        var result=from[^1];
        if(!result.Saved.SequenceEqual(current.Saved))persist(result.Saved.ToList());
        from.RemoveAt(from.Count-1);
        to.Add(current);
        return result;
    }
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
