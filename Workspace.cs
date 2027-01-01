using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Studio;

public sealed record Clip(string Name, string FullPath, long Bytes, DateTime Modified) : System.ComponentModel.INotifyPropertyChanged
{
    // WPF tracks selection by item identity. Duration and binding subscribers
    // change while the list is displayed and must never change the row hash.
    public bool Equals(Clip? other) => ReferenceEquals(this,other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    internal double Seconds { get; private set; }
    public string Length { get; private set; } = "…";
    internal void SetDuration(double seconds)
    {
        Seconds=seconds;
        Length = LengthCache.Display(seconds);
        PropertyChanged?.Invoke(this,new(nameof(Length)));
    }
    public string Size => Workspace.FormatSize(Bytes);
    public string Date => Modified.ToString("MMM d, yyyy   h:mm tt");
}

public static class Workspace
{
    // Check the current sorted view, including after a refresh of the same folder.
    internal static Clip? SelectedRow(System.Collections.IList rows,int index,object? selected) =>
        index>=0 && index<rows.Count && selected is Clip clip && ReferenceEquals(rows[index],clip)
            ? clip : null;

    // Snapshot selection in the current visible sort order. Reject stale rows
    // rather than silently opening a partial or previous-folder selection.
    internal static Clip[] SelectedRows(System.Collections.IList rows,System.Collections.IList selected)
    {
        var wanted=new HashSet<Clip>(selected.OfType<Clip>());
        if(wanted.Count!=selected.Count)return [];
        var ordered=rows.OfType<Clip>().Where(wanted.Contains).ToArray();
        return ordered.Length==wanted.Count?ordered:[];
    }

    public static readonly string[] Folders = { "Test Videos", "Captures", "Exports" };
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mkv", ".avi", ".mp4", ".mov", ".mpg", ".mpeg", ".wmv", ".m4v", ".ts", ".vob", ".dv", ".m2ts" };

    internal static bool SupportsVideo(string extension)=>Extensions.Contains(extension);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, SetLastError=true)]
    private static extern bool GetDiskFreeSpaceEx(string directory, out long available, IntPtr total, IntPtr free);

    // Query the destination directory itself to handle mounted volumes and shares.
    internal static long AvailableBytes(string directory)
    {
        if (!OperatingSystem.IsWindows()) return new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace;
        string path = Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;
        if (GetDiskFreeSpaceEx(path, out long bytes, IntPtr.Zero, IntPtr.Zero))
            return bytes;
        throw new IOException("Cannot check available space in " + directory,
            new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()));
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB" };
        double size = bytes;
        int i = 0;
        while (size >= 1024 && i < units.Length - 1) { size /= 1024; i++; }
        return size.ToString(i == 0 ? "0" : "0.##") + " " + units[i];
    }

    public static List<Clip> Read(string folder, CancellationToken token)
    {
        var clips = new List<Clip>();
        foreach (var f in new DirectoryInfo(folder).EnumerateFiles())
        {
            token.ThrowIfCancellationRequested();
            if (!Extensions.Contains(f.Extension)) continue;
            clips.Add(new Clip(f.Name, f.FullName, f.Length, f.LastWriteTime));
        }
        return clips.OrderByDescending(c => c.Modified).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
