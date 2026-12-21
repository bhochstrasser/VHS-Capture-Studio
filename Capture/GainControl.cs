using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Studio;

internal sealed record RecordingEndpoint(string Id, string Name, Guid? WaveId);
internal sealed record GainReading(RecordingEndpoint Endpoint, float Db, float Minimum, float Maximum, float Step, bool Muted)
{
    public bool Valid => float.IsFinite(Db) && float.IsFinite(Minimum) && float.IsFinite(Maximum)
        && float.IsFinite(Step) && Minimum <= Db + .001f && Maximum >= Db - .001f && Minimum <= Maximum;
    public bool IsUnity => Math.Abs(Db) < .001f;
    public bool Boosted => Db >= .001f;
    public bool SupportsUnity => Valid && Minimum <= 0 && Maximum >= 0 &&
        (Minimum == 0 || Maximum == 0 || (Step > 0 && Math.Abs(Minimum - Math.Round(Minimum / Step) * Step) < .001));
    public string Display => IsUnity ? "0.0 dB" : Db.ToString("+0.0##;-0.0##;0.0") + " dB";
}

internal interface IGainBackend
{
    IReadOnlyList<RecordingEndpoint> Enumerate();
    GainReading Read(RecordingEndpoint endpoint);
    GainReading SetUnity(GainReading expected);
}

internal sealed record GainCheck(GainReading? Reading, string? Warning, bool Verified)
{
    public bool CanSet => Verified && Warning == null && Reading is { SupportsUnity: true, IsUnity: false };
    public static GainCheck Failed(string message) => new(null, message, false);
}

internal sealed class GainControl(IGainBackend backend)
{
    // The preview owns this gate from before FFmpeg starts until cleanup ends.
    // A worker holding the gate for a confirmed change excludes preview startup.
    private const int Idle = 0, Preview = 1, Writing = 2;
    private int owner;
    public bool TryBeginPreview() => Interlocked.CompareExchange(ref owner, Preview, Idle) == Idle;
    public void EndPreview() => Interlocked.CompareExchange(ref owner, Idle, Preview);

    // DirectShow audio monikers end in \wave_{...}. The category GUID before
    // that suffix is shared by all microphones and is not an endpoint ID.
    internal static Guid? AudioGuid(string? alias)
    {
        const string marker = @"\wave_";
        if (alias == null) return null;
        int i = alias.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        return i >= 0 && Guid.TryParse(alias[(i + marker.Length)..], out var id) && id != Guid.Empty ? id : null;
    }

    public GainCheck Check(InputDevice input)
    {
        if (input.Video) return GainCheck.Failed("Choose a recording input.");
        var endpoints = backend.Enumerate();
        var guid = AudioGuid(input.Alias);
        var byId = endpoints.Where(e => guid.HasValue && e.WaveId == guid).ToArray();
        bool verified = byId.Length == 1;
        var candidates = verified ? byId : endpoints.Where(e =>
            string.Equals(e.Name.Trim(), input.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (byId.Length > 1 || candidates.Length > 1 || (!verified && input.Count != 1))
            return GainCheck.Failed("Multiple recording inputs match. Check Windows Levels.");
        if (candidates.Length != 1) return GainCheck.Failed("Recording input unavailable. Refresh devices.");
        var reading = backend.Read(candidates[0]);
        if (!reading.Valid || reading.Endpoint != candidates[0]) return GainCheck.Failed("Invalid recording level.");
        if (!verified) return new(reading, "Name match only. Adjust in Windows Levels.", false);
        return new(reading, null, true);
    }

    // Called only after the named, device-wide change has been confirmed.
    public GainCheck SetUnity(InputDevice input, GainCheck shown)
    {
        if (!shown.CanSet) return shown;
        if (Interlocked.CompareExchange(ref owner, Writing, Idle) != Idle)
            return GainCheck.Failed("Stop preview before adjusting gain.");
        try { return WriteUnity(input, shown); }
        finally { Volatile.Write(ref owner, Idle); }
    }

    private GainCheck WriteUnity(InputDevice input, GainCheck shown)
    {
        var current = Check(input);
        if (!current.CanSet || current.Reading != shown.Reading)
            return current with { Warning = "Device or level changed. Recheck before setting gain." };
        var result = backend.SetUnity(current.Reading!);
        if (result.Endpoint != current.Reading!.Endpoint || !result.Valid)
            return GainCheck.Failed("Could not verify the result. Check Windows Levels.");
        return new(result, result.IsUnity ? null : "Windows did not report 0 dB. Check Levels.", true);
    }
}
