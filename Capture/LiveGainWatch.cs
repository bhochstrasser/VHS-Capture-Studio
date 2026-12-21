using System;

namespace Studio;

// Baseline only after audio is flowing. The idle reading may predate a
// deliberate adjustment made just before the user pressed Start.
internal sealed class LiveGainWatch
{
    private GainReading? baseline;
    public bool Changed { get; private set; }

    // Signal just the first transition. A later return to the original dB
    // setting cannot demonstrate recovery of the actual audio signal.
    public bool Observe(GainCheck check)
    {
        if (Changed || !check.Verified || check.Reading is not { Valid: true } current) return false;
        baseline ??= current;
        if (baseline.Endpoint.Id != current.Endpoint.Id || baseline.Endpoint.WaveId != current.Endpoint.WaveId ||
            Math.Abs(baseline.Db - current.Db) < .001f) return false;
        Changed = true;
        return true;
    }

    public void Reset()
    {
        baseline = null;
        Changed = false;
    }
}
