using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Studio;

internal sealed record Cut(string Name,double Start,double End)
{
    public Restoration? Custom { get; init; }
    public bool Bypass { get; init; }
    internal Restoration Effective(Restoration defaults)=>Bypass ? new() : (Custom ?? defaults).ResolveMapping(defaults);
    [System.Text.Json.Serialization.JsonIgnore]
    public string Timing => $"{Transport.Clock(Start)} – {Transport.Clock(End)}";
    [System.Text.Json.Serialization.JsonIgnore]
    public string DurationText => Transport.Clock(End-Start);
    internal void Validate(double length)
    {
        Custom?.Validate();
        if (!double.IsFinite(Start) || !double.IsFinite(End) || Start<0 || End<=Start || End>length+.001)
            throw new InvalidDataException("Mark Out must follow Mark In within this recording.");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length>150 || Name.Trim()!=Name || Name.EndsWith('.') ||
            Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Name.Contains('/') || Name.Contains('\\') ||
            System.Text.RegularExpressions.Regex.IsMatch(Name,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException("Choose a valid file name without a folder or extension.");
    }
}

internal static class Edits
{
    // A new range defaults to the common playable/probed endpoint. The
    // two duration reports can arrive in either order and differ slightly.
    internal static double DefaultEnd(double playback,double probed)
    {
        bool validPlayback=double.IsFinite(playback) && playback>0;
        bool validProbe=double.IsFinite(probed) && probed>0;
        return validPlayback ? (validProbe?Math.Min(playback,probed):playback) : (validProbe?probed:0);
    }

    internal static string Key(Clip clip) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        FormattableString.Invariant($"{clip.FullPath.ToUpperInvariant()}|{clip.Bytes}|{clip.Modified.ToUniversalTime().Ticks}"))));
    internal static void CheckSource(Clip clip)
    {
        var f = new FileInfo(clip.FullPath);
        if (!f.Exists || f.Length!=clip.Bytes || f.LastWriteTimeUtc!=clip.Modified.ToUniversalTime())
            throw new IOException("The recording changed. Refresh Workspace and reopen it.");
    }
    internal static void Validate(IReadOnlyList<Cut> cuts,double length)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cut in cuts)
        {
            cut.Validate(length);
            if (!names.Add(cut.Name)) throw new InvalidDataException("Use different names for each range.");
        }
    }
    internal static List<Cut> Read(string file)
    {
        if (!File.Exists(file)) return new();
        var cuts = JsonSerializer.Deserialize<List<Cut>>(File.ReadAllText(file)) ?? throw new InvalidDataException("Empty edit list.");
        Validate(cuts,double.MaxValue);
        return cuts;
    }
    internal static void Save(string file,List<Cut> cuts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(cuts,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temp,file,true);
        }
        finally { File.Delete(temp); }
    }
}

internal sealed class LengthCache
{
    private readonly Dictionary<string,double> values = new();
    internal void Store(Clip clip,double seconds)
    {
        if (seconds>0 && double.IsFinite(seconds)) values[Edits.Key(clip)]=seconds;
    }
    internal double Get(Clip clip) => values.GetValueOrDefault(Edits.Key(clip));
    internal static string Display(double s)
    {
        if (!double.IsFinite(s) || s<=0) return "—";
        long n=(long)Math.Round(s,MidpointRounding.AwayFromZero);
        return $"{n/3600:00}:{n/60%60:00}:{n%60:00}";
    }
}
