using System;
using System.IO;
using System.Text.Json;

namespace Studio;

public sealed class Preferences
{
    public string? Root { get; set; }
    // Preserve the saved destination and compatibility with 0.9.8 settings.
    [System.Text.Json.Serialization.JsonPropertyName("Mp4Folder")]
    public string? OutputFolder { get; set; }
    public string ExportFolder() => OutputFolder ?? Path.Combine(Root!, "Exports");

    public void SetOutputFolder(string? path)
    {
        OutputFolder = path == null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Root != null && string.Equals(OutputFolder, Path.Combine(Root, "Exports"), StringComparison.OrdinalIgnoreCase))
            OutputFolder = null;
        if (OutputFolder == null && Folder == Workspace.Folders.Length) Folder = 2;
    }
    public string? ToolFolder { get; set; }
    private static string PackagedMpv => Path.Combine(AppContext.BaseDirectory,"Tools","mpv","mpv.exe");
    public static string DefaultMpv => File.Exists(PackagedMpv) ? PackagedMpv : @"E:\mpv\mpv.exe";
    public string MpvPath { get; set; } = DefaultMpv;
    public int PlayerVolume { get; set; } = 80;
    public bool PlayerMuted { get; set; }
    public CaptureProfile? Profile { get; set; }
    public int Folder { get; set; }
    public bool Light { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
    public double Width { get; set; } = 1100;
    public double Height { get; set; } = 700;
    public bool Maximized { get; set; }

    public static Preferences Load(string file, out string? warning)
    {
        warning = null;
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file))
                    ?? throw new InvalidDataException("Empty preferences");
            if (p.Root != null)
            {
                if (!Path.IsPathFullyQualified(p.Root)) throw new InvalidDataException("Invalid workspace path");
                p.Root = Path.GetFullPath(p.Root);
            }
            if (p.OutputFolder != null && !Path.IsPathFullyQualified(p.OutputFolder))
                p.OutputFolder = null;
            p.SetOutputFolder(p.OutputFolder);
            if (string.IsNullOrWhiteSpace(p.MpvPath) || (!File.Exists(p.MpvPath) && File.Exists(PackagedMpv))) p.MpvPath = DefaultMpv;
            p.PlayerVolume = Math.Clamp(p.PlayerVolume, 0, 100);
            if (p.Folder < 0 || p.Folder >= Workspace.Folders.Length + (p.OutputFolder == null ? 0 : 1)) p.Folder = 0;
            if (!double.IsFinite(p.Width) || !double.IsFinite(p.Height) ||
                p.Width < 800 || p.Height < 520 || p.Width > 32000 || p.Height > 32000)
            {
                p.Width = 1100;
                p.Height = 700;
            }
            if (p.X is not double x || p.Y is not double y || !double.IsFinite(x) ||
                !double.IsFinite(y) || Math.Abs(x) > 100000 || Math.Abs(y) > 100000)
                p.X = p.Y = null;
            return p;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            string backup = file + "." + Guid.NewGuid().ToString("N") + ".invalid";
            File.Move(file, backup);
            warning = "Invalid settings were saved at " + backup + ". Defaults restored.";
            return new();
        }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
