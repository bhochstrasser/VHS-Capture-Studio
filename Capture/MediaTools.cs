using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

public sealed record ToolInfo(string Name, string? File, string? Version, string? Error)
{
    public bool Ready => Version != null;
    public string Summary => Version ?? Error ?? "Unavailable";
}

public sealed class MediaTools(Action<string> log)
{
    // The installed copy is also available when running a separate Visual Studio build.
    public static string? FindBundledFolder(string app, string? installedApp)
    {
        foreach (string? root in new[] { app, installedApp })
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            string bin = Path.Combine(root, "Tools", "FFmpeg");
            if (File.Exists(Path.Combine(bin, "ffmpeg.exe")) &&
                File.Exists(Path.Combine(bin, "ffprobe.exe"))) return bin;
        }
        return null;
    }

    public static string? Locate(string name, string? folder, string app, string path)
    {
        var dirs = folder != null ? new[] { folder } :
            new[] { Path.Combine(app,"Tools","FFmpeg"), app, Path.Combine(app, "bin"), Path.Combine(app, "ffmpeg", "bin") }
                .Concat(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (string dir in dirs)
        {
            string clean = dir.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(clean)) continue;
            string file = Path.Combine(clean, name + ".exe");
            if (File.Exists(file)) return file;
        }
        return null;
    }

    public async Task<ToolInfo> Inspect(string name, string? folder, CancellationToken token)
    {
        string? file = Locate(name, folder, AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH") ?? "");
        if (file == null) return new(name, null, null, "Not found");
        try
        {
            var text = await Run(file, ["-version"], token);
            var m = Regex.Match(text, @"(?im)^" + Regex.Escape(name) + @" version\s+(\S+)");
            return m.Success ? new(name, file, m.Groups[1].Value, null) : new(name, file, null, "Version unknown");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log(ex.Message);
            return new(name, file, null, ex.Message);
        }
    }

    public Task<string> Devices(string ffmpeg, CancellationToken token) =>
        Run(ffmpeg, ["-hide_banner", "-nostdin", "-f", "dshow", "-list_devices", "true", "-i", "dummy"], token);

    public Task<string> Options(string ffmpeg, InputDevice input, CancellationToken token)
    {
        string id = input.Alias ?? input.Name;
        if (id.Contains(':')) throw new InvalidDataException("The video device identifier contains an unsupported colon.");
        return Run(ffmpeg, ["-hide_banner", "-nostdin", "-f", "dshow", "-list_options", "true",
            "-video_device_number", input.Alias == null ? input.Index.ToString() : "0", "-i", "video=" + id], token);
    }

    // FFmpeg can report a nonzero exit after printing a valid DirectShow list.
    // The caller checks the actual device and mode lines in the diagnostic stream.
    internal async Task<string> Run(string file, string[] args, CancellationToken token, int timeoutMs = 15000)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["AV_LOG_FORCE_NOCOLOR"] = "1";
        log(file + " " + string.Join(" ", args));
        using var process = Process.Start(start) ?? throw new IOException("Could not launch " + file);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        void StopChild()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception kill) { log(kill.Message); }
        }
        using var registration = limit.Token.Register(StopChild);
        limit.CancelAfter(timeoutMs);
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(limit.Token);
            var stderr = process.StandardError.ReadToEndAsync(limit.Token);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(limit.Token)).ConfigureAwait(false);
            limit.Token.ThrowIfCancellationRequested();
            string result = stdout.Result + "\n" + stderr.Result;
            log($"Exit {process.ExitCode}\n{result}");
            return result;
        }
        catch (Exception ex)
        {
            StopChild();
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            if (ex is OperationCanceledException || limit.IsCancellationRequested)
                throw new TimeoutException($"{Path.GetFileName(file)} timed out. Close other capture apps and refresh.");
            throw;
        }
    }
}
