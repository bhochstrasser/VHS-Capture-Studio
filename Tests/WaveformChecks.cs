using System.Buffers.Binary;
using System.Security.Cryptography;
using Studio;

internal static class WaveformChecks
{
    public static async Task Run(Action<bool,string> check,string root)
    {
        var stereo=new WaveformEnvelope(.025,1000,2);
        var bytes=new byte[25*8];
        void Sample(int frame,int channel,float value)=>
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame*8+channel*4),BitConverter.SingleToInt32Bits(value));
        Sample(1,0,-.8f);Sample(9,1,.6f);Sample(16,0,.9f);Sample(24,1,-.7f);
        stereo.Consume(bytes.AsSpan(0,80));stereo.Consume(bytes.AsSpan(80));
        check(stereo.Frames==25&&stereo.Bins==3&&stereo.FramesPerBin==10,
            "Waveform bounded bins retain partial final bucket");
        check(stereo.Peak(0,0,1)==(-.8f,0f)&&stereo.Peak(1,0,1)==(0f,.6f)
            &&stereo.Peak(0,1,3)==(0f,.9f)&&stereo.Peak(1,2,3)==(-.7f,0f),
            "Waveform signed stereo peaks remain independent");
        var mock=new TrackInfo("pcm",1000,2,0,.025,"ffv1",0,.025);
        string identityFile=Path.Combine(root,"identity.bin");
        File.WriteAllBytes(identityFile,bytes);
        string key=WaveformEnvelope.Identity(identityFile,mock,.025);
        string cache=Path.Combine(root,"test.vcswave");
        stereo.SaveCache(cache,key,default);
        var hit=WaveformEnvelope.LoadCache(cache,key,mock,.025);
        check(hit.Frames==25 && Enumerable.Range(0,3).All(i=>Enumerable.Range(0,2).All(c=>
            stereo.Peak(c,i,i+1)==hit.Peak(c,i,i+1))),"Cached stereo peaks round-trip exactly");
        File.AppendAllText(identityFile,"x");
        check(key!=WaveformEnvelope.Identity(identityFile,mock,.025),"Changed source invalidates cache");
        var damaged=File.ReadAllBytes(cache);damaged[0]^=1;File.WriteAllBytes(cache,damaged);
        bool rejected=false;
        try{WaveformEnvelope.LoadCache(cache,key,mock,.025);}catch(InvalidDataException){rejected=true;}
        check(rejected,"Damaged cache rejected");
        stereo.SaveCache(cache,key,default);
        check(WaveformEnvelope.LoadCache(cache,key,mock,.025).Frames==25,"Damaged entry replaced");
        var longFilm=new WaveformEnvelope(7200,48000,2);
        check((7200L*48000+longFilm.FramesPerBin-1)/longFilm.FramesPerBin<=WaveformEnvelope.MaxBins,
            "Two-hour waveform has bounded envelope memory");
        bool bad=false;
        try{stereo.Consume(new byte[1]);}catch(InvalidDataException){bad=true;}
        check(bad,"Waveform rejects incomplete PCM frames");
        string ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))return;
        string path=Path.Combine(root,"Waveform delay.mkv");
        await new MediaTools(Console.WriteLine).Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=64x48:r=25:d=3",
            "-itsoffset","0.5","-f","lavfi","-i","sine=sample_rate=48000:duration=2",
            "-c:v","ffv1","-c:a","pcm_s16le",path],default);
        var info=new FileInfo(path);
        var clip=new Clip(info.Name,info.FullName,info.Length,info.LastWriteTime);
        var track=await TrackInfo.Read(probe,path,Console.WriteLine,default);
        byte[] hash=SHA256.HashData(File.ReadAllBytes(path));
        var result=await WaveformEnvelope.Read(ff,clip,track,3,Console.WriteLine,new Progress<int>(),default);
        check(result.Channels==1&&result.Frames==144000&&result.Bins==300,"Waveform exact video-relative sample count");
        check(result.Peak(0,0,40)==(0f,0f)&&result.Peak(0,60,100).Max>.1f&&result.Peak(0,260,300)==(0f,0f),
            "Waveform represents delayed audio and silent tail on video timeline");
        check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))),"Waveform leaves source unchanged");
        using var cts=new CancellationTokenSource();cts.Cancel();bad=false;
        try{await WaveformEnvelope.Read(ff,clip,track,3,Console.WriteLine,new Progress<int>(),cts.Token);}
        catch(OperationCanceledException){bad=true;}
        check(bad,"Waveform honors cancellation");
    }
}
