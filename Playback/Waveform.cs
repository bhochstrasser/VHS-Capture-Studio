using System.IO.Compression;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Peak envelope of the first original audio track, on the video-relative clock.
// Keep at most 200,000 buckets per channel, rather than a whole PCM recording.
internal sealed class WaveformEnvelope
{
    internal const int MaxBins=200000;
    internal double Duration {get;}
    internal int Rate {get;}
    internal int Channels {get;}
    internal long FramesPerBin {get;}
    internal long Frames {get;private set;}
    internal int Bins=>Frames==0?0:(int)((Frames-1)/FramesPerBin+1);
    private readonly long expected;
    private readonly float[] min,max;

    internal WaveformEnvelope(double duration,int rate,int channels)
    {
        if(!double.IsFinite(duration)||duration<=0||duration>7*86400||rate<=0||rate>768000||channels is <1 or >2)
            throw new InvalidDataException("Waveform requires a valid mono or stereo audio track and duration.");
        Duration=duration;Rate=rate;Channels=channels;
        expected=(long)Math.Ceiling(duration*rate);
        FramesPerBin=Math.Max((rate+99)/100,(expected+MaxBins-1)/MaxBins);
        int size=(int)((expected+FramesPerBin-1)/FramesPerBin)*channels;
        min=new float[size];max=new float[size];
    }
    internal void Consume(ReadOnlySpan<byte> samples)
    {
        int stride=4*Channels;
        if(samples.Length%stride!=0)throw new InvalidDataException("Incomplete waveform PCM frame.");
        for(int i=0;i<samples.Length && Frames<expected;i+=stride,Frames++)
        {
            int index=(int)(Frames/FramesPerBin)*Channels;
            bool first=Frames%FramesPerBin==0;
            for(int c=0;c<Channels;c++)
            {
                float value=BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(samples[(i+4*c)..]));
                if(!float.IsFinite(value))throw new InvalidDataException("Non-finite audio sample.");
                int at=index+c;
                if(first){min[at]=max[at]=value;}
                else {min[at]=Math.Min(min[at],value);max[at]=Math.Max(max[at],value);}
            }
        }
    }
    internal (float Min,float Max) Peak(int channel,int first,int last)
    {
        if(channel<0||channel>=Channels||Bins==0)return (0,0);
        first=Math.Clamp(first,0,Bins-1);last=Math.Clamp(last,first+1,Bins);
        float low=min[first*Channels+channel],high=max[first*Channels+channel];
        for(int i=first+1;i<last;i++){int at=i*Channels+channel;low=Math.Min(low,min[at]);high=Math.Max(high,max[at]);}
        return(low,high);
    }
    internal static string[] Args(string path,TrackInfo track,double duration)
    {
        string Sec(double t)=>t.ToString("0.######",CultureInfo.InvariantCulture);
        return ["-nostdin","-hide_banner","-v","error","-xerror","-copyts","-itsoffset",Sec(-track.VideoStart),"-i",path,
            "-map","0:a:0","-vn","-af","aresample=async=1:first_pts=0:min_hard_comp=0.01,apad,atrim=duration="+Sec(duration),
            "-t",Sec(duration),"-c:a","pcm_f32le","-f","f32le","pipe:1"];
    }
    internal static async Task<WaveformEnvelope> Read(string ffmpeg,Clip clip,TrackInfo track,double duration,
        Action<string> log,IProgress<int> progress,CancellationToken token)
    {
        Edits.CheckSource(clip);
        var result=new WaveformEnvelope(duration,track.Rate,track.Channels);
        var start=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in Args(clip.FullPath,track,duration))start.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        log("Waveform · "+clip.FullPath);
        using var process=Process.Start(start)??throw new IOException("Could not start FFmpeg.");
        void Kill(){try{if(!process.HasExited)process.Kill(true);}catch(Exception ex){log(ex.Message);}}
        using var registration=token.Register(Kill);
        var errors=process.StandardError.ReadToEndAsync();
        try
        {
            var stream=process.StandardOutput.BaseStream;
            var buffer=new byte[65536];
            int previous=-1;
            while(true)
            {
                int n=await stream.ReadAtLeastAsync(buffer,buffer.Length,false,token);
                if(n==0)break;
                result.Consume(buffer.AsSpan(0,n));
                int p=Math.Min(99,(int)(100d*result.Frames/result.expected));
                if(p!=previous)progress.Report(previous=p);
            }
            await process.WaitForExitAsync(token);
            string error=await errors;
            token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0||!string.IsNullOrWhiteSpace(error))
            {log(error);throw new IOException("Waveform audio decode failed. See Open logs.");}
            if(result.Frames==0||result.expected-result.Frames>Math.Max(1,result.Rate/100))
                throw new InvalidDataException("Waveform audio is incomplete.");
            Edits.CheckSource(clip);
            log($"Waveform complete · {result.Frames:N0} samples/channel · {result.Bins:N0} envelope buckets");
            return result;
        }
        finally
        {
            Kill();await process.WaitForExitAsync();
            try{await errors;}catch(Exception ex){log(ex.Message);}
        }
    }

    internal static string CacheRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VHS Capture Studio","WaveformCache");

    // First audio stream only. Store a digest of the identity rather than private paths.
    internal static string Identity(string path,TrackInfo track,double duration)
    {
        var file=new FileInfo(path);
        return Identity(file.FullName,file.Length,file.LastWriteTimeUtc.Ticks,track,duration);
    }
    internal static string Identity(string fullPath,long bytes,long modifiedUtcTicks,TrackInfo track,double duration)
    {
        string data=FormattableString.Invariant($"VCSW1|{Path.GetFullPath(fullPath)}|{bytes}|{modifiedUtcTicks}|a:0|{track.Codec}|{track.Rate}|{track.Channels}|{track.Start:R}|{track.Duration:R}|{track.VideoStart:R}|{duration:R}|{MaxBins}");
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(data)));
    }
    internal static string CachePath(string key)=>Path.Combine(CacheRoot,key+".vcswave");

    internal void SaveCache(string path,string key,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using var body=new MemoryStream();
            using(var w=new BinaryWriter(body,System.Text.Encoding.UTF8,true))
            {
                w.Write(0x31574356);w.Write(Convert.FromHexString(key));
                w.Write(Duration);w.Write(Rate);w.Write(Channels);w.Write(FramesPerBin);w.Write(Frames);
                w.Write(MemoryMarshal.AsBytes(min.AsSpan()));w.Write(MemoryMarshal.AsBytes(max.AsSpan()));
            }
            var bytes=body.GetBuffer().AsSpan(0,(int)body.Length);
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                file.Write(SHA256.HashData(bytes));
                using var zip=new BrotliStream(file,CompressionLevel.Fastest);
                zip.Write(bytes);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,path,true);
        }
        finally {try{File.Delete(temp);}catch(IOException){}}
    }

    internal static WaveformEnvelope LoadCache(string path,string key,TrackInfo track,double duration)
    {
        var result=new WaveformEnvelope(duration,track.Rate,track.Channels);
        using var file=File.OpenRead(path);
        if(file.Length>4000000)throw new InvalidDataException("Oversized waveform cache.");
        byte[] digest=new byte[32];file.ReadExactly(digest);
        // Bound decompression by the expected envelope, never by an untrusted header.
        byte[] bytes=new byte[68+8*result.min.Length];
        using var zip=new BrotliStream(file,CompressionMode.Decompress);
        zip.ReadExactly(bytes);
        if(zip.ReadByte()!=-1||!SHA256.HashData(bytes).AsSpan().SequenceEqual(digest))
            throw new InvalidDataException("Waveform checksum mismatch.");
        using var r=new BinaryReader(new MemoryStream(bytes));
        if(r.ReadInt32()!=0x31574356||Convert.ToHexString(r.ReadBytes(32))!=key||
           r.ReadDouble()!=duration||r.ReadInt32()!=track.Rate||r.ReadInt32()!=track.Channels||
           r.ReadInt64()!=result.FramesPerBin)throw new InvalidDataException("Waveform metadata changed.");
        result.Frames=r.ReadInt64();
        if(result.Frames<=0||result.Frames>result.expected||result.expected-result.Frames>Math.Max(1,track.Rate/100))
            throw new InvalidDataException("Incomplete waveform.");
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(result.min.AsSpan()));
        r.BaseStream.ReadExactly(MemoryMarshal.AsBytes(result.max.AsSpan()));
        return result;
    }
}
