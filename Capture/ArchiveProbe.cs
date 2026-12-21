using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Studio;

internal static class ArchiveProbe
{
    public static double Check(string tool, string path, ArchivePlan spec, Action<string> log)
    {
        const string entries = "stream=codec_name,width,height,pix_fmt,display_aspect_ratio,r_frame_rate,field_order,sample_rate,channels:stream_tags=duration:format=duration";
        string text = Read(tool,path,entries,20000,log);
        log("FFprobe metadata " + text);
        return Validate(text,spec);
    }

    public static TestReport DecodeTest(string tool, string path, ArchivePlan spec, Action<string> log)
    {
        if (!spec.Test) throw new InvalidOperationException("Only timed tests support a decoded report.");
        const string entries = "frame=media_type,best_effort_timestamp_time,nb_samples,interlaced_frame,top_field_first";
        var report = TestReport.Parse(Read(tool,path,entries,60000,log),spec.Mode);
        log("Decoded test\n" + report.Details);
        return report;
    }

    public static int LeadFrames(string tool, string path, Action<string> log)
    {
        using var json = JsonDocument.Parse(Read(tool,path,"packet=stream_index",20000,log));
        int count = 0;
        foreach (var packet in json.RootElement.GetProperty("packets").EnumerateArray())
            if (packet.GetProperty("stream_index").GetInt32()==0) count++;
        return count;
    }

    private static string Read(string tool, string path, string entries, int timeout, Action<string> log)
    {
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in new[] { "-v","error","-show_entries",entries,"-of","json","-i",path }) start.ArgumentList.Add(arg);
        using var p = Process.Start(start) ?? throw new IOException("Could not start FFprobe.");
        var json = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeout))
        {
            p.Kill();
            throw new IOException("FFprobe timed out.");
        }
        var text = json.GetAwaiter().GetResult();
        var detail = error.GetAwaiter().GetResult();
        if (detail.Length > 0) log("FFprobe diagnostic " + detail);
        if (p.ExitCode != 0 || !string.IsNullOrWhiteSpace(detail))
            throw new InvalidDataException("FFprobe could not verify the recording.");
        return text;
    }

    private static string Get(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) ? v.ToString() : "";

    private static double Duration(JsonElement stream)
    {
        if (!stream.TryGetProperty("tags",out var tags)) return 0;
        var parts = Get(tags,"DURATION").Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[0],out int h) || !int.TryParse(parts[1],out int m) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double s)) return 0;
        return h * 3600d + m * 60 + s;
    }

    internal static double Validate(string json, ArchivePlan spec)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var streams = root.GetProperty("streams");
        if (streams.GetArrayLength()!=2) throw new InvalidDataException("Expected one video and one audio stream.");
        var v = streams[0];
        var a = streams[1];
        var inv = CultureInfo.InvariantCulture;
        if (Get(v,"codec_name")!="ffv1" || Get(v,"width")!=spec.Mode.Width.ToString(inv) ||
            Get(v,"height")!=spec.Mode.Height.ToString(inv) || Get(v,"pix_fmt")!="yuv422p" ||
            Get(v,"display_aspect_ratio")!=spec.Aspect)
            throw new InvalidDataException("Unexpected video format, dimensions or aspect ratio.");
        if (Get(a,"codec_name")!="pcm_s16le" || Get(a,"sample_rate")!="48000" || Get(a,"channels")!="2")
            throw new InvalidDataException("Expected 48 kHz 16-bit stereo PCM.");
        if (!double.TryParse(Get(root.GetProperty("format"),"duration"),NumberStyles.Float,inv,out double seconds)
            || !double.IsFinite(seconds) || seconds<=0 || Duration(v)<=0 || Duration(a)<=0)
            throw new InvalidDataException("Missing video, audio or final duration.");
        if (Math.Abs(Duration(v)-Duration(a)) > 1)
            throw new InvalidDataException("Audio and video end times differ by over one second. Review the file.");
        return seconds;
    }
}
