using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using static System.FormattableString;

namespace Studio;

internal static class Sequence
{
    internal static List<Cut> Split(List<Cut> cuts,int index,double at)
    {
        var list=new List<Cut>(cuts);
        var cut=list[index];
        if(!double.IsFinite(at) || at<=cut.Start || at>=cut.End)
            throw new InvalidDataException("Place the playhead between this range’s In and Out marks.");
        string stem=cut.Name[..Math.Min(135,cut.Name.Length)];
        int n=2;
        string name;
        do name=stem+"_"+n++; while(list.Any(x=>string.Equals(name,x.Name,StringComparison.OrdinalIgnoreCase)));
        list[index]=cut with{End=at};
        list.Insert(index+1,cut with{Name=name,Start=at});
        return list;
    }
    internal static List<Cut> Move(List<Cut> cuts,int index,int destination)
    {
        var list=new List<Cut>(cuts);
        var cut=list[index];
        list.RemoveAt(index);
        list.Insert(destination,cut);
        return list;
    }
}

internal sealed record Finishing(bool FadeIn=false,bool FadeOut=false,bool Normalize=false,int Offset=0,
    double InSeconds=1,double OutSeconds=1,double Between=0,bool Cross=false)
{
    // Edge 0 and edge N are the outer fades. Scale both ends of a short
    // segment proportionally, sharing the smaller allowance at a join.
    internal (double[] Edges,double Duration,bool Adjusted) Plan(Cut[] cuts)
    {
        int n=cuts.Length;
        if(n==0)return ([],0,false);
        double[] edges=new double[n+1];
        Array.Fill(edges,Cross?Between:Between/2);
        edges[0]=FadeIn?InSeconds:0;
        edges[n]=FadeOut?OutSeconds:0;
        var requested=(double[])edges.Clone();
        double total=0;
        for(int i=0;i<n;i++)
        {
            double seconds=cuts[i].End-cuts[i].Start;
            total+=seconds;
            double need=requested[i]+requested[i+1];
            if(need<=0)continue;
            double scale=Math.Min(1,seconds/need);
            for(int j=i;j<=i+1;j++)
                edges[j]=Math.Min(edges[j],requested[j]*scale);
        }
        if(Cross)for(int i=1;i<n;i++)total-=edges[i];
        return (edges,total,!edges.SequenceEqual(requested));
    }

    public string Effects(double seconds,bool audio,double? opening=null,double? closing=null)
    {
        var f=new List<string>();
        if(audio)
        {
            if(Offset is <-5000 or >5000)throw new InvalidDataException("Offset must be within ±5000 ms.");
            if(Offset>0)f.Add($"adelay={Offset}:all=1");
            if(Offset<0)f.Add(Invariant($"atrim=start={-Offset/1000d},asetpts=PTS-STARTPTS,apad=whole_dur={seconds}"));
            // Flush the loudness filter even when the finished join is shorter
            // than its analysis window. Never publish the extra silence.
            if(Normalize)f.Add(Invariant($"apad=pad_dur=3,loudnorm=I=-16:TP=-1.5:LRA=11,aresample=48000,atrim=duration={seconds:0.######}"));
        }
        string fade=audio?"afade":"fade";
        double start=opening??(FadeIn?InSeconds:0), end=closing??(FadeOut?OutSeconds:0);
        if(start+end>seconds)
        {
            double factor=seconds/(start+end);
            start*=factor;
            end*=factor;
        }
        if(start>0)f.Add(Invariant($"{fade}=t=in:d={start:0.######}"));
        if(end>0)f.Add(Invariant($"{fade}=t=out:st={seconds-end:0.######}:d={end:0.######}"));
        return string.Join(",",f);
    }
}

internal sealed partial class RangeExport
{
    // Independent input seeks let ranges overlap or play in any order. Encode only once.
    internal static List<string> Joined(string path,Cut[] cuts,OutputKind kind,PlaybackInfo info, string output,Restoration defaults,Finishing finish,OutputSettings? options=null,int originalIndex=-1,string? primaryWave=null)
        =>JoinedCore(cuts.Select(_=>path).ToArray(),cuts,kind,info,output,cuts.Select(c=>c.Effective(defaults)).ToArray(),finish,options,originalIndex:originalIndex,primaryWave:primaryWave);

