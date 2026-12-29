using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Recovery is deliberately limited to recognizable MPEG-2 decoder damage.
// DVD read errors, mux errors, unsupported codecs and unexplained diagnostics
// are never treated as recoverable. Full tool diagnostics remain in the log.
internal static class DvdRecovery
{
    internal static string[] Lines(string text)=>text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
    internal static bool OpeningDiagnostic(string line)=>
        (line.Contains("libdvdread:",StringComparison.OrdinalIgnoreCase)||line.Contains("libdvdnav:",StringComparison.OrdinalIgnoreCase)) &&
        new[]{"Could not open ","Can't open ","CSS authentication not available.","Unable to open device file ","findDirFile: Could not open dir "}
            .Any(s=>line.Contains(s,StringComparison.OrdinalIgnoreCase));
    private static bool Damaged(string line)=>line.Contains("mpeg2video",StringComparison.OrdinalIgnoreCase)&&
        new[]{"ac-tex damaged","dc-tex damaged","corrupt decoded frame","invalid mb type","invalid macroblock","slice mismatch","slice below image","invalid cbp","end mismatch"}
            .Any(s=>line.Contains(s,StringComparison.OrdinalIgnoreCase));
    private static bool Related(string line)=>line.Contains("mpeg2video",StringComparison.OrdinalIgnoreCase)&&
        (Damaged(line)||new[]{"Warning MVs not available","Error processing packet in decoder: Invalid data found when processing input",
            "Task finished with error: Invalid data found when processing input","Terminating thread with error: Invalid data found when processing input",
            "Task finished with error code: -1094995529 (Invalid data found when processing input)",
            "Terminating thread with return code -1094995529 (Invalid data found when processing input)"}
            .Any(s=>line.Contains(s,StringComparison.OrdinalIgnoreCase)));
    internal static bool KnownDamage(string text)
    {
        var lines=Lines(text).Where(s=>!OpeningDiagnostic(s)).ToArray();
        return lines.Any(Damaged)&&lines.All(Related);
    }
    internal static void CheckDiagnostics(string text,bool allowDamage,bool dvd)
    {
        var lines=Lines(text).Where(s=>!dvd||!OpeningDiagnostic(s)).ToArray();
        if(lines.Length==0)return;
        if(allowDamage&&KnownDamage(string.Join("\n",lines)))return;
        throw new InvalidDataException(RangeExport.MediaFailureMessage(string.Join("\n",lines),0));
    }
    // streamhash v1 (older FFmpeg) lists stream/type/SHA256. Version 2
    // (FFmpeg 9.1) lists index, payload byte count, digest, optional packet
    // side-data checksums, and codec extradata in the header. Compare encoded
    // payload and v2 codec initialization bytes; mux-specific side data and
    // time bases are not payload and may change in a container conversion.
    private const string EmptyHash="e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string Hex=@"[0-9a-fA-F]{64}";
    private static bool ValidDigest(string value)=>Regex.IsMatch(value,"^"+Hex+"$")&&!value.Equals(EmptyHash,StringComparison.OrdinalIgnoreCase);
    private static string Invariant(long n)=>n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static bool PositiveCount(string value,out long count)=>long.TryParse(value,System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture,out count)&&count>0;
    internal static string[] ParseHashes(IEnumerable<string> lines,int audioTracks)
    {
        var all=lines.Where(s=>!string.IsNullOrWhiteSpace(s)).Select(s=>s.Trim()).ToArray();
        var headers=all.Where(s=>s.StartsWith("#",StringComparison.Ordinal)).ToArray();
        var hashLines=all.Where(s=>!s.StartsWith("#",StringComparison.Ordinal)).ToArray();
        if(hashLines.Length!=audioTracks+1)
            throw new InvalidDataException($"Compressed stream hash count does not match expected tracks: expected {audioTracks+1}, received {hashLines.Length}.");
        if(headers.Length==0)
        {
            var hashes=new List<string>();
            for(int i=0;i<hashLines.Length;i++)
            {
                var match=Regex.Match(hashLines[i],@"^(\d+),([va]),SHA256=("+Hex+")$");
                if(!match.Success||match.Groups[1].Value!=Invariant(i)||match.Groups[2].Value!=(i==0?"v":"a")||!ValidDigest(match.Groups[3].Value))
                    throw new InvalidDataException("Missing or invalid compressed stream hash.");
                hashes.Add(match.Groups[3].Value.ToLowerInvariant());
            }
            return hashes.ToArray();
        }
        if(headers.Count(s=>s=="#format: stream checksums")!=1||headers.Count(s=>s.StartsWith("#version:",StringComparison.Ordinal))!=1||
            !headers.Contains("#version: 2")||headers.Count(s=>s.StartsWith("#hash:",StringComparison.Ordinal))!=1||
            !headers.Contains("#hash: SHA256"))
            throw new InvalidDataException("Unsupported compressed stream checksum format.");
        var types=new Dictionary<int,string>();var extras=new Dictionary<int,string>();
        foreach(string header in headers)
        {
            if(header.StartsWith("#media_type",StringComparison.Ordinal))
            {
                var m=Regex.Match(header,@"^#media_type\s+(\d+):\s*(video|audio)$");
                if(!m.Success||!int.TryParse(m.Groups[1].Value,out int index)||index<0||index>=hashLines.Length||
                    !types.TryAdd(index,m.Groups[2].Value))
                    throw new InvalidDataException("Invalid or duplicate stream type in checksum header.");
            }
            else if(header.StartsWith("#extradata",StringComparison.Ordinal))
            {
                var m=Regex.Match(header,@"^#extradata\s+(\d+)\s*,\s*(\d+)\s*,\s*("+Hex+")$");
                if(!m.Success||!int.TryParse(m.Groups[1].Value,out int index)||index<0||index>=hashLines.Length||
                    !PositiveCount(m.Groups[2].Value,out long bytes)||!ValidDigest(m.Groups[3].Value)||
                    !extras.TryAdd(index,Invariant(bytes)+":"+m.Groups[3].Value.ToLowerInvariant()))
                    throw new InvalidDataException("Invalid or duplicate codec extradata checksum.");
            }
        }
        var result=new string[hashLines.Length];
        for(int i=0;i<hashLines.Length;i++)
        {
            if(!types.TryGetValue(i,out var type)||type!=(i==0?"video":"audio"))
                throw new InvalidDataException("Compressed stream type does not match expected tracks.");
            var fields=hashLines[i].Split(',').Select(s=>s.Trim()).ToArray();
            if(fields.Length<3||fields[0]!=Invariant(i)||!PositiveCount(fields[1],out long bytes)||!ValidDigest(fields[2]))
                throw new InvalidDataException("Missing or invalid compressed stream checksum.");
            // Validate the optional side-data checksum syntax/count, but do not
            // compare it across the DVD and MKV container.
            if(fields.Length>3)
            {
                if(!fields[3].StartsWith("S=",StringComparison.Ordinal)||!int.TryParse(fields[3][2..],out int side)||
                    side<1||side!=(fields.Length-4)/2||(fields.Length-4)%2!=0)
                    throw new InvalidDataException("Invalid stream checksum side-data count.");
                for(int j=4;j<fields.Length;j+=2)
                    if(!PositiveCount(fields[j],out _)||!ValidDigest(fields[j+1]))
                        throw new InvalidDataException("Invalid stream checksum side-data entry.");
            }
            result[i]=Invariant(bytes)+":"+fields[2].ToLowerInvariant()+";extradata="+(extras.TryGetValue(i,out var extra)?extra:"none");
        }
        return result;
    }
    internal static void CompareHashes(string[] source,string[] output)
    {
        if(source.Length==0||!source.SequenceEqual(output))
            throw new InvalidDataException("Recovery refused: compressed video/audio SHA-256, byte count or codec initialization checksums differ. No MKV published.");
    }
}

