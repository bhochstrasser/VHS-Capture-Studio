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

internal sealed class DvdSource
{
    private readonly string contentPath;
    private readonly string[] stamp;
    internal string PathName {get;}
    internal bool IsIso {get;}
    internal string Name {get;}
    private DvdSource(string path,string content,bool iso)
    {
        PathName=path;contentPath=content;IsIso=iso;
        string name=iso?Path.GetFileNameWithoutExtension(path):new DirectoryInfo(path).Name;
        Name=string.IsNullOrWhiteSpace(name)?"DVD":name;
        stamp=Snapshot();
    }

    internal static DvdSource Open(string path)
    {
        path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if(File.Exists(path) && Path.GetExtension(path).Equals(".iso",StringComparison.OrdinalIgnoreCase))
            return new(path,path,true);
        if(!Directory.Exists(path))throw new IOException("Choose an existing DVD folder or ISO image.");
        bool HasIfo(string dir)=>Directory.EnumerateFiles(dir).Any(f=>Path.GetFileName(f).Equals("VIDEO_TS.IFO",StringComparison.OrdinalIgnoreCase));
        if(HasIfo(path))
        {
            // A conventional VIDEO_TS child is opened via its parent. Flat backups
            // with VIDEO_TS.IFO beside title VOBs are also accepted.
            var dir=new DirectoryInfo(path);
            return new(dir.Name.Equals("VIDEO_TS",StringComparison.OrdinalIgnoreCase)&&dir.Parent!=null?dir.Parent.FullName:path,path,false);
        }
        var child=Directory.EnumerateDirectories(path).FirstOrDefault(d=>new DirectoryInfo(d).Name.Equals("VIDEO_TS",StringComparison.OrdinalIgnoreCase));
        if(child!=null && HasIfo(child))return new(path,child,false);
        throw new InvalidDataException("No VIDEO_TS.IFO found. Choose the DVD folder or its VIDEO_TS subfolder.");
    }

    private string[] Snapshot()
    {
        var files=IsIso?new[]{contentPath}:Directory.EnumerateFiles(contentPath).Where(f=>
            new[]{".ifo",".bup",".vob"}.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase));
        return files.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).Select(f=>
        {
            var info=new FileInfo(f);
            return FormattableString.Invariant($"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
        }).ToArray();
    }

    internal void Check()
    {
        if(!stamp.SequenceEqual(Snapshot()))throw new IOException("DVD source changed. Scan it again before importing.");
    }

    internal string Destination(string folder,int title,bool recovered=false)
    {
        if(title is <1 or >99)throw new ArgumentOutOfRangeException(nameof(title));
        string name=new string(Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).ToArray()).Trim(' ','.');
        if(string.IsNullOrWhiteSpace(name))name="DVD";
        if(name.Length>100)name=name[..100];
        folder=Path.GetFullPath(folder);
        if(!IsIso)
        {
            string root=Path.TrimEndingDirectorySeparator(PathName);
            if(folder.Equals(root,StringComparison.OrdinalIgnoreCase) ||
                folder.StartsWith(Path.EndsInDirectorySeparator(root)?root:root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an output folder outside the original DVD structure.");
        }
        return Path.Combine(folder,$"{name}-Title{title:00}"+(recovered?"-source-errors":"")+".mkv");
    }
}

internal sealed record DvdTitle(int Number,VobStreams Streams,int Chapters)
{
    internal MediaChapter[] ChapterList {get;init;} = [];
    internal double Duration=>Streams.Duration;
    internal string Display=>$"Title {Number:00}    ·    {(Duration>0?Transport.Clock(Duration):"Duration unknown")}    ·    {Chapters} chapter marker(s)    ·    {Streams.Audio.Length} audio track(s)";
    internal static DvdTitle Parse(int number,string json)
    {
        var streams=VobStreams.Parse(json);
        using var doc=JsonDocument.Parse(json);
        int chapters=doc.RootElement.TryGetProperty("chapters",out var c)&&c.ValueKind==JsonValueKind.Array?c.GetArrayLength():0;
        return new(number,streams,chapters){ChapterList=global::Studio.Chapters.Parse(doc.RootElement)};
    }
}

internal sealed record DvdScanResult(List<DvdTitle> Titles,List<string> Warnings);
internal sealed record DvdImported(string Path,int Frames,int Chapters,double Duration,int AudioTracks,bool Recovered=false);

internal sealed partial class RangeExport
{
    private const string DvdEntries="stream=codec_type,codec_name:stream_disposition=attached_pic:format=duration:"+Chapters.Entries;

    internal static string[] DvdInput(string source,int title,bool preindex)
    {
        if(title is <1 or >99)throw new ArgumentOutOfRangeException(nameof(title));
        return ["-f","dvdvideo","-title",title.ToString(CultureInfo.InvariantCulture),"-angle","1",
            "-preindex",preindex?"1":"0","-i",source];
    }

