using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record AudioCleanup(int High=0,int Low=0,int Hum=0,int Noise=0,
    bool Projector=false,bool Speech=false,bool Compress=false,bool Clicks=false,
    int NoiseFloor=-45,int NoiseSmooth=0,bool TrackNoise=false)
{
    internal static readonly (string Name,AudioCleanup Settings)[] Presets=[
        ("Off",new()),
        ("Projector thump · after Movavi",new(100,Projector:true)),
        ("VHS hiss reduction",new(Low:12000,Noise:8)),
        ("Speech enhancement",new(80,Speech:true,Compress:true)),
        ("Electrical hum · 50 Hz",new(Hum:50)),
        ("Electrical hum · 60 Hz",new(Hum:60)),
        ("Music preservation · gentle rumble cut",new(35)),
        ("Broadband · gentle",new(Noise:6,NoiseFloor:-50,NoiseSmooth:5)),
        ("Broadband · balanced",new(Noise:12,NoiseFloor:-45,NoiseSmooth:8)),
        ("Broadband · strong",new(Noise:18,NoiseFloor:-40,NoiseSmooth:12))
    ];
    internal bool Active=>High>0 || Low>0 || Hum>0 || Noise>0 || Projector || Speech || Compress || Clicks;
    internal void ValidateNoise()
    {
        if(High is <0 or >200 || Low is <0 or >20000 || Hum is not (0 or 50 or 60) ||
            Noise is <0 or >24 || NoiseFloor is <-80 or >-20 || NoiseSmooth is <0 or >50)
            throw new InvalidDataException("Invalid broadband noise settings.");
    }
    internal string Label
    {
        get
        {
            foreach(var preset in Presets)if(preset.Settings==this)return preset.Name;
            return !Active?"Off":Noise>0?$"Custom · {Noise} dB noise reduction":"Custom filters";
        }
    }
    internal string Chain(int rate,bool preserveTimestamp=false)
    {
        ValidateNoise();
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
            string denoise=$"afftdn=nr={Noise}:nf={NoiseFloor}";
            if(NoiseSmooth>0)denoise+=$":gs={NoiseSmooth}";
            if(TrackNoise)denoise+=":tn=1";
            // Restored video must retain the original timestamp origin and source audio offset.
            // The legacy WAV workflows use a zero-based sample clock.
            filters.Add(preserveTimestamp
                ?$"asettb=1/sr,apad=pad_len={delay},{denoise},atrim=start_sample={delay},asettb=1/sr,asetpts=PTS-{delay}"
                :$"apad=pad_len={delay},{denoise},atrim=start_sample={delay},asetpts=N/SR/TB");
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
