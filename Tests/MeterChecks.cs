using System.Buffers.Binary;
using Studio;

internal static class MeterChecks
{
    public static void Run(Action<bool,string> check)
    {
        var playback = new PeakMeter();
        playback.UpdateDb(-1.25, 100);
        playback.UpdateDb(-24, 600);
        check(playback.MarkerDb == -1.25 && playback.LevelDb == -16.25, "Playback preserves fractional peaks and releases at 30 dB per second");
        playback.UpdateDb(double.NegativeInfinity, 1599);
        check(playback.MarkerDb == -1.25, "Silent playback retains an unexpired peak");
        playback.UpdateDb(double.NaN, 1600);
        check(playback.MarkerDb == -24, "Playback releases the oldest peak at exactly 1500 ms");
        playback.UpdateDb(1.2, 1700);
        check(playback.LevelDb == 0 && playback.MarkerDb == 0, "Over-range playback fills the bar");
        playback.Clear();
        playback.UpdateDb(-95, 1800);
        check(playback.LevelDb == -60 && playback.MarkerDb == -60, "Playback reset clears history and bounds the display floor");

        var left = new PeakMeter();
        var right = new PeakMeter();
        static double Db(int n) => PreviewStream.Decibels(n);
        left.Update(32768, 0);
        right.Update(1000, 0);
        left.Update(16000, 600);
        right.Update(32000, 600);
        check(left.MarkerDb == 0 && right.MarkerDb == Db(32000), "New high updates immediately on its own channel");
        left.Update(900, 1499);
        check(left.MarkerDb == 0 && left.LevelDb < -10, "Peak marker holds for 1.5 seconds as the meter falls");
        left.Update(0, 1500);
        right.Update(0, 1500);
        check(left.MarkerDb == Db(16000) && right.MarkerDb == Db(32000), "Next highest peak survives earlier peak expiry");
        left.Update(0, 2100);
        right.Update(0, 2100);
        check(left.MarkerDb == Db(900) && right.MarkerDb == -60, "Channels expire independently on silence");
        left.Update(0, 3000);
        check(left.MarkerDb == -60 && left.LevelDb == -60, "Silent meter clears despite display release");
        left.Update(32768, 3010);
        left.Update(32768, 4100);
        left.Update(0, 5000);
        check(left.MarkerDb == 0, "An equally loud new peak renews its hold");
        left.Clear();
        left.Update(60, 5050);
        check(left.MarkerDb == Db(60) && left.LevelDb == Db(60), "Reset or restart clears the previous peak immediately");
        left.Update(0, 30000);
        check(left.MarkerDb == -60, "Elapsed time handles long UI gaps");

        var stats = new AudioStatistics();
        void Pair(short l, short r)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt16LittleEndian(bytes, l);
            BinaryPrimitives.WriteInt16LittleEndian(bytes[2..], r);
            stats.Measure(bytes);
        }
        Pair(short.MinValue, 16384);
        Pair(0, -16384);
        var window = stats.Snapshot();
        check(window.LeftRms == "-3.0" && window.RightRms == "-6.0", "Signed RMS includes silence and the negative rail");
        left.Update(stats.TakePeaks().Left, 30200);
        left.Update(0, 31700);
        check(left.MarkerDb == -60 && stats.Snapshot() == window && window.Left.FullScale == 1,
            "Expiring a marker preserves the maximum, rail count and RMS");
        stats.Snapshot(true);
        check(stats.Snapshot().LeftRms == "—", "No RMS before the first sample");
        Pair(0, 0);
        check(stats.Snapshot().LeftRms == "−∞", "Digital silence has zero RMS amplitude");
        stats.Snapshot(true);
        Pair(8192, -8192);
        check(stats.Snapshot().LeftRms == "-12.0" && stats.Snapshot().RightRms == "-12.0", "Fresh comparison after reset");
    }
}
