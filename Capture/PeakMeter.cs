using System;
using System.Collections.Generic;

namespace Studio;

// One per channel, driven by the UI's monotonic clock. Use actual interval
// peaks in the window so the animated release can't keep a marker alive.
internal sealed class PeakMeter
{
    private const int WindowMs = 1500;
    private readonly Queue<(long Time, double Peak)> recent = new(36);
    public double LevelDb { get; private set; } = -60;
    public double MarkerDb { get; private set; } = -60;
    private long lastTime;

    public void Update(int intervalPeak, long now) => UpdateDb(PreviewStream.Decibels(intervalPeak), now);

    // Playback already supplies dBFS. Keep fractional peaks without a PCM round trip.
    public void UpdateDb(double db, long now)
    {
        db = double.IsFinite(db) ? Math.Clamp(db, -60, 0) : -60;
        while (recent.TryPeek(out var oldest) && now - oldest.Time >= WindowMs)
            recent.Dequeue();
        if (db > -60) recent.Enqueue((now, db));

        // About 30 entries per channel at the preview meter's refresh rate.
        double maximum = -60;
        foreach (var sample in recent) maximum = Math.Max(maximum, sample.Peak);
        MarkerDb = maximum;
        double decay = Math.Max(0, now - lastTime) * .030;
        LevelDb = Math.Min(MarkerDb, Math.Max(db, LevelDb - decay));
        lastTime = now;
    }

    public void Clear()
    {
        recent.Clear();
        LevelDb = MarkerDb = -60;
        lastTime = 0;
    }
}
