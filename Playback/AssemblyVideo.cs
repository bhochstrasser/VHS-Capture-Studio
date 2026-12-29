using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static System.FormattableString;

namespace Studio;

// Assembly-only output choices; do not change single-recording export presets.
internal enum AssemblyCadence { Auto, NtscField, NtscFrame, PalField, PalFrame, Film, Fps24, Fps30, Fps60 }
internal enum AssemblyCanvas { Auto, SdSquare, SdNtsc, Hd720, Hd1080 }
internal sealed record AssemblyVideoOutput(AssemblyCadence Cadence=AssemblyCadence.Auto,AssemblyCanvas Canvas=AssemblyCanvas.Auto);

internal sealed record AssemblyVideoPlan(FrameSize Canvas,double Rate,string Fps,long[] Frames,int AudioRate,int AudioChannels)
{
    internal long TotalFrames=>Frames.Sum();
    internal string FormatLabel=>Canvas.Label+Invariant($" · {Rate:0.###}p");

    // Retain the existing compatible-source Auto path unchanged.
    internal static bool NeedsNormalization(AssemblyInput[] input,AssemblyVideoOutput? options)
    {
        options??=new();
        var first=input[0].Info;
        return options!=new AssemblyVideoOutput() || input.Any(i=>
            i.Info.Frame.Width!=first.Frame.Width || i.Info.Frame.Height!=first.Frame.Height ||
            Math.Abs(i.Info.Frame.Aspect-first.Frame.Aspect)>.0001 ||
            Math.Abs(i.Info.SourceRate-first.SourceRate)>.001 || i.Info.Interlaced!=first.Interlaced);
    }

    internal static AssemblyVideoPlan Resolve(AssemblyInput[] input,AssemblyVideoOutput? options)
    {
        options??=new();
        if(!Enum.IsDefined(options.Cadence) || !Enum.IsDefined(options.Canvas))
            throw new InvalidDataException("Choose a valid assembly output format.");
        double rate=options.Cadence switch
        {
            AssemblyCadence.Auto=>input.Max(i=>i.Info.SourceRate*(i.Info.Interlaced==true?2:1)),
            AssemblyCadence.NtscField=>60000d/1001,AssemblyCadence.NtscFrame=>30000d/1001,
            AssemblyCadence.PalField=>50,AssemblyCadence.PalFrame=>25,AssemblyCadence.Film=>24000d/1001,
            AssemblyCadence.Fps24=>24,AssemblyCadence.Fps30=>30,AssemblyCadence.Fps60=>60,
            _=>throw new InvalidDataException("Unknown assembly cadence.")
        };
        rate=Math.Round(rate,6);
        string fps=Invariant($"{rate:0.######}");
        foreach(var (n,d) in new[]{(24000,1001),(30000,1001),(60000,1001),(120000,1001)})
            if(Math.Abs(rate-(double)n/d)<.001){rate=(double)n/d;fps=$"{n}/{d}";break;}
        if(!double.IsFinite(rate) || rate<1 || rate>500)throw new InvalidDataException("Cannot determine an assembly output cadence. Choose an explicit frame rate.");
        var first=Edges.Resolve(input[0].Entry.Look,input[0].Info.Frame).Output;
        var canvas=options.Canvas switch
        {
            AssemblyCanvas.Auto=>new FrameSize(first.Width/2*2,first.Height/2*2,first.Aspect),
            AssemblyCanvas.SdSquare=>new FrameSize(640,480,4d/3),
            AssemblyCanvas.SdNtsc=>new FrameSize(720,480,4d/3),
            AssemblyCanvas.Hd720=>new FrameSize(1280,720,16d/9),
            AssemblyCanvas.Hd1080=>new FrameSize(1920,1080,16d/9),
            _=>throw new InvalidDataException("Unknown assembly canvas.")
        };
        if(canvas.Width is <2 or >8192 || canvas.Height is <2 or >8192 ||
            !double.IsFinite(canvas.Aspect) || canvas.Aspect<=0)
            throw new InvalidDataException("Choose a supported assembly canvas.");
        // Round cumulative cuts to output frame boundaries, avoiding accumulated drift.
        var frames=new long[input.Length];
        double elapsed=0;long previous=0;
        for(int i=0;i<input.Length;i++)
        {
            elapsed+=input[i].Entry.Range.End-input[i].Entry.Range.Start;
            long end=(long)Math.Round(elapsed*rate,MidpointRounding.AwayFromZero);
            frames[i]=end-previous;previous=end;
            if(frames[i]<1)throw new InvalidDataException($"Range '{input[i].Entry.Range.Name}' is shorter than one output frame. Extend it or select a higher cadence.");
        }
        var info=input[0].Info;
        bool audio=info.Audio!="No audio stream";
        return new(canvas,rate,fps,frames,audio?info.AudioRate:0,
            audio?(info.AudioChannels==2 || input.Any(i=>i.Entry.Look.StereoMapping)?2:1):0);
    }

