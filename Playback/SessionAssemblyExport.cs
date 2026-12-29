using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record AssemblyInput(AssemblyEntry Entry,PlaybackInfo Info);

internal static class AssemblyExportPlan
{
    internal static void CheckDestination(IReadOnlyList<Clip> sources,string destination)
    {
        if(sources.Any(c=>RangeExport.MatchesSource(c.FullPath,destination)))
            throw new IOException("The output path matches a session source. Choose another name or folder.");
        // Deliberately no replacement consent for combined exports in dev04.
        if(File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Destination already exists. Choose a new output name or folder.");
    }

    internal static void CheckSaved(AssemblyEntry[] entries,string editFolder)
    {
        foreach(var group in entries.GroupBy(e=>e.Source))
        {
            Edits.CheckSource(group.Key);
            string path=Path.Combine(editFolder,Edits.Key(group.Key)+".json");
            var current=Edits.Read(path);
            var defaults=Restoration.Read(Path.ChangeExtension(path,"restore.json")).GetValueOrDefault("Recording")??new();
            foreach(var entry in group)
                if(entry.StaleReason(current,defaults) is {Length:>0} reason)
                    throw new InvalidDataException($"{entry.Range.Name} · {group.Key.Name}: {reason} Remove and re-add the saved range.");
        }
    }

    internal static void Validate(AssemblyInput[] input,OutputKind kind,bool checkFields=true)
    {
        if(input.Length<2)throw new InvalidDataException("Add at least two saved ranges to the assembly.");
        var first=input[0].Info;
        bool working=kind==OutputKind.Working;
        var audio=first.Audio!="No audio stream";
        foreach(var item in input)
        {
            var info=item.Info;
            string label=item.Entry.Source.Name;
            void Fail(string why)=>throw new InvalidDataException($"{label}: {why} "+(working?"Lossless assembly requires matching source specifications.":"Check source metadata and audio compatibility."));
            if(!info.Frame.Known || !double.IsFinite(info.Frame.Aspect) || info.Frame.Aspect<=0 ||
                !double.IsFinite(info.SourceRate) || info.SourceRate<=0 || info.SourceRate>250 || info.Interlaced==null ||
                !double.IsFinite(info.Duration) || info.Duration<=0)
                Fail("Unknown source dimensions, frame rate, scan or duration.");
            item.Entry.Range.Validate(info.Duration+.001);
            item.Entry.Look.Validate();
            if(working && (info.Frame.Width!=first.Frame.Width || info.Frame.Height!=first.Frame.Height ||
                Math.Abs(info.Frame.Aspect-first.Frame.Aspect)>.0001))
                Fail("Dimensions or display aspect ratio differ.");
            if(working && (Math.Abs(info.SourceRate-first.SourceRate)>.001 || info.Interlaced!=first.Interlaced))
                Fail("Source frame rate or scan type differs.");
            if(working && (info.PixelFormat!=first.PixelFormat || info.PixelFormat=="" ||
                info.PixelFormat.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_')))
                Fail("Lossless export needs matching, known pixel formats.");
            if(working && checkFields)
            {
                if(info.Interlaced==true ? info.ScanOrder is not ("Top field first" or "Bottom field first") : info.ScanOrder!="Progressive")
                    Fail($"Range '{item.Entry.Range.Name}' has {info.ScanOrder.ToLowerInvariant()} or conflicts with its source scan type. Lossless export requires consistent decoded flags; mixed or unknown field order is not supported.");
                if(info.ScanOrder!=first.ScanOrder)
                    Fail($"Range '{item.Entry.Range.Name}' has {info.ScanOrder.ToLowerInvariant()}; the first range has {first.ScanOrder.ToLowerInvariant()}. Lossless export requires matching field order.");
            }
            if((info.Audio!="No audio stream")!=audio)
                Fail("Some sources contain audio and others do not.");
            if(audio)
            {
                if(info.AudioRate<1 || info.AudioChannels is not (1 or 2) ||
                    info.AudioRate!=first.AudioRate || info.AudioChannels!=first.AudioChannels)
                    Fail("Audio sample rate or mono/stereo channel count differs or is unknown.");
                string expected=info.AudioChannels==1?"mono":"stereo";
                if(info.AudioLayout!="" && info.AudioLayout!="—" && info.AudioLayout!=expected)
                    Fail("Audio channel layout is not standard mono or stereo.");
            }
            if(!working)Edges.Resolve(item.Entry.Look,info.Frame);
        }
    }

    internal static void VerifyWorkingFormat(PlaybackInfo expected,PlaybackInfo result)
    {
        if(result.Frame.Width!=expected.Frame.Width || result.Frame.Height!=expected.Frame.Height ||
            Math.Abs(result.Frame.Aspect-expected.Frame.Aspect)>.0001 ||
            result.PixelFormat!=expected.PixelFormat || result.Interlaced!=expected.Interlaced ||
            expected.ScanOrder!=result.ScanOrder ||
            Math.Abs(result.SourceRate-expected.SourceRate)>.001 ||
            result.AudioRate!=expected.AudioRate || result.AudioChannels!=expected.AudioChannels)
            throw new InvalidDataException("Lossless output format differs from the compatible source format.");
    }
}

// showinfo observes the same decoded frame stream as the lossless join,
// not the container's field-order summary or unrelated lead-in frames.
internal sealed class AssemblyFields
{
    private static readonly Regex Flag=new(@"\bi:([TBP])(?:\s|$)",RegexOptions.Compiled);
    internal long Top{get;private set;}
    internal long Bottom{get;private set;}
    internal long Progressive{get;private set;}
    internal long Unknown{get;private set;}
    internal long Frames=>Top+Bottom+Progressive+Unknown;
    internal string Order=>Unknown>0||Frames==0?"Unknown scan":
        Top==Frames?"Top field first":Bottom==Frames?"Bottom field first":
        Progressive==Frames?"Progressive":"Mixed field order";
    internal string Summary=>$"{Frames} frames: {Top} top, {Bottom} bottom, {Progressive} progressive, {Unknown} unknown";

    // Return true only for showinfo's own informational messages.
    internal bool Consume(string line)
    {
        if(!line.StartsWith("[Parsed_showinfo_",StringComparison.Ordinal))return false;
        if(line.Contains(" n:",StringComparison.Ordinal))
        {
            var m=Flag.Match(line);
            switch(m.Success?m.Groups[1].Value:"")
            {
                case "T":Top++;break;
                case "B":Bottom++;break;
                case "P":Progressive++;break;
                default:Unknown++;break;
            }
        }
        return true;
    }
}

internal sealed partial class RangeExport
{
    internal static List<string> AssemblyArguments(AssemblyInput[] input,OutputKind kind,string part,OutputSettings? settings,AssemblyVideoOutput? videoOutput=null,Finishing? finish=null)
    {
        AssemblyExportPlan.Validate(input,kind);
        if(kind==OutputKind.Working && AssemblyFinishPlan.Active(finish))
            throw new InvalidDataException("Finishing is only available for restored MP4 assembly exports.");
        if(kind!=OutputKind.Working && (AssemblyVideoPlan.NeedsNormalization(input,videoOutput) || AssemblyFinishPlan.Active(finish)))
        {
            var video=AssemblyVideoPlan.Resolve(input,videoOutput);
            var finishing=AssemblyFinishPlan.Active(finish)?AssemblyFinishPlan.Resolve(video,finish!):null;
            return NormalizedAssemblyArguments(input,kind,part,settings,video,finishing);
        }
        return JoinedCore(input.Select(i=>i.Entry.Source.FullPath).ToArray(),input.Select(i=>i.Entry.Range).ToArray(),
            kind,input[0].Info,part,input.Select(i=>i.Entry.Look).ToArray(),new Finishing(),settings,session:true);
    }

    // MPEG program streams can seek into the middle of an AC3 packet.
    // Decode a VOB sequentially through the selected end, then trim both
    // streams on the source-relative clock. Keep the normal indexed seek
    // for MKV/MP4 and use the same window for lossless field verification.
    private static void AssemblyWindow(List<string> args,string path,Cut cut)
    {
        if(IsVob(path))args.AddRange(["-t",Seconds(cut.End)]);
        else args.AddRange(["-ss",Seconds(cut.Start),"-t",Seconds(cut.End-cut.Start)]);
    }

    private static string VobVideoStart(Cut cut)=>"trim=start="+Seconds(cut.Start)+",setpts=PTS-STARTPTS";
    private static string VobAudioStart(Cut cut)=>"atrim=start="+Seconds(cut.Start)+",asetpts=PTS-STARTPTS";

    private async Task<AssemblyFields> ScanAssemblyFields(string path,Cut? cut,CancellationToken token)
    {
        var fields=new AssemblyFields();
        var args=new List<string>{"-nostdin","-hide_banner","-nostats","-loglevel","info","-xerror"};
        if(cut!=null)AssemblyWindow(args,path,cut);
        args.AddRange(["-i",path,"-map","0:V:0","-an","-sn","-dn","-vf",
            (cut==null?"":(IsVob(path)?VobVideoStart(cut)+",":"")+"trim=duration="+Seconds(cut.End-cut.Start)+",")+"showinfo=checksum=0",
            "-fps_mode","passthrough","-f","null","-"]);
        await Execute(ffmpeg,args,_=>{},token,consumeDiagnostic:fields.Consume);
        log("Decoded field scan · "+path+(cut==null?"":" · "+cut.Name)+" · "+fields.Summary);
        return fields;
    }

    internal async Task<string> ExportAssembly(AssemblyEntry[] entries,IReadOnlyList<Clip> protectedSources,string editFolder,
        string folder,string name,OutputKind kind,Action<ExportProgress> report,CancellationToken token,AssemblyVideoOutput? videoOutput=null,Finishing? finish=null)
    {
        token.ThrowIfCancellationRequested();
        if(entries.Length<2)throw new InvalidDataException("Add at least two saved ranges.");
        double duration=entries.Sum(e=>e.Range.End-e.Range.Start);
        var output=new Cut(name,0,duration);
        output.Validate(double.MaxValue);
        string dest=Destination(folder,output,kind);
        var sources=protectedSources.Concat(entries.Select(e=>e.Source)).Distinct().ToArray();
        void CheckInputs()
        {
            token.ThrowIfCancellationRequested();
            AssemblyExportPlan.CheckDestination(sources,dest);
            AssemblyExportPlan.CheckSaved(entries,editFolder);
        }
        CheckInputs();
        report(new("Checking source compatibility…"));
        var info=new Dictionary<Clip,PlaybackInfo>();
        foreach(var entry in entries)
        {
            if(info.ContainsKey(entry.Source))continue;
            info.Add(entry.Source,await PlaybackInfo.ReadFile(new MediaTools(log),probe,entry.Source.FullPath,token,inspectFields:false));
        }
        var input=entries.Select(e=>new AssemblyInput(e,info[e.Source])).ToArray();
        AssemblyExportPlan.Validate(input,kind,checkFields:false);
        long sourceFrames=0;
        if(kind==OutputKind.Working)
        {
            for(int i=0;i<input.Length;i++)
            {
                var item=input[i];
                report(new($"Checking decoded field order · range {i+1} of {input.Length}"));
                var fields=await ScanAssemblyFields(item.Entry.Source.FullPath,item.Entry.Range,token);
                sourceFrames+=fields.Frames;
                input[i]=item with{Info=item.Info with{ScanOrder=fields.Order}};
            }
        }
        AssemblyExportPlan.Validate(input,kind);
        if(kind==OutputKind.Working && AssemblyFinishPlan.Active(finish))
            throw new InvalidDataException("Finishing is only available for restored MP4 assembly exports.");
        AssemblyVideoPlan? videoPlan=kind!=OutputKind.Working &&
            (AssemblyVideoPlan.NeedsNormalization(input,videoOutput) || AssemblyFinishPlan.Active(finish))
            ? AssemblyVideoPlan.Resolve(input,videoOutput):null;
        var finishing=videoPlan!=null && AssemblyFinishPlan.Active(finish)?AssemblyFinishPlan.Resolve(videoPlan,finish!):null;
        long expectedFrames=finishing?.TotalFrames??videoPlan?.TotalFrames??0;
        if(finishing!=null)duration=finishing.Duration;
        if(videoPlan!=null)
            log("MP4 assembly output · "+videoPlan.FormatLabel+" · "+expectedFrames+" frames"+
                (finishing?.Adjusted==true?" · fades shortened to fit":""));
        CheckInputs();
        Directory.CreateDirectory(folder);
        CheckSpace(folder);
        string part=Path.Combine(folder,".vcs-"+Guid.NewGuid().ToString("N")+".partial");
        try
        {
            var args=AssemblyArguments(input,kind,part,Settings,videoOutput,finish);
            var clock=new ExportClock("Encoding assembly",duration,report);
            report(new("Encoding assembly",0));
            long last=Environment.TickCount64;
            await Execute(ffmpeg,args,line=>{
                clock.Add(line);
                long now=Environment.TickCount64;
                if(now-last>=1000){CheckSpace(folder);last=now;}
            },token,strict:true);
            clock.Complete();
            EncodeSeconds+=clock.Seconds;
            if(videoPlan!=null && clock.Frames!=expectedFrames)
                throw new InvalidDataException($"Normalized assembly produced {clock.Frames} of {expectedFrames} planned frames.");
            report(new("Checking timing…"));
            var timing=new PacketTiming();
            await Execute(probe,["-v","error","-show_packets","-show_entries","packet=stream_index,pts_time,duration_time",
                "-of","csv=p=0",part],timing.Add,token);
            string warning=timing.Check(duration,input[0].Info.Audio!="No audio stream");
            if(kind==OutputKind.Working)
            {
                report(new("Verifying decoded field order…"));
                var result=await PlaybackInfo.ReadFile(new MediaTools(log),probe,part,token,inspectFields:false);
                var fields=await ScanAssemblyFields(part,null,token);
                if(fields.Frames!=sourceFrames)
                    throw new InvalidDataException($"Lossless assembly frame count changed: {sourceFrames} source frames, {fields.Frames} output frames.");
                AssemblyExportPlan.VerifyWorkingFormat(input[0].Info,result with{ScanOrder=fields.Order});
            }
            if(videoPlan!=null)
            {
                report(new("Checking output format…"));
                var result=await PlaybackInfo.ReadFile(new MediaTools(log),probe,part,token,inspectFields:false);
                videoPlan.Verify(result);
            }
            await Verify(part,kind,clock.Frames,duration,report,token);
            CheckInputs();
            File.Move(part,dest,false);
            log("Saved assembly "+dest+" "+warning);
            return videoPlan==null?warning:
                "Output · "+videoPlan.FormatLabel+(finishing==null?"":" · "+Transport.Clock(finishing.Duration))+
                (finishing?.Adjusted==true?"\nFades shortened to fit short ranges.":"")+(warning==""?"":"\n"+warning);
        }
        finally{await DeletePartialAsync(part,log);}
    }
}
