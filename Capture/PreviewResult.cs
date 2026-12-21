using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Studio;

public enum PreviewEnd { Stopped, StartFailed, Disconnected, TimedOut, InvalidStream, Unexpected }

public sealed record PreviewResult(PreviewEnd End, string? Message, string Details = "")
{
    public static readonly PreviewResult Stopped = new(PreviewEnd.Stopped, null);

    // Prefer the driver diagnostic over FFmpeg's final generic input-open error.
    public static string Reason(string text)
    {
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => Regex.Replace(line, @"^(?:\[[^\]]+\]\s*)+", "").Trim())
            .Where(line => line.Length != 0 && !line.StartsWith("Error opening input file ", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        string? reason = lines.FirstOrDefault(line => Regex.IsMatch(line,
            @"could not|cannot|unable to|access is denied|permission denied|not found|not supported|already in use|failed to|invalid argument",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) ?? lines.LastOrDefault();
        if (reason == null) return "";
        reason = Regex.Replace(reason, @"@device_[^\s""']+", "selected device", RegexOptions.IgnoreCase);
        return reason.Length > 180 ? reason[..177] + "…" : reason;
    }
}