    internal static (int Width,int Height) Fit(FrameSize picture,FrameSize canvas)
    {
        double ratio=picture.Aspect/canvas.Aspect;
        int w=Math.Clamp(2*(int)Math.Round(canvas.Width*Math.Min(1,ratio)/2),2,canvas.Width);
        int h=Math.Clamp(2*(int)Math.Round(canvas.Height*Math.Min(1,1/ratio)/2),2,canvas.Height);
        return(w,h);
    }

    internal void Verify(PlaybackInfo result)
    {
        if(result.Frame.Width!=Canvas.Width || result.Frame.Height!=Canvas.Height ||
            Math.Abs(result.Frame.Aspect-Canvas.Aspect)>.001 || result.Interlaced!=false ||
            Math.Abs(result.SourceRate-Rate)>.001 || result.PixelFormat!="yuv420p" ||
            result.AudioRate!=AudioRate || result.AudioChannels!=AudioChannels)
            throw new InvalidDataException("Normalized assembly output does not match the planned progressive format.");
    }
}

internal sealed partial class RangeExport
{
    private static List<string> NormalizedAssemblyArguments(AssemblyInput[] input,OutputKind kind,string output,
        OutputSettings? options,AssemblyVideoPlan plan,AssemblyFinishPlan? finish=null)
    {
        var args=new List<string>{"-nostdin","-hide_banner","-loglevel","error","-xerror","-n","-progress","pipe:1","-filter_complex_threads","4"};
        var graph=new List<string>();
        string links="";
        bool audio=plan.AudioChannels>0;
        for(int i=0;i<input.Length;i++)
        {
            var item=input[i];var info=item.Info;var cut=item.Entry.Range;var look=item.Entry.Look;
            string sourceDuration=Seconds(cut.End-cut.Start),duration=Seconds(plan.Frames[i]/plan.Rate);
            string path=item.Entry.Source.FullPath;
            AssemblyWindow(args,path,cut);
            args.AddRange(["-i",path]);
            var v=new List<string>();
            if(IsVob(path))v.Add(VobVideoStart(cut));
            if(info.Interlaced==true)v.Add("bwdif=mode=send_field:parity=auto:deint=all");
            if(look.Video(info.Frame) is {Length:>0} filters)v.Add(filters);
            var size=Edges.Resolve(look,info.Frame).Output;
            var (w,h)=AssemblyVideoPlan.Fit(size,plan.Canvas);
            if(w!=size.Width || h!=size.Height)v.Add($"scale={w}:{h}");
            if(w!=plan.Canvas.Width || h!=plan.Canvas.Height)
                v.Add($"pad={plan.Canvas.Width}:{plan.Canvas.Height}:(ow-iw)/2:(oh-ih)/2:black");
            v.Add(Invariant($"setsar={plan.Canvas.Aspect*plan.Canvas.Height/plan.Canvas.Width:0.############}:max=10000,format=yuv420p,setfield=prog"));
            v.Add($"trim=duration={sourceDuration},setpts=PTS-STARTPTS,fps={plan.Fps}:start_time=0");
            // Permit only a short boundary extension for rounding/input seek latency.
            // A truncated source still fails the final exact planned-frame check.
            v.Add($"tpad=stop_mode=clone:stop_duration={Seconds(Math.Max(2/info.SourceRate,2/plan.Rate))},trim=end_frame={plan.Frames[i]},setpts=PTS-STARTPTS");
            if(finish?.Dip==true)
                AssemblyFinishPlan.VideoFades(v,plan.Frames[i],i==0?0:finish.Edges[i],i==input.Length-1?0:finish.Edges[i+1]);
            // xfade requires identical constant frame rates, time bases and pixel
            // formats. fps after setpts refreshes the filter link's cadence.
            if(finish?.Cross==true)
                v.Add($"format=yuv444p,settb=expr=1/({plan.Fps}),setpts=N,fps={plan.Fps}");
            graph.Add($"[{i}:V:0]"+string.Join(",",v)+$"[v{i}]");links+=$"[v{i}]";
            if(audio)
            {
                var a=new List<string>{"aresample=async=1:first_pts=0"};
                if(IsVob(path))a.Add(VobAudioStart(cut));
                if(look.Audio(sampleRate:info.AudioRate,includeCleanup:true) is {Length:>0} sound)a.Add(sound);
                a.Add($"aformat=sample_rates={plan.AudioRate}:channel_layouts={(plan.AudioChannels==2?"stereo":"mono")}");
                a.Add(finish==null?$"apad=whole_dur={duration},atrim=duration={duration},asetpts=PTS-STARTPTS":finish.AudioWindow(plan.Frames[i]));
                if(finish?.Dip==true)
                    finish.AudioFades(a,plan.Frames[i],i==0?0:finish.Edges[i],i==input.Length-1?0:finish.Edges[i+1]);
                graph.Add($"[{i}:a:0]"+string.Join(",",a)+$"[a{i}]");links+=$"[a{i}]";
            }
        }
        string videoLink="joined",audioLink="audio";
        if(finish?.Cross==true)
        {
            long elapsed=plan.Frames[0];
            videoLink="v0";audioLink="a0";
            for(int i=1;i<input.Length;i++)
            {
                long overlap=finish.Edges[i];
                long offset=elapsed-overlap;
                graph.Add($"[{videoLink}][v{i}]xfade=transition=fade:duration={Seconds(overlap/plan.Rate)}:offset={Seconds(offset/plan.Rate)},fps={plan.Fps}[mixv{i}]");
                if(audio)graph.Add($"[{audioLink}][a{i}]acrossfade=ns={finish.Samples(overlap)}:c1=tri:c2=tri[mixa{i}]");
                videoLink=$"mixv{i}";audioLink=$"mixa{i}";
                elapsed=offset+plan.Frames[i];
            }
        }
        else
        {
            if(finish!=null && audio)audioLink="joinedAudio";
            graph.Add(links+$"concat=n={input.Length}:v=1:a={(audio?1:0)}[joined]"+(audio?$"[{audioLink}]":""));
        }
        // Retain the exact planned frame clock; do NOT pad/trim the final
        // picture to hide missing frames. Export verifies the actual count.
        var finalVideo=new List<string>{$"settb=expr=1/({plan.Fps})","setpts=N"};
        if(finish!=null)
        {
            if(finish.Cross)finalVideo.Add("format=yuv420p");
            AssemblyFinishPlan.VideoFades(finalVideo,finish.TotalFrames,finish.Edges[0],finish.Edges[^1]);
        }
        graph.Add($"[{videoLink}]"+string.Join(",",finalVideo)+"[video]");
        if(finish!=null && audio)
        {
            var finalAudio=new List<string>();
            if(finish.Options.Offset>0)finalAudio.Add($"adelay={finish.Options.Offset}:all=1");
            if(finish.Options.Offset<0)finalAudio.Add($"atrim=start_sample={(long)Math.Round(-finish.Options.Offset/1000d*plan.AudioRate)},asetpts=N/SR/TB");
            finalAudio.Add(finish.AudioWindow(finish.TotalFrames));
            if(finish.Options.Normalize)
            {
                // Flush the loudness analysis on short assemblies and remove
                // the extra silence. Preserve the planned sample rate/layout.
                finalAudio.Add($"apad=pad_dur=3,loudnorm=I=-16:TP=-1.5:LRA=11,aresample={plan.AudioRate}");
                finalAudio.Add($"aformat=sample_rates={plan.AudioRate}:channel_layouts={(plan.AudioChannels==2?"stereo":"mono")}");
                finalAudio.Add(finish.AudioWindow(finish.TotalFrames));
            }
            finish.AudioFades(finalAudio,finish.TotalFrames,finish.Edges[0],finish.Edges[^1]);
            graph.Add($"[{audioLink}]"+string.Join(",",finalAudio)+"[audio]");
        }
        args.AddRange(["-filter_complex",string.Join(";",graph),"-map","[video]"]);
        if(audio)args.AddRange(["-map","[audio]"]);
        args.AddRange(["-r",plan.Fps,"-map_chapters","-1","-map_metadata","-1","-fps_mode","cfr"]);
        AddEncoder(args,kind,options);
        args.Add(output);return args;
    }
}
