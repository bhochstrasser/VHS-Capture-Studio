using Studio;

internal static class AudioToolsChecks
{
    public static async Task Run(Action<bool,string> check,string root)
    {
        var lane=new ClipLane();
        short[] samples=[32767,0,32767,32767,0,-32768,-32768,-32768,0,32767];
        for(int i=0;i<samples.Length;i++)lane.Add(samples[i],i,100);
        lane.Finish();
        check(lane.Yellow.SequenceEqual(new[]{(0,0),(2,2),(9,9)}) && lane.Bins.Single()==(5,7),"Yellow singles and pairs, red triple and end flush");
        var c=new Clip("cache","source",1,DateTime.Now);
        var scan=new ClippingScan(5,9,48000,2);
        scan.Left.Bins.Add((10,12));scan.Left.Runs=1;scan.Right.Yellow.Add((120,121));
        var file=ScanCache.FileFor(root,c,5,9);
        ScanCache.Save(file,scan,default,Console.WriteLine);
        var cached=ScanCache.Load(file,5,9);
        check(cached!=null && cached.Left.Runs==1 && cached.Right.Yellow.Single()==(120,121) && new ClipNavigation(cached).Move(5,true).Time==5.1,"Scan cache preserves both colors and timing");
        check(ScanCache.Load(file,0,9)==null && file!=ScanCache.FileFor(root,c with{Bytes=2},5,9),"Cache invalidates changed source and bounds");
        File.WriteAllText(file,"corrupt");
        check(ScanCache.Load(file,5,9)==null,"Unreadable cache falls back to scan");
        var ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))return;
        string path=Path.Combine(root,"Audio tools.mkv");
        string wav=path+".wav",output=path+".new.mkv";
        var tools=new MediaTools(Console.WriteLine);
        var job=new RangeExport(ff,probe,Console.WriteLine);
        await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=144x96:r=25:d=4","-itsoffset","0.05","-f","lavfi","-i","sine=sample_rate=48000:duration=3.95","-vf","setfield=tff","-c:v","ffv1","-level","3","-c:a","pcm_s16le",path],default);
        static Clip ClipOf(string file){var f=new FileInfo(file);return new(f.Name,f.FullName,f.Length,f.LastWriteTime);}
        var source=ClipOf(path);
        var meta=await TrackInfo.Read(probe,path,Console.WriteLine,default);
        check(meta.Offset==50 && meta.Rate==48000 && meta.VideoLength==4,"Read original track delay");
        await job.AudioFile(AudioAction.Extract,source,null,wav,0,4,0,null,_=>{},default);
        var music=ClipOf(wav);
        var audio=await TrackInfo.Read(probe,wav,Console.WriteLine,default);
        check(Math.Abs(audio.Duration-3.95)<.001 && audio.Codec=="pcm_s16le","Whole WAV retains PCM and unpadded length");
        await job.AudioFile(AudioAction.Extract,source,null,wav+".wav",1,2.5,0,null,_=>{},default,true);
        check(Math.Abs((await TrackInfo.Read(probe,wav+".wav",Console.WriteLine,default)).Duration-1.5)<.001,"Extract current range");
        await job.AudioFile(AudioAction.Remux,source,music,output,0,4,50,null,_=>{},default);
        async Task<string> Hash(string file)=>await tools.Run(ff,["-v","error","-i",file,"-map","0:v:0","-c","copy","-f","hash","-"],default);
        string hash=await Hash(path);
        check(hash.Contains("SHA256=") && hash==await Hash(output),"Remux preserves video packet bytes");
        var raw=Path.Combine(root,"delay.raw");
        await tools.Run(ff,["-v","error","-i",output,"-map","0:a","-f","s16le",raw],default);
        byte[] bytes=File.ReadAllBytes(raw);
        check(bytes.Length==384000 && bytes.Take(4800).All(x=>x==0) && bytes[4802]!=0,"Delay applied once");
        await job.AudioFile(AudioAction.Test,source,music,output+".mkv",1,4,-50,null,_=>{},default);
        check(File.Exists(output+".mkv"),"Sync test at playhead with negative offset");
        string silence=path+".quiet.wav";
        await tools.Run(ff,["-v","error","-f","lavfi","-i","anullsrc=r=44100:cl=stereo","-t","1.5",silence],default);
        async Task<byte[]> Render(string name,Clip audioClip,AudioPatch patch,int delay=0,double? playhead=null)
        {
            string result=path+name+".mkv";
            await job.AudioFile(playhead.HasValue?AudioAction.Test:AudioAction.Remux,source,audioClip,result,
                playhead??0,4,delay,null,_=>{},default,patch:patch);
            if(!playhead.HasValue)check(await Hash(result)==hash,name+" copies all video packets");
            await tools.Run(ff,["-v","error","-i",result,"-map","0:a","-f","s16le",result+".raw"],default);
            return File.ReadAllBytes(result+".raw");
        }
        var middle=new AudioPatch(1,2.5);
        var muted=await Render("middle",ClipOf(silence),middle);
        check(muted.Length==bytes.Length && muted[..96000].SequenceEqual(bytes[..96000]) &&
            muted[96000..240000].All(x=>x==0) && muted[240000..].SequenceEqual(bytes[240000..]),"Only middle changes, including with mismatched WAV format");
        var part=ClipOf(wav+".wav");
        var outer=await Render("outer",part,new(1,2.5,true));
        check(outer[..96000].All(x=>x==0) && outer[96000..240000].Any(x=>x!=0) && outer[240000..].All(x=>x==0),"Explicit silence outside range");
        var late=await Render("late",part,middle,100);
        check(late[96000..105600].All(x=>x==0) && late[105600..240000].SequenceEqual(outer[96000..230400]) &&
            late[240000..].SequenceEqual(bytes[240000..]),"Positive delay stops at Out");
        var early=await Render("early",part,middle,-100);
        check(early[96000..230400].SequenceEqual(outer[105600..240000]) && early[230400..240000].All(x=>x==0),"Advance pads inside range only");
        var preview=await Render("preview",part,middle,100,1.5);
        check(preview[..96000].SequenceEqual(late[144000..240000]),"Range sync test seeks relative to In");
        var projector=AudioCleanup.Presets[1].Settings;
        check(projector.Chain(48000)=="highpass=f=100,equalizer=f=216.8:t=h:w=12:g=-10","Exact projector treatment");
        check(new AudioCleanup().Chain(48000)=="","No default filtering");
        foreach(var preset in AudioCleanup.Presets.Skip(1).Append(("Combined",new AudioCleanup(80,12000,60,8,true,true,true,true))))
        {
            string clean=path+preset.Item1+".wav";
            await job.AudioFile(AudioAction.Extract,source,music,clean,0,4,0,null,_=>{},default,cleanup:preset.Item2);
            var result=await TrackInfo.Read(probe,clean,Console.WriteLine,default);
            check(result.Rate==48000 && Math.Abs(result.Duration-audio.Duration)<.001,preset.Item1+" retains WAV timing");
        }
        string measured=await job.MeasureAudio(source,1,1.5,true,projector,_=>{},default);
        check(measured.Contains("LUFS") && measured.Contains("dBTP"),"Filtered range loudness");
        string patched=path+".filtered.mkv";
        await job.AudioFile(AudioAction.Remux,source,part,patched,0,4,0,null,_=>{},default,patch:middle,cleanup:projector);
        await tools.Run(ff,["-v","error","-i",patched,"-map","0:a","-f","s16le",patched+".raw"],default);
        var samplesOut=File.ReadAllBytes(patched+".raw");
        check(samplesOut[..96000].SequenceEqual(bytes[..96000]) && samplesOut[240000..].SequenceEqual(bytes[240000..]) &&
            !samplesOut[96000..240000].SequenceEqual(outer[96000..240000]) && await Hash(patched)==hash,"Filters affect only inserted audio");
        await job.AudioFile(AudioAction.Remux,source,music,patched+".mkv",0,4,50,null,_=>{},default,cleanup:projector);
        check(await Hash(patched+".mkv")==hash,"Filtered full remux copies video");
        await job.AudioFile(AudioAction.Test,source,music,patched+".test.mkv",1,4,50,null,_=>{},default,cleanup:projector);
        check(File.Exists(patched+".test.mkv"),"Filtered sync preview");
        try{await job.AudioFile(AudioAction.Remux,source,music,path,0,4,0,null,_=>{},default);check(false,"Source overwrite");}
        catch(IOException){check(true,"Audio tools protect original");}
        using var cancel=new CancellationTokenSource();
        try{await job.AudioFile(AudioAction.Remux,source,music,output,0,4,0,ReplaceConsent.Read(output),_=>cancel.Cancel(),cancel.Token);check(false,"Cancellation");}
        catch(OperationCanceledException){check(hash==await Hash(output),"Cancellation retains existing output");}
    }
}
