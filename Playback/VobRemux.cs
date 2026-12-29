using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record VobStreams(string Video, string[] Audio, double Duration, int Width=0, int Height=0)
{
    internal static VobStreams Parse(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var streams=root.GetProperty("streams").EnumerateArray().ToArray();
        string Field(JsonElement s,string key)=>s.TryGetProperty(key,out var v)?v.ToString():"";
        var video=streams.FirstOrDefault(s=>Field(s,"codec_type")=="video" &&
            !(s.TryGetProperty("disposition",out var d)&&Field(d,"attached_pic")=="1"));
        if(video.ValueKind==JsonValueKind.Undefined || Field(video,"codec_name")=="")
            throw new InvalidDataException("No usable video stream in this file.");
        var audio=streams.Where(s=>Field(s,"codec_type")=="audio").Select(s=>Field(s,"codec_name")).ToArray();
        double duration=0;
        if(root.TryGetProperty("format",out var format) &&
           double.TryParse(Field(format,"duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out var n) &&
           double.IsFinite(n)&&n>0)duration=n;
        int.TryParse(Field(video,"width"),out int width);
        int.TryParse(Field(video,"height"),out int height);
        return new(Field(video,"codec_name"),audio,duration,width,height);
    }

    internal void CheckCopy(VobStreams output)
    {
        if(Video!=output.Video || !Audio.SequenceEqual(output.Audio))
            throw new InvalidDataException("The remux did not preserve the expected video and audio codecs/tracks.");
        if(Width>0&&Height>0&&(Width!=output.Width||Height!=output.Height))
            throw new InvalidDataException("The remux did not preserve the video dimensions.");
        if(output.Duration<=0)throw new InvalidDataException("The remux has no valid duration.");
    }
}

internal sealed record VobRemuxResult(string Path,string Message,bool Recovered);

// Accept only identifiable MPEG-2/AC-3 decode damage, not generic I/O,
// demux, mux or device errors. Split verification may compare exact duplicate
// AC3 timestamps from the discarded null muxer. Strict stream copy stays mandatory.
internal static class VobRecovery
{
    private static readonly string[] VideoDamage=["ac-tex damaged","dc-tex damaged","corrupt decoded frame",
        "invalid mb type","invalid macroblock","slice mismatch","slice below image","invalid cbp","end mismatch"];
    private static readonly string[] AudioDamage=["incomplete frame","corrupt decoded frame"];
    private static readonly string[] Related=["Warning MVs not available",
        "Error processing packet in decoder: Invalid data found when processing input",
        "Error submitting packet to decoder: Invalid data found when processing input",
        "Task finished with error: Invalid data found when processing input",
        "Terminating thread with error: Invalid data found when processing input",
        "Task finished with error code: -1094995529 (Invalid data found when processing input)",
        "Terminating thread with return code -1094995529 (Invalid data found when processing input)"];
    private static (string Codec,string Message) Decoder(string line)
    {
        var m=Regex.Match(line,@"^(?:\[(?:vist|aist)#[^\]]+\]\s*)?\[(?:dec:)?(mpeg2video|ac3) @ [^\]]+\]\s*(.*)$",RegexOptions.IgnoreCase);
        return m.Success?(m.Groups[1].Value.ToLowerInvariant(),m.Groups[2].Value):("","");
    }
    private static string? Damage(string line)
    {
        var (codec,message)=Decoder(line);
        var known=codec=="mpeg2video"?VideoDamage:codec=="ac3"?AudioDamage:Array.Empty<string>();
        var kind=known.FirstOrDefault(s=>message.Contains(s,StringComparison.OrdinalIgnoreCase));
        return kind==null?null:codec+":"+kind;
    }
    private static bool IsRelated(string line)
    {
        var (codec,message)=Decoder(line);
        // Modern FFmpeg also reports some decoder thread errors against the
        // input-stream prefix alone; require the codec and exact known message.
        if(codec=="")
        {
            var m=Regex.Match(line,@"^\[(?:vist|aist)#[^\]]+/(mpeg2video|ac3) @ [^\]]+\]\s*(.*)$",RegexOptions.IgnoreCase);
            if(m.Success){codec=m.Groups[1].Value.ToLowerInvariant();message=m.Groups[2].Value;}
        }
        return (codec=="mpeg2video"||codec=="ac3")&&Related.Any(s=>message.Equals(s,StringComparison.OrdinalIgnoreCase));
    }
    internal static bool KnownDamage(string text)
    {
        var lines=DvdRecovery.Lines(text);
        return lines.Any(s=>Damage(s)!=null)&&lines.All(s=>Damage(s)!=null||IsRelated(s));
    }
    // Only the exact decoder diagnostic from stream discovery, not a generic
    // invalid-dimensions or mux error. FFmpeg may discover valid dimensions
    // later when a physical VOB starts in the middle of a GOP.
    internal static bool StartupHeader(string line)=>Regex.IsMatch(line,
        @"^\[mpeg2video @ [^\]]+\] Invalid frame dimensions 0x0\.$",RegexOptions.IgnoreCase);
    internal static bool StartupOnly(string text)
    {
        var lines=DvdRecovery.Lines(text);
        return lines.Length>0&&lines.All(StartupHeader);
    }
    internal static void CheckStartupDiagnostics(string text)
    {
        if(DvdRecovery.Lines(text).Length>0&&!StartupOnly(text))
            throw new InvalidDataException("VOB recovery refused: "+RangeExport.MediaFailureMessage(text,0));
    }
    // This is the decoder's discarded null output, not the archival muxer.
    // Accept only equal DTS (never decreasing) on a mapped AC3 audio track;
    // independently compare every occurrence in both decodes before publication.
    internal static bool TryDuplicateAudioDts(string line,string[] audio,out (int Stream,long Dts) duplicate)
    {
        duplicate=default;
        var m=Regex.Match(line,@"^\[null @ [^\]]+\] Application provided invalid, non monotonically increasing dts to muxer in stream (\d+): (-?\d+) >= (-?\d+)$");
        if(!m.Success||!int.TryParse(m.Groups[1].Value,out int stream)||stream<1||stream>audio.Length||
            audio[stream-1]!="ac3"||!long.TryParse(m.Groups[2].Value,out long left)||
            !long.TryParse(m.Groups[3].Value,out long right)||left!=right)return false;
        duplicate=(stream,left);return true;
    }
    internal static void CheckDuplicateAudioDts(IEnumerable<(int Stream,long Dts)> before,IEnumerable<(int Stream,long Dts)> after)
    {
        if(!before.OrderBy(d=>d.Stream).ThenBy(d=>d.Dts).SequenceEqual(after.OrderBy(d=>d.Stream).ThenBy(d=>d.Dts)))
            throw new InvalidDataException("VOB recovery refused: duplicate AC3 decode timestamps differ between source and MKV.");
    }
    internal static string[] CheckDiagnostics(string text,bool allowStartup=false,
        string[]? duplicateAudio=null,List<(int Stream,long Dts)>? duplicates=null)
    {
        var lines=new List<string>();
        foreach(var line in DvdRecovery.Lines(text))
        {
            if(allowStartup&&StartupHeader(line))continue;
            if(duplicateAudio!=null&&duplicates!=null&&TryDuplicateAudioDts(line,duplicateAudio,out var duplicate))
            {duplicates.Add(duplicate);continue;}
            lines.Add(line);
        }
        if(lines.Count==0)return [];
        if(!KnownDamage(string.Join("\n",lines)))
        {
            var unknown=lines.Where(s=>Damage(s)==null&&!IsRelated(s)).ToArray();
            throw new InvalidDataException("VOB recovery refused: "+RangeExport.MediaFailureMessage(
                string.Join("\n",unknown.Length>0?unknown:lines.ToArray()),0));
        }
        return lines.Select(Damage).OfType<string>().Distinct().ToArray();
    }
    internal static string Destination(string dest)
    {
        string stem=Path.GetFileNameWithoutExtension(dest);
        return stem.EndsWith("-source-errors",StringComparison.OrdinalIgnoreCase)?dest:
            Path.Combine(Path.GetDirectoryName(dest)??"",stem+"-source-errors.mkv");
    }
}

internal sealed partial class RangeExport
{
    internal static bool IsVob(string path)=>Path.GetExtension(path).Equals(".vob",StringComparison.OrdinalIgnoreCase);

    private static string[] HeaderProbeArgs=>["-probesize","64000000","-analyzeduration","30000000"];
    private static string[] VobInput(string path,bool expanded=false)=>
        ["-fflags","+genpts",..(expanded?HeaderProbeArgs:Array.Empty<string>()),"-i",path];

    internal static string[] VobCopyArgs(string source,string dest,bool splitHeader=false)=>
        ["-nostdin","-hide_banner","-v",splitHeader?"repeat+error":"error","-xerror","-n","-progress","pipe:1",
         ..VobInput(source,splitHeader),"-map","0:V:0","-map","0:a?","-c","copy","-f","matroska",dest];

    internal static string[] VobVerifyArgs(string path)=>
        ["-nostdin","-hide_banner","-v","error","-xerror","-progress","pipe:1","-fflags","+genpts","-i",path,
         "-map","0:V:0","-map","0:a?","-fps_mode","passthrough","-f","null","-"];

    // FFmpeg's stream-copy progress counts packets, not necessarily decoded
    // pictures. MPEG-2 sequence headers/end markers or field pictures can
    // produce different counts. Compare decoded frames against decoded frames.
    internal static void CheckVobFrames(int sourceFrames,int outputFrames)
    {
        if(sourceFrames<=0 || outputFrames!=sourceFrames)
            throw new InvalidDataException($"Verification decoded {outputFrames} MKV frames; the source decoded {sourceFrames} frames.");
    }

    private async Task<int> DecodeVob(string path,string stage,double duration,
        Action<ExportProgress> report,CancellationToken token,Action<string>? diagnostic=null)
    {
        var clock=new ExportClock(stage,duration,report);
        report(new(stage,0));
        await Execute(ffmpeg,VobVerifyArgs(path),clock.Add,token,true,diagnostic);
        clock.Complete();
        log($"{stage}: {clock.Frames} decoded video frames.");
        return clock.Frames;
    }

    private async Task<VobStreams> ReadVobStreams(string path,CancellationToken token,bool allowHeader=false,Action<bool>? header=null)
    {
        var result=new System.Text.StringBuilder();
        string errors="";
        await Execute(probe,["-v",allowHeader?"repeat+error":"error",..(allowHeader?HeaderProbeArgs:Array.Empty<string>()),"-show_entries",
            "stream=codec_type,codec_name,width,height:stream_disposition=attached_pic:format=duration","-of","json",path],
            line=>result.AppendLine(line),token,strict:!allowHeader,diagnostic:s=>errors=s,allowProbeDiagnostics:allowHeader);
        var streams=VobStreams.Parse(result.ToString());
        if(allowHeader)
        {
            VobRecovery.CheckStartupDiagnostics(errors);
            bool split=VobRecovery.StartupOnly(errors);
            if(split&&(streams.Video!="mpeg2video"||streams.Width<=0||streams.Height<=0))
                throw new InvalidDataException("VOB recovery refused: no valid MPEG-2 sequence dimensions found. Import the full DVD title.");
            header?.Invoke(split);
        }
        return streams;
    }

    private async Task<string[]> HashSplitVob(string path,int audioTracks,CancellationToken token)
    {
        var lines=new List<string>();string errors="";
        var args=DvdHashArgs(VobInput(path,true));
        args[3]="repeat+error";
        // Exit status and streamhash validation are still mandatory.
        await Execute(ffmpeg,args,lines.Add,token,diagnostic:s=>errors=s);
        VobRecovery.CheckStartupDiagnostics(errors);
        log("Split VOB compressed checksum report:\n"+string.Join("\n",lines));
        return DvdRecovery.ParseHashes(lines,audioTracks);
    }

    private async Task<(ExportClock Clock,string[] Damage,List<(int Stream,long Dts)> Duplicates)> DecodeRecoveredVob(string path,string stage,double duration,
        Action<ExportProgress> report,CancellationToken token,bool splitHeader=false,string[]? duplicateAudio=null)
    {
        var clock=new ExportClock(stage,duration,report);
        string errors="";
        report(new(stage,0));
        await Execute(ffmpeg,RecoveryDecodeArgs(VobInput(path,splitHeader)),clock.Add,token,diagnostic:s=>errors=s);
        var duplicates=new List<(int Stream,long Dts)>();
        var damage=VobRecovery.CheckDiagnostics(errors,splitHeader,duplicateAudio,duplicates);
        clock.Complete();
        log($"{stage}: {clock.Frames} decoded frames, end {clock.MediaEnd:F3} s, {duplicates.Count} duplicate AC3 timestamp diagnostic(s).");
        return (clock,damage,duplicates);
    }

    private async Task<int> VerifyRecoveredVob(string original,string part,VobStreams output,
        Action<ExportProgress> report,CancellationToken token,bool splitHeader=false)
    {
        report(new("Recovery · hashing original compressed streams…"));
        var before=splitHeader?await HashSplitVob(original,output.Audio.Length,token):
            await HashDvdStreams(VobInput(original),output.Audio.Length,false,token,"Original VOB");
        report(new("Recovery · hashing MKV compressed streams…"));
        var after=await HashDvdStreams(["-fflags","+genpts","-i",part],output.Audio.Length,false,token);
        DvdRecovery.CompareHashes(before,after);
        log("VOB recovery compressed stream SHA-256 matches: "+string.Join(", ",before));
        var duplicateAudio=splitHeader?output.Audio:null;
        var a=await DecodeRecoveredVob(original,"Recovery · decoding original VOB",output.Duration,report,token,splitHeader,duplicateAudio);
        var b=await DecodeRecoveredVob(part,"Recovery · decoding MKV",output.Duration,report,token,false,duplicateAudio);
        VobRecovery.CheckDuplicateAudioDts(a.Duplicates,b.Duplicates);
        if(a.Duplicates.Count>0)
            log("VOB recovery: identical duplicate AC3 null-mux decode timestamps: "+string.Join(", ",a.Duplicates));
        CheckVobFrames(a.Clock.Frames,b.Clock.Frames);
        if(b.Damage.Except(a.Damage).Any())
            throw new InvalidDataException("VOB recovery refused: MKV reported decoder damage not found in the original VOB.");
        foreach(double end in new[]{a.Clock.MediaEnd,b.Clock.MediaEnd})
            if(!double.IsFinite(end)||end<=0||Math.Abs(end-output.Duration)>.5)
                throw new InvalidDataException("VOB recovery refused: decoded duration does not match the MKV (0.5 s tolerance).");
        return b.Clock.Frames;
    }

    // A standalone VOB is not a DVD title: only its first video and all audio
    // streams are copied. No navigation packets, subtitles or title reconstruction.
    internal async Task<VobRemuxResult> RemuxVob(Clip clip,string dest,Action<ExportProgress> report,CancellationToken token,bool allowRecovery=false)
    {
        if(!IsVob(clip.FullPath) || !Path.GetExtension(dest).Equals(".mkv",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a VOB source and an MKV destination.");
        if(MatchesSource(clip.FullPath,dest) || File.Exists(dest))
            throw new IOException("Choose a new MKV file; existing files are never overwritten.");
        string recoveryDest=VobRecovery.Destination(dest);
        if(allowRecovery&&File.Exists(recoveryDest))
            throw new IOException("Choose a new filename; the potential source-errors MKV already exists.");
        Edits.CheckSource(clip);
        string folder=Path.GetDirectoryName(Path.GetFullPath(dest))!;
        CheckSpace(folder);
        var part=Path.Combine(folder,".vcs-"+Guid.NewGuid().ToString("N")+".partial");
        bool splitHeader=false;
        try
        {
            report(new("Reading VOB streams…"));
            var source=await ReadVobStreams(clip.FullPath,token,allowRecovery,value=>splitHeader=value);
            if(splitHeader)log($"VOB recovery: later MPEG-2 sequence established {source.Width}x{source.Height}. All compressed-stream and decode checks are required.");

            report(new("Remuxing · stream copy",0));
            var clock=new ExportClock("Remuxing · stream copy",source.Duration>0?source.Duration:1,
                p=>report(source.Duration>0?p:p with{Fraction=null,Speed=0,Remaining=null}));
            long lastCheck=Environment.TickCount64;
            string copyErrors="";
            await Execute(ffmpeg,VobCopyArgs(clip.FullPath,part,splitHeader),line=>
            {
                clock.Add(line);
                long now=Environment.TickCount64;
                if(now-lastCheck>=1000){CheckSpace(folder);lastCheck=now;}
            },token,strict:!splitHeader,diagnostic:s=>copyErrors=s);
            if(splitHeader)VobRecovery.CheckStartupDiagnostics(copyErrors);
            clock.Complete();
            report(new("Checking output streams…"));
            var output=await ReadVobStreams(part,token);
            source.CheckCopy(output);
            log($"VOB stream copy progress reported {clock.Frames} video units (not used as a decoded-frame count).");
            int outputFrames;
            bool recovered=splitHeader;
            string sourceErrors="";
            int sourceFrames=0;
            try
            {
                if(!splitHeader)sourceFrames=await DecodeVob(clip.FullPath,"Verifying source VOB · CPU",output.Duration,report,token,s=>sourceErrors=s);
            }
            catch(IOException) when(!token.IsCancellationRequested&&source.Video=="mpeg2video"&&VobRecovery.KnownDamage(sourceErrors))
            {
                if(!allowRecovery)
                    throw new InvalidDataException("Source decoder errors detected. No MKV saved. Retry with source-error recovery enabled, or import the full DVD title.\n"+MediaFailureMessage(sourceErrors,0));
                recovered=true;
            }
            if(recovered)
                outputFrames=await VerifyRecoveredVob(clip.FullPath,part,output,report,token,splitHeader);
            else
            {
                outputFrames=await DecodeVob(part,"Verifying output MKV · CPU",output.Duration,report,token);
                CheckVobFrames(sourceFrames,outputFrames);
            }
            Edits.CheckSource(clip);
            token.ThrowIfCancellationRequested();
            string target=recovered?recoveryDest:dest;
            File.Move(part,target,false);
            log((recovered?"VOB archival recovery saved (source errors retained): ":"VOB remux saved and decode verified: ")+target);
            string detail=$"Duration {Transport.Clock(output.Duration)}. {outputFrames:N0} video frames and {output.Audio.Length} audio track(s).";
            if(source.Duration>0&&Math.Abs(source.Duration-output.Duration)>.5)
                detail+=$" VOB estimated duration {Transport.Clock(source.Duration)}; review timing before editing.";
            if(splitHeader)detail+=" The VOB starts before a usable sequence header; leading pictures may be undecodable. Review playback.";
            return new(target,detail,recovered);
        }
        catch(Exception ex) when(!token.IsCancellationRequested&&(ex is IOException or InvalidDataException)&&
            (splitHeader||ex.Message.Contains("Invalid frame dimensions 0x0",StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("VOB starts without usable MPEG-2 dimensions. "+(allowRecovery?
                "Recovery could not verify this file. Import the full DVD title if available.":
                "Try the source-error recovery option or import the full DVD title.")+"\n"+ex.Message,ex);
        }
        finally { await DeletePartialAsync(part,log); }
    }
}
