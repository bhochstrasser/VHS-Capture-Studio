using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal enum AudioAction { Extract, Test, Remux }

internal sealed record AudioPatch(double In,double Out,bool SilenceOutside=false);

internal sealed record TrackInfo(string Codec,int Rate,int Channels,double Start,double Duration,
    string Video,double VideoStart,double VideoLength)
{
    internal int Offset => (int)Math.Round((Start-VideoStart)*1000);
    internal string Description=>$"{Codec} · {Rate:N0} Hz · {Channels} ch\n{Transport.Clock(Duration)}";
    internal static async Task<TrackInfo> Read(string probe,string path,Action<string> log,CancellationToken token)
    {
        string data=await new MediaTools(log).Run(probe,["-v","quiet","-show_entries",
            "stream=codec_type,codec_name,start_time,duration,sample_rate,channels:stream_disposition=attached_pic:stream_tags=DURATION:format=duration,start_time",
            "-of","json","-i",path],token);
        using var doc=JsonDocument.Parse(data);
        if(!doc.RootElement.TryGetProperty("streams",out var streams))throw new InvalidDataException("Cannot read media information.");
        string Get(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(k,out var x)?x.ToString():"";
        double Num(JsonElement e,string k)=>double.TryParse(Get(e,k),NumberStyles.Float,CultureInfo.InvariantCulture,out double n)&&double.IsFinite(n)?n:0;
        doc.RootElement.TryGetProperty("format",out var format);
        var audio=streams.EnumerateArray().FirstOrDefault(x=>Get(x,"codec_type")=="audio");
        var video=streams.EnumerateArray().FirstOrDefault(x=>Get(x,"codec_type")=="video" &&
            (!x.TryGetProperty("disposition",out var flags)||Get(flags,"attached_pic")!="1"));
        double Length(JsonElement stream)
        {
            if(stream.ValueKind!=JsonValueKind.Object)return 0;
            if(Num(stream,"duration")>0)return Num(stream,"duration");
            if(stream.TryGetProperty("tags",out var tags) && TimeSpan.TryParse(Get(tags,"DURATION").Split('.')[0],CultureInfo.InvariantCulture,out var time))
            {
                string[] parts=Get(tags,"DURATION").Split('.');
                double fraction=parts.Length>1 && double.TryParse("0."+parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out var f)?f:0;
                if(time.TotalSeconds+fraction>Num(stream,"start_time"))return time.TotalSeconds+fraction-Num(stream,"start_time");
            }
            return Math.Max(0,Num(format,"duration")+Num(format,"start_time")-Num(stream,"start_time"));
        }
        return new(Get(audio,"codec_name"),(int)Num(audio,"sample_rate"),(int)Num(audio,"channels"),
            Num(audio,"start_time"),Length(audio),Get(video,"codec_name"),Num(video,"start_time"),Length(video));
    }
}

internal sealed partial class RangeExport
{
    internal async Task AudioFile(AudioAction action,Clip source,Clip? replacement,string dest,
        double start,double end,int offset,ReplaceConsent? consent,Action<ExportProgress> report,CancellationToken token,bool rangeOnly=false,AudioPatch? patch=null,AudioCleanup? cleanup=null,double windowStart=0)
    {
        bool wav=action==AudioAction.Extract, test=action==AudioAction.Test;
        if(MatchesSource(source.FullPath,dest) || replacement!=null && MatchesSource(replacement.FullPath,dest))
            throw new IOException("Choose a new file. Source and replacement are protected.");
        if(!dest.EndsWith(wav?".wav":".mkv",StringComparison.OrdinalIgnoreCase))throw new IOException("Unexpected output extension.");
        void CheckInputs()
        {
            token.ThrowIfCancellationRequested();
            Edits.CheckSource(source);
            if(replacement!=null) Edits.CheckSource(replacement);
            if(consent!=null)consent.Check(dest);
            else if(File.Exists(dest))throw new IOException("Destination already exists.");
        }
        CheckInputs();
        var folder=Path.GetDirectoryName(dest)!;
        CheckSpace(folder);
        var original=await TrackInfo.Read(probe,source.FullPath,log,token);
        int originalIndex=KeepOriginalAudio && !wav && !test?await OriginalAudioIndex(source.FullPath,token):-1;
        string? originalCodec=originalIndex>=0?(await AudioStreams(source.FullPath,token))[originalIndex].Codec:null;
        if(original.Video=="")throw new InvalidDataException("No video stream.");
        var track=wav && replacement==null?original:await TrackInfo.Read(probe,replacement?.FullPath??throw new IOException("Choose a WAV first."),log,token);
        if(track.Rate<=0 || track.Channels<=0 || track.Duration<=0)throw new InvalidDataException("No readable audio track.");
        if(!wav && (!track.Codec.StartsWith("pcm_") || track.Video!=""))throw new InvalidDataException("Choose an uncompressed PCM WAV.");
        if(Math.Abs((long)offset)>60000)throw new InvalidDataException("Use an offset within ±60,000 ms.");
        double duration=end-start;
        if(start<0 || duration<=0 || !double.IsFinite(duration))throw new InvalidDataException("Select a valid interval.");
        if(test)duration=Math.Min(30,duration);
        if(patch!=null)
        {
            if(wav || !double.IsFinite(patch.In) || !double.IsFinite(patch.Out) ||
                patch.In<0 || patch.Out<=patch.In || patch.Out>original.VideoLength+.001 ||
                (!test && (start!=0 || Math.Abs(end-original.VideoLength)>.001)))
                throw new InvalidDataException("Select a range within the video.");
            if(original.Rate<=0 || original.Channels<=0)
                throw new InvalidDataException("Range replacement needs an original audio track.");
            if(offset/1000d>=patch.Out-patch.In || track.Duration+offset/1000d<=0)
                throw new InvalidDataException("The replacement does not overlap the selected range.");
        }
        else if(!wav && (offset/1000d>=start+duration || track.Duration+windowStart+offset/1000d<=start))
            throw new InvalidDataException("The replacement does not overlap this interval.");
        string effects=cleanup?.Chain(track.Rate)??"";
        string prefix=effects==""?"":effects+",";
        var part=Path.Combine(folder,".vcs-"+Guid.NewGuid().ToString("N")+".partial");
        var args=new List<string>{"-nostdin","-v","error","-xerror","-n","-nostats","-progress","pipe:1"};
        var outputTrack=patch==null?track:original;
        string pcm=outputTrack.Codec switch {"pcm_s16le" or "pcm_s16be"=>"pcm_s16le","pcm_s32le"=>"pcm_s32le",
            "pcm_f32le"=>"pcm_f32le","pcm_f64le"=>"pcm_f64le",_=>"pcm_s24le"};
        if(wav)
        {
            bool whole=!rangeOnly;
            if(whole)duration=track.Duration;
            else args.AddRange(["-ss",Seconds(start)]);
            args.AddRange(["-i",replacement?.FullPath??source.FullPath,"-map","0:a:0","-map_metadata","-1"]);
            if(!whole)args.AddRange(["-af","aresample=async=1:first_pts=0,apad,atrim=duration="+Seconds(duration)+
                (effects==""?"":","+effects),"-t",Seconds(duration)]);
            else if(effects!="")args.AddRange(["-af",effects]);
            args.AddRange(["-c:a",pcm,"-rf64","auto","-f","wav",part]);
        }
        else
        {
            if(test)args.AddRange(["-ss",Seconds(start)]);
            else args.AddRange(["-copyts","-itsoffset",Seconds(-original.VideoStart)]);
            args.AddRange(["-i",source.FullPath]);
            if(patch!=null)
            {
                // Work in samples relative to the first frame of this output. Never delay the original.
                int rate=original.Rate;
                long Sample(double t)=>(long)Math.Round(t*rate);
                long total=Sample(duration), first=Math.Max(0,Sample(patch.In-start));
                long last=Math.Min(total,Sample(patch.Out-start));
                long origin=Sample(patch.In-start)+Sample(offset/1000d);
                long insert=Math.Max(first,origin);
                if(insert>=last || Sample(track.Duration)+origin<=first)
                    throw new InvalidDataException("Move the playhead into the replacement audio or check the offset.");
                long skip=insert-origin;
                // Seek near the required WAV sample for long sync tests, then trim the residual exactly.
                long seek=Math.Max(0,skip/rate-1);
                if(seek>0)args.AddRange(["-ss",Seconds(seek)]);
                skip-=seek*rate;
                args.AddRange(["-i",replacement!.FullPath]);
                string layout=original.Channels switch {1=>"mono",2=>"stereo",_=>original.Channels+"c"};
                string format=$"aformat=sample_fmts=dbl:sample_rates={rate}:channel_layouts={layout}";
                string fill=$"apad,atrim=end_sample={total},asetpts=N/SR/TB";
                string clean=$"[1:a:0]{prefix}{format},atrim=start_sample={skip}:end_sample={skip+last-insert},"+
                    "asetpts=N/SR/TB";
                // Generate the lead-in incrementally even when In is hours into a recording.
                if(insert>0)clean=$"anullsrc=r={rate}:cl={layout},atrim=end_sample={insert},{format}[lead];"+
                    clean+"[clip];[lead][clip]concat=n=2:v=0:a=1";
                clean+=","+fill;
                string graph=patch.SilenceOutside?clean+"[out]":
                    $"[0:a:0]aresample=async=1:first_pts=0,{format},{fill},"+
                    $"aeval='if(between(n,{first},{last-1}),0,val(ch))':c=same[base];"+
                    clean+"[new];[base][new]amix=inputs=2:duration=first:normalize=0[out]";
                args.AddRange(["-filter_complex",graph,"-map","0:V:0","-map","[out]","-map_chapters",test?"-1":"0","-c:a:0",pcm]);
            }
            else
            {
                double skip=start-windowStart-offset/1000d;
                if(skip>0)args.AddRange(["-ss",Seconds(skip)]);
                args.AddRange(["-i",replacement!.FullPath,"-map","0:V:0","-map","1:a:0","-map_chapters",test?"-1":"0"]);
                // Align the WAV once, then pad or trim only audio. Never shorten the master video.
                string filter=prefix+"asetpts=PTS-STARTPTS,"+(skip<0?$"adelay={(long)Math.Round(-skip*track.Rate)}S:all=1,":"")+
                    "apad,atrim=duration="+Seconds(duration);
                args.AddRange(["-filter:a:0",filter,"-c:a:0",pcm]);
            }
            if(test)args.AddRange(["-t",Seconds(duration),"-c:v","ffv1","-level","3","-fps_mode","passthrough"]);
            else args.AddRange(["-c:v","copy"]);
            if(originalIndex>=0)
            {
                args.AddRange(["-map",$"0:a:{originalIndex}","-c:a:1","copy"]);
                LabelDualAudio(args,false);
            }
            args.AddRange(["-f","matroska",part]);
        }
        try
        {
            var clock=new ExportClock(wav?"Extracting WAV":test?"Making sync test":"Remuxing",duration,report);
            long last=Environment.TickCount64;
            await Execute(ffmpeg,args,line=>{
                clock.Add(line);
                if(Environment.TickCount64-last>1500){CheckSpace(folder);last=Environment.TickCount64;}
            },token,true);
            if(!clock.Ended)throw new IOException("Media job did not complete.");
            report(new("Checking timing"));
            var actual=await TrackInfo.Read(probe,part,log,token);
            if(actual.Rate!=outputTrack.Rate || actual.Channels!=outputTrack.Channels || Math.Abs(actual.Duration-duration)>.25 ||
               !wav && (actual.Video!=(test?"ffv1":original.Video) || Math.Abs(actual.VideoLength-duration)>.3 || Math.Abs(actual.Offset)>100))
                throw new InvalidDataException("Output track or duration verification failed. Check source timestamps.");
            if(originalIndex>=0)await VerifyDualAudio(part,originalCodec,token);
            var verify=new ExportClock("Verifying",duration,report);
            var decode=wav?new List<string>{"-v","error","-nostdin","-xerror","-progress","pipe:1","-i",part,"-map","0:a:0","-f","null","-"}:
                DecodeArgs(part,false,lossless:true);
            await Execute(ffmpeg,decode,verify.Add,token,true);
            if(!verify.Ended || !wav && verify.Frames==0)throw new IOException("Could not verify output.");
            CheckInputs();
            if(consent==null)File.Move(part,dest);
            else File.Replace(part,dest,null);
        }
        finally { if(File.Exists(part))File.Delete(part); }
    }
}
