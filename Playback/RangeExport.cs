using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal enum OutputKind { Working, Nvidia, Software }

internal sealed partial class RangeExport(string ffmpeg,string probe,Action<string> log)
{
    internal Func<string,long> Space {get;init;} = Workspace.AvailableBytes;
    internal void CheckSpace(string folder)
    {
        if (Space(folder) < 64L * 1024 * 1024)
            throw new IOException("Less than 64 MiB free on the export drive. Free space or choose another destination.");
    }

    public OutputSettings? Settings {get;init;}
    private static string Seconds(double value) => value.ToString("0.######",CultureInfo.InvariantCulture);
    internal static string Destination(string folder,Cut cut,OutputKind kind) =>
        Path.Combine(folder,cut.Name+(kind==OutputKind.Working ? ".mkv" : ".mp4"));

    // Protect the open recording while allowing its name in another output directory.
    internal static bool MatchesSource(string source, string destination) =>
        string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase);

    internal static List<string> Arguments(string path,Cut cut,OutputKind kind,bool? interlaced,string output,Restoration? defaults=null,bool audio=true,FrameSize frame=default,Finishing? finish=null,OutputSettings? options=null,int sampleRate=0,int originalIndex=-1,string? primaryWave=null)
    {
        var args=new List<string>{"-nostdin","-hide_banner","-loglevel","error","-xerror","-n","-progress","pipe:1",
            "-ss",Seconds(cut.Start),"-i",path,"-t",Seconds(cut.End-cut.Start),
            "-map","0:V:0","-map",primaryWave==null?"0:a:0?":"1:a:0","-map_chapters","-1","-map_metadata","-1","-fps_mode",kind==OutputKind.Working?"passthrough":"cfr"};
        if(kind!=OutputKind.Working)
        {
            if(primaryWave!=null)args.InsertRange(args.IndexOf("-t"),["-ss",Seconds(cut.Start),"-i",primaryWave]);
            var restore=cut.Effective(defaults??new());
            var fx=finish??new();
            var vf=new[]{Deinterlace(interlaced,options?.Scan??ScanMode.Auto),restore.Video(frame),fx.Effects(cut.End-cut.Start,false)};
            var af=new[]{audio && primaryWave==null?restore.Audio(sampleRate:sampleRate,includeCleanup:true):"",fx.Effects(cut.End-cut.Start,true)};
            if(vf.Any(x=>x!=""))args.AddRange(["-vf",string.Join(",",vf.Where(x=>x!=""))]);
            if(audio && af.Any(x=>x!=""))args.AddRange([originalIndex>=0?"-filter:a:0":"-af",string.Join(",",af.Where(x=>x!=""))]);
            if(audio && originalIndex>=0)
            {
                args.AddRange(["-map",$"0:a:{originalIndex}"]);
                LabelDualAudio(args,true);
            }
        }
        AddEncoder(args,kind,options);
        args.Add(output);
        return args;
    }

    private static string Deinterlace(bool? scan,ScanMode mode)
    {
        if(mode==ScanMode.Auto && scan==false)return "";
        string cadence=mode==ScanMode.Frame?"send_frame":"send_field";
        string apply=mode!=ScanMode.Auto || scan==true?"all":"interlaced";
        return $"bwdif=mode={cadence}:parity=auto:deint={apply},fps=source_fps";
    }

    private static void AddEncoder(List<string> args,OutputKind kind,OutputSettings? options)
    {
        if(kind==OutputKind.Working)
            args.AddRange(["-c:v","ffv1","-level","3","-g","1","-slicecrc","1","-c:a","pcm_s16le","-f","matroska"]);
        else (options??new(Speed:kind==OutputKind.Software?7:6)).Encode(args,kind);
    }

    internal static string MediaFailureMessage(string error,int code)
    {
        var lines=DvdRecovery.Lines(error);
        var relevant=lines.Where(s=>!DvdRecovery.OpeningDiagnostic(s)).ToArray();
        var picked=relevant.Length>0?relevant:lines;
        string message=string.Join("\n",picked.Length>5 ? picked.Take(2).Concat(picked.TakeLast(3)) : picked);
        return message.Length==0?"Media tool failed with exit code "+code:
            message.Length<=650?message:message[^650..];
    }

    private async Task Execute(string exe,IEnumerable<string> args,Action<string> line,CancellationToken token,bool strict=false,Action<string>? diagnostic=null,bool allowProbeDiagnostics=false,int timeoutMs=0,Func<string,bool>? consumeDiagnostic=null)
    {
        token.ThrowIfCancellationRequested();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        if(timeoutMs>0)limit.CancelAfter(timeoutMs);
        var runToken=limit.Token;
        var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in args) start.ArgumentList.Add(a);
        if(consumeDiagnostic!=null)start.Environment["AV_LOG_FORCE_NOCOLOR"]="1";
        log(exe+" "+string.Join(" ",args));
        using var process=Process.Start(start) ?? throw new IOException("Could not start media tool.");
        void Kill() { try { if(!process.HasExited) process.Kill(true); } catch(Exception ex){log(ex.Message);} }
        using var registration=runToken.Register(Kill);
        // Optional streaming consumer for per-frame diagnostics. The normal
        // error path is unchanged; consumed informational lines are not retained.
        async Task<string> ReadDiagnostics()
        {
            var remaining=new System.Text.StringBuilder();
            while(await process.StandardError.ReadLineAsync() is string text)
                if(!consumeDiagnostic!(text))remaining.AppendLine(text);
            return remaining.ToString();
        }
        var errors=consumeDiagnostic==null?process.StandardError.ReadToEndAsync():ReadDiagnostics();
        try
        {
            while(await process.StandardOutput.ReadLineAsync(runToken) is string text) line(text);
            await process.WaitForExitAsync(runToken);
            runToken.ThrowIfCancellationRequested();
            string error=(await errors).Trim();
            diagnostic?.Invoke(error);
            if(error.Length>0 && process.ExitCode==0 && !strict && (exe!=probe || allowProbeDiagnostics)) log(error);
            if(process.ExitCode!=0 || ((strict || (exe==probe && !allowProbeDiagnostics)) && error.Length>0))
            {
                log(error);
                throw new IOException(MediaFailureMessage(error,process.ExitCode));
            }
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested && limit.IsCancellationRequested)
        {throw new TimeoutException(Path.GetFileName(exe)+" timed out while reading media.");}
        finally
        {
            Kill();
            await process.WaitForExitAsync();
            // Do not dispose redirected streams while a diagnostic read is still active.
            try { await errors; } catch(Exception ex){log("Media diagnostics drain: "+ex.Message);}
        }
    }

    // Only the unique temporary filename owned by this operation is removed.
    // Cancellation cannot interrupt cleanup; Windows may briefly retain a file handle.
    internal static async Task DeletePartialAsync(string path,Action<string> log,Action<string>? delete=null,int retryMs=200)
    {
        delete??=File.Delete;
        for(int attempt=0;;attempt++)
        {
            try
            {
                delete(path);
                return;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                if(attempt==14)
                {
                    string message="Temporary output could not be removed: "+path+". Close any program using it and delete it manually.";
                    log(message+" "+ex.Message);
                    throw new IOException(message,ex);
                }
                await Task.Delay(retryMs);
            }
        }
    }

    internal async Task<string> One(Clip clip,Cut cut,string folder,OutputKind kind,PlaybackInfo info,
        Action<ExportProgress> progress,CancellationToken token,Restoration? defaults=null,ReplaceConsent? consent=null,Cut[]? join=null,Finishing? finish=null)
    {
        token.ThrowIfCancellationRequested();
        if(join==null)cut.Validate(info.Duration>0 ? info.Duration+.25 : double.MaxValue);
        else cut.Validate(double.MaxValue);
        Edits.CheckSource(clip);
        var dest=Destination(folder,cut,kind);
        if(MatchesSource(clip.FullPath,dest))
            throw new IOException("The output path matches the source recording. Change the folder, name or export format.");
        Directory.CreateDirectory(folder);
        CheckSpace(folder);
        if(consent!=null)consent.Check(dest);
        else if(File.Exists(dest)) throw new IOException("Already exists: "+dest);
        var part=Path.Combine(folder,".vcs-"+Guid.NewGuid().ToString("N")+".partial");
        double duration=join==null?cut.End-cut.Start:
            (kind==OutputKind.Working?new Finishing():finish??new()).Plan(join).Duration;
        try
        {
            int originalIndex=KeepOriginalAudio && kind!=OutputKind.Working && info.Audio!="No audio stream"
                ?await OriginalAudioIndex(clip.FullPath,token):-1;
            string? wave=kind==OutputKind.Working?null:PrimaryWave;
            var args=join!=null?Joined(clip.FullPath,join,kind,info,part,defaults??new(),finish??new(),Settings,originalIndex,wave):Arguments(clip.FullPath,cut,kind,info.Interlaced,part,defaults,info.Audio!="No audio stream",info.Frame,finish,Settings,info.AudioRate,originalIndex,wave);
            var clock=new ExportClock("Encoding",duration,progress);
            progress(new("Encoding",0));
            long lastCheck = Environment.TickCount64;
            await Execute(ffmpeg,args,line =>
            {
                clock.Add(line);
                long now = Environment.TickCount64;
                if (now - lastCheck < 1000) return;
                CheckSpace(folder);
                lastCheck = now;
            },token);
            clock.Complete();
            EncodeSeconds+=clock.Seconds;
            log($"Encoding · {clock.Frames} frames · {clock.Seconds:F2} s · {duration/Math.Max(.001,clock.Seconds):F1}×");
            progress(new("Checking timing…"));
            var timing=new PacketTiming();
            await Execute(probe,["-v","error","-show_packets","-show_entries","packet=stream_index,pts_time,duration_time",
                "-of","csv=p=0",part],timing.Add,token);
            string warning=timing.Check(duration,info.Audio!="No audio stream");
            if(originalIndex>=0)
            {
                await VerifyDualAudio(part,"aac",token);
                string secondary=timing.CheckSecondary();
                if(secondary!="")warning=(warning+" "+secondary).Trim();
            }
            await Verify(part,kind,clock.Frames,duration,progress,token);
            Edits.CheckSource(clip);
            token.ThrowIfCancellationRequested();
            if(consent==null)File.Move(part,dest,false);
            else
            {
                consent.Check(dest);
                token.ThrowIfCancellationRequested();
                File.Replace(part,dest,null);
            }
            log("Saved "+dest+" "+warning);
            return warning;
        }
        finally { if(File.Exists(part)) File.Delete(part); }
    }
}

