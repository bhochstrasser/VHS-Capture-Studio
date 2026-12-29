using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Studio;

// One child and one connection per open clip. All command writes happen on a
// single worker. UI events never block on pipe I/O or waiting for the decoder.
internal sealed class MpvSession : IDisposable
{
    private readonly Channel<string> queue = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource stop = new();
    private readonly string name = "vcs-" + Guid.NewGuid().ToString("N");
    private readonly Action<string> log;
    private Process? child;
    private int closed;
    internal event Action<JsonElement>? Message;

    internal MpvSession(Action<string> log) => this.log = log;
    internal CancellationToken Token => stop.Token;
    internal static string Encode(params object[] command) => JsonSerializer.Serialize(new { command });
    internal void Send(params object[] command) => queue.Writer.TryWrite(Encode(command));

    internal const long AudioFilterRequestBase=10000;
    internal static string EncodeAudioFilters(string filters,long request)=>
        JsonSerializer.Serialize(new {command=new[]{"af","set",filters},request_id=request});
    internal static bool IsAudioFilterRequest(JsonElement root)=>
        root.TryGetProperty("request_id",out var id)&&id.ValueKind==JsonValueKind.Number&&
        id.TryGetInt64(out long value)&&value>=AudioFilterRequestBase;
    internal void SetAudioFilters(string filters,long request)=>queue.Writer.TryWrite(EncodeAudioFilters(filters,request));

    internal void SetShuttle(string property, object value) =>
        queue.Writer.TryWrite(JsonSerializer.Serialize(new {command=new object[]{"set_property",property,value},request_id=704}));

    internal void ReadSessionPosition()=>queue.Writer.TryWrite("""{"command":["get_property","time-pos"],"request_id":705}""");

    internal void ReadAudioTracks()=>queue.Writer.TryWrite("""{"command":["get_property","track-list"],"request_id":703}""");

    internal void PreviewWave(string path)=>queue.Writer.TryWrite(JsonSerializer.Serialize(new {command=new[]{"audio-add",path,"select"},request_id=702}));

    internal void ReadPeaks()=>queue.Writer.TryWrite("""{"command":["get_property","af-metadata/vcs"],"request_id":701}""");

