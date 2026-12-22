using Studio;

internal static class ClippingChecks
{
    public static async Task Run(Action<bool,string> check,string folder)
    {
        var ranges=new ClippingScan(20,60,48000,2);
        check(new ClipNavigation(ranges).Count==0,"No navigation without red marks");
        ranges.Left.Bins.AddRange([(0,0),(425,425),(540,540)]);
        ranges.Right.Bins.AddRange([(425,425),(470,470)]);
        var nav=new ClipNavigation(ranges);
        check(nav.Count==4 && nav.Move(22,true)==new ClipNavigation.Mark(24.25,"L + R") && nav.SeekTime==22.25,"Stereo mark and two-second lead-in");
        check(nav.Move(nav.SeekTime,true).Channel=="R" && nav.Index==2,"Next advances through closely spaced marks");
        check(nav.Move(nav.SeekTime,false).Time==24.25 && nav.Move(22,false).Time==20 && nav.SeekTime==20,"Previous stops lead-in at range start");
        check(nav.Move(20,false).Channel=="L" && nav.Index==3 && nav.Move(23,true).Time==20,"Wrap navigation at either end");
        nav.Reset();
        check(nav.Move(25,false).Time==24.7,"Navigate relative to playhead after scrubbing");
        check(ClipNavigation.Elapsed(TimeSpan.FromSeconds(245))=="04:05" && ClipNavigation.Elapsed(TimeSpan.FromSeconds(3602))=="01:00:02","Scan time format");
        var lane=new ClipLane();
        short[] samples=[32767,-32768,-32768,0,32767,32767,32767,32767,-32768,-32768,-32768];
        for(int i=0;i<samples.Length;i++) lane.Add(samples[i],i,48000);
        check(lane.Singles==1 && lane.Runs==2 && lane.Longest==4 && lane.Hits==10 && lane.Bins.Count==1,"Count separate rails and merge nearby marks");
        var mono=new ClippingScan(0,1,48000,1);
        byte[] dense=new byte[96000];
        for(int i=1;i<dense.Length;i+=2) dense[i]=128;
        mono.Consume(dense.AsSpan(0,4));
        mono.Consume(dense.AsSpan(4));
        check(mono.Left.Bins.Single()==(0,99) && mono.Left.Runs==1 && mono.Right.Hits==0,"Dense mono plateau across reads");
        string? Locate(string name)=>OperatingSystem.IsLinux()?"/usr/bin/"+name:MediaTools.Locate(name,null,AppContext.BaseDirectory,Environment.GetEnvironmentVariable("PATH")??"");
        string? ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??Locate("ffmpeg");
        string? probe=ff==null?null:Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe)) return;
        string path=Path.Combine(folder,"test stereo.wav");
        using(var w=new BinaryWriter(File.Create(path)))
        {
            w.Write("RIFF"u8); w.Write(384036); w.Write("WAVEfmt "u8); w.Write(16);
            w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(192000);
            w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(384000);
            for(int i=0;i<96000;i++)
            {
                w.Write((short)(i>=16382 && i<16388?32767:0));
                w.Write((short)(i>=72000 && i<72004?-32768:0));
            }
        }
        Task<ClippingScan> Scan(double start,CancellationToken token=default)=>
            ClippingScan.Read(probe,ff,path,start,2,_=>{},new Progress<int>(),token);
        var full=await Scan(0);
        check(full.Left.Longest==6 && full.Left.Bins.Single()==(34,34) && full.Right.Bins.Single()==(150,150),"Stereo timing across pipe boundary");
        var range=await Scan(1);
        check(range.Left.Hits==0 && range.Right.Bins.Single()==(50,50) && range.Frames==48000,"Selected interval excludes earlier peaks");
        string tape=Path.Combine(folder,"Delayed.mkv");
        await new MediaTools(_=>{}).Run(ff,["-v","error","-f","lavfi","-i","color=s=96x64:d=2.1",
            "-itsoffset","0.05","-i",path,"-c:v","ffv1","-c:a","copy",tape],default);
        path=tape;
        var delayed=await Scan(0);
        check(delayed.Left.Bins.Single().First==39 && delayed.Right.Bins.Single().First==155,"FFV1 master with 50 ms audio delay");
        var delayedRange=await Scan(1);
        check(delayedRange.Right.Bins.Single().First==55,"Selected FFV1 interval respects audio offset");
        try { await Scan(0,new CancellationToken(true)); check(false,"Expected cancellation"); }
        catch(OperationCanceledException) { check(true,"Cancel before decoding"); }
    }
}
