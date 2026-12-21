using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// One worker owns the output until FFmpeg has closed it and FFprobe has
// checked it. The UI only reads counters and requests a graceful stop.
internal sealed class RecordingJob(string root, string probe, ArchivePlan spec, Action<string> log)
{
    public ArchivePlan Spec => spec;
    public ArchiveTarget? Target { get; private set; }
    public string? Saved { get; private set; }
    public string? Notice { get; private set; }
    public TestReport? Report { get; private set; }
    public double Duration { get; private set; }
    public bool Retried { get; private set; }
    private long bytes, available, frames, microseconds;
    private volatile string phase = "Preparing";
    private int warnings;
    public long Bytes => Interlocked.Read(ref bytes);
    public long Available => Interlocked.Read(ref available);
    public long Frames => Interlocked.Read(ref frames);
    public TimeSpan Elapsed => TimeSpan.FromTicks(Math.Clamp(Interlocked.Read(ref microseconds),0,TimeSpan.MaxValue.Ticks/10)*10);
    public string Phase => phase;
    public int Warnings => Volatile.Read(ref warnings);
    internal Func<string,long> Space { get; init; } = path => new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;

    private void RemoveLead(ArchiveTarget target)
    {
        try { File.Delete(target.LeadFile); }
        catch (Exception ex) { log("Warmup file retained. " + ex.Message); }
    }

    private void RefreshSpace()
    {
        long free = Space(Target!.Partial);
        Interlocked.Exchange(ref available,free);
        if (free < ArchivePlan.Reserve)
            throw new IOException("Less than 1 GiB free on the capture drive.");
    }

    private async Task<string> Progress(StreamReader reader)
    {
        var tail = new StringBuilder();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is string line)
        {
            int at = line.IndexOf('=');
            string key = at > 0 ? line[..at] : "";
            if (key is "frame" or "total_size" or "out_time_us" or "drop_frames" or "dup_frames")
            {
                if (long.TryParse(line.AsSpan(at+1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long count))
                {
                    if (key == "frame") Interlocked.Exchange(ref frames,count);
                    else if (key == "total_size") Interlocked.Exchange(ref bytes,count);
                    else if (key == "out_time_us") Interlocked.Exchange(ref microseconds,count);
                    else if (count > 0) Interlocked.Exchange(ref warnings,1);
                }
                continue;
            }
            if (key is "fps" or "bitrate" or "out_time" or "out_time_ms" or "speed" or "progress" ||
                key.StartsWith("stream_",StringComparison.Ordinal)) continue;
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (line.Contains("frame dropped",StringComparison.OrdinalIgnoreCase) ||
                line.Contains("dropping",StringComparison.OrdinalIgnoreCase) ||
                line.Contains("buffer too full",StringComparison.OrdinalIgnoreCase) ||
                line.Contains("non-monoton",StringComparison.OrdinalIgnoreCase) ||
                line.Contains("corrupt",StringComparison.OrdinalIgnoreCase) ||
                line.Contains("timestamp discontinuity",StringComparison.OrdinalIgnoreCase))
                Interlocked.Exchange(ref warnings,1);
            tail.AppendLine(line);
            if (tail.Length > 8192) tail.Remove(0, tail.Length-6000);
        }
        return tail.ToString();
    }

    public PreviewResult Run(string executable, PreviewPlan preview, PreviewStream media, Action<byte[]> play,
        CancellationToken stop, int startupMs, int stallMs)
    {
        try
        {
            if (stop.IsCancellationRequested) return PreviewResult.Stopped;
            Target = ArchiveTarget.Create(root,spec);
            RefreshSpace();
            if (!File.Exists(probe)) throw new IOException("FFprobe unavailable. Refresh devices in Settings.");
            var result = RunAttempt(executable,preview,media,play,stop,startupMs,stallMs);
            // Only retry a rejected mode before an output was opened.
            if (!stop.IsCancellationRequested && media.Samples == 0 && !File.Exists(Target.Partial) && !File.Exists(Target.LeadFile) && !File.Exists(Target.MediaFile) &&
                preview.RetryFor(result) is PreviewPlan retry)
            {
                Retried = true;
                log("Capture retry with VIDBOX device timing.");
                result = RunAttempt(executable,retry,media,play,stop,startupMs,stallMs);
            }
            return result;
        }
        catch (Exception ex)
        {
            log("Capture failed. " + ex);
            return new(PreviewEnd.Unexpected,ex.Message,ex.ToString());
        }
        finally
        {
            phase = "Finished";
            if (Saved == null && Target != null && File.Exists(Target.Partial))
                log("Capture left for recovery at " + Target.Partial);
        }
    }

