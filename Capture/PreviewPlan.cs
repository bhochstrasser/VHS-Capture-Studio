using System;
using System.Collections.Generic;
using System.Globalization;

namespace Studio;

// One DirectShow input. Only the preview branch is converted to BGRA and stereo PCM.
public sealed record PreviewPlan(int Width, int Height, string[] Arguments)
{
    internal bool AllowDriverTiming { get; init; }

    // Only the fixed, advertised VCDE8 NTSC mode may negotiate device timing.
    // Leave both endpoints, resolution, pixel format and display pipeline intact.
    internal PreviewPlan? RetryFor(PreviewResult result)
    {
        if (!AllowDriverTiming || result.End != PreviewEnd.StartFailed ||
            !result.Details.Contains("Could not set video options", StringComparison.OrdinalIgnoreCase))
            return null;
        var args = new List<string>(Arguments);
        int index = args.IndexOf("-framerate");
        if (index < 0 || index + 1 >= args.IndexOf("-i")) return null;
        args.RemoveRange(index, 2);
        return this with { Arguments = args.ToArray(), AllowDriverTiming = false };
    }

    public const int AudioBytes = 960 * 2 * sizeof(short);  // 20 ms at 48 kHz

    public static PreviewPlan Device(InputDevice video, InputDevice audio, InputMode mode, string? deinterlaceOrder = null)
    {
        static string Source(InputDevice device)
        {
            string id = device.Alias ?? device.Name;
            if (!device.CanRemember || string.IsNullOrWhiteSpace(id) || id.Contains(':'))
                throw new ArgumentException("Select a device with an unambiguous DirectShow identifier.");
            return id;
        }
        if (!video.Video || audio.Video) throw new ArgumentException("Check video and audio selections.");
        // DirectShow converts fps to an integral interval in 100 ns units.
        // On this fixed-rate driver 29.97 and 30000/1001 can differ by one tick.
        bool vcde8 = video.Name.Contains("VCDE8", StringComparison.OrdinalIgnoreCase)
            && mode is { Width: 720, Height: 480, Format: "yuyv422", Fps: 29.97m, Endpoint: false, Compressed: false };
        string rate = vcde8 ? "29.97" : mode.Fps switch {
            >= 29.965m and < 29.975m => "30000/1001",
            >= 59.935m and < 59.945m => "60000/1001",
            >= 23.975m and < 23.977m => "24000/1001",
            _ => mode.Fps.ToString(CultureInfo.InvariantCulture)
        };
        return Build(mode,
            ["-f","dshow","-rtbufsize","128M","-audio_buffer_size","100",
             "-video_size",$"{mode.Width}x{mode.Height}","-framerate",rate,
             mode.Compressed ? "-vcodec" : "-pixel_format",mode.Format,
             "-i","video=" + Source(video) + ":audio=" + Source(audio)], "0:a:0", deinterlaceOrder) with { AllowDriverTiming = vcde8 };
    }

    internal static PreviewPlan Build(InputMode mode, string[] input, string audioStream, string? deinterlaceOrder = null)
    {
        if (mode.Width < 2 || mode.Height < 2 || mode.Fps <= 0)
            throw new ArgumentOutOfRangeException(nameof(mode));
        double scale = Math.Min(1, Math.Min(1280.0 / mode.Width, 960.0 / mode.Height));
        int w = Math.Max(2, (int)(mode.Width * scale) & ~1);
        int h = Math.Max(2, (int)(mode.Height * scale) & ~1);
        string fps = mode.Fps.ToString(CultureInfo.InvariantCulture);
        string parity = deinterlaceOrder switch
        {
            "Top field first" => "tff",
            "Bottom field first" => "bff",
            _ => "auto"
        };
        var filter = deinterlaceOrder == null ? "" : $"bwdif=mode=send_frame:parity={parity}:deint=all,";
        // Regenerate timestamps only on this disposable preview stream. Bound display
        // bandwidth and send both media types over a single inherited stdout pipe.
        List<string> args = ["-hide_banner","-loglevel","warning","-nostdin","-nostats",
            "-filter_threads","2", .. input,
            "-map","0:v:0","-map",audioStream,
            "-vf",$"{filter}scale={w}:{h}:flags=fast_bilinear,format=bgra,setpts=N/({fps}*TB)",
            "-c:v","rawvideo","-threads:v","1","-pix_fmt","bgra","-fps_mode","passthrough",
            "-af","aresample=48000,asetnsamples=n=960:p=0,asetpts=N/SR/TB",
            "-ac","2","-ar","48000","-c:a","pcm_s16le",
            "-max_interleave_delta","100000","-flush_packets","1","-f","avi","pipe:1"];
        return new(w, h, args.ToArray());
    }
}
