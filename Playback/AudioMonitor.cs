namespace Studio;

// Monitoring only: neither the editor's saved range nor any export filter is changed.
internal enum AudioMonitorMode { CurrentEdit, Recording, Original }
internal static class AudioMonitor
{
    internal static EqProfile AuditionEq(EqProfile draft,bool bypass)=>bypass?EqProfile.Flat:draft;
    internal static Restoration Select(AudioMonitorMode mode,Restoration effective,Restoration recording,bool replacement)
        =>replacement||mode==AudioMonitorMode.Original?new Restoration():
            mode==AudioMonitorMode.Recording?recording:effective;
}
