using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record SpectrumPeak(double Hz,double Db);

// Hann-windowed, overlapping FFTs. Average linear power before conversion to
// dBFS (a full-scale bin-centred sine is 0 dBFS). Never mix source channels.
internal sealed class AudioSpectrum
{
    internal const int MaxRate=192000, MaxSeconds=10, MaxFft=65536;
    internal int Rate {get;}
    internal int Channels=>Levels.Length;
    internal int Size {get;}
    internal int Frames {get;}
    internal int Windows {get;}
    internal double BinHz=>Rate/(double)Size;
    internal double[][] Levels {get;}
    internal int StrongestChannel=>Enumerable.Range(0,Channels).OrderByDescending(c=>Levels[c].Skip(1).Max()).First();

    private AudioSpectrum(int rate,int size,int frames,int windows,double[][] levels)
    {Rate=rate;Size=size;Frames=frames;Windows=windows;Levels=levels;}

    internal static AudioSpectrum Analyze(ReadOnlySpan<byte> pcm,int rate,int channels,CancellationToken token)
    {
        if(rate is <1000 or >MaxRate||channels is <1 or >2||pcm.Length%(4*channels)!=0)
            throw new InvalidDataException("Spectrum requires complete mono/stereo PCM samples.");
        int frames=pcm.Length/(4*channels);
        if(frames<Math.Max(2048,rate/10)||frames>(long)rate*MaxSeconds+rate/10)
            throw new InvalidDataException("Not enough audio in the interval, or interval exceeds the spectrum limit.");
        int n=MaxFft;
        while(n>frames)n/=2;
        int step=n/2;
        int windows=1+(frames-n+step-1)/step;
        var window=new double[n];
        double sum=0;
        for(int i=0;i<n;i++)sum+=window[i]=.5-.5*Math.Cos(2*Math.PI*i/(n-1));
        var re=new double[n];var im=new double[n];var levels=new double[channels][];
        for(int c=0;c<channels;c++)
        {
            var power=new double[n/2+1];
            for(int w=0;w<windows;w++)
            {
                token.ThrowIfCancellationRequested();
                int first=Math.Min(w*step,frames-n);
                double mean=0;
                for(int i=0;i<n;i++)
                {
                    float v=BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(pcm[(((first+i)*channels+c)*4)..]));
                    if(!float.IsFinite(v))throw new InvalidDataException("Non-finite audio sample.");
                    re[i]=v;mean+=v;
                }
                mean/=n;
                for(int i=0;i<n;i++){re[i]=(re[i]-mean)*window[i];im[i]=0;}
                Fft(re,im);
                for(int i=0;i<power.Length;i++)
                {
                    double factor=(i==0||i==n/2?1:2)/sum;
                    power[i]+=(re[i]*re[i]+im[i]*im[i])*factor*factor;
                }
            }
            for(int i=0;i<power.Length;i++)power[i]=10*Math.Log10(Math.Max(1e-16,power[i]/windows));
            levels[c]=power;
        }
        return new(rate,n,frames,windows,levels);
    }

    private static void Fft(double[] re,double[] im)
    {
        int n=re.Length;
        for(int i=1,j=0;i<n;i++)
        {
            int bit=n>>1;
            while((j&bit)!=0){j^=bit;bit>>=1;}
            j^=bit;
            if(i<j){(re[i],re[j])=(re[j],re[i]);(im[i],im[j])=(im[j],im[i]);}
        }
        for(int len=2;len<=n;len*=2)
        {
            int half=len/2;
            double theta=-2*Math.PI/len,cs=Math.Cos(theta),sn=Math.Sin(theta);
            for(int a=0;a<n;a+=len)
            {
                double wr=1,wi=0;
                for(int j=0;j<half;j++)
                {
                    int u=a+j,v=u+half;
                    double tr=wr*re[v]-wi*im[v],ti=wr*im[v]+wi*re[v];
                    re[v]=re[u]-tr;im[v]=im[u]-ti;re[u]+=tr;im[u]+=ti;
                    (wr,wi)=(wr*cs-wi*sn,wr*sn+wi*cs);
                }
            }
        }
    }

    internal SpectrumPeak[] Peaks(int channel,double high,int count=6)
    {
        var values=Levels[channel];var peaks=new List<SpectrumPeak>();
        int first=Math.Max(1,(int)Math.Ceiling(20/BinHz));
        int last=Math.Min(values.Length-2,(int)Math.Floor(high/BinHz));
        for(int i=first;i<=last;i++)
        {
            double a=values[i-1],b=values[i],c=values[i+1];
            if(b< -100||b<a||b<=c)continue;
            double denominator=a-2*b+c;
            double offset=denominator<0?Math.Clamp(.5*(a-c)/denominator,-.5,.5):0;
            double hz=(i+offset)*BinHz;
            if(hz>=20&&hz<=high)peaks.Add(new(hz,b-.25*(a-c)*offset));
        }
        var selected=new List<SpectrumPeak>();
        foreach(var peak in peaks.OrderByDescending(p=>p.Db))
        {
            if(selected.All(p=>Math.Abs(p.Hz-peak.Hz)>=Math.Max(5,3*BinHz)))selected.Add(peak);
            if(selected.Count==count)break;
        }
        return selected.ToArray();
    }

    internal bool Comparable(AudioSpectrum other)=>Rate==other.Rate&&Channels==other.Channels&&Frames==other.Frames&&Size==other.Size;
    internal double BinLevel(int channel,double hz)=>Levels[channel][Math.Clamp((int)Math.Round(hz/BinHz),0,Size/2)];

    internal static string[] Args(string path,TrackInfo track,double start,double duration,EqProfile? eq=null,bool fast=true)
    {
        string Sec(double t)=>t.ToString("0.######",CultureInfo.InvariantCulture);
        // Video-relative PTS as in the waveform. Trim only actual source audio:
        // no padding, channel remapping, restoration or resampling.
        string chain=eq?.Filter(track.Rate)??"";
        // Seek by absolute stream time. Preserve packet timestamps for the existing
        // video-relative trim. Allow decoder preroll and avoid discontinuous DVD clocks.
        double seekAt=track.VideoStart+start-3;
        string[] seek=fast && start>3 && seekAt>0 && double.IsFinite(seekAt) &&
            !path.EndsWith(".vob",StringComparison.OrdinalIgnoreCase)
            ? ["-seek_timestamp","1","-ss",Sec(seekAt),"-noaccurate_seek"] : [];
        return ["-nostdin","-hide_banner","-v","error","-xerror","-copyts","-itsoffset",Sec(-track.VideoStart),..seek,"-i",path,
            "-map","0:a:0","-vn","-af","atrim=start="+Sec(start)+":end="+Sec(start+duration)+",asetpts=N/SR/TB"+(chain==""?"":","+chain),
            "-t",Sec(duration),"-c:a","pcm_f32le","-f","f32le","pipe:1"];
    }

    internal static async Task<AudioSpectrum> Read(string ffmpeg,Clip clip,TrackInfo track,double start,double duration,
        Action<string> log,CancellationToken token,EqProfile? eq=null)
    {
        Edits.CheckSource(clip);token.ThrowIfCancellationRequested();
        if(!double.IsFinite(start)||!double.IsFinite(duration)||start<0||duration<=0||duration>MaxSeconds||
            track.Rate is <1000 or >MaxRate||track.Channels is <1 or >2)
            throw new InvalidDataException("Select a valid mono/stereo interval up to 10 seconds.");
        int limit=(int)(Math.Ceiling(duration*track.Rate)+track.Rate/10)*track.Channels*4;
        var args=Args(clip.FullPath,track,start,duration,eq);
        if(args.Contains("-ss"))
        {
            try { return await Decode(args,true); }
            catch(IOException ex) when(!token.IsCancellationRequested)
            { log("Spectrum seek failed, retrying sequentially: "+ex.Message); }
            catch(InvalidDataException ex) when(!token.IsCancellationRequested)
            { log("Spectrum seek incomplete, retrying sequentially: "+ex.Message); }
            args=Args(clip.FullPath,track,start,duration,eq,false);
        }
        return await Decode(args,false);

        async Task<AudioSpectrum> Decode(string[] input,bool seeking)
        {
            token.ThrowIfCancellationRequested();
            var psi=new ProcessStartInfo(ffmpeg){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string arg in input)psi.ArgumentList.Add(arg);
            log($"Spectrum · {(seeking?"seek":"sequential")} · {clip.FullPath} · {start:F3} + {duration:F3} s · {(eq==null?"original":"draft EQ only")}");
            using var process=Process.Start(psi)??throw new IOException("Could not start FFmpeg.");
            void Kill(){try{if(!process.HasExited)process.Kill(true);}catch(Exception ex){log(ex.Message);}}
            using var registration=token.Register(Kill);
            var errors=process.StandardError.ReadToEndAsync();
            try
            {
                using var pcm=new MemoryStream(Math.Min(limit,1024*1024));
                byte[] buffer=new byte[65536];
                int n;
                while((n=await process.StandardOutput.BaseStream.ReadAsync(buffer.AsMemory(),token))>0)
                {
                    if(pcm.Length+n>limit)throw new InvalidDataException("Spectrum audio exceeded the requested interval.");
                    pcm.Write(buffer,0,n);
                }
                await process.WaitForExitAsync(token);
                string error=await errors;
                token.ThrowIfCancellationRequested();
                if(process.ExitCode!=0||!string.IsNullOrWhiteSpace(error)){log(error);throw new IOException("Spectrum decode failed. See Open logs.");}
                if(seeking && pcm.Length < (duration-.005)*track.Rate*track.Channels*4)
                    throw new InvalidDataException("Short audio window after seek.");
                var result=Analyze(pcm.GetBuffer().AsSpan(0,(int)pcm.Length),track.Rate,track.Channels,token);
                Edits.CheckSource(clip);
                log($"Spectrum complete · {result.Frames:N0} samples/channel · {result.Windows} FFT windows");
                return result;
            }
            finally
            {
                Kill();await process.WaitForExitAsync();
                try{await errors;}catch(Exception ex){log(ex.Message);}
            }
        }
    }
}
