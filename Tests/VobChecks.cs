using Studio;

internal static class VobChecks
{
    internal static void Run(Action<bool,string> check)
    {
        check(RangeExport.IsVob("VTS_01_1.VOB") && !RangeExport.IsVob("movie.mkv"),"VOB action extension matching");
        const string input="folder with spaces/VTS_01_1.VOB", output="another folder/out.partial";
        var args=RangeExport.VobCopyArgs(input,output);
        check(args.Contains(input) && args.Last()==output && args.Contains("copy") && args.Contains("-n") &&
            args.Contains("0:V:0") && args.Contains("0:a?") && !args.Contains("-vf") && !args.Contains("-af"),
            "VOB remux copies video and all detected audio without filters or overwrite");
        var verify=RangeExport.VobVerifyArgs(output);
        check(verify.Contains("0:a?") && verify.Contains("-xerror") && verify.Contains("null"),"VOB strict decode includes all audio");
        RangeExport.CheckVobFrames(18174,18174);
        check(true,"Matching decoded frame counts pass even if stream-copy progress reported 18175 units");
        try { RangeExport.CheckVobFrames(18174,18173);throw new Exception("expected missing frame rejection"); }
        catch(InvalidDataException){check(true,"Reject a genuine decoded-frame mismatch");}
        try { RangeExport.CheckVobFrames(0,0);throw new Exception("expected empty decode rejection"); }
        catch(InvalidDataException){check(true,"Reject empty video decode");}
        var streams=VobStreams.Parse("""
            {"streams":[{"codec_type":"data","codec_name":"dvd_nav_packet"},
                {"codec_type":"video","codec_name":"mpeg2video"},
                {"codec_type":"audio","codec_name":"ac3"},{"codec_type":"audio","codec_name":"pcm_dvd"},
                {"codec_type":"subtitle","codec_name":"dvd_subtitle"}],"format":{"duration":"60.25"}}
            """);
        check(streams.Video=="mpeg2video" && streams.Audio.SequenceEqual(new[]{"ac3","pcm_dvd"}) &&
            streams.Duration==60.25,"Probe ignores navigation and subtitles, retains audio stream order");
        streams.CheckCopy(streams);
        try { streams.CheckCopy(streams with{Audio=["ac3"]});throw new Exception("expected missing audio rejection"); }
        catch(InvalidDataException){check(true,"Reject a missing audio track");}
        try { streams.CheckCopy(streams with{Video="h264"});throw new Exception("expected changed codec rejection"); }
        catch(InvalidDataException){check(true,"Reject a changed video codec");}
        try { streams.CheckCopy(streams with{Duration=0});throw new Exception("expected missing duration rejection"); }
        catch(InvalidDataException){check(true,"Reject an empty output duration");}
        try { VobStreams.Parse("""{"streams":[{"codec_type":"audio","codec_name":"ac3"}]}""");throw new Exception("expected video rejection"); }
        catch(InvalidDataException){check(true,"Reject audio-only VOB");}
        var silent=VobStreams.Parse("""{"streams":[{"codec_type":"video","codec_name":"mpeg2video"}]}""");
        check(silent.Audio.Length==0 && silent.Duration==0,"Silent VOB and unknown source duration supported");
        const string ac3="[ac3 @ 0000028c164066c0] incomplete frame\n[aist#0:1/ac3 @ 0000028c1629da00] [dec:ac3 @ 0000028c1431ee40] corrupt decoded frame";
        const string mpeg="[mpeg2video @ 0x123] ac-tex damaged at 41 13\n[mpeg2video @ 0x123] Warning MVs not available";
        const string related="[vist#0:2/mpeg2video @ 0x123] [dec:mpeg2video @ 0x456] Error processing packet in decoder: Invalid data found when processing input";
        check(VobRecovery.KnownDamage(ac3+"\n"+related)&&VobRecovery.KnownDamage(mpeg),"VOB recovery recognizes AC3/MPEG2 source decoder damage");
        check(!VobRecovery.KnownDamage(related)&&!VobRecovery.KnownDamage(ac3+"\n[mpeg @ 0x123] I/O error")&&
            !VobRecovery.KnownDamage("[h264 @ 0x123] corrupt decoded frame"),"Reject generic, unknown codec and I/O errors");
        const string header="[mpeg2video @ 00000113d7e54400] Invalid frame dimensions 0x0.";
        check(VobRecovery.StartupOnly(header+"\n"+header)&&!VobRecovery.StartupOnly(header+"\n"+ac3)&&
            !VobRecovery.StartupOnly("[mpeg2video @ 0x123] Invalid frame dimensions 0x480."),
            "Only exact MPEG2 zero-dimensions diagnostic qualifies for expanded probe recovery");
        check(VobRecovery.CheckDiagnostics(header,true).Length==0&&!VobRecovery.KnownDamage(header)&&
            !DvdRecovery.KnownDamage(header),"Split-header diagnostic is opt-in and never expands DVD recovery");
        var splitArgs=RangeExport.VobCopyArgs(input,output,true);
        check(splitArgs.Contains("-xerror")&&splitArgs.Contains("-probesize")&&splitArgs.Contains("-analyzeduration")&&
            splitArgs.Contains("copy")&&!splitArgs.Contains("-ss"),"Split VOB stream copy retains xerror without seeking or re-encoding");
        const string duplicate="[null @ 000001e94fc9fb80] Application provided invalid, non monotonically increasing dts to muxer in stream 1: 4608 >= 4608";
        check(VobRecovery.TryDuplicateAudioDts(duplicate,["ac3"],out var d)&&d==(1,4608L)&&
            !VobRecovery.TryDuplicateAudioDts(duplicate.Replace(">= 4608",">= 4607"),["ac3"],out _)&&
            !VobRecovery.TryDuplicateAudioDts(duplicate.Replace("stream 1","stream 0"),["ac3"],out _)&&
            !VobRecovery.TryDuplicateAudioDts(duplicate,["aac"],out _),"Only equal DTS on mapped AC3 null-mux audio qualifies");
        var duplicates=new List<(int Stream,long Dts)>();
        check(VobRecovery.CheckDiagnostics(header+"\n"+ac3+"\n"+duplicate,true,["ac3"],duplicates).Length==2&&
            duplicates.SequenceEqual(new[]{(1,4608L)}),"Recognized decoder damage and duplicate DTS captured separately");
        VobRecovery.CheckDuplicateAudioDts(duplicates,new[]{(1,4608L)});
        try{VobRecovery.CheckDuplicateAudioDts(duplicates,new[]{(1,4609L)});throw new Exception("Expected mismatched DTS rejection");}
        catch(InvalidDataException){check(true,"Different duplicate DTS is rejected");}
        try{VobRecovery.CheckDuplicateAudioDts(duplicates,Array.Empty<(int Stream,long Dts)>());throw new Exception("Expected unmatched duplicate rejection");}
        catch(InvalidDataException){check(true,"Missing duplicate DTS is rejected");}
        try{VobRecovery.CheckDiagnostics(ac3+"\n"+duplicate);throw new Exception("Expected ordinary recovery rejection");}
        catch(InvalidDataException ex){check(ex.Message.Contains("non monotonically increasing"),"Ordinary recovery remains strict; rejected diagnostic is shown");}
        check(!DvdRecovery.KnownDamage(ac3),"DVD recovery remains restricted to its existing MPEG2 rules");
        check(VobRecovery.Destination("movie.mkv")=="movie-source-errors.mkv"&&
            VobRecovery.Destination("movie-source-errors.mkv")=="movie-source-errors.mkv","Recovered output suffix applied exactly once");
    }

