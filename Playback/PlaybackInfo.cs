using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record PlaybackInfo(string Video, string Format, string Audio, double Duration, bool? Interlaced)
{
    internal MediaChapter[] ChapterList {get;init;} = [];
    public double SourceRate {get;init;}
    internal string PixelFormat {get;init;}="";
    internal string ScanOrder {get;init;}="";
    internal int AudioRate {get;init;}
    internal int AudioChannels {get;init;}
    internal string AudioLayout {get;init;}="";
    public FrameSize Frame {get;init;}
    public string Summary { get; init; } = "";
    public string Footer(string path)
    {
        string type = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return (type.Length == 0 ? "Source" : "Source · " + type) + "   /   " + Summary;
    }

    private const string Entries = "stream=codec_type,codec_name,width,height,pix_fmt,display_aspect_ratio,sample_aspect_ratio,field_order,avg_frame_rate,r_frame_rate,sample_rate,channels,channel_layout:stream_disposition=attached_pic:format=duration:"+Chapters.Entries;

    public static async Task<PlaybackInfo> Read(MediaTools tools, string? folder, string path, CancellationToken token, bool inspectFields = true)
    {
        var exe = MediaTools.Locate("ffprobe", folder, AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH") ?? "");
        if (exe == null) throw new FileNotFoundException("Choose the FFprobe folder in Settings.");
        return await ReadFile(tools,exe,path,token,inspectFields);
    }

    internal static async Task<PlaybackInfo> ReadFile(MediaTools tools,string exe,string path,CancellationToken token,bool inspectFields=true,bool sampleAllInterlaced=false)
    {
        var json = await tools.Run(exe, ["-v","quiet","-show_entries",Entries,"-show_chapters","-of","json","-i",path], token);
        var info = Parse(json);
        if (!inspectFields || !(info.NeedsFieldSample || sampleAllInterlaced && info.Interlaced==true)) return info;

        // FFV1 in Matroska can report tb/bt even when decoded fields have
        // the opposite display order. Sample only the first video packets.
        try
        {
            var frames = await tools.Run(exe, ["-v","quiet","-select_streams","V:0",
                "-read_intervals","%+#12","-show_entries","frame=interlaced_frame,top_field_first",
                "-of","json","-i",path], token, 5000);
            token.ThrowIfCancellationRequested();
            return Parse(json, SampleOrder(frames) ?? (sampleAllInterlaced?"Interlaced (order uncertain)":null));
        }
        catch (Exception e) when (e is TimeoutException or IOException or JsonException or System.ComponentModel.Win32Exception)
        {
            token.ThrowIfCancellationRequested();
            return sampleAllInterlaced?Parse(json,"Interlaced (order uncertain)"):info;
        }
    }

    private bool NeedsFieldSample { get; init; }

    internal static string? SampleOrder(string frames)
    {
        using var doc = JsonDocument.Parse(frames);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("frames", out var list)
            || list.ValueKind != JsonValueKind.Array) return null;
        bool top = false, bottom = false;
        foreach (var frame in list.EnumerateArray())
        {
            if (Field(frame,"interlaced_frame") != "1") continue;
            top |= Field(frame,"top_field_first") == "1";
            bottom |= Field(frame,"top_field_first") == "0";
        }
        return (top,bottom) switch
        {
            (true,true) => "Mixed field order",
            (true,false) => "Top field first",
            (false,true) => "Bottom field first",
            _ => null
        };
    }

    private static string Field(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value)
        && value.ToString() is string s && s is not ("" or "N/A") ? s : "—";

    private static double Number(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
        && double.IsFinite(n) && n > 0 ? n : 0;

    private static double Rate(string value)
    {
        var parts = value.Split('/');
        if (parts.Length == 1) return Number(value);
        double denominator = Number(parts[1]);
        return parts.Length == 2 && denominator > 0 ? Number(parts[0]) / denominator : 0;
    }

    internal static PlaybackInfo Parse(string json, string? sampledOrder = null)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        JsonElement video = default, audio = default;
        foreach (var stream in root.GetProperty("streams").EnumerateArray())
        {
            if (Field(stream, "codec_type") == "video" && video.ValueKind == JsonValueKind.Undefined &&
                !(stream.TryGetProperty("disposition", out var d) && Field(d,"attached_pic") == "1"))
                video = stream;
            if (Field(stream,"codec_type") == "audio" && audio.ValueKind == JsonValueKind.Undefined)
                audio = stream;
        }
        if (video.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("No video stream found.");
        string V(string key) => Field(video,key);
        var order = V("field_order");
        bool ambiguous = V("codec_name") == "ffv1" && order is "tb" or "bt";
        string scan = sampledOrder ?? (ambiguous ? "Interlaced (order uncertain)" : order switch
        {
            "tt" or "bt" => "Top field first",
            "bb" or "tb" => "Bottom field first",
            "progressive" => "Progressive",
            _ => "Unknown scan"
        });
        bool? interlaced = order switch { "tt" or "bt" or "bb" or "tb" => true, "progressive" => false, _ => null };
        var fps = Rate(V("avg_frame_rate"));
        if (fps == 0) fps = Rate(V("r_frame_rate"));
        var rate = fps > 0 ? $"{fps:0.###} fps" : "Unknown fps";
        string A(string key) => Field(audio,key);
        var sound = audio.ValueKind == JsonValueKind.Undefined ? "No audio stream" :
            $"{A("codec_name").ToUpperInvariant()}   ·   {A("sample_rate")} Hz   ·   {A("channels")} ch";
        string codec = V("codec_name").ToUpperInvariant() switch
        {
            "H264" => "H.264", "HEVC" => "H.265 HEVC", "—" => "Unknown video", var name => name
        };
        string audioCodec = A("codec_name").ToUpperInvariant();
        if (audioCodec.StartsWith("PCM_", StringComparison.Ordinal)) audioCodec = "PCM";
        string audioLabel = audio.ValueKind == JsonValueKind.Undefined ? "No audio" :
            audioCodec == "—" ? "Unknown audio" : audioCodec;
        double hz = Number(A("sample_rate"));
        if (hz > 0) audioLabel += $" {hz/1000:0.###} kHz";
        string summary = $"{codec}   ·   {V("width")} × {V("height")}   ·   {rate}";
        if (interlaced.HasValue) summary += interlaced.Value ? " interlaced" : " progressive";
        summary += "   ·   " + audioLabel;
        double duration = root.TryGetProperty("format",out var format) ? Number(Field(format,"duration")) : 0;
        int width=(int)Number(V("width")),height=(int)Number(V("height"));
        double aspect=Rate(V("display_aspect_ratio").Replace(':','/'));
        double sar=Rate(V("sample_aspect_ratio").Replace(':','/'));
        if(aspect<=0 && height>0)aspect=(sar>0?sar:1)*width/height;
        return new($"{V("codec_name").ToUpperInvariant()}   ·   {V("width")} × {V("height")}   ·   {V("pix_fmt")}",
            $"{V("display_aspect_ratio")}   ·   {rate}   ·   {scan}", sound, duration, interlaced){Frame=new(width,height,aspect),SourceRate=fps,PixelFormat=V("pix_fmt"),ScanOrder=scan,AudioRate=(int)Number(A("sample_rate")),AudioChannels=(int)Number(A("channels")),AudioLayout=A("channel_layout"),Summary=summary,NeedsFieldSample=ambiguous,ChapterList=Chapters.Parse(root)};
    }
}

internal static class Transport
{
    internal static string Clock(double seconds)
    {
        long ms = (long)Math.Round(Math.Clamp(double.IsFinite(seconds) ? seconds : 0, 0, 1e10) * 1000);
        return $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
    }

    internal static double Target(double x, double width, double duration) =>
        width > 0 && duration > 0 && double.IsFinite(x) && double.IsFinite(duration)
            ? Math.Clamp(x / width, 0, 1) * duration : 0;

    internal static int SpeedAt(int index) => 1 << Math.Clamp(index,0,3);
    internal static int JumpSeconds(int seconds,int speedIndex)=>seconds*SpeedAt(speedIndex);

    // Single-frame commands retain legacy mpv compatibility. Multi-frame commands
    // use mpv's native count; backward steps use its precise seek mode.
    internal static object[] FrameStep(bool forward,int speedIndex)
    {
        int count=SpeedAt(speedIndex);
        if(count==1)return [forward?"frame-step":"frame-back-step"];
        return ["frame-step",forward?count:-count,forward?"mute":"seek"];
    }

    internal static double EditPosition(double position, double duration, bool atEnd, bool reverse) =>
        Math.Clamp(atEnd ? (reverse ? 0 : duration) : position,0,Math.Max(0,duration));

    // Seek just inside the far end rather than into EOF when restarting backward.
    internal static double ReplayStart(double duration, bool reverse) =>
        reverse ? Math.Max(0,duration-.05) : 0;

    internal static object[] Seek(double seconds, bool exact) =>
        ["seek", Math.Max(0,seconds), exact ? "absolute+exact" : "absolute+keyframes"];
}
