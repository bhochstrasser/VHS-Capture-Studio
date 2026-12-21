using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

public sealed class PreviewSession(string file, PreviewPlan plan, Action<string> log)
{
    public PreviewStream Media { get; } = new(plan.Width, plan.Height);
    internal RecordingJob? Recording { get; init; }
    private int driverTiming;
    public bool DriverTiming => Volatile.Read(ref driverTiming) != 0;
    private int volume;
    public int Volume { get => Volatile.Read(ref volume); set => Volatile.Write(ref volume, Math.Clamp(value, 0, 100)); }
    private string? audioError;
    public string? AudioError => Volatile.Read(ref audioError);
    internal MonitorDiagnostics Diagnostics { get; } = new();
    private WaveMonitor? monitor;

    internal static bool KeepMonitor(CaptureProfile? prior, CaptureProfile? current, bool recording)
        => recording && prior != null && prior == current;

    internal static bool MuteForFailure(bool received, bool live, string? error)
        => error != null || (received && !live);

    private void Audio(byte[] block)
    {
        int level = Volume;
        if (level == 0 || AudioError != null)
        {
            if (monitor != null) Diagnostics.Closed();
            monitor?.Dispose();
            monitor = null;
            return;
        }
        try
        {
            monitor ??= new WaveMonitor();
            bool accepted = monitor.Push(block, level);
            if (Diagnostics.Enabled) Diagnostics.Submitted(accepted, monitor.QueueDepth());
        }
        catch (Exception ex)
        {
            log(ex.Message);
            Volatile.Write(ref audioError, ex.Message);
            Volume = 0;
            Diagnostics.Closed();
            monitor?.Dispose();
            monitor = null;
        }
    }

    private static async Task<string> ReadErrors(StreamReader stderr)
    {
        var tail = new StringBuilder();
        while (await stderr.ReadLineAsync().ConfigureAwait(false) is string line)
        {
            tail.AppendLine(line);
            if (tail.Length > 8192) tail.Remove(0, tail.Length - 6000);
        }
        return tail.ToString();
    }

    // Stopping is a successful command. Do not cancel the scheduled task itself:
    // the worker must always reach its result and cleanup path, even on an early stop.
    public Task<PreviewResult> RunAsync(CancellationToken token, int firstFrameMs = 15000, int stallMs = 8000) =>
        Task.Run(() =>
        {
            try
            {
                if (Recording is RecordingJob job)
                {
                    try { return job.Run(file, plan, Media, Audio, token, firstFrameMs, stallMs); }
                    finally { monitor?.Dispose(); monitor = null; }
                }
                var result = Run(plan, token, firstFrameMs, stallMs);
                if (token.IsCancellationRequested) return PreviewResult.Stopped;
                if (plan.RetryFor(result) is not PreviewPlan retry) return result;
                log("VIDBOX rejected the requested video options. Retrying once with device timing.");
                Volatile.Write(ref driverTiming, 1);
                var second = Run(retry, token, firstFrameMs, stallMs);
                if (token.IsCancellationRequested || second.End == PreviewEnd.Stopped)
                    return PreviewResult.Stopped;
                return second with { Details = "Requested timing\n" + result.Details +
                    "\n\nDriver timing\n" + second.Details };
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) return PreviewResult.Stopped;
                log("Preview worker: " + ex);
                return new PreviewResult(PreviewEnd.Unexpected, "Preview unavailable. " + ex.Message, ex.ToString());
            }
        });

    private PreviewResult Run(PreviewPlan attempt, CancellationToken token, int firstFrameMs, int stallMs)
    {
        if (token.IsCancellationRequested) return PreviewResult.Stopped;
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["AV_LOG_FORCE_NOCOLOR"] = "1";
        foreach (string argument in attempt.Arguments) start.ArgumentList.Add(argument);
        string command = file + " " + string.Join(" ", attempt.Arguments);
        log("Preview start: " + command);
        using var process = Process.Start(start) ?? throw new IOException("Could not launch FFmpeg.");
        var errors = ReadErrors(process.StandardError);
        void Kill()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) { log("Preview stop: " + ex.Message); }
        }
        using var onStop = token.Register(Kill);
        var started = Environment.TickCount64;
        int timedOut = 0;
        using var timer = new Timer(_ =>
        {
            var last = Media.LastVideo;
            if (Environment.TickCount64 - (last == 0 ? started : last) > (last == 0 ? firstFrameMs : stallMs))
            {
                Interlocked.Exchange(ref timedOut, 1);
                Kill();
            }
        }, null, 250, 250);
        Exception? failure = null;
        string tail = "", details = "";
        try
        {
            using var stream = new BufferedStream(process.StandardOutput.BaseStream, 65536);
            Media.Read(stream, Audio, token);
        }
        catch (Exception ex) { failure = ex; }
        finally
        {
            timer.Change(Timeout.Infinite, Timeout.Infinite);
            monitor?.Dispose();
            monitor = null;
            if (!process.WaitForExit(250)) Kill();
            process.WaitForExit(2000);
            try { if (errors.Wait(2000)) tail = errors.Result.Trim(); }
            catch (AggregateException ex) { log("Error reading FFmpeg log: " + ex.GetBaseException().Message); }
            string exit = process.HasExited ? process.ExitCode.ToString() : "still exiting";
            details = $"FFmpeg exit {exit} · {Media.Frames} frames · {Media.Samples} stereo samples.\n{tail}";
            if (failure != null && !token.IsCancellationRequested) details += "\nPreview reader: " + failure.Message;
            log("Preview audio since last reset. " + Media.Statistics().Summary);
            log("Preview ended. " + details);
        }
        if (token.IsCancellationRequested) return PreviewResult.Stopped;
        if (timedOut != 0)
            return new(PreviewEnd.TimedOut, "No video is arriving. Check the source and reconnect the device.", details);
        if (failure is InvalidDataException)
            return new(PreviewEnd.InvalidStream, failure.Message, details);
        string cause = PreviewResult.Reason(tail);
        if (Media.Frames == 0)
            return new(PreviewEnd.StartFailed, cause.Length > 0 ? "FFmpeg: " + cause :
                "No frames received. Check the selected mode and whether another app is using the device.", details);
        return new(PreviewEnd.Disconnected, cause.Length > 0 ? "FFmpeg: " + cause :
            "Preview ended unexpectedly. Check the device connection.", details);
    }
}
