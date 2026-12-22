using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Store occupied 10 ms intervals. A sustained plateau extends one interval.
internal sealed class ClipLane
{
    internal readonly List<(int First,int Last)> Bins = new();
    internal readonly List<(int First,int Last)> Yellow=new();
    private int pending;
    internal void Finish()
    {
        if(run is 1 or 2)
        {
            if(Yellow.Count==0 || pending>Yellow[^1].Last+1)Yellow.Add((pending,pending));
            else Yellow[^1]=(Yellow[^1].First,pending);
        }
        run=0;
    }
    internal long Hits, Singles, Runs, Longest;
    private long run;
    private short previous;

    internal void Add(short sample,long index,int rate)
    {
        if(run>0 && sample!=previous)Finish();
        if(sample is not (short.MaxValue or short.MinValue))return;
        Hits++;
        run=sample==previous ? run+1 : 1;
        previous=sample;
        Longest=Math.Max(Longest,run);
        if(run==1) { pending=(int)(index*100/rate); Singles++; return; }
        if(run==2) { Singles--; return; }
        if(run==3) Runs++;
        int first=(int)((index-2)*100/rate), last=(int)(index*100/rate);
        if(Bins.Count==0 || first>Bins[^1].Last+1) Bins.Add((first,last));
        else if(last>Bins[^1].Last) Bins[^1]=(Bins[^1].First,last);
    }
}

internal sealed class ClippingScan(double start,double end,int rate,int channels)
{
    internal readonly ClipLane Left=new(), Right=new();
    internal int Rate=>rate;
    internal bool Stereo=>channels==2;
    internal double Start=>start;
    internal double End=>end;
    internal long Frames {get;private set;}

    internal void Consume(ReadOnlySpan<byte> data)
    {
        int stride=channels*2;
        if(data.Length%stride!=0) throw new InvalidDataException("Incomplete audio frame.");
        for(int i=0;i<data.Length;i+=stride)
        {
            Left.Add(BinaryPrimitives.ReadInt16LittleEndian(data[i..]),Frames,rate);
            if(Stereo) Right.Add(BinaryPrimitives.ReadInt16LittleEndian(data[(i+2)..]),Frames,rate);
            Frames++;
        }
    }

    internal static async Task<ClippingScan> Read(string probe,string ffmpeg,string path,double from,double to,
        Action<string> log,IProgress<int> progress,CancellationToken token)
    {
        string json=await new MediaTools(log).Run(probe,["-v","quiet","-select_streams","a:0",
            "-show_entries","stream=sample_rate,channels","-of","json","-i",path],token);
        using var doc=JsonDocument.Parse(json);
        var streams=doc.RootElement.GetProperty("streams");
        if(streams.GetArrayLength()==0) throw new InvalidDataException("No audio track found.");
        int rate=int.Parse(streams[0].GetProperty("sample_rate").GetString()!,CultureInfo.InvariantCulture);
        int channels=streams[0].GetProperty("channels").GetInt32();
        if(channels is <1 or >2 || rate<=0) throw new InvalidDataException("Choose mono or stereo audio.");
        var result=new ClippingScan(from,to,rate,channels);
        var info=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        // Input seeking rebases timestamps. Pad delayed audio to the video clock.
        foreach(string arg in new[]{"-nostdin","-v","error","-xerror","-ss",from.ToString("F6",CultureInfo.InvariantCulture),
            "-i",path,"-map","0:a:0","-t",(to-from).ToString("F6",CultureInfo.InvariantCulture),
            "-af","aresample=async=1:first_pts=0:min_hard_comp=0.01","-c:a","pcm_s16le","-f","s16le","pipe:1"})
            info.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        using var process=Process.Start(info)??throw new IOException("Cannot start FFmpeg.");
        void Stop()
        {
            try { if(!process.HasExited) process.Kill(true); }
            catch(Exception ex) { log(ex.Message); }
        }
        using var registration=token.Register(Stop);
        try
        {
            var errors=process.StandardError.ReadToEndAsync();
            var stream=process.StandardOutput.BaseStream;
            byte[] buffer=new byte[65536];
            int percent=-1;
            while(true)
            {
                int n=await stream.ReadAtLeastAsync(buffer,buffer.Length,false,token);
                if(n==0) break;
                result.Consume(buffer.AsSpan(0,n));
                int next=Math.Min(99,(int)(100d*result.Frames/rate/(to-from)));
                if(next!=percent) progress.Report(percent=next);
            }
            await process.WaitForExitAsync(token);
            string error=await errors;
            token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0) { log(error); throw new IOException("Audio decode failed. See logs."); }
            if(result.Frames==0) throw new InvalidDataException("No audio in this interval.");
            result.Left.Finish(); result.Right.Finish();
            return result;
        }
        finally { Stop(); }
    }
}