    // Session export has independently validated compatible source properties.
    // Pass the exact source and effective restoration for each ordered entry.
    private static List<string> JoinedCore(string[] paths,Cut[] cuts,OutputKind kind,PlaybackInfo info,string output,
        Restoration[] looks,Finishing finish,OutputSettings? options,bool session=false,int originalIndex=-1,string? primaryWave=null)
    {
        bool audio=info.Audio!="No audio stream",working=kind==OutputKind.Working;
        bool dual=audio && !working && originalIndex>=0;
        var source=info.Frame;
        if(cuts.Length<2 || !source.Known)throw new InvalidDataException("Joining needs two or more ranges and source dimensions.");
        var args=new List<string>{"-nostdin","-hide_banner","-loglevel","error","-xerror","-n","-progress","pipe:1","-filter_complex_threads","4"};
        var graph=new List<string>();
        var links="";
        if(working)finish=new();
        var (edges,total,_)=finish.Plan(cuts);
        bool blend=finish.Cross && finish.Between>0;
        var sizes=looks.Select(r=>working?source:Edges.Resolve(r,source).Output).ToArray();
        var canvas=sizes.All(s=>s==sizes[0])?sizes[0]:source;
        var mode=options?.Scan??ScanMode.Auto;
        double rate=info.SourceRate*(mode==ScanMode.Frame || (mode==ScanMode.Auto && info.Interlaced==false)?1:2);
        if(!working && (rate<=0 || rate>500))throw new InvalidDataException("Cannot determine joined video frame rate.");
        string fps=Math.Abs(rate-60000d/1001)<.001?"60000/1001":
            Math.Abs(rate-30000d/1001)<.001?"30000/1001":Seconds(rate);
        for(int i=0;i<cuts.Length;i++)
        {
            var c=cuts[i];
            c.Validate(session?double.MaxValue:info.Duration>0?info.Duration+.25:double.MaxValue);
            double duration=c.End-c.Start;

            string d=Seconds(duration);
            if(session)AssemblyWindow(args,paths[i],c);
            else args.AddRange(["-ss",Seconds(c.Start),"-t",d]);
            args.AddRange(["-i",paths[i]]);
            var v=new List<string>();
            var a=new List<string>{"aresample=async=1:first_pts=0"};
            if(session && IsVob(paths[i]))
            {
                v.Add(VobVideoStart(c));
                a.Add(VobAudioStart(c));
            }
            if(!working)
            {
                if(Deinterlace(info.Interlaced,mode) is {Length:>0} deint)v.Add(deint.Replace("fps=source_fps","fps="+fps));
                if(looks[i].Video(source) is {Length:>0} filters)v.Add(filters);
                if(audio && primaryWave==null && looks[i].Audio(sampleRate:info.AudioRate,includeCleanup:true) is {Length:>0} sound)a.Add(sound);
                if(sizes[i]!=canvas)
                {
                    double ratio=sizes[i].Aspect/canvas.Aspect;
                    int w=2*(int)Math.Round(canvas.Width*Math.Min(1,ratio)/2);
                    int h=2*(int)Math.Round(canvas.Height*Math.Min(1,1/ratio)/2);
                    v.Add($"settb=AVTB,scale={w}:{h},pad={canvas.Width}:{canvas.Height}:(ow-iw)/2:(oh-ih)/2:black");
                }
                v.Add(Invariant($"setsar={canvas.Aspect*canvas.Height/canvas.Width:0.############}:max=10000,format=yuv420p"));
            }
            if(session && working)
                v.Add(Invariant($"setsar={source.Aspect*source.Height/source.Width:0.############}:max=10000,format={info.PixelFormat}"));
            if(audio && primaryWave==null && (session || (!working && looks.Any(r=>r.StereoMapping))))
            {
                // A channel mapping override can expand mono to stereo. Make
                // every MP4 input use the same layout; lossless retains layout.
                bool stereo=info.AudioChannels==2 || (!working && looks.Any(r=>r.StereoMapping));
                string layout=stereo?"stereo":"mono";
                a.Add(session?$"aformat=sample_rates={info.AudioRate}:channel_layouts={layout}":$"aformat=channel_layouts={layout}");
            }
            v.Add("trim=duration="+d+",setpts=PTS-STARTPTS");
            if(blend)
            {
                // Give xfade a common clock and enough frames at seek boundaries.
                v.Add($"fps={fps},tpad=stop_mode=clone:stop_duration=1,trim=duration={d},setpts=PTS-STARTPTS,fps={fps}");
                a.Add("aresample=48000");
            }
            else if(finish.Between>0)
            {
                double incoming=i==0?0:edges[i], outgoing=i==cuts.Length-1?0:edges[i+1];
                var dip=new Finishing();
                v.Add(dip.Effects(duration,false,incoming,outgoing));
                a.Add(dip.Effects(duration,true,incoming,outgoing));
            }
            graph.Add($"[{i}:V:0]"+string.Join(",",v)+$"[v{i}]");
            links+=$"[v{i}]";
            if(audio)
            {
                a.Add($"apad=whole_dur={d},atrim=duration={d},asetpts=PTS-STARTPTS");
                graph.Add($"[{(primaryWave==null?i:i+cuts.Length)}:a:0]"+string.Join(",",a)+$"[a{i}]");
                links+=$"[a{i}]";
                if(dual)
                {
                    graph.Add($"[{i}:a:{originalIndex}]aresample=async=1:first_pts=0,"+
                        (blend?"aresample=48000,":"")+$"apad=whole_dur={d},atrim=duration={d},asetpts=PTS-STARTPTS[raw{i}]");
                    links+=$"[raw{i}]";
                }
            }
        }
        if(blend)
        {
            double elapsed=cuts[0].End-cuts[0].Start;
            string video="v0",sound="a0",raw="raw0";
            for(int i=1;i<cuts.Length;i++)
            {
                double overlap=edges[i];
                if(overlap*rate<1)throw new InvalidDataException("Range too short for a crossfade. Extend the range or disable transitions.");
                elapsed-=overlap;
                string nv=i==cuts.Length-1?"video":"mixv"+i;
                string na=i==cuts.Length-1?"audio":"mixa"+i;
                graph.Add($"[{video}][v{i}]xfade=transition=fade:duration={Seconds(overlap)}:offset={Seconds(Math.Max(0,elapsed))},fps={fps}[{nv}]");
                if(audio)graph.Add($"[{sound}][a{i}]acrossfade=d={Seconds(overlap)}[{na}]");
                if(dual)
                {
                    string nr=i==cuts.Length-1?"original":"mixraw"+i;
                    graph.Add($"[{raw}][raw{i}]acrossfade=d={Seconds(overlap)}[{nr}]");
                    raw=nr;
                }
                video=nv;
                sound=na;
                elapsed+=cuts[i].End-cuts[i].Start;
            }
        }
        else graph.Add(links+$"concat=n={cuts.Length}:v=1:a={(dual?2:audio?1:0)}[video]"+(audio?"[audio]":"")+(dual?"[original]":""));
        string Map(string name,bool sound)
        {
            var fx=working?"":finish.Effects(total,sound,edges[0],edges[^1]);
            if(!working && !sound)fx="fps="+fps+(fx==""?"":","+fx);
            if(fx=="")return $"[{name}]";
            graph.Add($"[{name}]"+fx+$"[{name}fx]");
            return $"[{name}fx]";
        }
        var videoMap=Map("video",false);
        var audioMap=audio?Map("audio",true):"";
        if(primaryWave!=null)
            foreach(var c in cuts)
                args.AddRange(["-ss",Seconds(c.Start),"-t",Seconds(c.End-c.Start),"-i",primaryWave]);
        args.AddRange(["-filter_complex",string.Join(";",graph),"-map",videoMap]);
        if(audio)args.AddRange(["-map",audioMap]);
        if(dual)
        {
            args.AddRange(["-map","[original]"]);
            LabelDualAudio(args,true);
        }
        // Each lossless assembly input already has its own bounded seek and
        // trim. Concat can round segment endpoints up to a frame boundary,
        // so capping the aggregate duration can discard the last selected frame.
        // Keep the source's nominal frame clock explicit without an fps filter.
        if(session && working)
            args.AddRange(["-enc_time_base:v",Invariant($"1/{info.SourceRate:R}")]);
        else args.AddRange(["-t",Seconds(total)]);
        args.AddRange(["-map_chapters","-1","-map_metadata","-1","-fps_mode",working?"passthrough":"cfr"]);
        AddEncoder(args,kind,options);
        if(session && working)args.AddRange(["-pix_fmt",info.PixelFormat]);
        args.Add(output);
        return args;
    }
}
