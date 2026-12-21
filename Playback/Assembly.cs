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

internal sealed record Finishing(bool FadeIn=false,bool FadeOut=false,bool Normalize=false,int Offset=0)
{
    public string Effects(double seconds,bool audio)
    {
        var f=new List<string>();
        if(audio)
        {
            if(Offset is <-5000 or >5000)throw new InvalidDataException("Offset must be within ±5000 ms.");
            if(Offset>0)f.Add($"adelay={Offset}:all=1");
            if(Offset<0)f.Add(Invariant($"atrim=start={-Offset/1000d},asetpts=PTS-STARTPTS,apad=whole_dur={seconds}"));
            if(Normalize)f.Add("loudnorm=I=-16:TP=-1.5:LRA=11,aresample=48000");
        }
        string fade=audio?"afade":"fade";
        double d=Math.Min(seconds/2,1);
        if(FadeIn)f.Add(Invariant($"{fade}=t=in:d={d}"));
        if(FadeOut)f.Add(Invariant($"{fade}=t=out:st={seconds-d}:d={d}"));
        return string.Join(",",f);
    }
}

internal sealed partial class RangeExport
{
    // Independent input seeks let ranges overlap or play in any order. Encode only once.
    internal static List<string> Joined(string path,Cut[] cuts,OutputKind kind,PlaybackInfo info, string output,Restoration defaults,Finishing finish,OutputSettings? options=null)
    {
        bool audio=info.Audio!="No audio stream",working=kind==OutputKind.Working;
        var source=info.Frame;
        if(cuts.Length<2 || !source.Known)throw new InvalidDataException("Joining needs two or more ranges and source dimensions.");
        var args=new List<string>{"-nostdin","-hide_banner","-loglevel","error","-xerror","-n","-progress","pipe:1","-filter_complex_threads","4"};
        var graph=new List<string>();
        var links="";
        double total=0;
        var looks=cuts.Select(c=>c.Effective(defaults)).ToArray();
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
            c.Validate(info.Duration>0?info.Duration+.25:double.MaxValue);
            double duration=c.End-c.Start;
            total+=duration;
            string d=Seconds(duration);
            args.AddRange(["-ss",Seconds(c.Start),"-t",d,"-i",path]);
            var v=new List<string>();
            var a=new List<string>{"aresample=async=1:first_pts=0"};
            if(!working)
            {
                if(Deinterlace(info.Interlaced,mode) is {Length:>0} deint)v.Add(deint.Replace("fps=source_fps","fps="+fps));
                if(looks[i].Video(source) is {Length:>0} filters)v.Add(filters);
                if(looks[i].Audio() is {Length:>0} sound)a.Add(sound);
                if(sizes[i]!=canvas)
                {
                    double ratio=sizes[i].Aspect/canvas.Aspect;
                    int w=2*(int)Math.Round(canvas.Width*Math.Min(1,ratio)/2);
                    int h=2*(int)Math.Round(canvas.Height*Math.Min(1,1/ratio)/2);
                    v.Add($"settb=AVTB,scale={w}:{h},pad={canvas.Width}:{canvas.Height}:(ow-iw)/2:(oh-ih)/2:black");
                }
                v.Add(Invariant($"setsar={canvas.Aspect*canvas.Height/canvas.Width:0.############}:max=10000,format=yuv420p"));
            }
            v.Add("trim=duration="+d+",setpts=PTS-STARTPTS");
            graph.Add($"[{i}:V:0]"+string.Join(",",v)+$"[v{i}]");
            links+=$"[v{i}]";
            if(audio)
            {
                a.Add($"apad=whole_dur={d},atrim=duration={d},asetpts=PTS-STARTPTS");
                graph.Add($"[{i}:a:0]"+string.Join(",",a)+$"[a{i}]");
                links+=$"[a{i}]";
            }
        }
        graph.Add(links+$"concat=n={cuts.Length}:v=1:a={(audio?1:0)}[video]"+(audio?"[audio]":""));
        string Map(string name,bool sound)
        {
            var fx=working?"":finish.Effects(total,sound);
            if(!working && !sound)fx="fps="+fps+(fx==""?"":","+fx);
            if(fx=="")return $"[{name}]";
            graph.Add($"[{name}]"+fx+$"[{name}fx]");
            return $"[{name}fx]";
        }
        var videoMap=Map("video",false);
        var audioMap=audio?Map("audio",true):"";
        args.AddRange(["-filter_complex",string.Join(";",graph),"-map",videoMap]);
        if(audio)args.AddRange(["-map",audioMap]);
        args.AddRange(["-t",Seconds(total),"-map_chapters","-1","-map_metadata","-1","-fps_mode",working?"passthrough":"cfr"]);
        AddEncoder(args,kind,options);
        args.Add(output);
        return args;
    }
}
