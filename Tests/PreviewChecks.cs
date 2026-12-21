using Studio;
using System.Diagnostics;
using System.Text;

internal static class PreviewChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        var video = new InputDevice("VIDBOX VCDE8 Video", @"@device_pnp_\\?\usb#test", true, 0, 1);
        var line = new InputDevice("Line (VIDBOX VCDE8 Audio)", "@device_cm_line", false, 0, 1);
        var ntsc = new InputMode("yuyv422",720,480,29.97m,false,false);
        var webcam = new InputMode("mjpeg",1920,1080,30,true,false);
        var input = InputFooter.Describe(ntsc,"4:3",false,true);
        check(input.Text == $"Input · 720 × 480 · {ntsc.Fps:0.###} fps · YUYV422 · 4:3" && !input.PreviewOnly, "VIDBOX settings footer");
        check(InputFooter.Describe(ntsc,"16:9",false,true).Text.EndsWith("16:9"), "Draft aspect changes the footer");
        var hd = InputFooter.Describe(webcam,"16:9",false,true);
        check(hd.PreviewOnly && hd.Text == "Input · 1920 × 1080 · 30 fps · MJPEG · 16:9", "Compressed webcam preview warning");
        check(InputFooter.Describe(webcam,"16:9",false,false) == hd, "Preview-only Capture avoids recording claims");
        check(InputFooter.Describe(ntsc,"4:3",false,false).Text.StartsWith("Recording format"), "Capture labels supported output");
        check(InputFooter.Describe(webcam,null,true,true) == InputFooter.Describe(null,null,true,true), "Rescan clears stale input mode");
        check(!InputFooter.Describe(null,null,false,true).PreviewOnly, "Missing mode has no preview claim");
        var vhs = PreviewPlan.Device(video,line,ntsc);
        var profile = new CaptureProfile(video.Key,video.Name,line.Key,line.Name,ntsc.Key,"4:3","Top field first");
        check(PreviewSession.KeepMonitor(profile,profile with {},true),"Unmuted monitor follows the same capture profile");
        check(!PreviewSession.KeepMonitor(null,profile,true) && !PreviewSession.KeepMonitor(profile,profile,false),
            "Direct record, muted transition and fresh preview stay muted");
        check(!PreviewSession.KeepMonitor(profile,profile with{AudioId="other"},true),"Changed input never inherits unmute");
        check(!PreviewSession.MuteForFailure(false,false,null) && !PreviewSession.MuteForFailure(true,true,null),
            "Keep monitor through startup and healthy audio");
        check(PreviewSession.MuteForFailure(true,false,null) && PreviewSession.MuteForFailure(false,false,"error"),
            "Stall or playback failure still mutes");
        var cam = PreviewPlan.Device(video with { Alias = null, Name = "HD Web Camera" },line,webcam);
        string Arg(PreviewPlan p, string key) => p.Arguments[Array.IndexOf(p.Arguments,key)+1];
        check(vhs.Arguments.Count(a => a == "-i") == 1 && Arg(vhs,"-i") == $"video={video.Alias}:audio={line.Alias}", "Single DirectShow device graph");
        check(Arg(vhs,"-framerate") == "29.97" && Arg(vhs,"-pixel_format") == "yuyv422", "VCDE8 advertised 29.97 fps and YUY2 selection");
        check(Arg(cam,"-vcodec") == "mjpeg" && !cam.Arguments.Contains("-pixel_format") &&
              Arg(cam,"-i").Contains("HD Web Camera:audio="), "MJPEG and spaces in device name");
        check(cam.Width == 1280 && cam.Height == 720 && Arg(cam,"-video_size") == "1920x1080", "Webcam source preserved with bounded preview");
        check(vhs.Width == 720 && vhs.Height == 480 && vhs.Arguments.Last() == "pipe:1", "Full SD preview over stdout");
        check(Arg(PreviewPlan.Device(video,line,ntsc with {Height=576, Fps=25}),"-framerate") == "25", "PAL frame rate");
        check(!Arg(vhs,"-vf").Contains("bwdif") && Arg(PreviewPlan.Device(video,line,ntsc,"Bottom field first"),"-vf").Contains("parity=bff"), "Deinterlacing opt-in and field order");
        try { PreviewPlan.Device(video with { Alias=null, Count=2 },line,ntsc); throw new Exception("Unsafe duplicate"); }
        catch (ArgumentException) { check(true, "Ambiguous input blocked"); }
        check(PreviewStream.Decibels(0) == -60 && PreviewStream.Decibels(32768) == 0 &&
            Math.Abs(PreviewStream.Decibels(16384) + 6.02) < .01, "Logarithmic dBFS scale");

        static void Chunk(BinaryWriter writer, string name, byte[] data)
        {
            writer.Write(Encoding.ASCII.GetBytes(name));
            writer.Write(data.Length);
            writer.Write(data);
            if ((data.Length & 1) == 1) writer.Write((byte)0);
        }
        using var fixture = new MemoryStream();
        var writer = new BinaryWriter(fixture);
        writer.Write("RIFF"u8); writer.Write(uint.MaxValue); writer.Write("AVI "u8);
        Chunk(writer,"JUNK",[1,2,3]);
        writer.Write("LIST"u8); writer.Write(uint.MaxValue); writer.Write("movi"u8);
        Chunk(writer,"00dc",[]);
        Chunk(writer,"00dc",Enumerable.Repeat((byte)1,16).ToArray());
        Chunk(writer,"01wb",[0,128,0,0]);
        Chunk(writer,"00db",Enumerable.Repeat((byte)2,16).ToArray());
        Chunk(writer,"01wb",[0,0,0,64]);
        byte[] source = fixture.ToArray();
        var trace = new List<string>();
        var diagSession = new PreviewSession("unused",new PreviewPlan(2,2,[]),trace.Add);
        var d = diagSession.Diagnostics;
        d.Configure(29.97,"FFmpeg test",true);
        d.Tick(diagSession, trace.Add, Environment.TickCount64);
        check(trace.Count == 0 && !d.Enabled, "Diagnostics default off");
        d.Set(true, diagSession, trace.Add);
        diagSession.Media.Read(new MemoryStream(source),null,default);
        diagSession.Media.Statistics(reset:true);
        d.Submitted(true,1);
        d.Submitted(false,10);
        d.Tick(diagSession,trace.Add,Environment.TickCount64);
        check(trace.Last().Contains("streams preview") && trace.Last().Contains("frames=2") &&
            trace.Last().Contains("pairs=2") && trace.Last().Contains("queued20ms=10 sent20ms=1 dropped20ms=1"),
            "Diagnostic counters survive meter resets and distinguish drops");
        check(MonitorDiagnostics.Next(0)==1000 && MonitorDiagnostics.Next(1000)==5000 &&
            MonitorDiagnostics.Next(5000)==10000 && MonitorDiagnostics.Next(10000)==30000 &&
            MonitorDiagnostics.Next(30000)==60000, "Startup and 30-second schedule");
        d.Closed();
        d.Set(false,diagSession,trace.Add);
        int lines = trace.Count;
        d.Tick(diagSession,trace.Add,Environment.TickCount64+31000);
        d.Finish(diagSession,trace.Add);
        check(trace.Count == lines && trace.Last().Contains("queued20ms=0"),"Diagnostic switch off stops reports");
        var recording = new PreviewSession("unused",vhs,trace.Add) {
            Recording = new RecordingJob("unused","unused",new ArchivePlan(ntsc,"4:3","Top field first",false),trace.Add) };
        recording.Diagnostics.Configure(29.97,"FFmpeg Full",false);
        recording.Diagnostics.Set(true,recording,trace.Add);
        recording.Diagnostics.Tick(recording,trace.Add,Environment.TickCount64+31000);
        check(trace.Last().Contains("sample record warmup_s=3 out_s="), "Recording progress logged");
        recording.Diagnostics.Finish(recording,trace.Add);
        check(trace.Last().Contains("end record"),"Diagnostic summary at stop");
        var reader = new PreviewStream(2,2);
        reader.Read(new PartialStream(source),null,default);
        check(reader.Frames == 2 && reader.Samples == 2, "Fragmented pipe with padding and empty video chunks");
        var held = reader.TakeFrame()!;
        check(held.All(b => b == 2) && reader.TakeFrame() == null, "Latest frame replaces stale frames");
        check(reader.TakePeaks() == (32768,16384) && reader.TakePeaks() == (0,0), "Independent signed peaks and atomic reset");
        reader.Read(new MemoryStream(source),null,default);
        check(!ReferenceEquals(reader.TakeFrame(),held), "In-use display buffer is not reused");
        try { reader.Read(new MemoryStream(source[..^1]),null,default); throw new Exception("Missing short-read detection"); }
        catch (EndOfStreamException) { check(true, "Truncated packet rejected"); }
        try { reader.Read(new MemoryStream(new byte[24]),null,default); throw new Exception("Missing signature check"); }
        catch (InvalidDataException) { check(true, "Bad stream signature rejected"); }

        string? tool = Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG");
        if (string.IsNullOrEmpty(tool) && File.Exists("/usr/bin/ffmpeg")) tool = "/usr/bin/ffmpeg";
        if (string.IsNullOrEmpty(tool)) { Console.WriteLine("Set VCS_TEST_FFMPEG to include live FFmpeg tests."); return; }
        static PreviewPlan Generated(InputMode mode, bool live, string? order = null)
        {
            string rate = mode.IsNtsc ? "30000/1001" : "30";
            string duration = live ? "" : ":d=1";
            string[] speed = live ? ["-re"] : [];
            return PreviewPlan.Build(mode, [.. speed, "-f","lavfi","-i",
                $"color=red:s={mode.Width}x{mode.Height}:r={rate}{duration},drawbox=y=0:h=100:w=iw:c=blue:t=fill",
                .. speed, "-f","lavfi","-i",
                "aevalsrc=0.5*sin(2*PI*440*t)|0.125*sin(2*PI*880*t):s=48000"+duration], "1:a:0",order);
        }
        const string deviceFailure = """
            [in#0 @ 1234] Could not set video options
            [in#0 @ 1234] Error opening input: I/O error
            Error opening input file video=@device_fixture:audio=@device_line
            Error opening input files: I/O error
            """;
        check(PreviewResult.Reason(deviceFailure) == "Could not set video options", "Driver error takes precedence over generic I/O error");
        var rejected = new PreviewResult(PreviewEnd.StartFailed,"Rejected",deviceFailure);
        var retry = vhs.RetryFor(rejected)!;
        check(retry != null && !retry.Arguments.Contains("-framerate") && retry.RetryFor(rejected) == null,
            "One VCDE8 driver-timing retry at most");
        int rateIndex = Array.IndexOf(vhs.Arguments, "-framerate");
        check(vhs.Arguments.Take(rateIndex).Concat(vhs.Arguments.Skip(rateIndex+2)).SequenceEqual(retry!.Arguments),
            "Retry preserves selected hardware and every option except rate");
        check(cam.RetryFor(rejected) == null && vhs.RetryFor(PreviewResult.Stopped) == null &&
            vhs.RetryFor(rejected with {Details="Device in use"}) == null &&
            vhs.RetryFor(rejected with {End=PreviewEnd.Disconnected}) == null, "No retry on unrelated or interrupted sessions");
        var otherPlan = PreviewPlan.Device(video with {Name="Other card"},line,ntsc);
        check(Arg(otherPlan,"-framerate") == "30000/1001" && otherPlan.RetryFor(rejected) == null, "Other NTSC cards unchanged");
        var before = new PreviewSession("must-not-run",vhs,_=>{});
        var alreadyStopped = before.RunAsync(new CancellationToken(true));
        check((await alreadyStopped).End == PreviewEnd.Stopped && alreadyStopped.IsCompletedSuccessfully,
            "Immediate stop returns normally before launch");
        if (OperatingSystem.IsLinux())
        {
            var staging = Directory.CreateTempSubdirectory("vcs-preview-");
            try
            {
                var testTool = Path.Combine(staging.FullName, "ffmpeg test");
                void Prepare(string contents)
                {
                    File.WriteAllText(testTool, "#!/bin/sh\n" + contents);
                    if (OperatingSystem.IsLinux()) File.SetUnixFileMode(testTool,UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
                string reject = "cat >&2 <<'END'\n"+deviceFailure+"\nEND\nexit 7\n";
                Prepare(reject);
                var messages = new List<string>();
                var unable = new PreviewSession(testTool,vhs,messages.Add);
                var failJob = unable.RunAsync(default);
                var failed = await failJob.WaitAsync(TimeSpan.FromSeconds(5));
                check(failJob.IsCompletedSuccessfully && failed.End == PreviewEnd.StartFailed &&
                      failed.Message!.Contains("Could not set video options"),"Zero frames reports the driver cause without throwing");
                check(messages.Count(m=>m.StartsWith("Preview start:")) == 2 &&
                      failed.Details.Contains("Driver timing") && failed.Details.Contains("FFmpeg exit 7"),
                      "Diagnostics retained for both failed attempts");
                Prepare("case \" $* \" in\n*' -framerate '*)\n"+reject+";;\nesac\n"+
                    "exec /usr/bin/ffmpeg -hide_banner -loglevel error -re -f lavfi -i 'color=blue:s=720x480:r=30000/1001' "+
                    "-f lavfi -i anullsrc=r=48000:cl=stereo -map 0:v -map 1:a -pix_fmt bgra -c:v rawvideo -threads:v 1 -c:a pcm_s16le -f avi pipe:1\n");
                var recovered = new PreviewSession(testTool,vhs,_=>{});
                using var limit = new CancellationTokenSource(9000);
                var recovery = recovered.RunAsync(limit.Token);
                while(!recovery.IsCompleted && !limit.IsCancellationRequested &&
                       (recovered.Media.Frames < 3 || recovered.Media.Samples == 0)) await Task.Delay(25);
                limit.Cancel();
                var outcome = await recovery.WaitAsync(TimeSpan.FromSeconds(4));
                check(recovered.DriverTiming && recovered.Media.Frames >= 3 && recovered.Media.Samples > 0 &&
                      outcome == PreviewResult.Stopped, "Rate refusal then successful synthetic blue-screen preview with silence");
                Prepare("exec /bin/sleep 10\n");
                using var early = new CancellationTokenSource(200);
                var opening = new PreviewSession(testTool,vhs,_=>{});
                var stopped = await opening.RunAsync(early.Token).WaitAsync(TimeSpan.FromSeconds(4));
                check(!opening.DriverTiming && stopped == PreviewResult.Stopped, "Stop during device initialization avoids retry");
            }
            finally { staging.Delete(true); }
        }
        foreach (var (mode,order) in new (InputMode,string?)[] {(ntsc,null),(webcam,null),(ntsc,"Top field first")})
        {
            var plan = Generated(mode,false,order);
            var start = new ProcessStartInfo(tool) { RedirectStandardOutput=true, RedirectStandardError=true, UseShellExecute=false };
            foreach(var arg in plan.Arguments) start.ArgumentList.Add(arg);
            using var proc = Process.Start(start)!;
            var tail = proc.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(15000);
            using var kill = deadline.Token.Register(() => { if(!proc.HasExited) proc.Kill(); });
            int blocks = 0;
            var media = new PreviewStream(plan.Width,plan.Height);
            media.Read(proc.StandardOutput.BaseStream, data =>
            {
                if(data.Length != 3840) throw new Exception("Wrong playback block size");
                blocks++;
            },deadline.Token);
            await proc.WaitForExitAsync(deadline.Token);
            var log = await tail;
            if(proc.ExitCode != 0) throw new Exception(log);
            string test = mode.Width + "x" + mode.Height + (order == null ? "" : " deinterlaced");
            check(media.Frames == 30 && media.Samples == 48000 && blocks == 50, test+" one second of video and PCM");
            var pixels = media.TakeFrame()!;
            check(pixels[0] > 225 && pixels[2] < 10 && pixels[3] == 255 &&
                pixels[^4] < 10 && pixels[^2] > 225, test+" upright BGRA output");
            var maximum = media.Statistics();
            check(maximum.LeftRms == "-9.0" && maximum.RightRms == "-21.1", test + " FFmpeg per-channel RMS");
            check(maximum.Frames == 48000 && maximum.Left.PeakText == "-6.0" && maximum.Right.PeakText == "-18.1" &&
                maximum.Left.FullScale + maximum.Right.FullScale == 0, test + " FFmpeg peak hold and headroom");
            var peak = media.TakePeaks();
            check(Math.Abs(peak.Left-16384)<=2 && Math.Abs(peak.Right-4096)<=2, test+" unequal stereo tone levels");
        }
        for (int cycle=0;cycle<2;cycle++)
        {
            using var duration = new CancellationTokenSource(10000);
            var session = new PreviewSession(tool,Generated(ntsc,true),_=>{});
            check(session.Volume == 0,"Session starts muted");
            var job = session.RunAsync(duration.Token);
            while(!job.IsCompleted && !duration.IsCancellationRequested && (session.Media.Frames < 5 || session.Media.Samples < 4800))
                await Task.Delay(20);
            duration.Cancel();
            var end = await job.WaitAsync(TimeSpan.FromSeconds(4));
            check(job.IsCompletedSuccessfully && end == PreviewResult.Stopped && session.Media.Frames >= 5 && session.Media.Samples >= 4800,
                "Normal completion after live stop #"+(cycle+1));
            var rms = session.Media.Statistics();
            check(Math.Abs(double.Parse(rms.LeftRms)+9.03)<0.12 && Math.Abs(double.Parse(rms.RightRms)+21.07)<0.12,
                "Generated audio levels consistent across preview starts #"+(cycle+1));
        }
        if (OperatingSystem.IsLinux())
        {
            var stalled = new PreviewSession("/bin/sleep",new PreviewPlan(2,2,["12"]),_=>{});
            var end = await stalled.RunAsync(default,300).WaitAsync(TimeSpan.FromSeconds(5));
            check(end.End == PreviewEnd.TimedOut && end.Message!.Contains("No video"),"Watchdog reports timeout without throwing");
        }
    }

    private sealed class PartialStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(Span<byte> bytes) => base.Read(bytes[..Math.Min(bytes.Length,3)]);
    }
}
