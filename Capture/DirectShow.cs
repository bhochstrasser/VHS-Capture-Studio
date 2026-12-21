using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Studio;

public sealed record InputDevice(string Name, string? Alias, bool Video, int Index, int Count)
{
    public string Key => Alias ?? "name:" + Name;
    public bool CanRemember => Alias != null || Count == 1;
    public string Label => Count > 1 ? $"{Name}  (#{Index + 1})" : Name;
    public override string ToString() => Label;
}

public sealed record InputMode(string Format, int Width, int Height, decimal Fps, bool Compressed, bool Endpoint)
{
    public string Key => FormattableString.Invariant($"{(Compressed ? "codec" : "pixel")}:{Format}:{Width}x{Height}:{Fps:G29}");
    public bool IsNtsc => Math.Abs(Fps - 29.97m) < .005m && Height == 480;
    public bool IsPal => Fps == 25 && Height == 576;
    public override string ToString()
    {
        string standard = IsNtsc ? "NTSC · " : IsPal ? "PAL · " : "";
        string kind = Compressed ? " (compressed)" : "";
        return $"{standard}{Width} × {Height}  ·  {Fps:0.####} fps  ·  {Format}{kind}" +
            (Endpoint ? "  ·  range limit" : "");
    }
}

public sealed record CaptureProfile(string VideoId, string VideoName, string AudioId, string AudioName,
                                    string ModeKey, string Aspect, string FieldOrder);

public static class DirectShow
{
    private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Device = new("^\"(.+)\"(?:\\s+\\(([^)]*)\\))?\\s*$", Flags);
    private static readonly Regex Alt = new("^Alternative name\\s+\"(.+)\"", Flags);
    private static readonly Regex Header = new(@"DirectShow (video|audio) devices", Flags);
    private static readonly Regex Modes = new(
        @"\b(pixel_format|vcodec)\s*=\s*(\S+)\s+min\s+s=(\d+)x(\d+)\s+fps=([0-9.eE+-]+)\s+max\s+s=(\d+)x(\d+)\s+fps=([0-9.eE+-]+)", Flags);

    public static List<InputDevice> Devices(string output)
    {
        var items = new List<(string name, string? alias, bool video)>();
        string? section = null;
        int pending = -1;
        foreach (string raw in output.Split('\n'))
        {
            string line = Regex.Replace(raw.Trim(), @"^(?:\[[^\]]*\]\s*)+", "");
            Match h = Header.Match(line);
            if (h.Success) { section = h.Groups[1].Value; pending = -1; continue; }
            Match alt = Alt.Match(line);
            if (alt.Success && pending >= 0)
            {
                for (int i = pending; i < items.Count; i++)
                    items[i] = (items[i].name, alt.Groups[1].Value, items[i].video);
                pending = -1;
                continue;
            }
            Match device = Device.Match(line);
            if (!device.Success) continue;
            string? types = device.Groups[2].Success ? device.Groups[2].Value : section;
            pending = items.Count;
            if (types == null) continue;
            foreach (var t in types.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries).Distinct())
                if (t is "video" or "audio") items.Add((device.Groups[1].Value, null, t == "video"));
        }
        return items.GroupBy(i => (i.name, i.video))
            .SelectMany(g => g.Select((d, i) => new InputDevice(d.name, d.alias, d.video, i, g.Count()))).ToList();
    }

    // A range is not a promise that every size/rate combination in it works.
    // Show only reported endpoints, retaining a fixed listing over an identical range limit.
    public static List<InputMode> ReadModes(string output)
    {
        var result = new Dictionary<string, InputMode>();
        foreach (Match match in Modes.Matches(output))
        {
            string Value(int n) => match.Groups[n].Value;
            InputMode? Parse(int n)
            {
                if (!int.TryParse(Value(n), out int w) || !int.TryParse(Value(n + 1), out int h) ||
                    !decimal.TryParse(Value(n + 2), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal fps)
                    || w <= 0 || h <= 0 || fps <= 0 || fps > 100000) return null;
                return new(Value(2), w, h, Math.Round(fps, 5), Value(1).Equals("vcodec", StringComparison.OrdinalIgnoreCase), false);
            }
            var low = Parse(3);
            var high = Parse(6);
            foreach (var mode in new[] { low, high })
            {
                if (mode == null) continue;
                if (low == high) result[mode.Key] = mode;
                else result.TryAdd(mode.Key, mode with { Endpoint = true });
            }
        }
        return result.Values.ToList();
    }

    public static InputMode? ChooseMode(IEnumerable<InputMode> modes, string? saved)
    {
        if (saved != null) return modes.FirstOrDefault(m => m.Key == saved);
        var native = modes.Where(m => m.Format == "yuyv422" && m.Width == 720 && !m.Compressed && !m.Endpoint);
        return native.FirstOrDefault(m => m.IsNtsc) ?? native.FirstOrDefault(m => m.IsPal);
    }

    public static (InputDevice? Video, InputDevice? Audio) Choose(List<InputDevice> devices, CaptureProfile? saved)
    {
        InputDevice? One(bool video, string? id)
        {
            var matches = devices.Where(d => d.Video == video && d.CanRemember &&
                (id != null ? d.Key == id : d.Name.Contains("VIDBOX", StringComparison.OrdinalIgnoreCase)
                    && d.Name.Contains("VCDE8", StringComparison.OrdinalIgnoreCase))).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }
        if (saved != null && (string.IsNullOrWhiteSpace(saved.VideoId) || string.IsNullOrWhiteSpace(saved.AudioId)))
            return (null, null);
        var v = One(true, saved?.VideoId);
        var a = One(false, saved?.AudioId);
        if (saved == null && (v == null || a == null)) return (null, null);
        return (v, a);
    }
}
