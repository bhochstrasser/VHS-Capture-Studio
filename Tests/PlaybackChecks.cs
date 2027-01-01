using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Studio;

internal static class PlaybackChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        var temp = Directory.CreateTempSubdirectory("vcs-player-");
        try
        {
            var settings = Path.Combine(temp.FullName,"settings.json");
            File.WriteAllText(settings,"""{"Light":true,"Folder":1}""");
            var prefs = Preferences.Load(settings,out _);
            check(prefs.MpvPath == @"E:\mpv\mpv.exe" && prefs.Light && prefs.Folder == 1, "Existing workspace gains default mpv path");
            prefs.MpvPath = @"C:\Video Tools\mpv.exe";
            prefs.PlayerMuted = true;
            check(prefs.ShowChapterMarkers,"Existing preferences default chapter ticks on");
            prefs.ShowChapterMarkers=false;
            prefs.PlayerVolume = 145;
            prefs.Save(settings);
            var saved = Preferences.Load(settings,out _);
            check(saved.MpvPath == prefs.MpvPath && saved.PlayerMuted && saved.PlayerVolume == 100 && !saved.ShowChapterMarkers,"Remember playback preferences, chapter ticks and bound volume");
            check(Transport.Clock(2760.15) == "00:46:00.150", "Basketball tape timecode");
            check(Transport.Clock(90000) == "25:00:00.000", "Timecode beyond 24 hours");
            check(Transport.Clock(double.NaN) == Transport.Clock(-1), "Invalid media time");
            check(Transport.Target(10,40,100)==25 && Transport.Target(-10,40,100)==0 && Transport.Target(55,40,100)==100,"Clamp timeline drag");
            check(Transport.Target(1,0,90)==0 && Transport.Target(1,10,0)==0, "Unmeasured timeline");
            check((string)Transport.Seek(1,false)[2]=="absolute+keyframes" && (string)Transport.Seek(1,true)[2]=="absolute+exact","Fast scrub and exact release");
            check(Transport.SpeedAt(0)==1 && Transport.SpeedAt(1)==2 && Transport.SpeedAt(2)==4 && Transport.SpeedAt(3)==8 && Transport.SpeedAt(9)==8 && Transport.SpeedAt(-1)==1,"Discrete shuttle speeds");
            check(Transport.FrameStep(true,0).SequenceEqual(new object[]{"frame-step"}) &&
                  Transport.FrameStep(false,0).SequenceEqual(new object[]{"frame-back-step"}),"Legacy single-frame commands");
            foreach(int index in new[]{0,1,2,3})
                check(Transport.JumpSeconds(-10,index)==-10*Transport.SpeedAt(index) && Transport.JumpSeconds(1,index)==Transport.SpeedAt(index),"Scaled chronological jumps");
            foreach(int index in new[]{1,2,3})
            {
                int count=Transport.SpeedAt(index);
                check(Transport.FrameStep(true,index).SequenceEqual(new object[]{"frame-step",count,"mute"}) &&
                      Transport.FrameStep(false,index).SequenceEqual(new object[]{"frame-step",-count,"seek"}),"Native signed "+count+"-frame commands");
            }
            check(Transport.EditPosition(2,5,true,true)==0 && Transport.EditPosition(2,5,true,false)==5 && Transport.EditPosition(2,5,false,true)==2,"Direction-aware edit boundaries");
            check(Transport.ReplayStart(5,false)==0 && Transport.ReplayStart(5,true)==4.95 && Transport.ReplayStart(.01,true)==0,"Reverse replay starts inside source");
            var args = MpvSession.StartInfo(prefs.MpvPath,"test",12345678901,83,true);
            check(!args.UseShellExecute && args.ArgumentList.Contains("--wid=12345678901") && args.ArgumentList.Contains("--keepaspect=yes"),"Full handle width and source aspect");
            check(args.ArgumentList.Contains("--mute=yes") && args.ArgumentList.Contains("--volume=83") && args.ArgumentList.Contains("--deinterlace=auto"),"Playback defaults");
            var audioPreview=MpvSession.StartInfo(prefs.MpvPath,"test",0,83,false,audioOnly:true);
            check(audioPreview.ArgumentList.Contains("--aid=2") && audioPreview.ArgumentList.Contains("--loop-file=inf") &&
                  !audioPreview.ArgumentList.Contains("--ao=null"),"Audio-only comparison uses a real audio output and loops B");
            var resumed=MpvSession.StartInfo(prefs.MpvPath,"test",1,83,true,true,123.456);
            check(resumed.ArgumentList.Contains("--pause=yes") && resumed.ArgumentList.Contains("--start=123.456") &&
                  resumed.ArgumentList.Contains("--hr-seek=yes"),"Resume source paused at invariant absolute timestamp");
            check(!args.ArgumentList.Any(a=>a.StartsWith("--start=")) && !args.ArgumentList.Contains("--pause=yes"),"Single-file open retains normal startup");
            var fresh=MpvSession.StartInfo(prefs.MpvPath,"test",1,83,true,true,0);
            check(fresh.ArgumentList.Contains("--pause=yes") && !fresh.ArgumentList.Any(a=>a.StartsWith("--start=")),"First session visit opens paused at beginning");
            string unusual = "A \"quote\" & 雪 \\ test\n.mkv";
            using var json = JsonDocument.Parse(MpvSession.Encode("loadfile",unusual,"replace"));
            check(json.RootElement.GetProperty("command")[1].GetString()==unusual,"IPC round trip for special filenames");
            const string sample = """
            {"streams":[{"codec_type":"video","disposition":{"attached_pic":1}},
            {"codec_type":"audio","sample_rate":"48000","codec_name":"pcm_s16le","channels":2},
            {"codec_type":"video","codec_name":"ffv1","width":720,"height":480,"display_aspect_ratio":"4:3","pix_fmt":"yuv422p",
            "field_order":"tt","avg_frame_rate":"0/0","r_frame_rate":"30000/1001"}],"format":{"duration":"2760.150"}}
            """;
            var info = PlaybackInfo.Parse(sample);
            var master = info.Footer("game.mkv");
            check(master.Contains("MKV") && master.Contains("FFV1") && master.Contains("PCM 48 kHz") && master.Contains("interlaced"), "Capture source footer");
            var export = PlaybackInfo.Parse(sample.Replace("ffv1","av1").Replace("pcm_s16le","aac")
                .Replace("30000/1001","60000/1001").Replace("field_order\":\"tt","field_order\":\"progressive")).Footer("visit.mp4");
            check(export.Contains("MP4") && export.Contains("AV1") && export.Contains("AAC 48 kHz") &&
                export.Contains("progressive") && export.Contains("720 × 480") && export.Contains((60000.0/1001).ToString("0.###")+" fps") &&
                !export.Contains("Lossless") && !export.Contains("FFV1"), "AV1 export footer uses source streams and cadence");
            check(PlaybackInfo.Parse(sample.Replace("ffv1","h264")).Footer("other.mkv").Contains("H.264"), "MKV does not imply FFV1");
            check(PlaybackInfo.Parse(sample.Replace("ffv1","hevc")).Footer("other.mp4").Contains("HEVC"), "HEVC source footer");
            check(info.Video.Contains("720 × 480") && info.Format.Contains("4:3") && info.Format.Contains("29.97"),"Skip cover and parse anamorphic NTSC with fallback rate");
            check(info.Interlaced==true && info.Format.Contains("Top field") && info.Duration==2760.15,"FFV1 interlaced metadata");
            check(info.Audio.Contains("48000") && info.Audio.Contains("PCM_S16LE"),"Read PCM even when audio listed first");
            check(PlaybackInfo.Parse(sample.Replace("\"tt\"","\"progressive\"")).Interlaced==false,"Progressive scan");
            check(PlaybackInfo.Parse(sample.Replace("\"tt\"","\"bb\"")).Format.Contains("Bottom field"),"Bottom field first");
            var ambiguous=sample.Replace("\"tt\"","\"tb\"");
            check(PlaybackInfo.Parse(ambiguous).Format.Contains("order uncertain"),"Ambiguous FFV1 does not guess without decoded flags");
            check(PlaybackInfo.Parse(ambiguous.Replace("ffv1","h264")).Format.Contains("Bottom field first"),"Keep H.264 display-order semantics");
            check(PlaybackInfo.SampleOrder("""{"frames":[{"interlaced_frame":0,"top_field_first":0},{}]}""")==null,"Ignore progressive and missing flags");
            var mixed=PlaybackInfo.SampleOrder("""{"frames":[{"interlaced_frame":1,"top_field_first":1},{"interlaced_frame":1,"top_field_first":0}]}""");
            check(PlaybackInfo.Parse(ambiguous,mixed).Format.Contains("Mixed field order"),"Conflicting field flags are reported as mixed");
            var unknown = PlaybackInfo.Parse("""{"streams":[{"codec_type":"video"}]}""");
            check(unknown.Interlaced==null && unknown.Audio=="No audio stream" && unknown.Duration==0,"Missing scan, audio and duration");
            check(unknown.Footer("silent.mov").Contains("No audio") && unknown.Footer("silent.mov").Contains("Unknown video"), "Unknown streams avoid capture defaults");
            try { PlaybackInfo.Parse("""{"streams":[]}"""); throw new Exception("Expected rejection"); }
            catch (InvalidDataException) { check(true,"No video track"); }
            using (var unavailable = new MpvSession(_ => {}))
            {
                try { await unavailable.Run(Path.Combine(temp.FullName,"missing.exe"),1,settings,80,false); throw new Exception("Expected missing executable"); }
                catch (FileNotFoundException ex) { check(ex.Message.Contains("Settings"),"Missing player points to Settings"); }
            }
            using (var removed = new MpvSession(_ => {}))
            {
                try { await removed.Run(prefs.MpvPath,1,Path.Combine(temp.FullName,"missing.mkv"),80,false); throw new Exception("Expected missing recording"); }
                catch (FileNotFoundException ex) { check(ex.Message.Contains("Workspace"),"Removed file points to Workspace"); }
            }
            var ff = Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG") ?? "/usr/bin/ffmpeg";
            var mpv = Environment.GetEnvironmentVariable("VCS_TEST_MPV");
            if (mpv == null || !File.Exists(ff)) { Console.WriteLine("Set VCS_TEST_MPV and VCS_TEST_FFMPEG to include real mpv tests."); return; }
            var path = Path.Combine(temp.FullName, "Clip & test 雪.mkv");
            var start = new ProcessStartInfo(ff) { UseShellExecute=false, CreateNoWindow=true };
            foreach (var a in new[]{"-v","error","-f","lavfi","-i","testsrc2=s=320x240:r=30000/1001","-f","lavfi","-i","sine=sample_rate=48000",
                "-t","5","-vf","setfield=tff","-c:v","ffv1","-level","3","-g","1","-pix_fmt","yuv422p","-c:a","pcm_s16le","-ac","2",path}) start.ArgumentList.Add(a);
            using var generator = Process.Start(start)!;
            await generator.WaitForExitAsync();
            check(generator.ExitCode==0,"Generated interlaced playback fixture");
            var folder = Path.GetDirectoryName(ff)!;
            if (OperatingSystem.IsLinux())
            {
                File.CreateSymbolicLink(Path.Combine(temp.FullName,"ffprobe.exe"),Path.Combine(folder,"ffprobe"));
                folder = temp.FullName;
            }
            var real = await PlaybackInfo.Read(new MediaTools(_=>{}),folder,path,default);
            check(real.Duration>4.9 && real.Video.Contains("FFV1") && real.Interlaced==true,"Real FFprobe reads working master");
            var original = File.ReadAllBytes(path);
            using var session = new MpvSession(Console.WriteLine);
            var messages = Channel.CreateUnbounded<JsonElement>();
            session.Message += e => messages.Writer.TryWrite(e);
            var run = OperatingSystem.IsLinux() ? LinuxPlayer(session,mpv,path,temp.FullName)
                : session.Run(mpv,0,path,70,true);
            async Task<JsonElement> Until(string name, Func<JsonElement,bool>? accept = null)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                while (true)
                {
                    var next = messages.Reader.ReadAsync(limit.Token).AsTask();
                    if (await Task.WhenAny(run,next)==run) { await run; throw new IOException("mpv exited"); }
                    var e = await next;
                    if (e.TryGetProperty("error",out _)) throw new IOException(e.ToString());
                    if (e.GetProperty("event").GetString()==name && accept==null) return e;
                    if (accept!=null && e.TryGetProperty("name",out var prop) && prop.GetString()==name &&
                        e.TryGetProperty("data",out var data) && accept(data)) return data;
                }
            }
            try
            {
                await Until("file-loaded");
                check(true,"Real mpv loads Unicode path via JSON IPC");
                session.Send("set_property","pause",true);
                await Until("pause",d=>d.ValueKind==JsonValueKind.True);
                check(true,"Real mpv pauses");
                session.Send(Transport.Seek(3.25,false));
                await Until("time-pos",d=>Math.Abs(d.GetDouble()-3.25)<0.10);
                check(true,"Keyframe preview during a drag");
                session.Send(Transport.Seek(2.0,true));
                var at = await Until("time-pos",d=>d.GetDouble()>=1.94 && d.GetDouble()<2.1);
                check(true,"Real mpv exact seek");
                session.Send("frame-step");
                var next = await Until("time-pos",d=>d.GetDouble()>at.GetDouble());
                check(true,"Real forward step");
                session.Send("frame-back-step");
                await Until("time-pos",d=>d.GetDouble()<next.GetDouble());
                check(true,"Real reverse step");
                session.Send("seek",1,"relative+exact");
                await Until("time-pos",d=>Math.Abs(d.GetDouble()-3.0)<0.15);
                session.Send("seek",-1,"relative+exact");
                await Until("time-pos",d=>Math.Abs(d.GetDouble()-2.0)<0.15);
                check(true,"Positive and negative relative jumps");
                session.Send("observe_property",82,"speed");
                session.Send("observe_property",83,"play-direction");
                session.Send("set_property","speed",2);
                await Until("speed",d=>d.GetDouble()==2);
                session.Send("set_property","speed",1);
                await Until("speed",d=>d.GetDouble()==1);
                session.Send("set_property","play-direction","backward");
                await Until("play-direction",d=>d.GetString()=="backward");
                session.Send("set_property","pause",false);
                await Until("time-pos",d=>d.GetDouble()<1.6 && d.GetDouble()>0);
                check(true,"Actual native reverse playback decreases the source clock");
                session.Send("set_property","pause",true);
                await Until("pause",d=>d.ValueKind==JsonValueKind.True);
                session.Send("set_property","play-direction","forward");
                await Until("play-direction",d=>d.GetString()=="forward");
                check(true,"Restore normal shuttle direction and speed");
                session.Send("set_property","deinterlace","no");
                await Until("deinterlace",d=>d.ToString() is "no" or "False");
                session.Send("set_property","deinterlace","yes");
                await Until("deinterlace",d=>d.ToString() is "yes" or "True");
                check(true,"Real deinterlace toggle");
                session.Send("set_property","volume",37);
                await Until("volume",d=>Math.Abs(d.GetDouble()-37)<0.01);
                session.Send("cycle","mute");
                await Until("mute",d=>d.ValueKind==JsonValueKind.False);
                check(true,"Real playback volume and mute");
                session.Send(Transport.Seek(4.65,true));
                session.Send("set_property","pause",false);
                await Until("eof-reached",d=>d.ValueKind==JsonValueKind.True);
                check(!run.IsCompleted,"Hold at EOF");
                session.Send(Transport.Seek(0,true));
                session.Send("set_property","pause",false);
                await Until("time-pos",d=>d.GetDouble()<0.5);
                check(true,"Replay from start");
                var r=new Restoration(6,4,3,1.1,5,2,1,4,4,2,2,-3,true);
                session.Send("observe_property",81,"video-out-params/w");
                session.Send("vf","set","@vcs:lavfi=["+r.Video()+"]");
                session.Send("af","set","@vcs:lavfi=["+r.Audio(true)+"]");
                await Until("video-out-params/w",d=>d.ToString()=="312");
                check(true,"Live mpv applies restoration crop");
                if(OperatingSystem.IsLinux())
                {
                    await Until("meter",d=>double.TryParse(d.ToString(),out var peak) && peak is >-24.2 and <-23.9);
                    check(true,"Stereo mpv meter sees -3 dB adjustment before player volume");
                }
                session.Send("vf","set","");
                session.Send("af","set","");
                await Until("video-out-params/w",d=>d.ToString()=="320");
                check(true,"Before/after removes preview filters");
            }
            finally { session.Dispose(); await run.WaitAsync(TimeSpan.FromSeconds(5)); }
            if(OperatingSystem.IsWindows())
            {
                using var reopened=new MpvSession(Console.WriteLine);
                var replies=Channel.CreateUnbounded<JsonElement>();
                reopened.Message+=e=>replies.Writer.TryWrite(e);
                var resumeRun=reopened.Run(mpv,0,path,70,true,true,2.4);
                using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(20));
                bool requested=false, sawPause=false;
                try
                {
                    while(true)
                    {
                        var next=replies.Reader.ReadAsync(limit.Token).AsTask();
                        if(await Task.WhenAny(resumeRun,next)==resumeRun){await resumeRun;throw new IOException("mpv exited during resume");}
                        var e=await next;
                        if(e.TryGetProperty("name",out var name) && name.GetString()=="pause" &&
                            e.TryGetProperty("data",out var pause))sawPause=pause.ValueKind==JsonValueKind.True;
                        if(e.TryGetProperty("event",out var type) && type.GetString()=="playback-restart" && !requested)
                        {requested=true;reopened.ReadSessionPosition();}
                        if(e.TryGetProperty("request_id",out var id) && id.ToString()=="705")
                        {
                            check(e.GetProperty("error").GetString()=="success" &&
                                  Math.Abs(e.GetProperty("data").GetDouble()-2.4)<.10 && sawPause,
                                  "Real mpv reopens paused at remembered playhead");
                            break;
                        }
                        if(e.TryGetProperty("error",out var error) && error.GetString()!="success")throw new IOException(e.ToString());
                    }
                }
                finally {reopened.Dispose();await resumeRun.WaitAsync(TimeSpan.FromSeconds(5));}
            }
            check(File.ReadAllBytes(path).SequenceEqual(original),"No changes to source after playback");
        }
        finally { temp.Delete(true); }
    }

    // Headless Linux runners may lack Unix sockets. Send the same JSON to
    // mpv's stdin IPC client. Lua relays native observations on stdout.
    private static async Task LinuxPlayer(MpvSession session,string mpv,string path,string directory)
    {
        var script = Path.Combine(directory,"observe.lua");
        File.WriteAllText(script, """
            local utils = require 'mp.utils'
            function emit(event)
             io.stdout:write(utils.format_json(event) .. '\n')
             io.stdout:flush()
            end
            mp.register_event('file-loaded', function() emit({event='file-loaded'}) end)
            mp.add_periodic_timer(.08,function()
              local levels=mp.get_property_native('af-metadata/vcs')
              if levels and levels['lavfi.astats.2.Peak_level'] then
                emit({event='property-change',name='meter',data=levels['lavfi.astats.2.Peak_level']})
              end
            end)
            for _,key in ipairs({'video-out-params/w','time-pos','pause','deinterlace','mute','volume','eof-reached','duration'}) do
             mp.observe_property(key,'native',function(name,data)
               if data~=nil then emit({event='property-change',name=name,data=data}) end
             end)
            end
            """);
        var start = MpvSession.StartInfo(mpv,"test",0,70,true);
        start.ArgumentList.Remove("--input-ipc-server=test");
        start.ArgumentList.Add("--input-ipc-client=fd://0");
        start.ArgumentList.Add("--script="+script);
        start.ArgumentList.Add("--terminal=no");
        start.RedirectStandardInput = true;
        using var process = Process.Start(start)!;
        process.ErrorDataReceived += (_,e) => { if (e.Data!=null) Console.WriteLine(e.Data); };
        process.BeginErrorReadLine();
        try
        {
            await session.Exchange(process.StandardOutput,process.StandardInput.BaseStream,path,process.WaitForExitAsync());
        }
        catch (Exception) when (session.Token.IsCancellationRequested) { }
        finally
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
        }
    }
}
