using Studio;
using System.Buffers.Binary;
using System.Globalization;

internal static class GainChecks
{
    private sealed class FakeWindows : IGainBackend
    {
        public List<GainReading> Levels { get; } = new();
        public List<RecordingEndpoint> Writes { get; } = new();
        public bool IgnoreChange { get; set; }
        public Action? BeforeWrite { get; set; }
        public IReadOnlyList<RecordingEndpoint> Enumerate() => Levels.Select(x => x.Endpoint).ToArray();
        public GainReading Read(RecordingEndpoint id) => Levels.Single(x => x.Endpoint == id);
        public GainReading SetUnity(GainReading expected)
        {
            BeforeWrite?.Invoke();
            int i = Levels.IndexOf(expected);
            if (i < 0) throw new Exception("Changed endpoint");
            Writes.Add(expected.Endpoint);
            if (!IgnoreChange) Levels[i] = expected with { Db = 0 };
            return Levels[i];
        }
    }

    public static void Run(Action<bool,string> check)
    {
        Guid id = Guid.NewGuid();
        string alias = $"@device_cm_{Guid.NewGuid():B}\\wave_{id:B}";
        var input = new InputDevice("Line (VIDBOX VCDE8 Audio)",alias,false,0,1);
        var device = new RecordingEndpoint("line-in",input.Name,id);
        var webcam = new RecordingEndpoint("webcam","Microphone (HD Web Camera)",Guid.NewGuid());
        var original = new GainReading(device,13,0,15,1,false);
        var fake = new FakeWindows();
        fake.Levels.Add(new GainReading(webcam,6,-30,30,.5f,false));
        fake.Levels.Add(original);
        var control = new GainControl(fake);
        check(GainControl.AudioGuid(alias.ToUpperInvariant()) == id && GainControl.AudioGuid("@device_cm_{guid}") == null,
            "Read wave GUID, never category GUID");
        var seen = control.Check(input);
        check(seen.Verified && seen.Reading == original && seen.CanSet && original.Boosted && original.Display == "+13.0 dB",
            "VCDE8 +13 dB warning and unity option");
        check(fake.Writes.Count == 0, "Discovery and polling are read only");
        var zero = control.SetUnity(input,seen);
        check(zero.Verified && zero.Reading is {IsUnity:true, Boosted:false, Display:"0.0 dB"} && !zero.CanSet,
            "Verify gain at 0 dB and disable redundant write");
        check(fake.Writes.SequenceEqual(new[]{device}) && fake.Levels[0].Db == 6, "Set only selected endpoint");
        control.SetUnity(input,zero);
        check(fake.Writes.Count == 1,"No repeated unity writes");
        fake.Levels[1] = original with { Db=4 };
        check(!control.SetUnity(input,seen).CanSet && fake.Writes.Count==1,"Changes during confirmation block write");
        fake.Levels[1] = original with { Endpoint=device with { WaveId=Guid.NewGuid() } };
        var substituted = control.Check(input);
        check(!substituted.Verified && !substituted.CanSet && substituted.Reading!=null, "Same name with new ID is read only");
        control.SetUnity(input,seen);
        check(fake.Writes.Count==1,"No write after hardware swap");
        fake.Levels.RemoveAt(1);
        check(control.Check(input).Reading == null && fake.Writes.Count==1, "Missing input never falls back to microphone");
        fake.Levels.Add(original);
        fake.Levels.Add(original with {Endpoint=new("other", input.Name, Guid.NewGuid())});
        check(control.Check(input).Reading==original, "ID distinguishes duplicate names");
        check(control.Check(input with {Alias=null}).Reading == null, "Ambiguous name-only selection blocked");
        fake.Levels.RemoveAt(2);
        check(!control.Check(input with {Alias=null}).CanSet && control.Check(input with {Video=true}).Reading==null,
            "Never write by name or to a video device");
        fake.Levels[1]=original with { Minimum=1 };
        check(!control.Check(input).CanSet, "Unity outside allowed range");
        fake.Levels[1]=original with { Minimum=-3, Step=2 };
        check(!control.Check(input).CanSet, "Unity not on device step");
        fake.Levels[1]=original with { Db=float.NaN };
        check(control.Check(input).Reading==null, "Invalid gain rejected");
        fake.Levels[1]=original with { Db=-4, Minimum=-20, Muted=true };
        var negative=control.Check(input);
        check(negative.CanSet && negative.Reading is {Boosted:false, Muted:true}, "Attenuated and muted state");
        fake.IgnoreChange=true;
        check(control.SetUnity(input,negative).Warning!=null,"Read-back detects ignored hardware request");
        fake.IgnoreChange=false;
        check(control.SetUnity(input,negative).Reading is {IsUnity:true,Muted:true}, "Unity does not unmute input");

        // Reproduce the VIDBOX sequence without access to a Windows endpoint.
        fake.Levels[1] = original with { Db = .484f };
        var boosted = control.Check(input);
        int writes = fake.Writes.Count;
        var watch = new LiveGainWatch();
        check(control.TryBeginPreview() && !control.TryBeginPreview(), "Preview acquires exclusive gain protection");
        check(!watch.Observe(boosted) && !watch.Changed, "A positive startup gain alone does not imply a live change");
        check(control.SetUnity(input, boosted).Warning!=null && fake.Writes.Count == writes,
            "Gain writes rejected during preview even with earlier confirmation");
        check(control.Check(input).Reading == boosted.Reading, "Reading gain remains available during preview");
        check(!watch.Observe(boosted with { Reading = boosted.Reading! with { Muted=true } }) &&
              !watch.Observe(GainCheck.Failed("read failed")) && !watch.Changed,
              "Mute or an unavailable reading does not imply a gain change");
        fake.Levels[1] = original with { Db = 0 };
        var unity = control.Check(input);
        check(!watch.Observe(unity with {Verified=false}) && !watch.Observe(unity with {
            Reading=unity.Reading! with {Endpoint=webcam}}), "Ignore unverified and different endpoints");
        check(watch.Observe(unity) && watch.Changed, "Live VIDBOX +0.484 to zero triggers restart warning");
        check(!watch.Observe(unity) && !watch.Observe(boosted) && watch.Changed, "Warn once and retain warning through restored gain");
        control.EndPreview();
        watch.Reset();
        check(control.TryBeginPreview() && !watch.Changed && !watch.Observe(unity), "Restart creates a fresh baseline");
        check(watch.Observe(boosted) && !watch.Observe(unity) && watch.Changed, "Raising then restoring unity also retains warning");
        control.EndPreview();
        control.SetUnity(input, unity);
        check(fake.Writes.Count == writes, "No reapply at zero after stop");
        fake.Levels[1] = boosted.Reading!;
        fake.BeforeWrite = () => check(!control.TryBeginPreview(), "Preview cannot race a pending write");
        check(control.SetUnity(input, boosted).Reading?.IsUnity == true && fake.Writes.Count == writes+1,
            "Confirmed idle change restores unity");
        fake.Levels[1] = boosted.Reading!;
        fake.BeforeWrite = () => throw new IOException("simulated write failure");
        try { control.SetUnity(input, boosted); } catch (IOException) { }
        check(control.TryBeginPreview(), "Failed gain write releases preview gate");
        control.EndPreview();
        fake.BeforeWrite = null;

        var stats = new AudioStatistics();
        void Feed(params (short left, short right)[] frames)
        {
            var data = new byte[frames.Length*4];
            for(int i=0;i<frames.Length;i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i*4),frames[i].left);
                BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i*4+2),frames[i].right);
            }
            stats.Measure(data);
        }
        Feed((0,0), (short.MaxValue,-8000), (0,0),(-32767,100));
        var first=stats.Snapshot();
        check(first.Frames==4 && first.Left == new ChannelData(32767,1,1,0) && first.Right.FullScale==0,
            "Exact positive rail and isolated sample");
        check(stats.TakePeaks() == (32767,8000) && stats.TakePeaks()==(0,0) && stats.Snapshot()==first,
            "Reading live meters retains session peak");
        Feed((1,short.MinValue),(1,short.MinValue));
        Feed((1,short.MinValue),(2,short.MinValue),(3,short.MinValue));
        check(stats.Snapshot().Right==new ChannelData(32768,5,5,1),
            "Negative plateau spans packet boundary and counts once");
        Feed((32767,32767),(-32768,32767),(32767,32767));
        check(stats.Snapshot().Left.LongestRun==1 && stats.Snapshot().Right.Runs==2,
            "Opposite rail breaks a plateau");
        var before=stats.Snapshot(true);
        check(before.Frames==12 && stats.Snapshot()==default && stats.TakePeaks()==(0,0),"Atomic reset of both channels");
        Feed((0,32767),(0,32767));
        check(stats.Snapshot().Right.LongestRun==2 && stats.Snapshot().Right.Runs==0,"Reset clears partial runs");
        stats.Snapshot(true);
        Feed((-7850,7770),(-5,-10));
        var safe=stats.Snapshot();
        check(safe.Left.PeakText=="-12.4" && safe.Right.PeakText=="-12.5" && safe.Left.FullScale==0,
            "Headroom similar to 0 dB VIDBOX test");
        check(new ChannelData(32766,0,0,0).PeakText!="0.0" && default(ChannelData).PeakText=="—",
            "Near-limit and silence do not display as full scale");
        var old=CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("de-DE");
            check(original.Display=="+13,0 dB" && original.SupportsUnity, "Gain math independent of decimal separator");
        }
        finally { CultureInfo.CurrentCulture=old; }
    }
}
