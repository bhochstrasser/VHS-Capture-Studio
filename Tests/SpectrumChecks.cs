using System.Buffers.Binary;
using System.Security.Cryptography;
using Studio;

internal static class SpectrumChecks
{
    public static async Task Run(Action<bool,string> check,string root)
    {
        const int rate=48000,frames=rate*3;
        var pcm=new byte[frames*8];
        for(int i=0;i<frames;i++)
        {
            float l=(float)(.05*Math.Sin(2*Math.PI*60*i/rate));
            float r=(float)(.25*Math.Sin(2*Math.PI*120*i/rate)+.02*Math.Sin(2*Math.PI*240*i/rate));
            BinaryPrimitives.WriteInt32LittleEndian(pcm.AsSpan(i*8),BitConverter.SingleToInt32Bits(l));
            BinaryPrimitives.WriteInt32LittleEndian(pcm.AsSpan(i*8+4),BitConverter.SingleToInt32Bits(r));
        }
        var s=AudioSpectrum.Analyze(pcm,rate,2,default);
        var left=s.Peaks(0,500);var right=s.Peaks(1,500);
        check(s.Channels==2&&s.Size==65536&&s.Windows>1&&s.BinHz<1,"Spectrum averages multiple high-resolution windows");
        check(Math.Abs(left[0].Hz-60)<.5&&Math.Abs(right[0].Hz-120)<.5&&right.Any(p=>Math.Abs(p.Hz-240)<.5),
            "Original stereo spectra independently identify hum and harmonics");
        check(Math.Abs(left[0].Db-20*Math.Log10(.05))<1&&Math.Abs(right[0].Db-20*Math.Log10(.25))<1&&s.StrongestChannel==1,
            "Spectrum level is calibrated to full-scale sine amplitude");
        var silent=AudioSpectrum.Analyze(new byte[rate*4],rate,1,default);
        check(silent.Peaks(0,500).Length==0,"Silence has no reported spectrum peaks");
        bool bad=false;
        try{AudioSpectrum.Analyze(new byte[3],rate,1,default);}catch(InvalidDataException){bad=true;}
        check(bad,"Spectrum rejects malformed PCM");
        bad=false;
        try{AudioSpectrum.Analyze(pcm,rate,2,new CancellationToken(true));}catch(OperationCanceledException){bad=true;}
        check(bad,"FFT observes cancellation");

        string ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))return;
        string path=Path.Combine(root,"Spectrum delay.mkv");
        await new MediaTools(Console.WriteLine).Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=64x48:r=25:d=5",
            "-itsoffset","0.5","-f","lavfi","-i","aevalsrc=0.05*sin(2*PI*60*t)|0.25*sin(2*PI*120*t):s=48000:d=4",
            "-c:v","ffv1","-c:a","pcm_f32le",path],default);
        var f=new FileInfo(path);
        var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
        var track=await TrackInfo.Read(probe,path,Console.WriteLine,default);
        byte[] hash=SHA256.HashData(File.ReadAllBytes(path));
        var decoded=await AudioSpectrum.Read(ff,clip,track,0,2,Console.WriteLine,default);
        check(Math.Abs(decoded.Frames/(double)rate-1.5)<.01&&Math.Abs(decoded.Peaks(1,500)[0].Hz-120)<.5,
            "Spectrum trims to video-relative interval without inserting leading silence");
        var eq=EqProfile.Flat with{B2=new(true,120,-12,8)};
        var fast=AudioSpectrum.Args(path,track,3600,5,eq);
        check(Array.IndexOf(fast,"-ss")>=0 && Array.IndexOf(fast,"-ss")<Array.IndexOf(fast,"-i") &&
            fast.Any(a=>a.StartsWith("atrim=start=3600:end=3605")),"Late EQ uses input seek with exact video-relative trim");
        check(!AudioSpectrum.Args(path,track,1,2).Contains("-ss"),"No negative preroll");
        var late=await AudioSpectrum.Read(ff,clip,track,3.5,.75,Console.WriteLine,default);
        var lateEq=await AudioSpectrum.Read(ff,clip,track,3.5,.75,Console.WriteLine,default,eq);
        check(late.Comparable(lateEq) && Math.Abs(late.Frames-36000)<50 &&
              Math.Abs(lateEq.BinLevel(1,120)-late.BinLevel(1,120)+12)<1,"Late seek preserves EQ window and tone");
        var measured=await AudioSpectrum.Read(ff,clip,track,0,2,Console.WriteLine,default,eq);
        check(decoded.Comparable(measured),"EQ measurement repeats the exact original sample interval");
        double delta=measured.BinLevel(1,120)-decoded.BinLevel(1,120);
        double other=measured.BinLevel(0,60)-decoded.BinLevel(0,60);
        check(Math.Abs(delta+12)<1&&Math.Abs(other)<1,"Measured EQ cut attenuates 120 Hz while preserving distant 60 Hz");
        var flatMeasured=await AudioSpectrum.Read(ff,clip,track,0,2,Console.WriteLine,default,EqProfile.Flat);
        check(decoded.Comparable(flatMeasured)&&decoded.Levels[1].SequenceEqual(flatMeasured.Levels[1]),"Flat comparison matches original spectrum");
        check(hash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))),"Spectrum leaves original file unchanged");
        bad=false;
        try{await AudioSpectrum.Read(ff,clip,track,0,2,Console.WriteLine,new CancellationToken(true));}
        catch(OperationCanceledException){bad=true;}
        check(bad,"Spectrum read honors cancellation");
    }
}