    internal static ProcessStartInfo StartInfo(string exe, string endpoint, long window, int volume, bool mute, bool startPaused=false, double startAt=0, bool audioOnly=false)
    {
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
            RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in new[] {
            "--no-config","--load-scripts=no","--idle=yes","--keep-open=yes",
            "--osc=no","--osd-level=0","--input-default-bindings=no","--input-vo-keyboard=no",
            "--input-cursor=no","--input-terminal=no","--msg-level=all=warn",
            "--keepaspect=yes","--deinterlace=auto","--audio-display=no","--sub-auto=no",
            "--save-position-on-quit=no","--resume-playback=no","--volume=" + Math.Clamp(volume,0,100),
            "--mute=" + (mute ? "yes" : "no"), "--input-ipc-server=" + endpoint })
            start.ArgumentList.Add(arg);
        if(startPaused)start.ArgumentList.Add("--pause=yes");
        if(double.IsFinite(startAt) && startAt>0)
        {
            start.ArgumentList.Add("--start="+startAt.ToString("0.#########",System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add("--hr-seek=yes");
        }
        if(audioOnly)
        {
            start.ArgumentList.Add("--vo=null");
            start.ArgumentList.Add("--force-window=no");
            start.ArgumentList.Add("--aid=2");
            start.ArgumentList.Add("--loop-file=inf");
        }
        else if (window != 0) start.ArgumentList.Add("--wid=" + window);
        else // Headless integration checks only.
        {
            start.ArgumentList.Add("--vo=null");
            start.ArgumentList.Add("--ao=null");
        }
        return start;
    }

    internal async Task Run(string exe, long window, string path, int volume, bool mute, bool startPaused=false, double startAt=0, bool audioOnly=false)
    {
        var token = Token;
        string endpoint = @"\\.\pipe\" + name;
        string? diagnostic = null;
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Recording unavailable. Refresh Workspace.");
            if (!Path.IsPathFullyQualified(exe) || !File.Exists(exe))
                throw new FileNotFoundException("Choose mpv.exe in Settings. Current path: " + exe);
            token.ThrowIfCancellationRequested();
            child = new Process { StartInfo = StartInfo(exe,endpoint,window,volume,mute,startPaused,startAt,audioOnly) };
            void Trace(object sender, DataReceivedEventArgs args)
            {
                if (!string.IsNullOrWhiteSpace(args.Data)) { diagnostic = args.Data; log("mpv: " + args.Data); }
            }
            child.OutputDataReceived += Trace;
            child.ErrorDataReceived += Trace;
            if (!child.Start()) throw new IOException("Could not start mpv.");
            child.BeginOutputReadLine();
            child.BeginErrorReadLine();
            log($"mpv PID {child.Id} · {path}");
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(token);
            startup.CancelAfter(TimeSpan.FromSeconds(10));
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            var connected = pipe.ConnectAsync(startup.Token);
            var exited = child.WaitForExitAsync(token);
            if (await Task.WhenAny(connected, exited).ConfigureAwait(false) == exited)
            {
                startup.Cancel();
                try { await connected.ConfigureAwait(false); } catch (OperationCanceledException) { }
                token.ThrowIfCancellationRequested();
                throw new IOException("mpv exited during startup. " + diagnostic);
            }
            await connected.ConfigureAwait(false);
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true);
            await Exchange(reader,pipe,path,exited).ConfigureAwait(false);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException) { throw new TimeoutException("Timed out connecting to mpv. " + diagnostic); }
        finally
        {
            Terminate();
            child?.Dispose();
            child = null;
        }
    }

    internal async Task Exchange(StreamReader reader, Stream writer, string path, Task exited)
    {
        string[] properties = ["duration", "time-pos", "pause", "eof-reached", "mute", "volume", "deinterlace"];
        for (int i = 0; i < properties.Length; i++) Send("observe_property",i+1,properties[i]);
        Send("loadfile",path,"replace");
        using var io = CancellationTokenSource.CreateLinkedTokenSource(Token);
        Task write = WriteLoop(writer,io.Token);
        Task read = ReadLoop(reader,io.Token);
        try
        {
            var done = await Task.WhenAny(read,write,exited).ConfigureAwait(false);
            await done.ConfigureAwait(false);
            Token.ThrowIfCancellationRequested();
            throw new IOException("mpv closed its playback connection.");
        }
        finally
        {
            io.Cancel();
            writer.Dispose();
            try { await Task.WhenAll(read,write).ConfigureAwait(false); } catch (Exception) { }
        }
    }

    private async Task WriteLoop(Stream stream, CancellationToken token)
    {
        await foreach (string line in queue.Reader.ReadAllAsync(token).ConfigureAwait(false))
            await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), token).ConfigureAwait(false);
    }

    private async Task ReadLoop(StreamReader reader, CancellationToken token)
    {
        while (await reader.ReadLineAsync(token).ConfigureAwait(false) is string line)
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if(IsAudioFilterRequest(root)||(root.TryGetProperty("request_id",out var id) && id.ToString() is "701" or "702" or "703" or "704" or "705"))
            {
                Message?.Invoke(root.Clone());
                continue;
            }
            bool failed = root.TryGetProperty("error",out var error) && error.ToString() != "success";
            if (failed)
                log("mpv IPC: " + line);
            if (root.TryGetProperty("event", out _) || failed)
                Message?.Invoke(root.Clone());
        }
    }

    private void Terminate()
    {
        try { if (child is { HasExited: false }) child.Kill(); }
        catch (Exception ex) { log("Closing mpv: " + ex.Message); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed,1) != 0) return;
        stop.Cancel();
        queue.Writer.TryComplete();
        Terminate();
    }
}
