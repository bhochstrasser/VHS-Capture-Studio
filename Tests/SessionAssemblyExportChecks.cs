namespace Studio;

internal static class SessionAssemblyExportChecks
{
    internal static async Task Run(Action<bool,string> check,string root)
    {
        var a=new Clip("One.mkv",Path.Combine(root,"One.mkv"),1,DateTime.Today);
        var b=new Clip("Two.mkv",Path.Combine(root,"Two.mkv"),1,DateTime.Today);
        var look1=new Restoration(Tint:20);
        var look2=new Restoration(Saturation:-100);
        var cut1=new Cut("First",.7,2.1){Custom=look1};
        var cut2=new Cut("Second",.7,2.1);
        var e1=new AssemblyEntry(0,a,cut1,look1);
        var e2=new AssemblyEntry(1,b,cut2,look2);
        var info=new PlaybackInfo("MPEG2VIDEO","4:3","AC3",4,true){
            Frame=new(720,480,4d/3),SourceRate=30000d/1001,PixelFormat="yuv420p",
            ScanOrder="Top field first",AudioRate=48000,AudioChannels=2,AudioLayout="stereo"};
        AssemblyInput[] input=[new(e1,info),new(e2,info)];
        var working=RangeExport.AssemblyArguments(input,OutputKind.Working,"out",null);
        var restored=RangeExport.AssemblyArguments(input,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3));
        check(restored.SequenceEqual(RangeExport.AssemblyArguments(input,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3),null,new Finishing())) &&
            working.SequenceEqual(RangeExport.AssemblyArguments(input,OutputKind.Working,"out",null,null,new Finishing())),
            "Disabled finishing preserves existing compatible MP4 and archival command lines");
        var graph=restored[restored.IndexOf("-filter_complex")+1];
        check(working.IndexOf(a.FullPath)<working.IndexOf(b.FullPath) && graph.Contains(look1.Video()) && graph.Contains(look2.Video()) &&
            !working.Any(x=>x.Contains("colorchannelmixer")||x.Contains("eq=")),"Assembly source order and independent restoration; lossless bypass");
        check(graph.Contains("fps=60000/1001") && working.Contains("passthrough") && working.Contains("yuv420p"),"Assembly MP4 field cadence and archival source cadence");
        check(working.Count(x=>x=="-t")==2 && restored.Count(x=>x=="-t")==3 && working.Contains("-enc_time_base:v"),
            "Only lossless assembly omits aggregate duration cap and uses a source frame clock");
        void Rejected(PlaybackInfo other,OutputKind kind,string label)
        {
            try{AssemblyExportPlan.Validate([input[0],new(e2,other)],kind);throw new Exception("Accepted "+label);}
            catch(InvalidDataException){check(true,label);}
        }
        Rejected(info with{Frame=new(640,480,4d/3)},OutputKind.Working,"Lossless rejects differing dimensions");
        Rejected(info with{SourceRate=25},OutputKind.Working,"Reject differing cadence");
        Rejected(info with{Interlaced=false},OutputKind.Working,"Lossless rejects differing scan types");
        var different=new AssemblyInput[]{input[0],new(e2,info with{Frame=new(640,360,16d/9),SourceRate=25,Interlaced=false,ScanOrder="Progressive"})};
        var normalized=AssemblyVideoPlan.Resolve(different,null);
        check(AssemblyVideoPlan.NeedsNormalization(different,null) && normalized.Fps=="60000/1001" &&
            normalized.Canvas==info.Frame && normalized.TotalFrames==168 && AssemblyVideoPlan.Fit(different[1].Info.Frame,normalized.Canvas)==(720,360),
            "Mixed formats use highest natural motion cadence and fit to first source without stretching");
        var explicitPlan=new AssemblyVideoOutput(AssemblyCadence.NtscFrame,AssemblyCanvas.Hd720);
        var normalizedArgs=RangeExport.AssemblyArguments(different,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3),explicitPlan);
        string ng=normalizedArgs[normalizedArgs.IndexOf("-filter_complex")+1];
        check(ng.Split("bwdif=").Length==2 && ng.Contains("fps=30000/1001:start_time=0") &&
            ng.Contains("scale=960:720,pad=1280:720") && ng.Contains("setpts=N[video]") &&
            !AssemblyVideoPlan.NeedsNormalization(input,null),"Explicit output format, deinterlace only interlaced source and keep legacy compatible path");
        var finishing=new Finishing(FadeIn:true,FadeOut:true,Normalize:true,Offset:80,Between:1,Cross:true);
        var finishVideo=AssemblyVideoPlan.Resolve(different,explicitPlan);
        var finishPlan=AssemblyFinishPlan.Resolve(finishVideo,finishing);
        check(finishPlan.TotalFrames==64 && finishPlan.Edges.SequenceEqual(new long[]{20,20,20}) && finishPlan.Adjusted,
            "Frame-quantized overlaps and outer fades share short range allowance");
        var dipPlan=AssemblyFinishPlan.Resolve(finishVideo,finishing with{Cross=false});
        check(dipPlan.TotalFrames==finishVideo.TotalFrames && dipPlan.Dip,"Fade to black preserves selected duration");
        var finishArgs=RangeExport.AssemblyArguments(different,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3),explicitPlan,finishing);
        string fg=finishArgs[finishArgs.IndexOf("-filter_complex")+1];
        check(fg.Contains("xfade=transition=fade") && fg.Contains("acrossfade=ns=") &&
            fg.Contains("loudnorm=I=-16") && fg.Contains("adelay=80:all=1") && fg.Contains("fade=t=in") && fg.Contains("fade=t=out"),
            "Crossfade, outer fades, offset and normalization composed in common frame clock");
        var dipArgs=RangeExport.AssemblyArguments(input,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3),null,finishing with{Cross=false,Offset=-80});
        string dg=dipArgs[dipArgs.IndexOf("-filter_complex")+1];
        check(!dg.Contains("xfade=") && dg.Contains("fade=t=out") && dg.Contains("afade=t=in") &&
            dg.Contains("atrim=start_sample=3840") && dg.Contains("concat=n=2"),"Compatible Auto finishing uses normalized dip and advances audio");
        try{RangeExport.AssemblyArguments(input,OutputKind.Working,"out",null,null,finishing);throw new Exception("Allowed archival finishing");}
        catch(InvalidDataException){check(true,"Lossless never applies finishing");}
        var silent=input.Select(i=>i with{Info=i.Info with{Audio="No audio stream",AudioRate=0,AudioChannels=0,AudioLayout=""}}).ToArray();
        var silentArgs=RangeExport.AssemblyArguments(silent,OutputKind.Software,"out",new(VideoCodec.H264,Speed:3),null,finishing with{Normalize=false,Offset=0});
        string sg=silentArgs[silentArgs.IndexOf("-filter_complex")+1];
        check(sg.Contains("xfade=") && !sg.Contains("acrossfade") && !sg.Contains("[audio]"),"Silent assembly permits video fades without audio filters");
        try{RangeExport.AssemblyArguments(silent,OutputKind.Software,"out",null,null,finishing);throw new Exception("Accepted audio finishing on silent sources");}
        catch(InvalidDataException){check(true,"Audio finishing requests require audio");}
        try{AssemblyFinishPlan.Resolve(finishVideo with{Frames=new long[]{1,83}},finishing);throw new Exception("Accepted subframe fade");}
        catch(InvalidDataException){check(true,"Reject impossible fades on a one-frame range");}
        var vobInput=new AssemblyInput[]{input[0],new(e2 with{Source=b with{FullPath=Path.ChangeExtension(b.FullPath,"VOB")}},info)};
        foreach(var kind in new[]{OutputKind.Working,OutputKind.Software})
        {
            var vobArgs=RangeExport.AssemblyArguments(vobInput,kind,"out",new(VideoCodec.H264,Speed:3),
                kind==OutputKind.Working?null:explicitPlan);
            string vobGraph=vobArgs[vobArgs.IndexOf("-filter_complex")+1];
            check(vobArgs.Count(x=>x=="-ss")==1 && vobGraph.Contains("[1:V:0]trim=start=0.7,setpts=PTS-STARTPTS") &&
                vobGraph.Contains("[1:a:0]aresample=async=1:first_pts=0,atrim=start=0.7,asetpts=PTS-STARTPTS"),
                "VOB assembly decodes from the beginning and trims both streams; MKV retains indexed seek");
        }
        Rejected(info with{ScanOrder="Bottom field first"},OutputKind.Working,"Reject differing field order for lossless");
        Rejected(info with{ScanOrder="Mixed field order"},OutputKind.Working,"Reject mixed selected field order");
        Rejected(info with{ScanOrder="Unknown scan"},OutputKind.Working,"Reject unknown selected field order");
        var flags=new AssemblyFields();
        check(flags.Order=="Unknown scan" && !flags.Consume("unrelated diagnostic"),"Empty scan fails closed; other diagnostics retained");
        flags.Consume("[Parsed_showinfo_1 @ 0x7] config in time_base: 1/1000");
        flags.Consume("[Parsed_showinfo_1 @ 0x7] n: 0 pts: 0 i:T iskey:1");
        check(flags.Order=="Top field first" && flags.Frames==1,"Count only decoded showinfo frame lines");
        flags.Consume("[Parsed_showinfo_1 @ 0x7] n: 1 pts: 33 i:B iskey:0");
        check(flags.Order=="Mixed field order" && flags.Frames==2,"Mixed decoded flags are not majority-voted");
        flags.Consume("[Parsed_showinfo_1 @ 0x7] n: 2 pts: 66 i:? iskey:0");
        check(flags.Order=="Unknown scan" && flags.Unknown==1,"Unrecognized frame flag fails closed");
        Rejected(info with{PixelFormat="yuv422p"},OutputKind.Working,"Reject differing lossless pixel formats");
        Rejected(info with{Audio="No audio stream"},OutputKind.Software,"Reject mixed audio and silent sources");
        Rejected(info with{AudioRate=44100},OutputKind.Software,"Reject differing audio rates");
        Rejected(info with{AudioChannels=1},OutputKind.Working,"Reject differing audio channel count");
        try{AssemblyExportPlan.CheckDestination([a,b],b.FullPath);throw new Exception("Accepted source destination");}
        catch(IOException){check(true,"Protect every selected source even before writing");}

        string ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))return;
        string dir=Path.Combine(root,"Assembly export"),edit=Path.Combine(dir,"Edits");
        Directory.CreateDirectory(dir);
        var tools=new MediaTools(Console.WriteLine);
        async Task<Clip> Fixture(string filename,string color,int tone)
        {
            string path=Path.Combine(dir,filename);
            if(color=="red")
                await tools.Run(ff,["-v","error","-f","lavfi","-i","color=red:s=720x480:r=30000/1001:d=0.5",
                    "-f","lavfi","-i","color=red:s=720x480:r=30000/1001:d=2.5","-f","lavfi","-i",$"sine=f={tone}:r=48000:d=3",
                    "-filter_complex","[0:v]setfield=bff[b];[1:v]setfield=tff[t];[b][t]concat=n=2:v=1:a=0,setsar=8/9[v]",
                    "-map","[v]","-map","2:a","-c:v","mpeg2video","-flags","+ilme+ildct","-fps_mode","passthrough",
                    "-c:a","ac3","-ac","2",path],default);
            else await tools.Run(ff,["-v","error","-f","lavfi","-i",$"color=c={color}:s=720x480:r=30000/1001:d=3",
                "-f","lavfi","-i",$"sine=f={tone}:r=48000:d=3","-vf","setsar=8/9,setfield=tff","-c:v","mpeg2video",
                "-flags","+ilme+ildct","-top","1","-c:a","ac3","-ac","2",path],default);
            var f=new FileInfo(path);return new(f.Name,f.FullName,f.Length,f.LastWriteTime);
        }
        a=await Fixture("A.mkv","red",440);b=await Fixture("B.mkv","blue",660);
        e1=e1 with{Source=a};e2=e2 with{Source=b};
        AssemblyEntry[] entries=[e1,e2];
        foreach(var e in entries)
        {
            string path=Path.Combine(edit,Edits.Key(e.Source)+".json");
            Edits.Save(path,[e.Range]);
            Restoration.Save(Path.ChangeExtension(path,"restore.json"),new(){{"Recording",e.Look}});
        }
        var leadIn=await PlaybackInfo.ReadFile(tools,probe,a.FullPath,default,sampleAllInterlaced:true);
        check(leadIn.ScanOrder=="Bottom field first","Fixture begins with incompatible field order outside selected range");
        var originals=entries.Select(e=>File.ReadAllBytes(e.Source.FullPath)).ToArray();
        var job=new RangeExport(ff,probe,Console.WriteLine){PreferNvdec=false};
        await job.ExportAssembly(entries,[a,b],edit,dir,"Joined",OutputKind.Working,_=>{},default);
        string mkv=Path.Combine(dir,"Joined.mkv");
        var meta=await PlaybackInfo.ReadFile(tools,probe,mkv,default,sampleAllInterlaced:true);
        check(meta.PixelFormat=="yuv420p" && meta.Interlaced==true && meta.ScanOrder=="Top field first" &&
            Math.Abs(meta.SourceRate-30000d/1001)<.001 && Math.Abs(meta.Duration-2.8)<.08 && meta.AudioRate==48000 &&
            meta.AudioChannels==2 && job.Decoder=="CPU","Real MPEG-2 cross-recording FFV1 export preserves format and verifies");
        async Task<byte[]> Pixel(string file,string at,string leaf)
        {
            string pixel=Path.Combine(dir,leaf);
            await tools.Run(ff,["-v","error","-ss",at,"-i",file,"-frames:v","1","-vf","scale=1:1",
                "-pix_fmt","rgb24","-threads","1","-f","rawvideo",pixel],default);
            return File.ReadAllBytes(pixel);
        }
        var red=await Pixel(mkv,"0.5","red.rgb");var blue=await Pixel(mkv,"2","blue.rgb");
        check(red.Length==3 && blue.Length==3 && red[0]>red[2]+100 && blue[2]>blue[0]+100,"Working assembly preserves order and source colors");
        var encoders=await tools.Run(ff,["-hide_banner","-encoders"],default);
        if(encoders.Contains("libx264"))
        {
            var mp4job=new RangeExport(ff,probe,Console.WriteLine){Settings=new(VideoCodec.H264,Speed:3),PreferNvdec=false};
            await mp4job.ExportAssembly(entries,[a,b],edit,dir,"Restored",OutputKind.Software,_=>{},default);
            string mp4=Path.Combine(dir,"Restored.mp4");
            var output=await PlaybackInfo.ReadFile(tools,probe,mp4,default);
            var gray=await Pixel(mp4,"2","gray.rgb");
            check(output.Interlaced==false && Math.Abs(output.SourceRate-60000d/1001)<.001 &&
                gray.Length==3 && gray.Max()-gray.Min()<12,"Real MP4 assembly applies second recording's restoration and deinterlaces");
            // Same stem, different containers and compression: no remux or
            // intermediate files needed; decoded specifications must match.
            async Task<Clip> ProgressiveFixture(string ext,string color,int tone)
            {
                string path=Path.Combine(dir,"Mix."+ext);
                var args=new List<string>{"-v","error","-f","lavfi","-i",$"color=c={color}:s=720x480:r=30000/1001:d=3",
                    "-f","lavfi","-i",$"sine=f={tone}:r=48000:d=3","-vf","setsar=8/9,setfield=prog"};
                args.AddRange(ext=="mp4"?new[]{"-c:v","libx264","-preset","ultrafast","-c:a","aac"}:
                    new[]{"-c:v","mpeg2video","-c:a","ac3"});
                args.AddRange(["-ac","2",path]);
                await tools.Run(ff,args.ToArray(),default);
                var file=new FileInfo(path);
                return new(file.Name,file.FullName,file.Length,file.LastWriteTime);
            }
            var ma=await ProgressiveFixture("mkv","red",440);
            var mb=await ProgressiveFixture("mp4","blue",660);
            var mixedSession=new RecordingSession([ma,mb]);
            var me1=e1 with{Source=ma};var me2=e2 with{Source=mb,Look=new Restoration()};
            AssemblyEntry[] mixedEntries=[me1,me2];
            var mixedOriginals=mixedEntries.Select(e=>File.ReadAllBytes(e.Source.FullPath)).ToArray();
            foreach(var entry in mixedEntries)
            {
                string path=Path.Combine(edit,Edits.Key(entry.Source)+".json");
                Edits.Save(path,[entry.Range]);
                Restoration.Save(Path.ChangeExtension(path,"restore.json"),new(){{"Recording",entry.Look}});
            }
            await job.ExportAssembly(mixedEntries,mixedSession.Sources,edit,dir,"MixedContainers",OutputKind.Working,_=>{},default);
            await mp4job.ExportAssembly(mixedEntries,mixedSession.Sources,edit,dir,"MixedContainers",OutputKind.Software,_=>{},default);
            foreach(string ext in new[]{"mkv","mp4"})
            {
                string result=Path.Combine(dir,"MixedContainers."+ext);
                var mixedInfo=await PlaybackInfo.ReadFile(tools,probe,result,default);
                var mixedRed=await Pixel(result,"0.5","mix-red."+ext+".rgb");
                var mixedBlue=await Pixel(result,"2","mix-blue."+ext+".rgb");
                check(mixedInfo.Interlaced==false && Math.Abs(mixedInfo.SourceRate-30000d/1001)<.001 &&
                    mixedRed.Length==3 && mixedBlue.Length==3 && mixedRed[0]>mixedRed[2]+100 && mixedBlue[2]>mixedBlue[0]+100,
                    "Real mixed-container "+ext+" assembly preserves order, progressive cadence and video");
            }
            try{await mp4job.ExportAssembly(mixedEntries,mixedSession.Sources,edit,dir,"Mix",OutputKind.Software,_=>{},default);
                throw new Exception("Accepted existing MP4 source");}
            catch(IOException){check(true,"Mixed session protects inactive MP4 destination");}
            try{await job.ExportAssembly([e1,me2],[a,mb],edit,dir,"MixedScan",OutputKind.Working,_=>{},default);
                throw new Exception("Accepted incompatible mixed scan");}
            catch(InvalidDataException){check(!File.Exists(Path.Combine(dir,"MixedScan.mkv")),"Mixed-container workflow still rejects incompatible scan type");}
            // Real mixed scan/cadence and geometry; compatible audio unchanged.
            string widePath=Path.Combine(dir,"Wide.mp4");
            await tools.Run(ff,["-v","error","-f","lavfi","-i","color=blue:s=640x360:r=25:d=3",
                "-f","lavfi","-i","sine=f=660:r=48000:d=3","-vf","setsar=1,setfield=prog",
                "-c:v","libx264","-preset","ultrafast","-c:a","aac","-ac","2",widePath],default);
            var wideFile=new FileInfo(widePath);
            var wideClip=new Clip(wideFile.Name,wideFile.FullName,wideFile.Length,wideFile.LastWriteTime);
            var wideEntry=me2 with{Source=wideClip};
            string wideEdit=Path.Combine(edit,Edits.Key(wideClip)+".json");
            Edits.Save(wideEdit,[wideEntry.Range]);
            Restoration.Save(Path.ChangeExtension(wideEdit,"restore.json"),new(){{"Recording",wideEntry.Look}});
            var wideOriginal=File.ReadAllBytes(widePath);
            AssemblyEntry[] differentEntries=[e1,wideEntry];
            await mp4job.ExportAssembly(differentEntries,[a,wideClip],edit,dir,"NormalizedAuto",OutputKind.Software,_=>{},default);
            var autoInfo=await PlaybackInfo.ReadFile(tools,probe,Path.Combine(dir,"NormalizedAuto.mp4"),default);
            var autoBlue=await Pixel(Path.Combine(dir,"NormalizedAuto.mp4"),"2","normalized-blue.rgb");
            check(autoInfo.Interlaced==false && Math.Abs(autoInfo.SourceRate-60000d/1001)<.001 &&
                autoInfo.Frame==info.Frame && autoBlue.Length==3 && autoBlue[2]>autoBlue[0]+100,
                "Real mixed MKV/MP4 Auto produces common progressive cadence and letterboxed source");
            await mp4job.ExportAssembly(differentEntries,[a,wideClip],edit,dir,"NormalizedExplicit",OutputKind.Software,_=>{},default,explicitPlan);
            var specific=await PlaybackInfo.ReadFile(tools,probe,Path.Combine(dir,"NormalizedExplicit.mp4"),default);
            check(specific.Interlaced==false && Math.Abs(specific.SourceRate-30000d/1001)<.001 &&
                specific.Frame==new FrameSize(1280,720,16d/9) && wideOriginal.SequenceEqual(File.ReadAllBytes(widePath)),
                "Real explicit MP4 canvas and cadence verified; mixed source unchanged");
            try{await job.ExportAssembly(differentEntries,[a,wideClip],edit,dir,"NormalizedLossless",OutputKind.Working,_=>{},default,explicitPlan);
                throw new Exception("Accepted lossless normalization");}
            catch(InvalidDataException){check(!File.Exists(Path.Combine(dir,"NormalizedLossless.mkv")),"Explicit MP4 choices never relax lossless guards");}
            // Standalone DVD program stream: nonzero MPEG-PS start timestamp,
            // MPEG-2 interlaced video and AC3. Exercise direct VOB input without remux.
            string vobPath=Path.Combine(dir,"VTS_01_1.VOB");
            await tools.Run(ff,["-v","error","-f","lavfi","-i","color=green:s=720x480:r=30000/1001:d=3",
                "-f","lavfi","-i","sine=f=880:r=48000:d=3","-vf","setsar=8/9,setfield=tff",
                "-c:v","mpeg2video","-flags","+ilme+ildct","-top","1","-c:a","ac3","-ac","2","-f","vob",vobPath],default);
            var vf=new FileInfo(vobPath);
            var vc=new Clip(vf.Name,vf.FullName,vf.Length,vf.LastWriteTime);
            var ve=e1 with{Source=vc,Look=new Restoration()};
            string vedit=Path.Combine(edit,Edits.Key(vc)+".json");
            Edits.Save(vedit,[ve.Range]);
            Restoration.Save(Path.ChangeExtension(vedit,"restore.json"),new(){{"Recording",ve.Look}});
            var vobBytes=File.ReadAllBytes(vobPath);
            var vs=new RecordingSession([a,vc,wideClip]);
            await mp4job.ExportAssembly([e1,ve,wideEntry],vs.Sources,edit,dir,"MixedVob",OutputKind.Software,_=>{},default,explicitPlan);
            string vout=Path.Combine(dir,"MixedVob.mp4");
            var vmeta=await PlaybackInfo.ReadFile(tools,probe,vout,default);
            var vg=await Pixel(vout,"2","vob-green.rgb");
            check(vmeta.Frame==new FrameSize(1280,720,16d/9) && Math.Abs(vmeta.SourceRate-30000d/1001)<.001 &&
                vg.Length==3 && vg[1]>vg[0]+40 && vg[1]>vg[2]+40,
                "Direct VOB/MKV/MP4 assembly exports selected range in order with normalized canvas/cadence");
            await job.ExportAssembly([ve,e2],[vc,b],edit,dir,"VobLossless",OutputKind.Working,_=>{},default);
            var vworking=await PlaybackInfo.ReadFile(tools,probe,Path.Combine(dir,"VobLossless.mkv"),default,sampleAllInterlaced:true);
            check(vworking.ScanOrder=="Top field first" && Math.Abs(vworking.SourceRate-30000d/1001)<.001 &&
                vobBytes.SequenceEqual(File.ReadAllBytes(vobPath)), "Compatible VOB/MKV lossless export verifies; VOB unchanged");
            // Apply finishing to the real three-container mixed assembly, including
            // a nonzero VOB start. Verify frame-count/timing through the normal export.
            AssemblyEntry[] finishEntries=[e1,ve,wideEntry];
            foreach(var (name,fx,canvasOptions) in new[]{
                ("VobCross",finishing,explicitPlan),
                ("VobDip",finishing with{Cross=false,Normalize=false,Offset=-80},new AssemblyVideoOutput())})
            {
                await mp4job.ExportAssembly(finishEntries,vs.Sources,edit,dir,name,OutputKind.Software,_=>{},default,canvasOptions,fx);
                var result=Path.Combine(dir,name+".mp4");
                var fm=await PlaybackInfo.ReadFile(tools,probe,result,default);
                var fileInfo=await Task.WhenAll(finishEntries.Select(e=>PlaybackInfo.ReadFile(tools,probe,e.Source.FullPath,default,inspectFields:false)));
                var planned=AssemblyFinishPlan.Resolve(AssemblyVideoPlan.Resolve(finishEntries.Select((e,i)=>new AssemblyInput(e,fileInfo[i])).ToArray(),canvasOptions),fx);
                var black=await Pixel(result,"0",name+"-black.rgb");
                check(Math.Abs(fm.Duration-planned.Duration)<.08 && fm.AudioRate==48000 && fm.AudioChannels==2 &&
                    black.Length==3 && black.Max()<20 && vobBytes.SequenceEqual(File.ReadAllBytes(vobPath)),
                    "Real "+name+" export has planned duration, black opening, verified audio metadata and unchanged VOB");
            }
            try{await job.ExportAssembly([ve,e2],[vc,b],edit,dir,"VobLosslessFinish",OutputKind.Working,_=>{},default,null,finishing);
                throw new Exception("Allowed archival finishing");}
            catch(InvalidDataException){check(!File.Exists(Path.Combine(dir,"VobLosslessFinish.mkv")),"Lossless finishing request never publishes an output");}
            check(mixedEntries.Select((e,i)=>mixedOriginals[i].SequenceEqual(File.ReadAllBytes(e.Source.FullPath))).All(x=>x),
                "Mixed-container source recordings unchanged");

        }
        try{await job.ExportAssembly(entries,[a,b],edit,dir,"Joined",OutputKind.Working,_=>{},default);throw new Exception("Overwrote result");}
        catch(IOException){check(true,"Assembly export never overwrites existing output");}
        // A canceled verification has an actual temporary output on disk.
        string unrelated=Path.Combine(dir,"unrelated.partial");
        File.WriteAllText(unrelated,"keep me");
        foreach(string cancelStage in new[]{"Encoding assembly","Verifying decode"})
        {
            using var cancel=new CancellationTokenSource();
            string name=cancelStage.StartsWith("Encoding")?"CancelEncode":"CancelVerify";
            try
            {
                await job.ExportAssembly(entries,[a,b],edit,dir,name,OutputKind.Working,p=>{
                    if(p.Stage.StartsWith(cancelStage)&&
                        (cancelStage!="Encoding assembly"||p.Fraction>0))cancel.Cancel();
                },cancel.Token);
                throw new Exception("Expected assembly cancellation");
            }
            catch(OperationCanceledException)
            {
                check(!File.Exists(Path.Combine(dir,name+".mkv"))&&
                    Directory.GetFiles(dir,"*.partial").SequenceEqual(new[]{unrelated}),
                    "Canceled "+cancelStage+" removes only its own partial output");
            }
        }
        File.Delete(unrelated);
        // These off-frame boundaries reproduced a one-frame truncation in
        // FFmpeg with the old aggregate -t cap (64 selected, 63 exported).
        var fractional1=e1 with{Range=cut1 with{Start=.71,End=1.745}};
        var fractional2=e2 with{Range=cut2 with{Start=.72,End=1.755}};
        Edits.Save(Path.Combine(edit,Edits.Key(a)+".json"),[fractional1.Range]);
        Edits.Save(Path.Combine(edit,Edits.Key(b)+".json"),[fractional2.Range]);
        await job.ExportAssembly([fractional1,fractional2],[a,b],edit,dir,"Fractional",OutputKind.Working,_=>{},default);
        string fractional=Path.Combine(dir,"Fractional.mkv");
        var fractionMeta=await PlaybackInfo.ReadFile(tools,probe,fractional,default,sampleAllInterlaced:true);
        check(fractionMeta.ScanOrder=="Top field first" && Math.Abs(fractionMeta.SourceRate-30000d/1001)<.001,
            "Fractional frame boundaries preserve every selected frame via strict export verification and nominal cadence");
        Edits.Save(Path.Combine(edit,Edits.Key(b)+".json"),[e2.Range]);
        var mixed=e1 with{Range=cut1 with{Start=0,End=1.4}};
        Edits.Save(Path.Combine(edit,Edits.Key(a)+".json"),[mixed.Range]);
        try{await job.ExportAssembly([mixed,e2],[a,b],edit,dir,"Mixed",OutputKind.Working,_=>{},default);throw new Exception("Accepted mixed selected flags");}
        catch(InvalidDataException){check(!File.Exists(Path.Combine(dir,"Mixed.mkv")),"Mixed field order inside selection blocks lossless publication");}
        Edits.Save(Path.Combine(edit,Edits.Key(a)+".json"),[e1.Range]);
        Edits.Save(Path.Combine(edit,Edits.Key(b)+".json"),[cut2 with{End=2}]);
        try{await job.ExportAssembly(entries,[a,b],edit,dir,"Stale",OutputKind.Working,_=>{},default);throw new Exception("Accepted stale source range");}
        catch(InvalidDataException){check(!File.Exists(Path.Combine(dir,"Stale.mkv")),"Block stale range before publication");}
        check(entries.Select((e,i)=>originals[i].SequenceEqual(File.ReadAllBytes(e.Source.FullPath))).All(x=>x) &&
            !Directory.GetFiles(dir,"*.partial").Any(),"Original sources unchanged; no partial outputs");
    }
}
