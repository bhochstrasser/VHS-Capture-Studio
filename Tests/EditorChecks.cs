using Studio;
using System.Diagnostics;

internal static class EditorChecks
{
    internal static async Task Run(Action<bool,string> check)
    {
        check(RestorationValue.TryParse("-20",-100,100,1,out var temperature) && temperature==-20,"Typed negative temperature");
        check(RestorationValue.TryParse("1.50",.5,2,.05,out var gamma) && gamma==1.5,"Typed gamma decimal");
        check(RestorationValue.TryParse("1.53",.5,2,.05,out gamma) && gamma==1.55,"Gamma respects slider increments");
        check(RestorationValue.TryParse("-2.5",-20,12,.5,out var gain) && gain==-2.5,"Typed negative fractional gain");
        check(RestorationValue.TryParse("5",0,48,2,out var edge) && edge==6,"Edge entry remains even");
        check(RestorationValue.TryParse("999",-100,100,1,out var upper) && upper==100 &&
            RestorationValue.TryParse("-999",-100,100,1,out var lower) && lower==-100,"Typed values clamp to slider limits");
        foreach(string invalid in new[]{"","-","NaN","Infinity","2x","1.2.3"})
            check(!RestorationValue.TryParse(invalid,.5,2,.05,out _),"Reject invalid numeric entry: "+invalid);
        var culture=System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            check(RestorationValue.TryParse("1,50",.5,2,.05,out gamma) && gamma==1.5 &&
                RestorationValue.TryParse("1.50",.5,2,.05,out gamma) && gamma==1.5 &&
                RestorationValue.Format(gamma,.05)=="1,50","Localized numeric values and invariant decimal input");
        }
        finally{System.Globalization.CultureInfo.CurrentCulture=culture;}
        var temp=Directory.CreateTempSubdirectory("vcs-edits-");
        try
        {
            var root=temp.FullName;
            var a=new Cut("Game 1",0.3,1.7);
            var b=new Cut("Game 2",12.3,13.7);
            string project=Path.Combine(root,"ranges.json");
            Edits.Save(project,[a,b]);
            check(Edits.Read(project).SequenceEqual(new[]{a,b}),"Two games survive edit list reload");
            var frame=new FrameSize(720,480,4d/3);
            var mask=new Restoration() with{Top=4,Bottom=6};
            var crop=System.Text.Json.JsonSerializer.Deserialize<Restoration>("""{"Top":4,"Bottom":6}""")!;
            var locked=mask with{Edge=EdgeMode.Maintain};
            check(mask.Edge==EdgeMode.Mask && Edges.Resolve(mask,frame).Output==frame,"Fresh mask retains dimensions");
            check(crop.Edge==EdgeMode.Crop && Edges.Resolve(crop,frame).Output.Height==470,"Legacy JSON uses crop");
            check(Edges.Resolve(locked,frame)==new Edges(new(704,470,4d/3),8,4,704,470),"Exact 4:3 crop geometry");
            check(Edges.Resolve(locked with{Left=30,Top=0,Bottom=0},frame).Output==new FrameSize(690,460,4d/3),"Side trim balances height");
            check(System.Text.Json.JsonSerializer.Deserialize<Restoration>(System.Text.Json.JsonSerializer.Serialize(locked))==locked,"Mode persists");
            check(crop.Mapping==AudioMapping.Original && crop.Audio()=="","Legacy projects retain original audio");
            var left=new Restoration() with{Mapping=AudioMapping.Left};
            var right=left with{Mapping=AudioMapping.Right};
            var mapped=b with{Custom=right};
            Edits.Save(project,[a,mapped]);
            check(Edits.Read(project)[1].Effective(left)==right && a.Effective(left)==left,"Range mapping overrides recording mapping");
            var inherited=right.AsRangeOverride() with{Tint=15,Gain=-2,Limiter=true,
                Eq=EqProfile.Flat with{B1=new EqBand(true,57,-12,8)},Cleanup=new AudioCleanup(Noise:18)};
            var linked=b with{Custom=inherited};
            Edits.Save(project,[a,linked]);
            var reloaded=Edits.Read(project)[1];
            check(reloaded==linked && reloaded.Custom!.InheritMapping && !crop.InheritMapping,
                "Independent mapping inheritance persists; legacy custom ranges remain explicit");
            check(reloaded.Effective(left)==(inherited with{Mapping=AudioMapping.Left,InheritMapping=false}) &&
                reloaded.Effective(right)==(inherited with{Mapping=AudioMapping.Right,InheritMapping=false}),
                "Inherited mapping follows defaults without changing EQ, cleanup, gain, limiter or video");
            check(reloaded.Effective(left with{Mapping=AudioMapping.Silence}).Audio(sampleRate:48000,includeCleanup:true)=="volume=0" &&
                (linked with{Bypass=true}).Effective(right).Audio()=="","Inherited silence and disabled restoration precedence");
            check(mapped.Effective(left)==right,"Existing explicit range mappings remain pinned");
            try{inherited.Audio();throw new Exception("Unresolved mapping accepted");}
            catch(InvalidDataException){check(true,"Unresolved inherited mapping cannot reach audio filters");}
            var muted=right with{Mapping=AudioMapping.Silence,Gain=12,Limiter=true};
            check(muted.Audio()=="volume=0" && muted.Audio(true).StartsWith("volume=0,astats=") && !muted.StereoMapping,"Silence keeps layout and suppresses gain/limiter");
            check((int)AudioMapping.Swap==4 && (int)AudioMapping.Silence==5,"Mapping values remain stable");
            check(System.Text.Json.JsonSerializer.Deserialize<Restoration>(System.Text.Json.JsonSerializer.Serialize(muted))==muted,"Silence settings persist");
            check((b with{Custom=muted}).Effective(left)==muted,"Range silence overrides recording mapping");
            string savedMap=Path.Combine(root,"channel-presets.json");
            Restoration.Save(savedMap,new(){{"left",left}});
            check(Restoration.Read(savedMap)["left"]==left,"Channel preset round trip");
            check((left with{Gain=2,Limiter=true}).Audio(true).StartsWith(left.Audio()+",volume=2dB,alimiter"),"Map before gain, limiter and peaks");
            try{(left with{Mapping=(AudioMapping)99}).Validate();throw new Exception("Bad mapping accepted");}
            catch(InvalidDataException){check(true,"Invalid channel mapping rejected");}
            var split=Sequence.Split([a with{Custom=mask},b],0,1);
            check(split[0].End==split[1].Start && split[1].Custom==mask && split[1].Name!=a.Name,"Split preserves custom settings");
            check(Sequence.Move(split,2,0)[0]==b,"Reorder by list index");
            var look=new Restoration(4,6,9,1.1,5,3,2,4,4,2,6,-3,true);
            check(new Restoration().Video()=="" && new Restoration().Audio()=="","Neutral video and audio");
            check(a.Effective(look)==look && (a with{Bypass=true}).Effective(look)==new Restoration(),"Inheritance and bypass");
            var tint=new Restoration(Tint:66);
            var warm=new Restoration(Temperature:100);
            var cool=new Restoration(Temperature:-100);
            var balanced=new Restoration(Temperature:20,Tint:66);
            check(crop.Temperature==0 && crop.Tint==0 && !crop.Video().Contains("colorchannelmixer"),"Legacy color defaults remain neutral");
            check(tint.Video()=="colorchannelmixer=rr=0.67:gg=1.33:bb=0.67","Positive tint increases green relative to red/blue");
            check(warm.Video()=="colorchannelmixer=rr=1.35:gg=1:bb=0.65" &&
                cool.Video()=="colorchannelmixer=rr=0.65:gg=1:bb=1.35","Warm and cool color gain directions");
            check((warm with{Tint=-100}).Video()=="colorchannelmixer=rr=1.85:gg=0.5:bb=1.15","Combined extreme gains are bounded");
            check((balanced with{Brightness=4}).Video().StartsWith(balanced.Video()+",eq="),"Color balance precedes tone adjustments");
            foreach(var invalidColor in new[]{balanced with{Tint=101},balanced with{Temperature=-101}})
            {
                try{invalidColor.Validate();throw new Exception("Unsafe color adjustment accepted");}
                catch(InvalidDataException){check(true,"Out of range color rejected");}
            }
            string colorPreset=Path.Combine(root,"color-presets.json");
            Restoration.Save(colorPreset,new(){{"Magenta film",balanced}});
            check(Restoration.Read(colorPreset)["Magenta film"]==balanced && a.Effective(balanced)==balanced,
                "Color preset and recording inheritance");
            var colorCut=a with{Custom=tint};
            Edits.Save(project,[colorCut,b with{Bypass=true}]);
            check(Edits.Read(project)[0].Effective(balanced)==tint &&
                Edits.Read(project)[1].Effective(balanced).Video()=="","Color range override and bypass round trip");
            check(RangeExport.Arguments("in",colorCut,OutputKind.Software,false,"out").Contains(tint.Video()) &&
                RangeExport.Arguments("in",colorCut,OutputKind.Nvidia,false,"out").Contains(tint.Video()) &&
                !RangeExport.Arguments("in",colorCut,OutputKind.Working,false,"out").Any(x=>x.Contains("colorchannelmixer")),
                "Software and NVIDIA export use adjustment; working MKV bypasses it");
            var custom=b with {Custom=look};
            Edits.Save(project,[custom,a with{Bypass=true}]);
            check(Edits.Read(project).SequenceEqual(new[]{custom,a with{Bypass=true}}),"Custom and disabled ranges persist");
            File.WriteAllText(project,"""[{"Name":"old","Start":0,"End":1}]""");
            check(Edits.Read(project)[0].Effective(look)==look,"Legacy range inherits defaults");
            var presetPath=Path.Combine(root,"presets.json");
            Restoration.Save(presetPath,new(){{"Game",look}});
            check(Restoration.Read(presetPath)["game"]==look,"Preset persistence");
            try{(look with {Gain=35}).Validate();throw new Exception("Unsafe gain");}catch(InvalidDataException){check(true,"Out of range settings rejected");}
            var filtered=RangeExport.Arguments("file",custom,OutputKind.Nvidia,true,"out");
            check(filtered.Contains(look.Audio()) && filtered.Any(s=>s.EndsWith("fps=source_fps,"+look.Video())),"NVIDIA restoration after deinterlacing");
            check(!RangeExport.Arguments("file",custom,OutputKind.Working,true,"out").Contains("-af"),"No restoration on lossless working copy");
            check(!RangeExport.Arguments("file",custom,OutputKind.Software,false,"out",null,false).Contains("-af"),"Silent restored source");
            foreach(var invalid in new[]{a with{Start=2},a with{End=15},a with{Name="../test"},a with{Name="game 1"}})
            {
                try {Edits.Validate([a,invalid],14);throw new Exception("Expected rejection");}
                catch(InvalidDataException){check(true,"Reject invalid cut or name: "+invalid.Name);}
            }
            var c=new Clip("test","test",1,DateTime.Now);
            var durations=new LengthCache();
            durations.Store(c,2760.149);
            check(LengthCache.Display(durations.Get(c))=="00:46:00" && LengthCache.Display(90000)=="25:00:00","Workspace length and long tapes");
            check(durations.Get(c with {Bytes=2})==0 && durations.Get(c with{Modified=c.Modified.AddSeconds(1)})==0,"Changed files invalidate duration");
            check(LengthCache.Display(0)=="—" && LengthCache.Display(29.98)=="00:00:30","Missing duration and rounded test");
            check(!RangeExport.Arguments("in",a,OutputKind.Nvidia,false,"out").Contains("-vf"),"Progressive export skips deinterlacing");
            var nv=RangeExport.Arguments("in",b,OutputKind.Nvidia,true,"out");
            check(nv.Contains("av1_nvenc") && nv.Any(x=>x.Contains("send_field")),"NVENC field-rate export plan");
            double initial=Edits.DefaultEnd(198.068,0);
            double refined=Edits.DefaultEnd(198.065,198.068);
            check(initial==198.068 && refined==198.065 && Edits.DefaultEnd(198.068,198.065)==refined,
                "Default Mark Out tracks the shorter valid duration regardless of report order");
            (a with{Start=0,End=refined}).Validate(198.065);
            check(Edits.DefaultEnd(double.NaN,198.065)==refined && Edits.DefaultEnd(198.065,double.NaN)==refined &&
                Edits.DefaultEnd(0,0)==0 && Edits.DefaultEnd(0,198.065)==refined,"Duration fallback and missing duration");
            var hist=new EditorHistory();
            var autoEnd=new EditState([], -1,a with{Start=0,End=initial},false,true);
            var manualEnd=autoEnd with{Draft=autoEnd.Draft with{End=198.048},Dirty=true,DefaultMarkOut=false};
            hist.Remember(autoEnd);
            var undone=hist.Move(false,manualEnd,_=>throw new Exception("Unexpected save"));
            check(undone.DefaultMarkOut && !hist.Move(true,undone,_=>throw new Exception("Unexpected save")).DefaultMarkOut,
                "Mark Out history remembers whether the endpoint is automatic or explicit");
            hist.Clear();
            EditState State(int n)=>new([a],0,a with{Start=n},true);
            for(int i=0;i<12;i++)hist.Remember(State(i));
            var cur=State(12);
            for(int i=0;i<10;i++)cur=hist.Move(false,cur,_=>throw new Exception("Unexpected save"));
            check(!hist.CanUndo && cur.Draft.Start==2,"Ten-step history cap");
            for(int i=0;i<10;i++)cur=hist.Move(true,cur,_=>{});
            check(!hist.CanRedo && cur.Draft.Start==12,"Redo ten mark changes");
            cur=hist.Move(false,cur,_=>{});
            hist.Remember(cur);
            check(!hist.CanRedo,"New edit invalidates redo");
            hist.Clear();
            hist.Remember(new([a,b],1,b,false));
            var removed=new EditState([a],-1,a,false);
            try {hist.Move(false,removed,_=>throw new IOException());}catch(IOException){}
            check(hist.CanUndo && !hist.CanRedo,"Failed save retains undo");
            hist.Move(false,removed,list=>Edits.Save(project,list));
            check(Edits.Read(project).SequenceEqual(new[]{a,b}),"Undo removal persists both ranges");
            var small=new Clip("A","a",2,DateTime.Today);
            var large=new Clip("B","b",10000,DateTime.Today.AddDays(-1));
            small.SetDuration(10.1);large.SetDuration(10.2);
            check(new ClipOrder("Length",true).Compare(small,large)>0 && new ClipOrder("Length",true).Compare(c,large)>0,"Sort exact lengths with unknown last");
            check(new ClipOrder("Size",false).Compare(small,large)<0 && new ClipOrder("Modified",true).Compare(small,large)<0 && new ClipOrder("Name",true).Compare(small,large)>0,"Numeric size, date and name ordering");
            check(nv.Contains("cfr") && nv.Any(x=>x.EndsWith("fps=source_fps")),"NVENC uses normalized field cadence");
            var ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
            if(!File.Exists(ff))return;
            string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
            var tools=new MediaTools(_=>{});
            await FieldOrderChecks.Run(check,tools,ff,probe,root);
            // Real FFmpeg RGB patch: neutral and color-adjusted outputs must preserve dimensions
            // and move channels in the intended direction, independently of display rendering.
            async Task<byte[]> ColorPatch(string name,Restoration adjustment)
            {
                string raw=Path.Combine(root,name+".rgb");
                var args=new List<string>{"-v","error","-filter_threads","1","-f","lavfi","-i","color=c=0xA050A0:s=16x16:d=0.1"};
                if(adjustment.Video() is {Length:>0} filter)args.AddRange(["-vf",filter]);
                args.AddRange(["-frames:v","1","-threads","1","-pix_fmt","rgb24","-f","rawvideo",raw]);
                await tools.Run(ff,args.ToArray(),default);
                return File.ReadAllBytes(raw);
            }
            var originalPatch=await ColorPatch("color-neutral",new());
            var tintedPatch=await ColorPatch("color-tint",tint);
            var warmedPatch=await ColorPatch("color-warm",warm);
            var cooledPatch=await ColorPatch("color-cool",cool);
            check(originalPatch.Length==16*16*3 && tintedPatch.Length==originalPatch.Length &&
                tintedPatch[0]<originalPatch[0] && tintedPatch[1]>originalPatch[1] && tintedPatch[2]<originalPatch[2],
                "FFmpeg applies tint to actual pixels");
            check(warmedPatch[0]>originalPatch[0] && warmedPatch[2]<originalPatch[2] &&
                cooledPatch[0]<originalPatch[0] && cooledPatch[2]>originalPatch[2],"FFmpeg applies temperature to actual pixels");

            foreach(var (mapping,l,r) in new (AudioMapping,int,int)[]{
                (AudioMapping.Original,10000,-2000),(AudioMapping.Left,10000,10000),
                (AudioMapping.Right,-2000,-2000),(AudioMapping.Mix,4000,4000),(AudioMapping.Swap,-2000,10000),(AudioMapping.Silence,0,0)})
            {
                var filter=(left with{Mapping=mapping}).Audio(true);
                var pcm=Path.Combine(root,mapping+".pcm");
                await tools.Run(ff,["-v","error","-f","lavfi","-i","aevalsrc=10000/32768|-2000/32768:s=48000:d=0.1",
                    "-af",filter,"-f","s16le",pcm],default);
                var bytes=File.ReadAllBytes(pcm);
                check(bytes.Length==19200 && Enumerable.Range(0,4800).All(i=>BitConverter.ToInt16(bytes,i*4)==l &&
                    BitConverter.ToInt16(bytes,i*4+2)==r),"Exact stereo PCM routing "+mapping);
            }
            var path=Path.Combine(root,"Tape.mkv");
            await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=size=180x120:rate=30000/1001:duration=14",
                "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=14","-vf","setsar=8/9,setfield=tff",
                "-af","aselect='not(between(t,2,12))'","-c:v","ffv1","-g","1","-pix_fmt","yuv422p","-c:a","pcm_s16le",path],default);
            var fi=new FileInfo(path);
            var clip=new Clip(fi.Name,path,fi.Length,fi.LastWriteTime);
            var original=File.ReadAllBytes(path);
            var info=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",path],default));
            var colorGraph=RangeExport.Joined(path,[colorCut,b],OutputKind.Software,info,"out",balanced,new());
            check(colorGraph.Any(x=>x.Contains(tint.Video()) && x.Contains(balanced.Video())) &&
                !RangeExport.Joined(path,[colorCut,b],OutputKind.Working,info,"out",balanced,new()).Any(x=>x.Contains("colorchannelmixer")),
                "Joined MP4 uses range/default colors while working MKV skips them");
            var graph=RangeExport.Joined(path,[a,mapped],OutputKind.Nvidia,info,"out",left,new());
            check(graph.Any(s=>s.Contains(left.Audio()) && s.Contains(right.Audio())),"Joined MP4 uses both channel overrides");
            check(!RangeExport.Joined(path,[a,mapped],OutputKind.Working,info,"out",left,new()).Any(x=>x.Contains("pan=")) &&
                !RangeExport.Arguments(path,mapped,OutputKind.Working,true,"out",left).Contains("-af"),"Single and joined MKVs bypass mapping");
            var updates=new List<ExportProgress>();
            var clock=new ExportClock("Testing",10,updates.Add);
            foreach(var line in new[]{"frame=12","out_time_us=5000000","progress=continue","out_time_us=N/A","progress=end"})clock.Add(line);
            check(updates.All(x=>x.Fraction==.5) && clock.Frames==12,"Media progress survives unavailable timestamps");
            clock.Complete();
            check(updates.Last().Fraction==1,"Progress finishes on success");
            check(RangeExport.DeviceUnavailable("Unknown decoder 'av1_cuvid'") && !RangeExport.DeviceUnavailable("Invalid data found when processing input"),"Hardware startup failure distinguished from corrupt data");
            check(RangeExport.DecodeArgs(path,true).Contains("av1_cuvid") && !RangeExport.DecodeArgs(path,false).Contains("cuda"),"Explicit hardware and software verification routes");
            var exporter=new RangeExport(ff,probe,Console.WriteLine);
            var joined=new Cut("Joined",0,2.8);
            var varied=new Finishing(true,true,InSeconds:2,OutSeconds:3,Between:2);
            var ten=new Cut("Ten",0,10);
            check(varied.Plan([ten,ten]).Duration==20 && varied.Plan([ten,ten]).Edges[1]==1,"Black dip splits time equally");
            check((varied with {Cross=true}).Plan([ten,ten,ten]).Duration==26,"Subtract both overlaps");
            check(varied.Effects(10,false)=="fade=t=in:d=2,fade=t=out:st=7:d=3","Independent opening and closing");
            check(new Finishing(true).Effects(10,true)=="afade=t=in:d=1" && new Finishing(FadeOut:true).Effects(10,false)=="fade=t=out:st=9:d=1","One-sided fades");
            check(!RangeExport.Joined(path,[a,b],OutputKind.Working,info,"out",new(),varied with{Cross=true}).Any(x=>x.Contains("fade=")),"No MKV transitions");
            var destination=new Preferences{Root=root,OutputFolder=Path.Combine(root,"Shared output")}.ExportFolder();
            var same=a with {Name="tApE"};
            check(RangeExport.MatchesSource(path,RangeExport.Destination(root,same,OutputKind.Working)),"Protect same-name MKV ignoring case");
            check(!RangeExport.MatchesSource(path,RangeExport.Destination(root,same,OutputKind.Nvidia)),"Allow same stem with MP4 extension");
            check(!RangeExport.MatchesSource(Path.Combine(root,"Tape.mp4"),RangeExport.Destination(root,same,OutputKind.Working)),"Allow same stem with MKV extension");
            var exact=a with {Name="Tape"};
            check(RangeExport.MatchesSource(path,RangeExport.Destination(Path.Combine(root,"sub",".."),exact,OutputKind.Working)),
                "Resolve relative segments before checking the source");
            try
            {
                await exporter.One(clip,exact,root,OutputKind.Working,info,_=>{},default,consent:ReplaceConsent.Read(path));
                throw new Exception("Allowed overwriting source");
            }
            catch(IOException ex) when(ex.Message.Contains("matches the source"))
            {
                check(original.SequenceEqual(File.ReadAllBytes(path)),"Protect original even with replacement consent");
            }
            await exporter.One(clip,exact,destination,OutputKind.Working,info,_=>{},default);
            var copyPath=Path.Combine(destination,clip.Name);
            check(File.Exists(copyPath) && original.SequenceEqual(File.ReadAllBytes(path)),
                "Allow same-name lossless trim in another folder without changing original");
            try
            {
                await exporter.One(clip,exact,destination,OutputKind.Working,info,_=>{},default);
                throw new Exception("Overwrote existing export");
            }
            catch(IOException ex) when(ex.Message.Contains("Already exists"))
            {
                check(File.Exists(copyPath),"Existing same-name export requires separate replacement consent");
            }
            await exporter.One(clip,a,destination,OutputKind.Working,info,_=>{},default);
            check(File.Exists(RangeExport.Destination(destination,a,OutputKind.Working)) &&
                !File.Exists(RangeExport.Destination(root,a,OutputKind.Working)),"Lossless trim goes to shared output folder");
            await exporter.One(clip,joined,destination,OutputKind.Working,info,_=>{},default,join:[b,a]);
            check(File.Exists(RangeExport.Destination(destination,joined,OutputKind.Working)),"Joined MKV goes to shared output folder");
            foreach(var cut in new[]{a,b})
            {
                var notice=await exporter.One(clip,cut,root,OutputKind.Working,info,_=>{},default);
                check(notice=="","Clean independent timing for "+cut.Name);
                string dest=RangeExport.Destination(root,cut,OutputKind.Working);
                var output=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",dest],default));
                check(output.Format.Contains("4:3"),"Anamorphic display ratio "+cut.Name);
                check(output.Interlaced==true && output.Video.Contains("yuv422p") && Math.Abs(output.Duration-1.4)<.06,"Preserve interlaced format and length "+cut.Name);
                foreach(var stream in new[]{"0:v","0:a"})
                {
                    var before=await tools.Run(ff,["-v","error","-ss",cut.Start.ToString(),"-i",path,"-t","1.4","-map",stream,"-f","md5","-"],default);
                    var after=await tools.Run(ff,["-v","error","-i",dest,"-map",stream,"-f","md5","-"],default);
                    check(before.StartsWith("MD5=")&&before==after,"Decoded payload matches "+cut.Name+" "+stream);
                }
            }
            var encoders=await tools.Run(ff,["-hide_banner","-encoders"],default);
            foreach(var codec in Enum.GetValues<VideoCodec>())
            {
                var settings=new OutputSettings(codec,7,22,2000,160,ScanMode.Frame);
                var profile=new OutputProfile(OutputKind.Nvidia,settings,true);
                var presetFile=Path.Combine(root,"profiles.json");
                OutputProfile.Write(presetFile,new(){["Tape"]=profile});
                check(OutputProfile.Read(presetFile)["tape"]==profile,"Profile round trip "+codec);
                var args=RangeExport.Arguments(path,a,OutputKind.Nvidia,true,"out",options:settings);
                check(args.Contains(settings.Stem+"_nvenc") && args.Contains("p7") && args.Contains("2000k") && !args.Contains("-cq") && args.Contains("160k"),"NVENC target "+codec);
                check(RangeExport.DecodeArgs(path,true,settings).Contains(settings.Stem+"_cuvid"),"NVDEC "+codec);
                var quality=RangeExport.Joined(path,[b,a],OutputKind.Nvidia,info,"out",new(),new(),settings with{TargetKbps=0});
                check(quality.Contains("-cq") && quality.Contains("22") && quality.Any(x=>x.Contains("fps=30000/1001")),"Joined CQ "+codec);
                var cpu=codec switch {VideoCodec.Av1=>"libsvtav1",VideoCodec.H264=>"libx264",_=>"libx265"};
                if(!encoders.Contains(cpu))continue;
                if(codec==VideoCodec.H264)
                {
                    var testJob=new RangeExport(ff,probe,Console.WriteLine){Settings=settings with{Speed=3,Scan=ScanMode.Auto},PreferNvdec=false};
                    foreach(bool cross in new[]{true,false})
                    {
                        Cut[] sequence=[b,a,b];
                        var fx=varied with {Cross=cross,Normalize=true,Offset=25};
                        var plan=fx.Plan(sequence);
                        check(plan.Adjusted,"Short ranges adjust transitions");
                        var outputCut=new Cut("Transition"+cross,0,4.2);
                        await testJob.One(clip,outputCut,destination,OutputKind.Software,info,_=>{},default,join:sequence,finish:fx);
                        string video=Path.Combine(destination,outputCut.Name+".mp4");
                        var resultInfo=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",video],default));
                        check(Math.Abs(resultInfo.Duration-plan.Duration)<.08 && resultInfo.Audio.Contains("AAC"),"Three-way transition timing "+cross);
                        string wave=video+".pcm";
                        await tools.Run(ff,["-v","error","-i",video,"-ac","1","-ar","48000","-f","s16le",wave],default);
                        var soundBytes=File.ReadAllBytes(wave);
                        double Peak(double seconds)
                        {
                            int start=(int)(seconds*48000);
                            return Enumerable.Range(start,480).Max(i=>Math.Abs((int)BitConverter.ToInt16(soundBytes,i*2)));
                        }
                        check(Peak(1)>200 && Peak(plan.Duration-.6)>200,"Normalized join retains audible signal "+cross);
                        if(!cross)check(Peak(1.425)<Peak(1)*.25 && Peak(2.825)<Peak(2)*.25,"Audio dips at both cuts with 25 ms offset");
                        var silent=RangeExport.Joined(path,sequence,OutputKind.Software,info with {Audio="No audio stream"},video+".silent.mp4",new(),fx,testJob.Settings);
                        await tools.Run(ff,silent.ToArray(),default);
                        check(File.Exists(video+".silent.mp4") && new FileInfo(video+".silent.mp4").Length>500,"Video-only transition "+cross);
                    }
                }
                foreach(bool combine in new[]{false,true})
                {
                    var options=settings with{Speed=codec==VideoCodec.Av1?9:3,TargetKbps=combine?500:0,Scan=combine?ScanMode.Frame:ScanMode.Field};
                    var job=new RangeExport(ff,probe,Console.WriteLine){Settings=options,PreferNvdec=false};
                    var sample=(combine?joined:a) with{Name=codec==VideoCodec.H264 && !combine?"Tape":codec.ToString()+combine,Custom=left};
                    await job.One(clip,sample,destination,OutputKind.Software,info,_=>{},default,join:combine?[mapped,a with{Custom=left}]:null,finish:new(true,true));
                    var output=Path.Combine(destination,sample.Name+".mp4");
                    var meta=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",output],default));
                    check(meta.Audio.Contains("2 ch"),"Mapped stereo AAC "+sample.Name);
                    check(meta.Video.Contains(settings.Stem,StringComparison.OrdinalIgnoreCase) && meta.Audio.Contains("AAC") && Math.Abs(meta.SourceRate-(combine?29.97:59.94))<.01 && Math.Abs(meta.Duration-(combine?2.8:1.4))<.1,"MP4 codec, audio, rate and length "+sample.Name);
                }
            }
            try{new OutputSettings(TargetKbps:-1).Validate(OutputKind.Nvidia);throw new Exception("Negative bitrate accepted");}
            catch(InvalidDataException){check(true,"Invalid target rejected");}
            await exporter.One(clip,joined,root,OutputKind.Working,info,_=>{},default,join:[b,a]);
            string joinedPath=Path.Combine(root,"Joined.mkv");
            check(File.Exists(joinedPath),"Joined FFV1 in reverse order");
            var consent=ReplaceConsent.Read(joinedPath);
            await exporter.One(clip,joined,root,OutputKind.Working,info,_=>{},default,consent:consent,join:[a,b]);
            check(File.Exists(joinedPath),"Verified replacement");
            check(exporter.Decoder=="CPU" && exporter.VerifySeconds>0 && exporter.EncodeSeconds>0,"CPU FFV1 verification and performance totals");
            var preserved=File.ReadAllBytes(joinedPath);
            using(var stopVerify=new CancellationTokenSource())
            {
                try
                {
                    await exporter.One(clip,a with{Name="Joined"},root,OutputKind.Working,info,
                        x=>{if(x.Stage.StartsWith("Verifying"))stopVerify.Cancel();},stopVerify.Token,consent:ReplaceConsent.Read(joinedPath));
                    throw new Exception("Expected cancellation during decode");
                }
                catch(OperationCanceledException){check(preserved.SequenceEqual(File.ReadAllBytes(joinedPath)),"Cancel verification protects previous export");}
            }
            try
            {
                await exporter.One(clip,a with{Name="Joined"},root,OutputKind.Working,info,
                    x=>{if(x.Stage.StartsWith("Verifying") && x.Fraction==0) File.WriteAllText(Directory.GetFiles(root,".vcs-*.partial").Single(),"invalid");},default,consent:ReplaceConsent.Read(joinedPath));
                throw new Exception("Corrupt candidate published");
            }
            catch(IOException){check(preserved.SequenceEqual(File.ReadAllBytes(joinedPath)),"Corrupt replacement fails full verification");}

            using(var abort=new CancellationTokenSource())
            {
                try
                {
                    await exporter.One(clip,a with{Name="Joined"},root,OutputKind.Working,info,_=>abort.Cancel(),abort.Token,consent:ReplaceConsent.Read(joinedPath));
                    throw new Exception("Cancellation expected");
                }
                catch(OperationCanceledException){check(preserved.SequenceEqual(File.ReadAllBytes(joinedPath)),"Canceled replacement retains original");}
            }
            var stale=ReplaceConsent.Read(joinedPath);
            File.AppendAllText(joinedPath,"changed");
            try{await exporter.One(clip,a with{Name="Joined"},root,OutputKind.Working,info,_=>{},default,consent:stale);throw new Exception("Consent stale");}
            catch(IOException){check(new FileInfo(joinedPath).Length>preserved.Length,"Changed export cannot be replaced");}
            string gap=await exporter.One(clip,new("Gap",1,13),root,OutputKind.Working,info,_=>{},default);
            check(gap.Contains("Review sync"),"Detect ten-second audio discontinuity inside range");
            try{await exporter.One(clip,a,root,OutputKind.Working,info,_=>{},default);throw new Exception("Overwrite");}
            catch(IOException){check(true,"Never overwrite existing game");}
            using var cancel=new CancellationTokenSource();
            try{await exporter.One(clip,new("Cancel",0,1),root,OutputKind.Working,info,_=>cancel.Cancel(),cancel.Token);throw new Exception("Cancellation");}
            catch(OperationCanceledException){check(!Directory.GetFiles(root,"*.partial").Any()&&!File.Exists(Path.Combine(root,"Cancel.mkv")),"Cancel without publishing");}
            if((await tools.Run(ff,["-hide_banner","-encoders"],default)).Contains("libsvtav1"))
            {
                string duplicate=Path.Combine(root,"duplicate.mkv");
                await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=size=180x120:rate=30000/1001:duration=3",
                    "-f","lavfi","-i","sine=sample_rate=48000:duration=3","-vf","setfield=tff,setpts='if(eq(mod(N,10),3),PTS-1,PTS)'",
                    "-fps_mode","passthrough","-c:v","ffv1","-g","1","-c:a","pcm_s16le",duplicate],default);
                var df=new FileInfo(duplicate);
                var repeated=new Clip(df.Name,duplicate,df.Length,df.LastWriteTime);
                await exporter.One(repeated,new("Trimmed",0,3),root,OutputKind.Working,info,_=>{},default);
                async Task<string> VideoPts(string input) => await tools.Run(probe,["-v","error","-select_streams","v:0","-show_entries","packet=pts","-of","csv=p=0",input],default);
                var pts=await VideoPts(duplicate);
                check(pts.Trim().Split('\n').Distinct().Count()<90 && pts==await VideoPts(Path.Combine(root,"Trimmed.mkv")),
                    "Repeated timestamps survive lossless MKV verification unchanged");
                updates.Clear();
                var warning=await exporter.One(repeated,new("Fixed",0,3),root,OutputKind.Software,info,updates.Add,default);
                check(updates.Any(x=>x.Stage.Contains("NVDEC")) && updates.Last().Fraction==1,"AV1 tries NVDEC and completes verification");
                check(updates.Any(x=>x.Stage=="Encoding" && x.Fraction==1) && updates.Any(x=>x.Stage.Contains("timing") && x.Fraction==null),"Encoding and timing stages");
                var times=await tools.Run(probe,["-v","quiet","-select_streams","v:0","-show_entries","packet=dts","-of","csv=p=0",Path.Combine(root,"Fixed.mp4")],default);
                var stamps=times.Split((char[])null!,StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray();
                check(stamps.Length==180 && stamps.Zip(stamps.Skip(1)).All(x=>x.First<x.Second),"Duplicate source timestamps produce 180 strictly increasing AV1 DTS");
                check(warning=="","Normalized AV1 stays aligned with continuous audio");
                foreach(var style in new[]{mask,locked,crop})
                {
                    var trial=a with{Name=style.Edge.ToString(),Custom=style};
                    await exporter.One(clip,trial,root,OutputKind.Software,info,_=>{},default);
                    var file=RangeExport.Destination(root,trial,OutputKind.Software);
                    var actual=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",file],default)).Frame;
                    var expected=Edges.Resolve(style,info.Frame).Output;
                    check(actual.Width==expected.Width && actual.Height==expected.Height && Math.Abs(actual.Aspect-expected.Aspect)<.001,"AV1 geometry "+style.Edge);
                }
                await exporter.One(clip,joined,root,OutputKind.Software,info,_=>{},default,join:[custom,a],finish:new(true,true,true,25));
                check(File.Exists(Path.Combine(root,"Joined.mp4")),"Joined restored AV1 with mixed crops, fades and normalized audio");
                var joinedInfo=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",Path.Combine(root,"Joined.mp4")],default));
                check(Math.Abs(joinedInfo.SourceRate-59.94)<.01 && Math.Abs(joinedInfo.Duration-2.8)<.1 && joinedInfo.Format.Contains("4:3"),"Joined NTSC preserves field rate, duration and aspect");
                var restored=a with{Name="Restored"};
                await exporter.One(clip,restored,root,OutputKind.Software,info,_=>{},default,look);
                var props=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",Path.Combine(root,"Restored.mp4")],default));
                check(props.Video.Contains("172 × 112") && props.Audio.Contains("AAC") && props.Format.Contains("59.94"),"Restored crop, field rate and audio decode");
                await exporter.One(clip,b,root,OutputKind.Software,info,_=>{},default);
                var result=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",Path.Combine(root,"Game 2.mp4")],default));
                check(result.Format.Contains("4:3"),"Anamorphic display ratio in MP4");
                check(result.Video.Contains("AV1") && result.Audio.Contains("AAC") && result.Format.Contains("59.94"),"Software AV1 field-rate export");
            }
            check(original.SequenceEqual(File.ReadAllBytes(path)),"Master remains byte identical");
        }
        finally {temp.Delete(true);}
    }
}
