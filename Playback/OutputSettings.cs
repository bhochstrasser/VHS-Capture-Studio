using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Studio;

internal enum VideoCodec { Av1, H264, Hevc }
internal enum ScanMode { Auto, Field, Frame }

internal sealed record OutputSettings(VideoCodec Codec=VideoCodec.Av1, int Speed=6,
    int Quality=24, int TargetKbps=0, int AudioKbps=192, ScanMode Scan=ScanMode.Auto)
{
    internal string Stem=>Codec switch {VideoCodec.Av1=>"av1",VideoCodec.H264=>"h264",VideoCodec.Hevc=>"hevc",_=>throw new InvalidDataException("Unknown codec.")};
    internal static readonly string[] CpuSpeeds=["ultrafast","superfast","veryfast","faster","fast","medium","slow","slower","veryslow"];
    internal int MaxSpeed(OutputKind kind)=>kind==OutputKind.Nvidia?7:Codec==VideoCodec.Av1?12:CpuSpeeds.Length;
    internal void Validate(OutputKind kind)
    {
        if(!Enum.IsDefined(kind)||!Enum.IsDefined(Codec)||!Enum.IsDefined(Scan))throw new InvalidDataException("Unknown export setting.");
        if(Speed<1||Speed>MaxSpeed(kind))throw new InvalidDataException("Choose an encoder preset.");
        if(Quality is <1 or >51)throw new InvalidDataException("Quality must be 1–51.");
        if(TargetKbps!=0 && TargetKbps is <100 or >100000)throw new InvalidDataException("Video bitrate must be 100–100000 kbps.");
        if(AudioKbps is <64 or >320)throw new InvalidDataException("AAC bitrate must be 64–320 kbps.");
    }
    internal double EstimatedMiB(double seconds,bool audio)=>
        (TargetKbps+(audio?AudioKbps:0))*1000d*seconds/(8*1024*1024);
    internal void Encode(List<string> args,OutputKind kind)
    {
        Validate(kind);
        if(kind==OutputKind.Nvidia)
        {
            args.AddRange(["-c:v",Stem+"_nvenc","-preset","p"+Speed,"-rc","vbr"]);
            if(TargetKbps==0)args.AddRange(["-cq",Quality.ToString(),"-b:v","0"]);
        }
        else
        {
            string encoder=Codec switch {VideoCodec.Av1=>"libsvtav1",VideoCodec.H264=>"libx264",_=>"libx265"};
            args.AddRange(["-c:v",encoder,"-preset",Codec==VideoCodec.Av1?Speed.ToString():CpuSpeeds[Speed-1]]);
            if(TargetKbps==0)args.AddRange(["-crf",Quality.ToString()]);
        }
        if(TargetKbps!=0)args.AddRange(["-b:v",TargetKbps+"k"]);
        if(Codec==VideoCodec.Hevc)args.AddRange(["-tag:v","hvc1"]);
        args.AddRange(["-pix_fmt","yuv420p","-c:a","aac","-b:a",AudioKbps+"k","-movflags","+faststart","-f","mp4"]);
    }
}

internal sealed record OutputProfile(OutputKind Kind,OutputSettings Settings,bool Nvdec)
{
    internal static Dictionary<string,OutputProfile> Read(string path)
    {
        var result=new Dictionary<string,OutputProfile>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(path))return result;
        var stored=JsonSerializer.Deserialize<Dictionary<string,OutputProfile>>(File.ReadAllText(path))??throw new InvalidDataException("Invalid preset file.");
        foreach(var (name,p) in stored)
        {
            if(p?.Settings==null || p.Kind==OutputKind.Working)throw new InvalidDataException("Invalid MP4 preset.");
            p.Settings.Validate(p.Kind);
            result.Add(name,p);
        }
        return result;
    }
    internal static void Write(string path,Dictionary<string,OutputProfile> data)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(data));
            File.Move(tmp,path,true);
        }
        finally {File.Delete(tmp);}
    }
}
