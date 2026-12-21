using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Studio;

// Each output gets its own map, filters, timestamps and encoder options.
// We only accept raw 8-bit 4:2:2 modes here. No implicit MJPEG conversion.
internal sealed record ArchivePlan(InputMode Mode, string Aspect, string Order, bool Test, bool Warmup = true)
{
    public ReplaceConsent? Replace { get; init; }
    public string? CaptureName { get; init; }
    public int LeadSeconds => Warmup ? 3 : 0;
    public int? CaptureSeconds { get; init; }
    public int? LimitSeconds => Test ? TestSeconds : CaptureSeconds;
    public static int? ParseTime(string text)
    {
        var fields = text.Trim().Split(':');
        if (fields.Length != 3) return null;
        int seconds = 0;
        foreach (string field in fields)
        {
            if (field.Length != 2 || !int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                return null;
            seconds = seconds * 60 + value;
        }
        return seconds > 0 && fields[1][0] < '6' && fields[2][0] < '6' ? seconds : null;
    }

    public const int TestSeconds = 30;
    public const long Reserve = 1024L * 1024 * 1024;

    public static bool Supports(InputMode m) => !m.Compressed &&
        m.Format is "yuyv422" or "uyvy422" or "yuv422p" &&
        m.Width >= 2 && m.Width % 2 == 0 && m.Height >= 2 && m.Fps > 0;

    public string Folder => Workspace.Folders[Test ? 0 : 1];

    public void Validate()
    {
        if (LimitSeconds is < 1 or > 359999) throw new InvalidOperationException("Use 00:00:01 through 99:59:59.");
        if (!Supports(Mode))
            throw new InvalidOperationException("Choose an uncompressed 4:2:2 mode such as yuyv422 in Settings.");
        if (Aspect is not ("4:3" or "16:9") ||
            Order is not ("Top field first" or "Bottom field first" or "Use source flag"))
            throw new InvalidOperationException("Check aspect ratio and field order in Settings.");
    }

    public string[] Arguments(PreviewPlan preview, string partial)
    {
        Validate();
        var args = new List<string>(preview.Arguments);
        int map = args.IndexOf("-map");
        if (map < 0 || args[map + 2] != "-map") throw new InvalidDataException("Invalid preview mapping.");
        var audio = args[map + 3];
        args[args.IndexOf("-nostdin")] = "-stdin";
        args.InsertRange(0, ["-n", "-progress", "pipe:2", "-stats_period", "0.5"]);
        map = args.IndexOf("-map");
        var archive = new List<string> { "-map", "0:v:0", "-map", audio };
        if (Order != "Use source flag")
            archive.AddRange(["-vf", Order == "Top field first" ? "setfield=tff" : "setfield=bff"]);
        archive.AddRange(["-c:v","ffv1","-level:v","3","-coder:v","1","-context:v","1",
            "-g:v","1","-slices:v","16","-slicecrc:v","1","-pix_fmt","yuv422p",
            "-aspect",Aspect,"-fps_mode","passthrough",
            "-c:a","pcm_s16le","-ar","48000","-ac","2"]);
        // Start both outputs immediately. The first MKV absorbs device startup.
        // A single split keeps the device open and preserves packet timing.
        if (Warmup)
            archive.AddRange(["-f","segment","-segment_format","matroska",
                "-segment_times",LeadSeconds.ToString(CultureInfo.InvariantCulture),
                "-reference_stream","v:0","-reset_timestamps","1"]);
        else archive.AddRange(["-f","matroska"]);
        if (LimitSeconds is int duration)
        {
            string end = (duration + LeadSeconds).ToString(CultureInfo.InvariantCulture);
            archive.AddRange(["-t",end]);
            args.InsertRange(args.Count - 1, ["-t",end]);
        }
        archive.Add(Warmup ? ArchiveTarget.Pattern(partial) : partial);
        args.InsertRange(map, archive);
        return args.ToArray();
    }
}

internal sealed record ReplaceConsent(string PathName,long Bytes,DateTime Modified,DateTime Created)
{
    public static ReplaceConsent Read(string path)
    {
        var f=new FileInfo(path);
        if(!f.Exists || (f.Attributes & (FileAttributes.ReadOnly|FileAttributes.ReparsePoint))!=0)
            throw new IOException("Choose another name. The existing recording is missing, linked or read-only.");
        return new(f.FullName,f.Length,f.LastWriteTimeUtc,f.CreationTimeUtc);
    }
    public void Check(string path)
    {
        if(this!=Read(path))throw new IOException("The original recording changed. Replacement canceled.");
    }
}

internal sealed record ArchiveTarget(string Final, string Partial)
{
    private ReplaceConsent? Consent { get; init; }
    public string LeadFile => Partial + ".0.partial";
    public string MediaFile => Partial + ".1.partial";
    internal static string Pattern(string path) => path.Replace("%","%%") + ".%d.partial";

    internal static string Suggest(bool test = false) =>
        (test ? "VHS_Test_" : "VHS_Capture_") +
        DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);

    internal static string ResolveName(string? input)
    {
        string name = input?.Trim() ?? "";
        if (name.Length == 0) return Suggest();
        if (name.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)) name = name[..^4].TrimEnd();
        if (name.Length is 0 or >150 || name.EndsWith('.') ||
            System.Text.RegularExpressions.Regex.IsMatch(name,
                """[<>:"/\\|?*\x00-\x1F]|^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)""",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new InvalidDataException("Enter a valid Windows file name of up to 150 characters without a folder.");
        return name;
    }

    internal static string ProposedPath(string root, ArchivePlan plan)
    {
        string name = plan.Test ? Suggest(true) : ResolveName(plan.CaptureName);
        return Path.Combine(root, plan.Folder, name + ".mkv");
    }
    internal static string Destination(string root, ArchivePlan plan)
    {
        var path=ProposedPath(root,plan);
        if(!plan.Test && plan.Replace!=null)
        {
            plan.Replace.Check(path);
            return path;
        }
        if (File.Exists(path) || Directory.Exists(path))
            throw new IOException("That capture name is already in use. Choose another name.");
        return path;
    }

    public static ArchiveTarget Create(string root, ArchivePlan plan)
    {
        plan.Validate();
        if (!Path.IsPathFullyQualified(root) || !Directory.Exists(root))
            throw new IOException("Video workspace unavailable. Check the drive in Workspace.");
        string path = Destination(root,plan);
        var folder = Directory.CreateDirectory(Path.GetDirectoryName(path)!).FullName;
        // Keep user text out of FFmpeg's warmup segment pattern.
        return new(path, Path.Combine(folder, Suggest(plan.Test) + ".mkv." + Guid.NewGuid().ToString("N") + ".partial")) { Consent=plan.Test ? null : plan.Replace };
    }

    public void Publish(bool verifiedReplacement=false)
    {
        if(Consent==null){File.Move(Partial,Final,overwrite:false);return;}
        if(!verifiedReplacement)throw new IOException("Replacement requires a verified capture.");
        Consent.Check(Final);
        File.Replace(Partial,Final,null);
    }
}