    internal static string[] DvdProbeArgs(string source,int title,bool preindex=false)=>
        ["-v","error",..DvdInput(source,title,preindex),"-show_entries",DvdEntries,"-show_chapters","-of","json"];

    internal static string[] DvdCopyArgs(string source,int title,string dest)=>
        ["-nostdin","-hide_banner","-v","error","-xerror","-n","-progress","pipe:1",
            ..DvdInput(source,title,true),"-map","0:V:0","-map","0:a?","-map_chapters","0","-c","copy","-f","matroska",dest];

    internal static string[] DvdVerifyArgs(string source,int title)=>
        ["-nostdin","-hide_banner","-v","error","-xerror","-progress","pipe:1",
            ..DvdInput(source,title,false),"-map","0:V:0","-map","0:a?","-fps_mode","passthrough","-f","null","-"];

    internal static bool DvdEndOfTitles(string diagnostic,int n)=>
        Regex.IsMatch(diagnostic,@"\bTitle\s+"+n.ToString(CultureInfo.InvariantCulture)+@"\s+not found\b",RegexOptions.IgnoreCase);

    internal static bool DvdCapability(string text)=>
        text.Contains("Demuxer dvdvideo",StringComparison.OrdinalIgnoreCase) &&
        text.Contains("-title",StringComparison.Ordinal) && text.Contains("-preindex",StringComparison.Ordinal);

    internal async Task CheckDvdTools(CancellationToken token)
    {
        foreach(var exe in new[]{ffmpeg,probe})
        {
            var output=new System.Text.StringBuilder();
            await Execute(exe,["-hide_banner","-h","demuxer=dvdvideo"],s=>output.AppendLine(s),token,
                diagnostic:s=>output.AppendLine(s),allowProbeDiagnostics:true,timeoutMs:15000);
            if(!DvdCapability(output.ToString()))
                throw new IOException(exe+" does not provide dvdvideo with title/preindex support. In Settings, choose Use bundled tools or select an FFmpeg Full build.");
        }
    }

    internal async Task<DvdScanResult> ScanDvd(DvdSource source,Action<int> progress,CancellationToken token)
    {
        await CheckDvdTools(token);
        source.Check();
        var titles=new List<DvdTitle>();var warnings=new List<string>();
        for(int number=1;number<=99;number++)
        {
            token.ThrowIfCancellationRequested();progress(number);
            string errors="";
            var json=new System.Text.StringBuilder();
            try
            {
                await Execute(probe,DvdProbeArgs(source.PathName,number),s=>json.AppendLine(s),token,
                    diagnostic:s=>errors=s,allowProbeDiagnostics:true,timeoutMs:60000);
                if(DvdEndOfTitles(errors,number))break;
                titles.Add(DvdTitle.Parse(number,json.ToString()));
            }
            catch(Exception ex) when(ex is not OperationCanceledException)
            {
                if(DvdEndOfTitles(errors,number))break;
                // A bad title need not invalidate other titles. A failure to open
                // the disc itself is different; don't run 99 doomed probes.
                if(titles.Count==0 && !Regex.IsMatch(errors,@"\bTitle\s+"+number+@"\b",RegexOptions.IgnoreCase))
                    throw new IOException("Cannot read DVD structure. Check that it is an unencrypted DVD and the source is accessible. "+ex.Message,ex);
                warnings.Add($"Title {number:00}: {ex.Message}");
                if(warnings.Count>=5 && titles.Count==0)break;
            }
        }
        source.Check();
        if(titles.Count==0)throw new InvalidDataException("No readable DVD video titles found. "+string.Join("\n",warnings));
        return new(titles,warnings);
    }

    private async Task<DvdTitle> ReadImportedDvd(string path,int title,CancellationToken token)
    {
        var json=new System.Text.StringBuilder();
        await Execute(probe,["-v","error","-show_entries",DvdEntries,"-show_chapters","-of","json","-i",path],
            s=>json.AppendLine(s),token,true);
        return DvdTitle.Parse(title,json.ToString());
    }

    internal static void CheckDvdDuration(double decodedEnd,double outputDuration)
    {
        if(!double.IsFinite(decodedEnd)||decodedEnd<=0||!double.IsFinite(outputDuration)||outputDuration<=0||
            Math.Abs(decodedEnd-outputDuration)>.5)
            throw new InvalidDataException($"Decoded DVD duration {Transport.Clock(decodedEnd)} differs from MKV duration {Transport.Clock(outputDuration)} or is unavailable (tolerance 0.5 s).");
    }

