using System;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Studio;

// Only the bounded test recording is decoded here. Packet timing is
// evidence for review. It cannot establish loss of unique tape pictures.
internal sealed record TestReport(long Pictures, long Samples, int Repeated, int LongIntervals, int MissingTimes,
    double? StartOffsetMs, double? EndOffsetMs, int? TopFirst, int? BottomFirst)
{
    public int EarlyGaps { get; init; }
    public int LaterGaps { get; init; }
    public int Overlaps { get; init; }
    public int MissingAudio { get; init; }
    public double? FirstGapSeconds { get; init; }
    public double FirstGapMs { get; init; }
    public double LargestGapMs { get; init; }
    public bool AudioWarning => EarlyGaps + LaterGaps + Overlaps + MissingAudio > 0;
    public bool TimingWarning => AudioWarning || Repeated + LongIntervals + MissingTimes > 0 ||
        Math.Abs(StartOffsetMs ?? 0) > 150 || Math.Abs(EndOffsetMs ?? 0) > 150;

    private static string Offset(double? value) => value is double n ? $"{n:+0;-0;0} ms" : "unavailable";
    public string Summary => $"{Pictures:N0} frames  ·  {Repeated} repeated/backward timestamps  ·  {LongIntervals} long intervals  ·  {EarlyGaps+LaterGaps} audio gaps";
    public string Details => $"Decoded video frames   {Pictures:N0}\nPCM sample pairs   {Samples:N0}\n" +
        $"PCM duration   {Samples/48000d:0.000} s\nAudio gaps over 10 ms   {EarlyGaps} in first 3 s, {LaterGaps} later\n" +
        (FirstGapSeconds is double at ? $"First gap at {at:0.0000} s   {FirstGapMs:0.0} ms   ·   Largest {LargestGapMs:0.0} ms\n" : "") +
        $"Audio overlaps over 10 ms   {Overlaps}   ·   Missing audio timestamps   {MissingAudio}\n" +
        $"Repeated or backward video timestamps   {Repeated}\nLong video intervals   {LongIntervals}\n" +
        $"Missing video timestamps   {MissingTimes}\nVideo minus audio start   {Offset(StartOffsetMs)}\n" +
        $"Video minus audio end   {Offset(EndOffsetMs)}\n" +
        (TopFirst.HasValue ? $"Interlaced flags   {TopFirst:N0} top first, {BottomFirst:N0} bottom first" :
            "Frame field flags unavailable in this FFprobe build") +
        "\n\nA long interval exceeds 1.5 frame periods. Offsets compare stream timestamps. Check motion and sound in playback.";

    public static TestReport Parse(string text, InputMode mode)
    {
        using var doc = JsonDocument.Parse(text);
        double period = 1d/(double)mode.Fps;
        double? v0 = null, v1 = null, a0 = null, a1 = null, last = null;
        long pictures = 0, samples = 0;
        int repeated = 0, gaps = 0, missing = 0, top = 0, bottom = 0;
        int early = 0, later = 0, overlaps = 0, absent = 0;
        double? firstGap = null;
        double firstMs = 0, largest = 0;
        bool flags = false;
        foreach (var frame in doc.RootElement.GetProperty("frames").EnumerateArray())
        {
            double? t = frame.TryGetProperty("best_effort_timestamp_time",out var time) &&
                double.TryParse(time.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds) &&
                double.IsFinite(seconds) ? seconds : null;
            if (frame.GetProperty("media_type").GetString()=="audio")
            {
                int n = frame.GetProperty("nb_samples").GetInt32();
                samples += n;
                if (t == null) absent++;
                if (a1 is double expected && t is double actual)
                {
                    double delta = (actual - expected) * 1000;
                    if (delta > 10.000001)
                    {
                        if (expected < 3) early++; else later++;
                        if (firstGap == null) { firstGap = expected; firstMs = delta; }
                        largest = Math.Max(largest,delta);
                    }
                    else if (delta < -10.000001) overlaps++;
                }
                a0 ??= t;
                a1 = t + n/48000d;
                continue;
            }
            pictures++;
            if (frame.TryGetProperty("interlaced_frame",out var interlaced) && frame.TryGetProperty("top_field_first",out var first))
            {
                flags = true;
                if (interlaced.GetInt32()==1) { if (first.GetInt32()==1) top++; else bottom++; }
            }
            if (t==null) missing++;
            if (t<=last) repeated++;
            if (t-last > 1.5*period) gaps++;
            last = t;
            v0 ??= t;
            v1 = t + period;
        }
        if (pictures==0 || samples==0) throw new InvalidDataException("No decoded video or audio in test.");
        return new(pictures,samples,repeated,gaps,missing,(v0-a0)*1000,(v1-a1)*1000,flags?top:null,flags?bottom:null)
        {
            EarlyGaps=early, LaterGaps=later, Overlaps=overlaps, MissingAudio=absent,
            FirstGapSeconds=firstGap, FirstGapMs=firstMs, LargestGapMs=largest
        };
    }
}
