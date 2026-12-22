using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record AudioCleanup(int High=0,int Low=0,int Hum=0,int Noise=0,
    bool Projector=false,bool Speech=false,bool Compress=false,bool Clicks=false)
{
    internal static readonly (string Name,AudioCleanup Settings)[] Presets=[
        ("Off",new()),
        ("Projector thump · after Movavi",new(100,Projector:true)),
        ("VHS hiss reduction",new(Low:12000,Noise:8)),
        ("Speech enhancement",new(80,Speech:true,Compress:true)),
        ("Electrical hum · 50 Hz",new(Hum:50)),
        ("Electrical hum · 60 Hz",new(Hum:60)),
        ("Music preservation · gentle rumble cut",new(35))
    ];
    internal bool Active=>this!=new AudioCleanup();
    internal string Chain(int rate)
    {
        if(!Active)return "";
        if(rate<8000 || High*2>=rate || Low*2>=rate)
            throw new InvalidDataException("Choose a cutoff below half the sample rate. Restoration requires at least 8 kHz.");
        var filters=new List<string>();
        if(Clicks)filters.Add("adeclick");
        if(High>0)filters.Add($"highpass=f={High}");
        if(Projector)filters.Add("equalizer=f=216.8:t=h:w=12:g=-10");
        if(Hum>0)foreach(int n in new[]{1,2,3})filters.Add($"bandreject=f={Hum*n}:t=h:w=3");
        if(Low>0)filters.Add($"lowpass=f={Low}");
        if(Noise>0)
        {
            // Flush the FFT tail and remove the two-hop processing delay at the input rate.
            int delay=2*(rate/80);
            filters.Add($"apad=pad_len={delay},afftdn=nr={Noise}:nf=-45,atrim=start_sample={delay},asetpts=N/SR/TB");
        }
        if(Speech)filters.Add("equalizer=f=2600:t=q:w=1:g=3");
        if(Compress)filters.Add("acompressor=threshold=0.125:ratio=2:attack=15:release=200:makeup=1.3");
        if(Speech || Compress)filters.Add("alimiter=limit=0.89125:level=0:latency=1");
        return string.Join(",",filters);
    }
}

internal sealed partial class RangeExport
{
    internal async Task<string> MeasureAudio(Clip input,double start,double duration,bool range,
        AudioCleanup cleanup,Action<ExportProgress> report,CancellationToken token)
    {
        Edits.CheckSource(input);
        var track=await TrackInfo.Read(probe,input.FullPath,log,token);
        if(track.Rate<=0 || duration<=0)throw new InvalidDataException("Choose a valid audio interval.");
        string chain=cleanup.Chain(track.Rate);
        var args=new List<string>{"-nostdin","-hide_banner","-nostats","-v","info","-xerror","-progress","pipe:1"};
        if(range)args.AddRange(["-ss",Seconds(start)]);
        args.AddRange(["-i",input.FullPath,"-map","0:a:0","-af",
            (range?"aresample=async=1:first_pts=0,apad,atrim=duration="+Seconds(duration)+",":"")+
            (chain==""?"":chain+",")+"loudnorm=print_format=json","-f","null","-"]);
        string data="";
        var clock=new ExportClock("Measuring loudness",duration,report);
        await Execute(ffmpeg,args,clock.Add,token,diagnostic:s=>data=s);
        Edits.CheckSource(input);
        int begin=data.LastIndexOf('{'),end=data.LastIndexOf('}');
        if(begin<0 || end<=begin)throw new InvalidDataException("No loudness measurement returned.");
        using var doc=JsonDocument.Parse(data[begin..(end+1)]);
        string Value(string key)=>doc.RootElement.GetProperty(key).ToString();
        return $"{Value("input_i")} LUFS integrated · {Value("input_lra")} LU range · {Value("input_tp")} dBTP true peak";
    }
}