internal sealed partial class RangeExport
{
    internal static string[] DvdHashArgs(string[] input)=>
        ["-nostdin","-hide_banner","-v","error","-xerror",..input,
            "-map","0:V:0","-map","0:a?","-map_chapters","-1","-map_metadata","-1","-c","copy","-f","streamhash","-hash","sha256","-"];
    internal static string[] RecoveryDecodeArgs(string[] input)=>
        ["-nostdin","-hide_banner","-v","repeat+error","-progress","pipe:1",..input,
            "-map","0:V:0","-map","0:a?","-fps_mode","passthrough","-f","null","-"];
    private async Task<string[]> HashDvdStreams(string[] input,int audioTracks,bool dvd,CancellationToken token,string? label=null)
    {
        var lines=new List<string>();string errors="";
        await Execute(ffmpeg,DvdHashArgs(input),lines.Add,token,diagnostic:s=>errors=s);
        log((label??(dvd?"Original DVD":"Output MKV"))+" stream checksum report:\n"+string.Join("\n",lines));
        DvdRecovery.CheckDiagnostics(errors,false,dvd);
        return DvdRecovery.ParseHashes(lines,audioTracks);
    }
    private async Task<ExportClock> RecoveryDecode(string[] input,string stage,double duration,bool dvd,
        Action<ExportProgress> report,CancellationToken token)
    {
        var clock=new ExportClock(stage,duration,report);string errors="";
        report(new(stage,0));
        await Execute(ffmpeg,RecoveryDecodeArgs(input),clock.Add,token,diagnostic:s=>errors=s);
        DvdRecovery.CheckDiagnostics(errors,true,dvd);
        clock.Complete();
        return clock;
    }
    private async Task<int> VerifyRecoveredDvd(DvdSource source,DvdTitle title,string part,DvdTitle output,
        Action<ExportProgress> report,CancellationToken token)
    {
        // Re-read the original logical title independently of the earlier remux.
        // Do not relax the stream-copy command, chapter checks or source checks.
        var original=DvdInput(source.PathName,title.Number,false);
        string[] mkv=["-fflags","+genpts","-i",part];
        report(new("Recovery · hashing original compressed streams…"));
        var a=await HashDvdStreams(original,output.Streams.Audio.Length,true,token);
        report(new("Recovery · hashing MKV compressed streams…"));
        var b=await HashDvdStreams(mkv,output.Streams.Audio.Length,false,token);
        DvdRecovery.CompareHashes(a,b);
        log($"DVD title {title.Number}: compressed stream SHA-256 matches: "+string.Join(", ",a));
        var before=await RecoveryDecode(original,"Recovery · decoding original with source errors",output.Duration,true,report,token);
        var after=await RecoveryDecode(mkv,"Recovery · decoding MKV with source errors",output.Duration,false,report,token);
        CheckVobFrames(before.Frames,after.Frames);
        CheckDvdDuration(before.MediaEnd,output.Duration);
        CheckDvdDuration(after.MediaEnd,output.Duration);
        return after.Frames;
    }
}