    internal async Task<DvdImported> ImportDvdTitle(DvdSource source,DvdTitle title,string folder,
        Action<ExportProgress> report,CancellationToken token,bool allowRecovery=false)
    {
        source.Check();
        var dest=source.Destination(folder,title.Number);
        var recoveryDest=source.Destination(folder,title.Number,true);
        if(File.Exists(dest)||File.Exists(recoveryDest))throw new IOException("An output already exists: "+(File.Exists(dest)?dest:recoveryDest));
        Directory.CreateDirectory(folder);
        CheckSpace(folder);
        var part=Path.Combine(folder,".vcs-"+Guid.NewGuid().ToString("N")+".partial");
        try
        {
            report(new("Reading indexed DVD chapter timing…"));
            var indexedJson=new System.Text.StringBuilder();
            await Execute(probe,DvdProbeArgs(source.PathName,title.Number,true),s=>indexedJson.AppendLine(s),token,
                allowProbeDiagnostics:true);
            var indexed=DvdTitle.Parse(title.Number,indexedJson.ToString());
            source.Check();
            if(title.Chapters>0 && indexed.Chapters==0)throw new InvalidDataException("DVD scan reported chapters but the indexed source has none.");
            double estimate=indexed.Duration>0?indexed.Duration:title.Duration>0?title.Duration:1;
            string stage="Indexing chapters and remuxing · stream copy";
            report(new(stage));
            var copy=new ExportClock(stage,estimate,p=>report(indexed.Duration>0||title.Duration>0?p:p with{Fraction=null,Speed=0,Remaining=null}));
            long lastCheck=Environment.TickCount64;
            // libdvdread can produce opening diagnostics even for a readable
            // directory. The command still uses -xerror and must exit cleanly.
            await Execute(ffmpeg,DvdCopyArgs(source.PathName,title.Number,part),line=>
            {
                copy.Add(line);
                long now=Environment.TickCount64;
                if(now-lastCheck>=1000){CheckSpace(folder);lastCheck=now;}
            },token);
            copy.Complete();
            report(new("Checking output streams and chapters…"));
            var output=await ReadImportedDvd(part,title.Number,token);
            title.Streams.CheckCopy(output.Streams);
            indexed.Streams.CheckCopy(output.Streams);
            Chapters.Verify(indexed.ChapterList,indexed.Chapters,output.ChapterList,output.Chapters);
            var inputClock=new ExportClock("Verifying source DVD title · CPU",output.Duration,report);
            report(new("Verifying source DVD title · CPU",0));
            string sourceErrors="";
            bool recovered=false;
            int frames;
            try
            {
                await Execute(ffmpeg,DvdVerifyArgs(source.PathName,title.Number),inputClock.Add,token,diagnostic:s=>sourceErrors=s);
                DvdRecovery.CheckDiagnostics(sourceErrors,false,true);
            }
            catch(Exception ex) when((ex is IOException or InvalidDataException)&&indexed.Streams.Video=="mpeg2video"&&DvdRecovery.KnownDamage(sourceErrors))
            {
                if(!allowRecovery)throw new InvalidDataException("Original DVD contains MPEG-2 decoder damage. Enable archival recovery to attempt verified preservation. "+ex.Message,ex);
                recovered=true;
            }
            // Non-decoder failures and cancellation cannot enter recovery.
            // Output-only errors never do.
            if(recovered)
            {
                log($"DVD title {title.Number}: source decoder damage; starting opt-in recovery.");
                frames=await VerifyRecoveredDvd(source,title,part,output,report,token);
                dest=recoveryDest;
            }
            else
            {
                inputClock.Complete();
                log($"DVD title {title.Number}: source decode complete; {inputClock.Frames} frames, decoded end {Transport.Clock(inputClock.MediaEnd)}.");
                frames=await DecodeVob(part,"Verifying output MKV · CPU",output.Duration,report,token);
                CheckVobFrames(inputClock.Frames,frames);
                CheckDvdDuration(inputClock.MediaEnd,output.Duration);
            }
            report(new("Rechecking original DVD…"));
            log($"DVD title {title.Number}: decode and chapter checks passed; checking source.");
            source.Check();
            token.ThrowIfCancellationRequested();
            report(new("Publishing verified MKV…"));
            if(File.Exists(source.Destination(folder,title.Number))||File.Exists(recoveryDest))
                throw new IOException("An output already exists. No file overwritten.");
            File.Move(part,dest,false);
            log($"DVD title {title.Number}: saved {dest}; {frames} decoded frames, {output.Chapters} chapter markers; "+(recovered?"RECOVERED: source errors, compressed hashes matched.":"strict decode verified."));
            return new(dest,frames,output.Chapters,output.Duration,output.Streams.Audio.Length,recovered);
        }
        finally{if(File.Exists(part))File.Delete(part);}
    }
}
