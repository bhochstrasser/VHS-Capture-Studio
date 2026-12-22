using System;
using System.Collections.Generic;

namespace Studio;

// Step through red marks in timeline order, independent of pixel width or seek latency.
internal sealed class ClipNavigation
{
    internal readonly record struct Mark(double Time,string Channel);
    private readonly List<Mark> marks=new();
    private readonly double start;
    internal int Count=>marks.Count;
    internal int Index {get;private set;}=-1;
    internal double SeekTime=>Math.Max(start,marks[Index].Time-2);

    internal ClipNavigation(ClippingScan scan)
    {
        start=scan.Start;
        var left=scan.Left.Bins;
        var right=scan.Right.Bins;
        int l=0,r=0;
        while(l<left.Count || r<right.Count)
        {
            int a=l<left.Count?left[l].First:int.MaxValue;
            int b=r<right.Count?right[r].First:int.MaxValue;
            string channel=!scan.Stereo?"Mono":a==b?"L + R":a<b?"L":"R";
            marks.Add(new(start+Math.Min(a,b)/100d,channel));
            if(a<=b)l++;
            if(b<=a)r++;
        }
    }

    internal void Reset()=>Index=-1;
    internal Mark Move(double playhead,bool forward)
    {
        if(Count==0)throw new InvalidOperationException("No clipping marks.");
        if(Index<0)
        {
            Index=forward ? marks.FindIndex(m=>m.Time>=playhead) : marks.FindLastIndex(m=>m.Time<=playhead);
            if(Index<0)Index=forward?0:Count-1;
        }
        else Index=(Index+(forward?1:Count-1))%Count;
        return marks[Index];
    }

    internal static string Elapsed(TimeSpan span)=>span.TotalHours>=1?
        $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}":$"{span.Minutes:00}:{span.Seconds:00}";
}
