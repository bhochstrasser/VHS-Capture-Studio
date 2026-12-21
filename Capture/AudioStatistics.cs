using System;
using System.Buffers.Binary;

namespace Studio;

public readonly record struct ChannelData(int Peak, long FullScale, long LongestRun, long Runs)
{
    public string PeakText => Peak == 0 ? "—" :
        (Peak >= 32767 ? "0.0" : Peak > 32579 ? ">−0.1" : (20 * Math.Log10(Peak / 32768.0)).ToString("0.0"));
}
public readonly record struct AudioSnapshot(long Frames, ChannelData Left, ChannelData Right)
{
    // RMS relative to the amplitude of a full-scale square wave, including silence.
    public double LeftSquares { get; init; }
    public double RightSquares { get; init; }
    private string Rms(double squares) => Frames == 0 ? "—" : squares == 0 ? "−∞" :
        (10 * Math.Log10(squares / Frames / (32768d * 32768d))).ToString("0.0");
    public string LeftRms => Rms(LeftSquares);
    public string RightRms => Rms(RightSquares);
    public string Summary => FormattableString.Invariant(
        $"{Frames} sample pairs ({Frames/48000d:0.000} s), L/R RMS dBFS {LeftRms}/{RightRms}, max dBFS {Left.PeakText}/{Right.PeakText}, full scale {Left.FullScale}/{Right.FullScale}, longest {Left.LongestRun}/{Right.LongestRun}, runs of 3+ {Left.Runs}/{Right.Runs}");
}

// Count exact signed rails, rather than treating all peaks displayed as 0.0 dBFS
// as clipped. A plateau must stay on the same rail across consecutive samples.
internal sealed class AudioStatistics
{
    private struct Channel
    {
        private short rail;
        private long run, longest, total, events;
        private int high;
        public int IntervalPeak;
        public double Squares;
        public void Add(short sample)
        {
            int magnitude = Math.Abs((int)sample);
            Squares += sample * sample;
            high = Math.Max(high, magnitude);
            IntervalPeak = Math.Max(IntervalPeak, magnitude);
            if (sample is not (short.MaxValue or short.MinValue)) { run = 0; return; }
            total++;
            run = rail == sample ? run + 1 : 1;
            rail = sample;
            longest = Math.Max(longest, run);
            if (run == 3) events++;
        }
        public readonly ChannelData Snapshot() => new(high, total, longest, events);
    }

    private Channel left, right;
    private long frames;
    private readonly object gate = new();

    public void Measure(ReadOnlySpan<byte> audio)
    {
        if (audio.Length % 4 != 0) throw new ArgumentException("Incomplete stereo sample.");
        lock (gate)
        {
            for (int i = 0; i < audio.Length; i += 4)
            {
                left.Add(BinaryPrimitives.ReadInt16LittleEndian(audio[i..]));
                right.Add(BinaryPrimitives.ReadInt16LittleEndian(audio[(i + 2)..]));
            }
            frames += audio.Length / 4;
        }
    }

    public (int Left, int Right) TakePeaks()
    {
        lock (gate)
        {
            var result = (left.IntervalPeak, right.IntervalPeak);
            left.IntervalPeak = right.IntervalPeak = 0;
            return result;
        }
    }

    public AudioSnapshot Snapshot(bool reset = false)
    {
        lock (gate)
        {
            var result = new AudioSnapshot(frames, left.Snapshot(), right.Snapshot())
                { LeftSquares = left.Squares, RightSquares = right.Squares };
            if (reset) { left = right = default; frames = 0; }
            return result;
        }
    }
}
