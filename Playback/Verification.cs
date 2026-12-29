using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record ExportProgress(string Stage,double? Fraction=null,double Speed=0,double? Remaining=null);

// Use the media clock, independent of localized FFmpeg status text.
internal sealed class ExportClock(string stage,double duration,Action<ExportProgress> report)
{
    private readonly Stopwatch timer=Stopwatch.StartNew();
    private double media;
    public int Frames {get;private set;}
    public bool Ended {get;private set;}
    public double MediaEnd {get;private set;}
    public double Seconds=>timer.Elapsed.TotalSeconds;
    public void Add(string line)
    {
        if(line.StartsWith("frame=") && int.TryParse(line[6..],out int n)) Frames=n;
        if(line.StartsWith("out_time_us=") && long.TryParse(line[12..],NumberStyles.Integer,CultureInfo.InvariantCulture,out long us))
        {
            MediaEnd=Math.Max(MediaEnd,us/1e6);
            media=Math.Clamp(us/1e6,media,duration);
        }
        if(!line.StartsWith("progress="))return;
        Ended=line=="progress=end";
        double elapsed=Seconds;
        double speed=elapsed>0?media/elapsed:0;
        report(new(stage,Math.Min(.99,media/duration),speed,elapsed>=.5 && speed>0?(duration-media)/speed:null));
    }
    public void Complete()
    {
        if(!Ended || Frames<=0)throw new InvalidDataException(stage+" did not finish with video frames.");
        report(new(stage,1,duration/Math.Max(.001,Seconds),0));
    }
}

internal sealed partial class RangeExport
{
    public bool PreferNvdec {get;init;}=true;
    public double EncodeSeconds {get;private set;}
    public double VerifySeconds {get;private set;}
    public double MediaSeconds {get;private set;}
    public string Decoder {get;private set;}="";
    private bool unavailable;

    internal static List<string> DecodeArgs(string file,bool gpu,OutputSettings? options=null,bool lossless=false)
    {
        var args=new List<string>{"-nostdin","-hide_banner","-v","error","-xerror","-nostats","-progress","pipe:1"};
        // Explicit video decoder prevents silent software fallback. Audio stays on the CPU.
        if(gpu)args.AddRange(["-hwaccel","cuda","-hwaccel_output_format","cuda","-c:v",(options?.Stem??"av1")+"_cuvid"]);
        args.AddRange(["-i",file,"-map","0:v:0","-map","0:a:0?"]);
        // Match capture verification. Only the discarded video gets a frame counter.
        // Original packet timing is checked separately and the MKV is never rewritten.
        if(lossless) args.AddRange(["-vf","settb=1/30,setpts=N","-enc_time_base:v","1:30"]);
        args.AddRange(["-fps_mode","passthrough","-f","null","-"]);
        return args;
    }

    internal static bool DeviceUnavailable(string error)=>
        new[]{"unknown decoder","decoder 'av1_cuvid' not found","cannot load libcuda","cannot load nvcuda",
            "cannot load nvcuvid","cannot load libnvcuvid","no device available for decoder","device creation failed",
            "could not dynamically load cuda","hardware device setup failed","cuda_error_no_device",
            "cuda_error_insufficient_driver","cuda_error_system_driver_mismatch","unrecognized hwaccel",
            "unsupported hwaccel","hardware is lacking required capabilities","codec av1 is not supported","codec h264 is not supported","codec hevc is not supported","_cuvid' not found",
            "cuvidgetdecodercaps","cuvidcreatedecoder","video width","video height"}
            .Any(x=>error.Contains(x,StringComparison.OrdinalIgnoreCase));

    private async Task Verify(string file,OutputKind kind,int expected,double duration,Action<ExportProgress> report,CancellationToken token)
    {
        bool gpu=PreferNvdec && kind!=OutputKind.Working && !unavailable;
        var timer=Stopwatch.StartNew();
        while(true)
        {
            token.ThrowIfCancellationRequested();
            string decoder=gpu?"NVDEC":"CPU";
            string stage="Verifying decode · "+decoder;
            var clock=new ExportClock(stage,duration,report);
            report(new(stage,0));
            try
            {
                await Execute(ffmpeg,DecodeArgs(file,gpu,Settings,kind==OutputKind.Working),clock.Add,token,true);
            }
            catch(IOException ex) when(gpu && clock.Frames==0 && !token.IsCancellationRequested && DeviceUnavailable(ex.Message))
            {
                unavailable=true;
                gpu=false;
                log("NVDEC unavailable. Restarting full verification on CPU. "+ex.Message);
                continue;
            }
            if(clock.Frames!=expected)throw new InvalidDataException($"Verification decoded {clock.Frames} of {expected} encoded frames.");
            clock.Complete();
            double elapsed=timer.Elapsed.TotalSeconds;
            VerifySeconds+=elapsed;
            MediaSeconds+=duration;
            Decoder=decoder;
            log($"Verification · {decoder} · {expected} frames · {elapsed:F2} s · {duration/Math.Max(.001,elapsed):F1}×");
            return;
        }
    }
}
