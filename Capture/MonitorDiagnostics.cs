using System;
using System.Threading;

namespace Studio;

// UI schedules reports. Only the audio worker ever inspects WaveOut headers.
internal sealed class MonitorDiagnostics
{
    private readonly long start = Environment.TickCount64;
    private volatile bool enabled;
    public bool Enabled => enabled;
    private long sent, dropped, firstWrite;
    private int queued;
    private long due;
    private int lastVolume = -1;
    private bool streaming, wrote;
    private double fps;
    private string context = "";

    internal void Configure(double rate, string build, bool deinterlace)
    {
        fps = rate;
        context = $"{build} deinterlace={deinterlace}";
    }

    internal void Submitted(bool accepted, int depth)
    {
        if (accepted)
        {
            if (Interlocked.Increment(ref sent) == 1)
                Interlocked.Exchange(ref firstWrite, Environment.TickCount64);
        }
        else Interlocked.Increment(ref dropped);
        Volatile.Write(ref queued, depth);
    }

    internal void Closed() => Volatile.Write(ref queued, 0);

    // Time relative to session creation, including device startup.
    private long Offset(long tick) => tick == 0 ? -1 : tick - start;

    internal void Set(bool on, PreviewSession session, Action<string> log)
    {
        if (on == enabled) return;
        enabled = on;
        Write(session, log, on ? "enabled" : "disabled", Environment.TickCount64);
    }

    internal void Tick(PreviewSession session, Action<string> log, long now)
    {
        if (!enabled) return;
        bool ready = session.Media.Frames > 0 && session.Media.Samples > 0;
        if (ready && !streaming) Write(session, log, "streams", now);
        else if (lastVolume != session.Volume) Write(session, log, "monitor", now);
        else if (!wrote && Interlocked.Read(ref firstWrite) != 0) Write(session, log, "output", now);
        else if (session.Recording?.Phase != "Checking" && now - start >= due) Write(session, log, "sample", now);
    }

    internal void Finish(PreviewSession session, Action<string> log)
    {
        if (enabled) Write(session, log, "end", Environment.TickCount64);
        enabled = false;
    }

    internal static long Next(long ms) => ms < 1000 ? 1000 : ms < 5000 ? 5000 :
        ms < 10000 ? 10000 : (ms / 30000 + 1) * 30000;

    private void Write(PreviewSession session, Action<string> log, string reason, long now)
    {
        var media = session.Media;
        var job = session.Recording;
        long frames = media.Frames, pairs = media.Samples;
        streaming = frames > 0 && pairs > 0;
        wrote = Interlocked.Read(ref firstWrite) != 0;
        lastVolume = session.Volume;
        due = Next(now - start);
        double audio = pairs / 48000d;
        double video = fps > 0 ? frames / fps : 0;
        string progress = "preview";
        if (job != null)
        {
            double output = job.Elapsed.TotalSeconds;
            progress = FormattableString.Invariant($"record warmup_s={job.Spec.LeadSeconds} out_s={output:F3} phase={job.Phase} out_minus_audio_ms={(output-audio)*1000:F0}");
        }
        string info = reason == "enabled" ? " " + context : "";
        log(FormattableString.Invariant($"[Diagnostic] {reason} {progress} t_ms={now-start} first_video_ms={Offset(media.FirstVideo)} first_audio_ms={Offset(media.FirstAudio)} frames={frames} fps={fps:0.###} pairs={pairs} audio_s={audio:F3} video_minus_audio_ms={(video-audio)*1000:F0} volume={lastVolume} first_write_ms={Offset(Interlocked.Read(ref firstWrite))} queued20ms={Volatile.Read(ref queued)} sent20ms={Interlocked.Read(ref sent)} dropped20ms={Interlocked.Read(ref dropped)}{info}"));
    }
}