    internal static void VerifyReplacement(string executable,string path,long expectedFrames=0)
    {
        // This is a decode check. Closely spaced VIDBOX timestamps can collapse
        // to the same tick at the null muxer. Number frames ONLY on the discard
        // branch and require a complete decode, including the original PCM.
        var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true};
        foreach(var arg in new[]{"-nostdin","-v","error","-xerror","-nostats","-progress","pipe:1",
            "-i",path,"-map","0:v:0","-map","0:a:0","-vf","settb=1/30,setpts=N",
            "-fps_mode","passthrough","-enc_time_base:v","1:30","-f","null","-"})
            start.ArgumentList.Add(arg);
        using var child=Process.Start(start) ?? throw new IOException("Cannot verify replacement.");
        var errors=child.StandardError.ReadToEndAsync();
        long count=0;
        bool ended=false;
        while(child.StandardOutput.ReadLine() is string line)
        {
            if(line.StartsWith("frame=",StringComparison.Ordinal))
                long.TryParse(line.AsSpan(6),NumberStyles.Integer,CultureInfo.InvariantCulture,out count);
            if(line=="progress=end")ended=true;
        }
        child.WaitForExit();
        string error=errors.GetAwaiter().GetResult();
        if(child.ExitCode!=0 || !string.IsNullOrWhiteSpace(error))
            throw new IOException("Replacement decode failed. Original retained. "+error[..Math.Min(error.Length,300)]);
        if(!ended || count<=0 || (expectedFrames>0 && count!=expectedFrames))
            throw new IOException($"Incomplete replacement verification ({count} of {expectedFrames} frames). Original retained.");
    }

    private PreviewResult RunAttempt(string executable, PreviewPlan preview, PreviewStream media, Action<byte[]> play,
        CancellationToken stop, int startupMs, int stallMs)
    {
        var target = Target!;
        var start = new ProcessStartInfo(executable) {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true,
            RedirectStandardOutput=true, RedirectStandardError=true, StandardErrorEncoding=Encoding.UTF8
        };
        start.Environment["AV_LOG_FORCE_NOCOLOR"]="1";
        if (spec.Warmup && (File.Exists(target.LeadFile) || File.Exists(target.MediaFile)))
            throw new IOException("Temporary capture name in use.");
        string[] args = spec.Arguments(preview,target.Partial);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        log("Capture start " + executable + " " + string.Join(" ",args));
        if (stop.IsCancellationRequested) return PreviewResult.Stopped;
        phase = "Opening";
        using var process = Process.Start(start) ?? throw new IOException("Could not start FFmpeg.");
        var errors = Progress(process.StandardError);
        long started = Environment.TickCount64;
        long lastSpace = started, sentAt = 0;
        bool requested = false, forced = false;
        string? fault = null;
        using var finished = new CancellationTokenSource();
        // Continue draining both pipes while FFmpeg flushes its encoders and
        // writes the Matroska trailer. Preview cancellation would kill it.
        var guard = Task.Run(async () =>
        {
            try
            {
                while (!finished.IsCancellationRequested && !process.HasExited)
                {
                    long now = Environment.TickCount64;
                    if (sentAt == 0)
                    {
                        if (now-lastSpace >= 1000)
                        {
                            try { RefreshSpace(); } catch (Exception ex) { fault = ex.Message; }
                            lastSpace = now;
                        }
                        long video = media.LastVideo, audio = media.LastAudio;
                        if (video == 0 ? now-started > startupMs : now-video > stallMs)
                            fault ??= "No video arriving. Check the capture device.";
                        if (audio == 0 ? now-started > startupMs : now-audio > stallMs)
                            fault ??= "No audio arriving. Check the recording input.";
                        if (spec.LimitSeconds is int limit && now-started > startupMs + (limit+spec.LeadSeconds+10)*1000L)
                            fault ??= spec.Test ? "Test exceeded its time limit." : "Timed recording exceeded its time limit. Check input timing.";
                        if (stop.IsCancellationRequested || fault != null)
                        {
                            requested = stop.IsCancellationRequested;
                            sentAt = now;
                            phase = "Finalizing";
                            try
                            {
                                process.StandardInput.BaseStream.WriteByte((byte)'q');
                                process.StandardInput.BaseStream.Flush();
                            }
                            catch (IOException) { /* FFmpeg may already be closing the input. */ }
                        }
                        else if (spec.Warmup && !File.Exists(target.MediaFile))
                        {
                            if (video != 0) phase = "Warming up";
                            if (now-started > startupMs + 10000) fault = "Warmup did not finish. Check input timing.";
                        }
                        else if (Frames > 0)
                        {
                            phase = "Recording";
                            if (spec.Warmup) Interlocked.Exchange(ref bytes,new FileInfo(target.MediaFile).Length);
                        }
                        else if (video != 0 && spec.Warmup) phase = "Warming up";
                    }
                    else if (now-sentAt > 15000)
                    {
                        forced = true;
                        process.Kill();
                        break;
                    }
                    await Task.Delay(200).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                if (process.HasExited) return;
                fault = "Recorder supervision failed. " + ex.Message;
                process.Kill();
            }
        });
        Exception? readerError = null;
        try
        {
            using var stream = new BufferedStream(process.StandardOutput.BaseStream,65536);
            media.Read(stream,play,CancellationToken.None);
        }
        catch (Exception ex) { readerError = ex; }
        finally
        {
            if (!process.WaitForExit(readerError == null ? 15000 : 2000))
            {
                forced = true;
                process.Kill();
                process.WaitForExit(3000);
            }
            finished.Cancel();
            guard.GetAwaiter().GetResult();
        }
        if (!process.HasExited) throw new IOException("FFmpeg did not close. Check the partial file.");
        string tail = errors.GetAwaiter().GetResult();
        string details = $"FFmpeg exit {process.ExitCode} · {Frames} frames · {Elapsed} · {Bytes} bytes\n" +
            $"Warmup {spec.LeadSeconds} s · Monitor audio since reset (includes any warmup since reset). {media.Statistics().Summary}\n{tail}" + (readerError?.ToString() ?? "");
        log("Capture ended. " + details);
        if (spec.Warmup && File.Exists(target.MediaFile))
            File.Move(target.MediaFile,target.Partial,overwrite:false);
        if (requested && spec.Warmup && !File.Exists(target.Partial) && process.ExitCode == 0 && !forced && fault == null && readerError == null)
        {
            RemoveLead(target);
            Notice = "Stopped during warmup.";
            return new(PreviewEnd.Stopped,null,details);
        }
        if (!forced && process.ExitCode == 0 && (Frames == 0 || !File.Exists(target.Partial)))
            return new(PreviewEnd.StartFailed, fault ?? "No recording frames arrived. Check the input and retry with warmup off.",details);
        if (forced) return new(PreviewEnd.TimedOut, "FFmpeg did not finish normally. Check the partial file.", details);
        if (process.ExitCode != 0 || readerError != null || media.Frames == 0 || media.Samples == 0)
        {
            var reason = PreviewResult.Reason(tail);
            return new(media.Frames == 0 ? PreviewEnd.StartFailed : PreviewEnd.Unexpected,
                fault ?? (reason.Length > 0 ? "FFmpeg: " + reason : "Incomplete video or audio. Check the log."),details);
        }
        if (!requested && spec.LimitSeconds == null && fault == null)
            return new(PreviewEnd.Disconnected,"Input ended before Stop. Check the partial file.",details);
        phase = "Checking";
        if (spec.Warmup)
        {
            int lead = ArchiveProbe.LeadFrames(probe,target.LeadFile,log);
            Interlocked.Add(ref frames,-lead);
            log($"Warmup excluded {lead} frames. Retained {Frames} frames.");
            details = $"Retained {Frames} frames after warmup. Encoder totals include warmup.\n" + details;
        }
        Duration = ArchiveProbe.Check(probe,target.Partial,spec,log);
        bool timedFinish = !requested && fault == null && spec.LimitSeconds.HasValue;
        if (timedFinish && Math.Abs(Duration-spec.LimitSeconds.GetValueOrDefault()) > (spec.Test ? 1 : .25))
            throw new InvalidDataException(spec.Test ? "Unexpected test duration. Inspect the partial file." :
                $"Expected {spec.LimitSeconds} s, received {Duration:0.000} s. Inspect the partial file. Any original was retained.");
        if (Frames < 1 || new FileInfo(target.Partial).Length == 0)
            throw new InvalidDataException("Empty capture or missing encoder progress.");
        if (spec.Test)
        {
            Report = ArchiveProbe.DecodeTest(probe,target.Partial,spec,log);
            if (Report.TimingWarning || Report.Pictures != Frames) Interlocked.Exchange(ref warnings,1);
        }
        Interlocked.Exchange(ref bytes,new FileInfo(target.Partial).Length);
        if (Math.Abs(Frames - Duration*(double)spec.Mode.Fps) > Math.Max(4, Frames*.005))
        {
            log($"Frame count differs from nominal rate · {Frames} frames in {Duration:0.000} s");
            Interlocked.Exchange(ref warnings,1);
        }
        Notice = fault ?? (spec.Test && requested && Duration < ArchivePlan.TestSeconds-0.5 ? "Test stopped early." :
            Report?.AudioWarning == true ? "Audio timing warning. Open Test details." :
            Warnings > 0 ? "Check log for timing or input warnings." : null);
        if (spec.Replace!=null)
        {
            if((!requested && !timedFinish) || fault!=null)
                throw new IOException((fault??"Recording interrupted.")+" Original retained.");
            VerifyReplacement(executable,target.Partial,Frames);
        }
        target.Publish(spec.Replace!=null);
        Saved = target.Final;
        if (spec.Warmup) RemoveLead(target);
        log($"Saved {Saved} · {Duration:0.000} s · {Frames} frames. {Notice}");
        return new(PreviewEnd.Stopped,null,details);
    }
}