internal sealed class PacketTiming
{
    private readonly double[] first={double.PositiveInfinity,double.PositiveInfinity,double.PositiveInfinity},end={0,0,0};
    private double gap;
    private static bool Parse(string s,out double n)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&double.IsFinite(n);
    internal void Add(string line)
    {
        var f=line.Split(',');
        if(f.Length<3 || !int.TryParse(f[0],out int i) || i is <0 or >2 || !Parse(f[1],out double pts)) return;
        if(i==1 && double.IsFinite(first[1])) gap=Math.Max(gap,Math.Abs(pts-end[1]));
        first[i]=Math.Min(first[i],pts);
        end[i]=Math.Max(end[i],pts+(Parse(f[2],out double d)?d:0));
    }
    internal string CheckSecondary()
    {
        if(!double.IsFinite(first[2]))throw new InvalidDataException("Missing expected original audio packets.");
        double start=first[2]-first[0],finish=end[2]-end[0];
        return Math.Abs(start)>.1 || Math.Abs(finish)>.1
            ? $"Review original audio sync. Start {start*1000:F0} ms, end {finish*1000:F0} ms relative to video." : "";
    }
    internal string Check(double duration,bool audio)
    {
        if(!double.IsFinite(first[0]) || audio && !double.IsFinite(first[1])) throw new InvalidDataException("Missing expected video or audio.");
        if(Math.Abs(end[0]-duration)>.5 || first[0]>.5) throw new InvalidDataException("Video timing differs from selection by more than 0.5 s. Check the source.");
        if(!audio) return "";
        double start=first[1]-first[0],finish=end[1]-end[0];
        return gap>.0101 || Math.Abs(start)>.1 || Math.Abs(finish)>.1
            ? $"Review sync. Audio start {start*1000:F0} ms, end {finish*1000:F0} ms relative to video, largest audio gap/overlap {gap*1000:F0} ms." : "";
    }
}