    internal static async Task RunMedia(Action<bool,string> check,string root)
    {
        var dir=Directory.CreateDirectory(Path.Combine(root,"VobRecovery")).FullName;
        string partial=Path.Combine(dir,"test.partial"),other=Path.Combine(dir,"other.partial");
        File.WriteAllText(partial,"temporary");File.WriteAllText(other,"unrelated");
        int attempts=0;
        await RangeExport.DeletePartialAsync(partial,_=>{},p=>{
            if(++attempts<3)throw new IOException("simulated sharing violation");
            File.Delete(p);
        },1);
        check(attempts==3&&!File.Exists(partial)&&File.Exists(other),"Cleanup retries a transient sharing violation and leaves unrelated files alone");
        try
        {
            await RangeExport.DeletePartialAsync(other,_=>{},_=>throw new UnauthorizedAccessException("simulated lock"),1);
            throw new Exception("Expected cleanup failure");
        }
        catch(IOException ex){check(ex.Message.Contains(other)&&File.Exists(other),"Persistent cleanup failure identifies exact remaining path");}
        File.Delete(other);
        string? ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??
            (OperatingSystem.IsWindows()?MediaTools.Locate("ffmpeg",null,AppContext.BaseDirectory,Environment.GetEnvironmentVariable("PATH")??""):"/usr/bin/ffmpeg");
        string? probe=ff==null?null:Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(ff==null||probe==null||!File.Exists(ff)||!File.Exists(probe)){Console.WriteLine("SKIP VOB media checks (FFmpeg/FFprobe unavailable)");return;}
        var tools=new MediaTools(Console.WriteLine);
        string clean=Path.Combine(dir,"clean.vob");
        await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=size=720x480:rate=30000/1001",
            "-f","lavfi","-i","sine=frequency=800:sample_rate=48000","-t","8","-c:v","mpeg2video","-g","15",
            "-b:v","3500k","-c:a","ac3","-b:a","192k","-f","vob",clean],default);
        Clip ClipFor(string path)
        {
            var f=new FileInfo(path);return new(f.Name,f.FullName,f.Length,f.LastWriteTime);
        }
        var job=new RangeExport(ff,probe,Console.WriteLine);
        var normal=await job.RemuxVob(ClipFor(clean),Path.Combine(dir,"clean.mkv"),_=>{},default,true);
        check(!normal.Recovered&&File.Exists(normal.Path),"Clean VOB with recovery enabled still saves normally");
        var bytes=File.ReadAllBytes(clean);
        var corrupt=(byte[])bytes.Clone();
        int at=-1;
        for(int i=corrupt.Length/2;i<corrupt.Length-48;i++)
            if(corrupt[i]==0&&corrupt[i+1]==0&&corrupt[i+2]==1&&corrupt[i+3]>=1&&corrupt[i+3]<=30){at=i+12;break;}
        check(at>0,"Locate synthetic MPEG2 slice payload");
        Array.Fill(corrupt,(byte)255,at,24);
        string damaged=Path.Combine(dir,"damaged.vob");
        File.WriteAllBytes(damaged,corrupt);
        string dest=Path.Combine(dir,"damaged.mkv");
        // Decoder behavior can differ by FFmpeg build; only exercise the
        // success path if the synthetic damage produces a recognized error.
        bool recognized=false;
        try
        {
            var result=await job.RemuxVob(ClipFor(damaged),dest,_=>{},default);
            File.Delete(result.Path);
            Console.WriteLine("SKIP recovery success fixture: injected slice damage was not flagged by this decoder");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException)
        {
            recognized=ex.Message.Contains("Source decoder errors detected");
            check(!File.Exists(dest)&&!Directory.GetFiles(dir,"*.partial").Any(),"Strict corrupt VOB remux never publishes a failed decode");
            if(!recognized)Console.WriteLine("SKIP recovery success fixture: this build reports different damage: "+ex.Message);
        }
        if(recognized)
        {
            var recovery=await job.RemuxVob(ClipFor(damaged),dest,_=>{},default,true);
            check(recovery.Recovered&&recovery.Path==VobRecovery.Destination(dest)&&File.Exists(recovery.Path)&&!File.Exists(dest),
                "Opt-in damaged VOB preserves compressed streams and publishes labeled recovery");
            try{await job.RemuxVob(ClipFor(damaged),dest,_=>{},default,true);throw new Exception("Expected collision refusal");}
            catch(IOException){check(File.Exists(recovery.Path),"Recovery cannot overwrite previous source-errors MKV");}
        }
        string whole=Path.Combine(dir,"whole.vob"),split=Path.Combine(dir,"split.vob");
        await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=size=720x480:rate=30000/1001",
            "-t","8","-c:v","mpeg2video","-g","12","-bf","0","-b:v","3500k","-an","-f","vob",whole],default);
        var splitBytes=File.ReadAllBytes(whole)[(50*2048)..];
        File.WriteAllBytes(split,splitBytes);
        string splitDest=Path.Combine(dir,"split.mkv");
        bool startup=false;
        try
        {
            var strictSplit=await job.RemuxVob(ClipFor(split),splitDest,_=>{},default);
            File.Delete(strictSplit.Path);
            Console.WriteLine("SKIP split header: this decoder accepts synthetic split strictly");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException)
        {
            startup=ex.Message.Contains("Invalid frame dimensions 0x0",StringComparison.OrdinalIgnoreCase);
            check(!File.Exists(splitDest)&&!Directory.GetFiles(dir,"*.partial").Any(),"Strict failed split never publishes");
        }
        if(startup)
        {
            // Results can vary across FFmpeg builds (e.g. codec extradata,
            // decoder diagnostics or timing). Any failed checks must refuse.
            try
            {
                var result=await job.RemuxVob(ClipFor(split),splitDest,_=>{},default,true);
                check(result.Recovered&&result.Path==VobRecovery.Destination(splitDest)&&File.Exists(result.Path),
                    "Split header recovery verifies and labels output");
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException)
            {
                check(!File.Exists(splitDest)&&!File.Exists(VobRecovery.Destination(splitDest)),
                    "Split header recovery refuses unmatched verification: "+ex.Message);
            }
        }
        check(splitBytes.SequenceEqual(File.ReadAllBytes(split)),"Original split VOB unchanged");
        check(bytes.SequenceEqual(File.ReadAllBytes(clean))&&corrupt.SequenceEqual(File.ReadAllBytes(damaged))&&
            !Directory.GetFiles(dir,"*.partial").Any(),"Remux leaves original VOB files unchanged and no partial outputs");
    }
}
