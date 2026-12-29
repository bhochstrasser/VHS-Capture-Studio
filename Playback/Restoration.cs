using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using static System.FormattableString;

namespace Studio;

// Stable values for saved restoration presets and range overrides.
internal enum AudioMapping { Original=0, Left=1, Right=2, Mix=3, Swap=4, Silence=5 }

// Values are stored in UI units. No user-entered filter text is evaluated.
[method: System.Text.Json.Serialization.JsonConstructor]
internal sealed record Restoration(int Brightness=0,int Contrast=0,int Saturation=0,
    double Gamma=1,int Hue=0,int Sharpness=0,int Noise=0,int Left=0,int Right=0,
    int Top=0,int Bottom=0,double Gain=0,bool Limiter=false,EdgeMode Edge=EdgeMode.Crop,
    AudioMapping Mapping=AudioMapping.Original,int Temperature=0,int Tint=0,EqProfile? Eq=null,AudioCleanup? Cleanup=null,bool InheritMapping=false)
{
    // Old JSON has no Edge field and therefore uses Crop. Fresh editor defaults mask.
    public Restoration():this(Edge:EdgeMode.Mask){}
    public void Validate()
    {
        static bool BadEdge(int x)=>x<0 || x>48 || x%2!=0;
        if(!Enum.IsDefined(Mapping) || !Enum.IsDefined(Edge) || Math.Abs((long)Brightness)>50 || Math.Abs((long)Contrast)>100 || Math.Abs((long)Saturation)>100 ||
           !double.IsFinite(Gamma) || Gamma is <.5 or >2 || Hue is <-180 or >180 ||
           Temperature is <-100 or >100 || Tint is <-100 or >100 ||
           Sharpness is <0 or >10 || Noise is <0 or >10 || BadEdge(Left) || BadEdge(Right) ||
           BadEdge(Top) || BadEdge(Bottom) || !double.IsFinite(Gain) || Gain is <-20 or >12)
            throw new InvalidDataException("Invalid restoration settings. Check the saved values.");
        Eq?.Validate();
        Cleanup?.ValidateNoise();
    }

    public string Video(FrameSize source=default)
    {
        Validate();
        var filters=new List<string>();
        bool trim=Left+Right+Top+Bottom>0;
        if(trim && source.Known)Edges.Resolve(this,source);
        if(trim && Edge==EdgeMode.Maintain)
        {
            var e=Edges.Resolve(this,source);
            filters.Add(Invariant($"crop={e.W}:{e.H}:{e.X}:{e.Y}:keep_aspect=1"));
        }
        else if(trim && Edge==EdgeMode.Crop)
            filters.Add(Invariant($"crop=iw-{Left+Right}:ih-{Top+Bottom}:{Left}:{Top}"));
        if(Noise>0)
            filters.Add(Invariant($"hqdn3d={Noise*0.6:0.##}:{Noise*0.45:0.##}:{Noise*0.9:0.##}:{Noise*0.675:0.###}"));
        if(Temperature!=0 || Tint!=0)
        {
            // Relative RGB gains: positive temperature warms, positive tint counters magenta.
            // Multiplication preserves black; bounded gains keep even combined extremes valid.
            // Apply white balance before contrast, saturation and hue. Neutral values emit no filter.
            double t=Temperature/100d, g=Tint/100d;
            filters.Add(Invariant($"colorchannelmixer=rr={1+.35*t-.5*g:0.###}:gg={1+.5*g:0.###}:bb={1-.35*t-.5*g:0.###}"));
        }
        if(Brightness!=0 || Contrast!=0 || Saturation!=0 || Gamma!=1)
            filters.Add(Invariant($"eq=brightness={Brightness/100d:0.##}:contrast={1+Contrast/100d:0.##}:saturation={1+Saturation/100d:0.##}:gamma={Gamma:0.##}"));
        if(Hue!=0) filters.Add(Invariant($"hue=h={Hue}"));
        if(Sharpness>0) filters.Add(Invariant($"unsharp=5:5:{Sharpness/10d:0.#}:5:5:0"));
        if(trim && Edge==EdgeMode.Mask)
        {
            if(Left>0)filters.Add(Invariant($"drawbox=x=0:y=0:w={Left}:h=ih:color=black:t=fill"));
            if(Right>0)filters.Add(Invariant($"drawbox=x=iw-{Right}:y=0:w={Right}:h=ih:color=black:t=fill"));
            if(Top>0)filters.Add(Invariant($"drawbox=x=0:y=0:w=iw:h={Top}:color=black:t=fill"));
            if(Bottom>0)filters.Add(Invariant($"drawbox=x=0:y=ih-{Bottom}:w=iw:h={Bottom}:color=black:t=fill"));
        }
        return string.Join(",",filters);
    }

    // A custom range stores a live link to recording mapping independently of its other settings.
    // Old custom ranges lack this field and keep their explicitly saved mapping.
    internal Restoration ResolveMapping(Restoration defaults)
        =>InheritMapping?this with{Mapping=defaults.Mapping,InheritMapping=false}:this;
    internal Restoration AsRangeOverride()
        =>this with{Mapping=AudioMapping.Original,InheritMapping=true};

    internal bool StereoMapping=>Mapping is AudioMapping.Left or AudioMapping.Right or AudioMapping.Mix or AudioMapping.Swap;

    public string Audio(bool meter=false,int sampleRate=0,bool includeCleanup=false)
    {
        Validate();
        if(InheritMapping)throw new InvalidDataException("Resolve recording channel mapping before processing audio.");
        var filters=new List<string>();
        if(Mapping==AudioMapping.Silence)filters.Add("volume=0");
        else if(StereoMapping)
        {
            // Give true mono inputs two channels before selecting a side.
            filters.Add("aformat=channel_layouts=stereo");
            filters.Add(Mapping switch
            {
                AudioMapping.Left => "pan=stereo|c0=c0|c1=c0",
                AudioMapping.Right => "pan=stereo|c0=c1|c1=c1",
                AudioMapping.Mix => "pan=stereo|c0=0.5*c0+0.5*c1|c1=0.5*c0+0.5*c1",
                AudioMapping.Swap => "pan=stereo|c0=c1|c1=c0",
                _ => throw new InvalidDataException("Unknown audio mapping.")
            });
        }
        if(Mapping!=AudioMapping.Silence)
        {
            if(Eq?.Filter(sampleRate) is {Length:>0} eq)filters.Add(eq);
            if(includeCleanup && Cleanup?.Chain(sampleRate,preserveTimestamp:true) is {Length:>0} cleanup)filters.Add(cleanup);
            if(Gain!=0) filters.Add(Invariant($"volume={Gain:0.##}dB"));
            if(Limiter) filters.Add("alimiter=limit=0.891251:level=0:latency=1");
        }
        if(meter) filters.Add("astats=metadata=1:reset=1:measure_perchannel=Peak_level:measure_overall=none");
        return string.Join(",",filters);
    }

    public static Dictionary<string,Restoration> Read(string path)
    {
        var result=new Dictionary<string,Restoration>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(path))return result;
        var data=JsonSerializer.Deserialize<Dictionary<string,Restoration>>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Empty restoration file.");
        foreach(var pair in data)
        {
            if(pair.Value==null || string.IsNullOrWhiteSpace(pair.Key))throw new InvalidDataException("Invalid restoration entry.");
            pair.Value.Validate();
            result.Add(pair.Key,pair.Value);
        }
        return result;
    }
    public static void Save(string path, Dictionary<string,Restoration> data)
    {
        foreach(var r in data.Values)r.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temp,path,true);
        }
        finally { File.Delete(temp); }
    }
}
