using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Studio;

// Finishing is an assembly-local output choice. All visual edges are expressed
// on the normalized output frame clock, not on rounded source timestamps.
internal sealed record AssemblyFinishPlan(Finishing Options,long[] Edges,long TotalFrames,double Rate,int AudioRate,bool Adjusted)
{
    internal static bool Active(Finishing? f)=>f!=null &&
        (f.FadeIn || f.FadeOut || f.Between!=0 || f.Normalize || f.Offset!=0);
    internal bool Cross=>Options.Cross && Options.Between>0;
    internal bool Dip=>!Options.Cross && Options.Between>0;
    internal double Duration=>TotalFrames/Rate;
    internal long Samples(long frames)=>(long)Math.Round(frames/Rate*AudioRate,MidpointRounding.AwayFromZero);

    internal static AssemblyFinishPlan Resolve(AssemblyVideoPlan video,Finishing options)
    {
        static bool Valid(double seconds)=>double.IsFinite(seconds) && seconds>0 && seconds<=3;
        if(options.FadeIn && !Valid(options.InSeconds) || options.FadeOut && !Valid(options.OutSeconds) ||
            options.Between!=0 && !Valid(options.Between) || options.Offset is <-5000 or >5000)
            throw new InvalidDataException("Choose valid fade durations (up to 3 seconds) and audio offset (±5000 ms).");
        if(video.AudioChannels==0 && (options.Normalize || options.Offset!=0))
            throw new InvalidDataException("This assembly has no audio. Turn off audio normalization and set offset to zero.");
        long Frames(double seconds)=>seconds==0?0:Math.Max(1,(long)Math.Round(seconds*video.Rate,MidpointRounding.AwayFromZero));
        var requested=new long[video.Frames.Length+1];
        Array.Fill(requested,Frames(options.Cross?options.Between:options.Between/2));
        requested[0]=options.FadeIn?Frames(options.InSeconds):0;
        requested[^1]=options.FadeOut?Frames(options.OutSeconds):0;
        var edges=(long[])requested.Clone();
        // Shared joins shrink to the smaller neighboring allowance. Leave
        // at least one frame outside the fades for every nonempty range.
        for(int i=0;i<video.Frames.Length;i++)
        {
            long need=requested[i]+requested[i+1];
            if(need==0)continue;
            double scale=Math.Min(1,(video.Frames[i]-1)/(double)need);
            for(int j=i;j<=i+1;j++)edges[j]=Math.Min(edges[j],(long)Math.Floor(requested[j]*scale+1e-9));
        }
        if(edges.Where((n,i)=>requested[i]>0 && n==0).Any())
            throw new InvalidDataException("A range is too short for the selected fades at this cadence. Extend it, shorten the fade or disable it.");
        long total=video.TotalFrames-(options.Cross?edges.Skip(1).Take(edges.Length-2).Sum():0);
        var plan=new AssemblyFinishPlan(options,edges,total,video.Rate,video.AudioRate,!edges.SequenceEqual(requested));
        if(options.Offset!=0 && Math.Abs(options.Offset)/1000d>=plan.Duration)
            throw new InvalidDataException("Audio offset must be shorter than the finished assembly.");
        return plan;
    }

    internal static void VideoFades(List<string> filters,long frames,long opening,long closing)
    {
        if(opening>0)filters.Add($"fade=t=in:s=0:n={Math.Max(1,opening-1)}");
        if(closing>0)
            filters.Add($"fade=t=out:s={Math.Max(0,frames-Math.Max(2,closing))}:n={Math.Max(1,closing-1)}");
    }

    internal void AudioFades(List<string> filters,long frames,long opening,long closing)
    {
        if(opening>0)filters.Add($"afade=t=in:ss=0:ns={Math.Max(1,Samples(opening))}");
        if(closing>0)filters.Add($"afade=t=out:ss={Math.Max(0,Samples(frames)-Samples(closing))}:ns={Math.Max(1,Samples(closing))}");
    }

    internal string AudioWindow(long frames)=>$"apad=whole_len={Samples(frames)},atrim=end_sample={Samples(frames)},asetpts=N/SR/TB";
}
