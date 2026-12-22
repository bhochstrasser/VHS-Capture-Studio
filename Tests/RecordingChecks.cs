using Studio;
using System.Diagnostics;

internal static class RecordingChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        var mode = new InputMode("yuyv422",720,480,29.97m,false,false);
        var vid = new InputDevice("VIDBOX VCDE8 Video",null,true,0,1);
        var line = new InputDevice("Line (VIDBOX VCDE8 Audio)",null,false,0,1);
        var preview = PreviewPlan.Device(vid,line,mode,"Top field first");
        var test = new ArchivePlan(mode,"4:3","Top field first",true,false);
        var full = test with {Test=false};
        check(ArchivePlan.ParseTime("02:00:00")==7200 && ArchivePlan.ParseTime("00:00:01")==1 &&
            ArchivePlan.ParseTime("99:59:59")==359999,"Timer accepts exact hours through 99:59:59");
        check(new[]{"", "00:00:00","1:00:00","00:60:00","00:00:60","-1:00:00","aa:00:00"}.All(x=>ArchivePlan.ParseTime(x)==null),"Reject invalid or zero duration");
        var timed=full with {CaptureSeconds=7200,Warmup=true};
        check(timed.Arguments(preview,"f").Count(x=>x=="7203")==2 && timed.Folder=="Captures","Two hours plus warmup on archive and preview");
        check((timed with {Test=true}).LimitSeconds==30,"Test ignores duration");
        var args = test.Arguments(preview,"file with spaces.partial");
        var split = Array.IndexOf(args,"file with spaces.partial");
        check(args.Count(x=>x=="-i")==1 && args.Contains("-stdin") && args.Contains("-n") &&
              !args.Contains("-nostdin") && args.Last()=="pipe:1","One input with interactive stop, no overwrite and live preview");
        check(args[..split].Contains("setfield=tff") && !args[..split].Any(a=>a.Contains("bwdif")||a.Contains("setpts")||a.Contains("scale=")) &&
              args[(split+1)..].Any(a=>a.Contains("bwdif")),"Deinterlacing and preview timing isolated from archive");
        check(args.Count(x=>x=="-t")==2 && !full.Arguments(preview,"f").Contains("-t"),"30 s caps both outputs only in test mode");
        check((full with {Order="Bottom field first"}).Arguments(preview,"f").Contains("setfield=bff") &&
            !(full with {Order="Use source flag"}).Arguments(preview,"f").Any(a=>a.StartsWith("setfield=")), "BFF and source tags");
        check(!ArchivePlan.Supports(mode with {Format="mjpeg",Compressed=true}) && !ArchivePlan.Supports(mode with {Format="nv12"}),
            "Reject compressed and 4:2:0 input for archival 4:2:2");
        var reject = new PreviewResult(PreviewEnd.StartFailed, "Rejected", "Could not set video options");
        check(!test.Arguments(preview.RetryFor(reject)!,"f").Contains("-framerate"),"Recording supports VCDE8 rate fallback");
        var jitter=TestReport.Parse("""
            {"frames":[{"media_type":"video","best_effort_timestamp_time":"0.0"},
            {"media_type":"video","best_effort_timestamp_time":"0.0"},
            {"media_type":"video","best_effort_timestamp_time":"0.067"},
            {"media_type":"audio","best_effort_timestamp_time":"0.0","nb_samples":4800}]}
            """,mode);
        check(jitter is {Repeated:1,LongIntervals:1,TimingWarning:true},"Detect duplicate timestamps and double intervals separately");
        var gap = TestReport.Parse("""
            {"frames":[{"media_type":"video","best_effort_timestamp_time":"0.110"},
            {"media_type":"audio","best_effort_timestamp_time":"0","nb_samples":4783},
            {"media_type":"audio","best_effort_timestamp_time":"1.126","nb_samples":4800},
            {"media_type":"audio","best_effort_timestamp_time":"1.225","nb_samples":4800}]}
            """,mode);
        check(gap is {EarlyGaps:1, LaterGaps:0, FirstGapMs:>1026 and <1027, Overlaps:0, AudioWarning:true},
            "VIDBOX packet gap measured from PCM end, ignoring millisecond jitter");
        var late = TestReport.Parse("""
            {"frames":[{"media_type":"video","best_effort_timestamp_time":"0"},
            {"media_type":"audio","best_effort_timestamp_time":"4.000","nb_samples":4800},
            {"media_type":"audio","best_effort_timestamp_time":"4.200","nb_samples":4800},
            {"media_type":"audio","best_effort_timestamp_time":"4.270","nb_samples":4800},
            {"media_type":"audio","nb_samples":4800}]}
            """,mode);
        check(late is {EarlyGaps:0,LaterGaps:1,Overlaps:1,MissingAudio:1,AudioWarning:true},
            "Separate later gaps, overlaps and missing audio timestamps");
        var folder = Directory.CreateTempSubdirectory("VCS test 041 ");
        var logs = new List<string>();
        try
        {
            var target = ArchiveTarget.Create(folder.FullName,full);
            File.WriteAllText(target.Final,"existing");
            File.WriteAllText(target.Partial,"unfinished");
            try { target.Publish(); throw new Exception("Unexpected overwrite"); } catch(IOException){}
            check(File.ReadAllText(target.Final)=="existing" && File.ReadAllText(target.Partial)=="unfinished" &&
                Workspace.Read(Path.GetDirectoryName(target.Final)!,default).Count==1,"Existing file protected and partial hidden from workspace");
            check(ArchiveTarget.ResolveName("  ").StartsWith("VHS_Capture_") &&
                ArchiveTarget.ResolveName(" Game 1.MKV ")=="Game 1","Default and optional MKV extension");
            foreach (string bad in new[]{@"..\game","../game","A:B","NUL.txt","com1","LPT²","bad?","end.",".mkv",new string('a',151)})
            {
                bool rejected=false;
                try { ArchiveTarget.ResolveName(bad); } catch(InvalidDataException) { rejected=true; }
                check(rejected,"Reject invalid capture name " + bad[..Math.Min(12,bad.Length)]);
            }
            bool duplicate=false;
            try { ArchiveTarget.Create(folder.FullName,full with {CaptureName=Path.GetFileName(target.Final)}); }
            catch(IOException){duplicate=true;}
            check(duplicate,"Duplicate capture blocked before recording");
            check(Path.GetFileName(ArchiveTarget.Create(folder.FullName,test with {CaptureName="Game"}).Final).StartsWith("VHS_Test_"),
                "Test ignores manual capture name");
            var consent=ReplaceConsent.Read(target.Final);
            var replacement=full with {CaptureName=Path.GetFileName(target.Final),Replace=consent};
            var candidate=ArchiveTarget.Create(folder.FullName,replacement);
            File.WriteAllText(candidate.Partial,"new");
            try{candidate.Publish();throw new Exception("Unverified replace");}catch(IOException){}
            check(File.ReadAllText(target.Final)=="existing","Unverified capture cannot replace original");
            File.AppendAllText(target.Final," changed");
            try{candidate.Publish(true);throw new Exception("Changed target");}catch(IOException){}
            check(File.ReadAllText(target.Final)=="existing changed","Changed recording protected");
            replacement=replacement with {Replace=ReplaceConsent.Read(target.Final)};
            var ff = Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG") ?? "/usr/bin/ffmpeg";
            var probe = Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
            if (!File.Exists(ff) || !File.Exists(probe)) { Console.WriteLine("FFmpeg capture checks skipped."); return; }
            const string picture="testsrc2=size=720x480:rate=30000/1001,format=yuyv422";
            const string sound="aevalsrc=0.5*sin(2*PI*440*t)|0.125*sin(2*PI*880*t):s=48000,aformat=sample_fmts=s16";
            PreviewPlan Generated(bool realTime=false, string? duration=null) =>
                PreviewPlan.Build(mode,[..(realTime ? new[]{"-re"} : Array.Empty<string>()),
                    ..(duration!=null ? new[]{"-t",duration} : Array.Empty<string>()),"-f","lavfi","-i",picture,
                    ..(duration!=null ? new[]{"-t",duration} : Array.Empty<string>()),"-f","lavfi","-i",sound],"1:a:0","Top field first");
            foreach (bool lead in new[]{false,true})
            {
                var plan=full with {CaptureSeconds=2,Warmup=lead,CaptureName=lead?"Timed warm":"Timed cold"};
                var timer=new RecordingJob(folder.FullName,probe,plan,logs.Add);
                var resultTimed=await new PreviewSession(ff,Generated(),logs.Add){Recording=timer}.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(45));
                check(resultTimed.Message==null && timer.Saved!=null && timer.Report==null &&
                    Path.GetFileName(Path.GetDirectoryName(timer.Saved))=="Captures" && Math.Abs(timer.Duration-2)<.15,
                    $"Timed save with warmup={lead} ({timer.Duration:0.000}s) {resultTimed.Message}");
            }
            var shortTimer=new RecordingJob(folder.FullName,probe,full with {CaptureSeconds=6,CaptureName="Short timer"},logs.Add);
            var disconnected=await new PreviewSession(ff,Generated(false,"1"),logs.Add){Recording=shortTimer}.RunAsync(default);
            check(disconnected.Message!=null && shortTimer.Saved==null && File.Exists(shortTimer.Target!.Partial),"Premature timed EOF retains partial");
            var low = new RecordingJob(folder.FullName,probe,test,logs.Add) { Space = _=>0 };
            var lowResult = await new PreviewSession(ff,Generated(),logs.Add){Recording=low}.RunAsync(default);
            check(lowResult.Message?.Contains("GiB")==true && !File.Exists(low.Target!.Partial),"Low disk preflight prevents start");
            var job = new RecordingJob(folder.FullName,probe,test,logs.Add);
            var capture = new PreviewSession(ff,Generated(),logs.Add){ Recording=job };
            var result = await capture.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(65));
            check(result.Message==null && job.Saved!=null && File.Exists(job.Saved) &&
                !File.Exists(job.Target!.Partial) && Path.GetFileName(Path.GetDirectoryName(job.Saved))=="Test Videos","Test finalized after probe in Test Videos");
            check(job.Duration is >=29.96 and <=30.06 && job.Frames is 899 or 900 && job.Bytes>1000000,
                $"NTSC duration {job.Duration:0.000}s, {job.Frames} FFV1 frames and encoder size");
            check(job.Report is {Samples:1440000,TimingWarning:false} && job.Report.Pictures==job.Frames,
                "Full test decoded with continuous timestamps and complete PCM");
            check(capture.Media.Samples==1440000 && capture.Media.Frames>=898 && capture.Media.TakeFrame()!=null,
                "Live monitor received stereo samples and deinterlaced video");
            async Task<string> Output(string tool, params string[] options)
            {
                var info=new ProcessStartInfo(tool){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
                foreach(string a in options) info.ArgumentList.Add(a);
                using var proc=Process.Start(info)!;
                var text=proc.StandardOutput.ReadToEndAsync();
                var err=proc.StandardError.ReadToEndAsync();
                await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));
                if (proc.ExitCode!=0) throw new Exception(await err);
                return (await text).Trim();
            }
            var repeatedFile=Path.Combine(folder.FullName,"Timestamp collisions.mkv");
            await Output(ff,"-v","error","-f","lavfi","-i","testsrc2=size=160x120:rate=30000/1001:duration=4",
                "-f","lavfi","-i","sine=duration=4:sample_rate=48000","-vf","setpts='if(eq(mod(N,10),3),PTS-1,PTS)'",
                "-fps_mode","passthrough","-c:v","ffv1","-level","3","-slicecrc","1","-c:a","pcm_s16le",repeatedFile);
            var beforeCheck=File.ReadAllBytes(repeatedFile);
            RecordingJob.VerifyReplacement(ff,repeatedFile,120);
            check(beforeCheck.SequenceEqual(File.ReadAllBytes(repeatedFile)),"Replacement verification tolerates repeated timestamps without rewriting");
            try { RecordingJob.VerifyReplacement(ff,repeatedFile,121); throw new Exception("Missing frame accepted"); }
            catch(IOException){check(true,"Replacement rejects missing frames");}
            string saved=job.Saved!;
            string field=await Output(probe,"-v","error","-select_streams","v:0","-read_intervals","%+#1",
                "-show_entries","frame=interlaced_frame,top_field_first","-of","csv=p=0",saved);
            if (field!="") check(field=="1,1" && job.Report?.TopFirst==job.Frames,"Every decoded archive frame retains TFF flags");
            else Console.WriteLine("FFprobe frame field flags unavailable");
            string[] hash=["-f","hash","-hash","sha256","-"];
            string[] video=["-pix_fmt","yuv422p","-fps_mode","passthrough",..hash];
            string v1=await Output(ff,["-v","error","-f","lavfi","-i",picture,"-t","30",..video]);
            string v2=await Output(ff,["-v","error","-xerror","-i",saved,"-map","0:v:0",..video]);
            check(v1.StartsWith("SHA256=") && v1==v2,"All decoded archive video bytes match source in planar 4:2:2");
            string a1=await Output(ff,["-v","error","-f","lavfi","-i",sound,"-t","30",..hash]);
            string a2=await Output(ff,["-v","error","-xerror","-i",saved,"-map","0:a:0",..hash]);
            check(a1.StartsWith("SHA256=") && a1==a2,"All decoded stereo PCM bytes match source with monitor muted");
            var warm = test with { Warmup=true };
            // Feed the same discontinuous clock to both branches via a timed input.
            string fixture = Path.Combine(folder.FullName,"gap.mkv");
            await Output(ff,"-v","error","-f","lavfi","-i",sound,"-af",
                "asetnsamples=n=4800,asetpts=PTS+gte(N\\,4800)*49248","-t","35","-c:a","pcm_s16le",fixture);
            string combined = Path.Combine(folder.FullName,"combined.mkv");
            await Output(ff,"-v","error","-itsoffset","0.110","-f","lavfi","-i",
                "color=size=720x480:rate=30000/1001,format=yuyv422","-i",fixture,"-t","35",
                "-c:v","ffv1","-g","1","-c:a","copy","-fps_mode","passthrough",combined);
            var glitch = PreviewPlan.Build(mode,["-i",combined],"0:a:0");
            var options = warm.Arguments(glitch,"test.partial");
            check(!options.Contains("-ss") && options.Contains("-segment_times") && options.Count(a=>a=="-i")==1,
                "Both outputs start immediately from a single interleaved input");
            var warmJob = new RecordingJob(folder.FullName,probe,warm,logs.Add);
            var warmSession = new PreviewSession(ff,glitch,logs.Add){ Recording=warmJob };
            var warmResult = await warmSession.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(80));
            check(warmResult.Message==null && warmJob.Saved!=null && warmJob.Report is {Samples:>1420000 and <=1440000,TimingWarning:false}
                  && warmJob.Frames is >=894 and <=900 && warmJob.Frames==warmJob.Report.Pictures && !File.Exists(warmJob.Target!.LeadFile) && warmSession.Media.Frames>960,
                  $"Warmup excludes startup gap, retains about 30 s and live preview ({warmJob.Report?.Samples} pairs)");
            string expectedPcm = await Output(ff,["-v","error","-i",fixture,"-af",
                $"atrim=start_sample={1534752-warmJob.Report!.Samples}:end_sample=1534752",..hash]);
            string savedPcm = await Output(ff,["-v","error","-i",warmJob.Saved!,"-map","0:a:0",..hash]);
            check(expectedPcm.StartsWith("SHA256=") && savedPcm==expectedPcm,
                "Warmup retains byte-identical PCM after segment boundary");
            var small = mode with {Width=160,Height=120};
            var coldPlan = PreviewPlan.Build(small,["-f","lavfi","-i","color=size=160x120:rate=30000/1001,format=yuyv422",
                "-i",fixture],"1:a:0");
            var coldJob = new RecordingJob(folder.FullName,probe,test with {Mode=small},logs.Add);
            var coldResult = await new PreviewSession(ff,coldPlan,logs.Add){Recording=coldJob}.RunAsync(default);
            check(coldResult.Message==null && coldJob.Report is {EarlyGaps:1,LaterGaps:0, Samples:1390752,TimingWarning:true}
                && coldJob.Notice?.Contains("Audio timing")==true,"Warmup off reproduces VIDBOX sample count and warns");
            try { RecordingJob.VerifyReplacement(ff,candidate.Partial);throw new Exception("Invalid media"); }
            catch(IOException){check(File.Exists(target.Final),"Corrupt replacement rejected");}
            var replaceJob=new RecordingJob(folder.FullName,probe,replacement,logs.Add);
            using(var stopReplace=new CancellationTokenSource(2300))
            {
                await new PreviewSession(ff,Generated(true),logs.Add){Recording=replaceJob}.RunAsync(stopReplace.Token);
                check(replaceJob.Saved==target.Final && new FileInfo(target.Final).Length>1000,"Verified replacement with a real capture");
            }
            var timedSwap=new RecordingJob(folder.FullName,probe,replacement with {Replace=ReplaceConsent.Read(target.Final),CaptureSeconds=2},logs.Add);
            await new PreviewSession(ff,Generated(),logs.Add){Recording=timedSwap}.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(45));
            check(timedSwap.Saved==target.Final && Math.Abs(timedSwap.Duration-2)<.1,"Automatic timed stop verifies and publishes replacement");
            var manual = new RecordingJob(folder.FullName,probe,full with {CaptureSeconds=120, Aspect="16:9", Order="Bottom field first", CaptureName="Game 1 – 100%.mkv"},logs.Add);
            var session = new PreviewSession(ff,Generated(true),logs.Add){ Recording=manual };
            // Start this timeout after the preceding replacement tests have finished.
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var run = session.RunAsync(stop.Token);
            while (!run.IsCompleted && session.Media.Frames<35 && !stop.IsCancellationRequested) await Task.Delay(30);
            stop.Cancel();
            var stopped=await run.WaitAsync(TimeSpan.FromSeconds(25));
            check(stopped.Message==null && manual.Duration>0.9 && manual.Saved!=null &&
                Path.GetFileName(manual.Saved)=="Game 1 – 100%.mkv" && Path.GetFileName(Path.GetDirectoryName(manual.Saved))=="Captures","Manual q stop drains both outputs, verifies 16:9 and publishes in Captures");
            foreach (bool earlyStop in new[]{true,false})
            {
                var real = new RecordingJob(folder.FullName,probe,warm with {Test=false},logs.Add);
                using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(13));
                var live = new PreviewSession(ff,PreviewPlan.Build(mode,["-re","-i",combined],"0:a:0"),logs.Add){Recording=real};
                var task = live.RunAsync(cancel.Token);
                while (!task.IsCompleted && !cancel.IsCancellationRequested &&
                    (earlyStop ? live.Media.Frames<15 : real.Phase!="Recording" || live.Media.Frames<135))
                    await Task.Delay(50);
                bool reached = !cancel.IsCancellationRequested && !task.IsCompleted;
                cancel.Cancel();
                var outcome = await task.WaitAsync(TimeSpan.FromSeconds(20));
                check(reached && outcome.Message==null && !File.Exists(real.Target!.LeadFile) &&
                    (earlyStop ? real.Saved==null && !File.Exists(real.Target.Partial) :
                     real.Saved!=null && real.Duration>1 && real.Frames>30),
                    earlyStop ? "Stopping during warmup publishes no recording" : "Real-time single input reaches Recording and saves on manual stop");
            }
            int spaceChecks=0;
            var filling=new RecordingJob(folder.FullName,probe,full,logs.Add) {
                Space=_=>++spaceChecks==1 ? 8*ArchivePlan.Reserve : 0 };
            await new PreviewSession(ff,Generated(true),logs.Add){ Recording=filling }.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(25));
            check(filling.Saved!=null && filling.Notice?.Contains("GiB")==true,"Free space guard stops gracefully and retains a playable file");
            try
            {
                ArchiveProbe.Check(probe,saved,full with {Aspect="16:9"},logs.Add);
                throw new Exception("Wrong aspect accepted");
            }
            catch (InvalidDataException) { check(true,"Probe rejects a mismatched aspect"); }
            var originalBytes=File.ReadAllBytes(target.Final);
            var swap=replacement with {Replace=ReplaceConsent.Read(target.Final)};
            int checks=0;
            var guarded=new RecordingJob(folder.FullName,probe,swap,logs.Add) {
                Space=_=>++checks==1 ? 8*ArchivePlan.Reserve : 0 };
            await new PreviewSession(ff,Generated(true),logs.Add){Recording=guarded}.RunAsync(default).WaitAsync(TimeSpan.FromSeconds(25));
            check(guarded.Saved==null && originalBytes.SequenceEqual(File.ReadAllBytes(target.Final)),"Low disk preserves old file during replacement");
            var interruptedTest=new RecordingJob(folder.FullName,probe,test,logs.Add);
            var shortResult=await new PreviewSession(ff,Generated(false,"1"),logs.Add){ Recording=interruptedTest }.RunAsync(default);
            check(shortResult.Message!=null && interruptedTest.Saved==null && File.Exists(interruptedTest.Target!.Partial),
                "Premature end cannot silently pass as 30 s test");
            var ended=new RecordingJob(folder.FullName,probe,full,logs.Add);
            var endedResult=await new PreviewSession(ff,Generated(false,"1"),logs.Add){ Recording=ended }.RunAsync(default);
            check(endedResult.End==PreviewEnd.Disconnected && ended.Saved==null && File.Exists(ended.Target!.Partial),
                "Unexpected input EOF preserves partial and does not report success");
        }
        catch { foreach (var l in logs) Console.Error.WriteLine(l); throw; }
        finally { folder.Delete(true); }
    }
}
