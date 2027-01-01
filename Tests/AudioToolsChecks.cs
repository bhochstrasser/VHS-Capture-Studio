using Studio;

internal static class AudioToolsChecks
{
    public static async Task Run(Action<bool,string> check,string root)
    {
        var partA=new SoundSection("Speech",1,2,"ffmpeg",true,new AudioCleanup(High:200));
        var partB=partA with{Name="Music",In=2,Out=3,Enabled=false};
        SoundSection.Validate([partA,partB],4);
        bool blocked=false;
        try{SoundSection.Validate([partA,partB with{In=1.5}],4);}
        catch(InvalidDataException){blocked=true;}
        check(blocked,"Overlapping audio sections are rejected");
        var lane=new ClipLane();
        short[] samples=[32767,0,32767,32767,0,-32768,-32768,-32768,0,32767];
        for(int i=0;i<samples.Length;i++)lane.Add(samples[i],i,100);
        lane.Finish();
        check(lane.Yellow.SequenceEqual(new[]{(0,0),(2,2),(9,9)}) && lane.Bins.Single()==(5,7),"Yellow singles and pairs, red triple and end flush");
        var c=new Clip("cache","source",1,DateTime.Now);
        var scan=new ClippingScan(5,9,48000,2);
        scan.Left.Bins.Add((10,12));scan.Left.Runs=1;scan.Right.Yellow.Add((120,121));
        var file=ScanCache.FileFor(root,c,5,9);
        ScanCache.Save(file,scan,default,Console.WriteLine);
        var cached=ScanCache.Load(file,5,9);
        check(cached!=null && cached.Left.Runs==1 && cached.Right.Yellow.Single()==(120,121) && new ClipNavigation(cached).Move(5,true).Time==5.1,"Scan cache preserves both colors and timing");
        check(ScanCache.Load(file,0,9)==null && file!=ScanCache.FileFor(root,c with{Bytes=2},5,9),"Cache invalidates changed source and bounds");
        File.WriteAllText(file,"corrupt");
        check(ScanCache.Load(file,5,9)==null,"Unreadable cache falls back to scan");
        var ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))return;
        string path=Path.Combine(root,"Audio tools.mkv");
        string wav=path+".wav",output=path+".new.mkv";
        var tools=new MediaTools(Console.WriteLine);
        var job=new RangeExport(ff,probe,Console.WriteLine);
        await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=144x96:r=25:d=4","-itsoffset","0.05","-f","lavfi","-i","sine=sample_rate=48000:duration=3.95","-vf","setfield=tff","-c:v","ffv1","-level","3","-c:a","pcm_s16le",path],default);
        static Clip ClipOf(string file){var f=new FileInfo(file);return new(f.Name,f.FullName,f.Length,f.LastWriteTime);}
        var source=ClipOf(path);
        var meta=await TrackInfo.Read(probe,path,Console.WriteLine,default);
        check(meta.Offset==50 && meta.Rate==48000 && meta.VideoLength==4,"Read original track delay");
        await job.AudioFile(AudioAction.Extract,source,null,wav,0,4,0,null,_=>{},default);
        var music=ClipOf(wav);
        var audio=await TrackInfo.Read(probe,wav,Console.WriteLine,default);
        check(Math.Abs(audio.Duration-3.95)<.001 && audio.Codec=="pcm_s16le","Whole WAV retains PCM and unpadded length");
        await job.AudioFile(AudioAction.Extract,source,null,wav+".wav",1,2.5,0,null,_=>{},default,true);
        check(Math.Abs((await TrackInfo.Read(probe,wav+".wav",Console.WriteLine,default)).Duration-1.5)<.001,"Extract current range");
        await job.AudioFile(AudioAction.Remux,source,music,output,0,4,50,null,_=>{},default);
        async Task<string> Hash(string file)=>await tools.Run(ff,["-v","error","-i",file,"-map","0:v:0","-c","copy","-f","hash","-"],default);
        string hash=await Hash(path);
        check(hash.Contains("SHA256=") && hash==await Hash(output),"Remux preserves video packet bytes");
        // Preserve the exact original stream while independently aligning restored audio.
        var dualJob=new RangeExport(ff,probe,Console.WriteLine){KeepOriginalAudio=true};
        string dual=path+".dual.mkv";
        await dualJob.AudioFile(AudioAction.Remux,source,music,dual,0,4,50,null,_=>{},default);
        async Task<string> AudioHash(string file,int index)=>await tools.Run(ff,
            ["-v","error","-i",file,"-map",$"0:a:{index}","-c","copy","-f","hash","-"],default);
        check(hash==await Hash(dual) && await AudioHash(path,0)==await AudioHash(dual,1),"Dual MKV copies both original video and original audio bytes");
        string dualAgain=path+".dual-again.mkv";
        await dualJob.AudioFile(AudioAction.Remux,ClipOf(dual),music,dualAgain,0,4,50,null,_=>{},default);
        check(await AudioHash(path,0)==await AudioHash(dualAgain,1),"Remuxing a dual MKV retains its original track, not restored track");
        var dualArgs=RangeExport.Arguments(dual,new Cut("Dual",0,4),OutputKind.Software,false,dual+".mp4",
            new Restoration(Mapping:AudioMapping.Silence),options:new OutputSettings(Codec:VideoCodec.H264,Speed:3),originalIndex:1);
        check(dualArgs.Contains("0:a:1") && dualArgs.Contains("-filter:a:0") && dualArgs.Contains("handler_name=Original Audio"),"MP4 maps original separately and isolates primary filters");
        var comparison=path+".ab.mkv";
        var eq=EqProfile.Flat with{B1=new EqBand(true,440,-12,2)};
        var compareLook=new Restoration(Mapping:AudioMapping.Right,Eq:eq,Gain:-3,Limiter:true);
        var compareCleanup=new AudioCleanup(Noise:12,NoiseFloor:-45,NoiseSmooth:8);
        string chain=AudioComparison.Chain(compareLook,compareCleanup,48000);
        check(chain.IndexOf("pan=",StringComparison.Ordinal)<chain.IndexOf("equalizer=",StringComparison.Ordinal)&&
              chain.IndexOf("equalizer=",StringComparison.Ordinal)<chain.IndexOf("afftdn=",StringComparison.Ordinal)&&
              chain.IndexOf("afftdn=",StringComparison.Ordinal)<chain.IndexOf("volume=-3dB",StringComparison.Ordinal),
              "Combined preview filter order");
        check(AudioComparison.Chain(compareLook with{Mapping=AudioMapping.Silence},compareCleanup,48000)=="volume=0","Silence dominates complete preview");
        var stored=compareLook with{Cleanup=compareCleanup};
        var storedPath=Path.Combine(root,"complete-restoration.json");
        Restoration.Save(storedPath,new(){{"Recording",stored}});
        check(Restoration.Read(storedPath)["Recording"]==stored &&
              stored.Audio(sampleRate:48000,includeCleanup:true)==chain &&
              !stored.Audio(sampleRate:48000).Contains("afftdn="),"Saved cleanup round-trip and export/A-B parity; live playback excludes cleanup");
        var range=new Cut("Cleanup test",0,4);
        var custom=range with{Custom=stored with{Cleanup=null}};
        var bypass=range with{Bypass=true};
        check(range.Effective(stored).Cleanup==compareCleanup && custom.Effective(stored).Cleanup==null &&
              bypass.Effective(stored).Cleanup==null,"Cleanup inheritance, custom Off and disabled restoration");
        check(RangeExport.Arguments(path,range,OutputKind.Software,false,path+".mp4",stored,sampleRate:48000).Contains(chain) &&
              !RangeExport.Arguments(path,range,OutputKind.Working,false,path+".lossless.mkv",stored,sampleRate:48000).Any(x=>x.Contains("afftdn=")),
              "Restored MP4 has complete chain; lossless MKV excludes it");
        string timed=path+".timed.mkv";
        await tools.Run(ff,["-v","error","-f","lavfi","-i","sine=sample_rate=48000:duration=1.037",
            "-af","asetpts=PTS+1488,"+compareCleanup.Chain(48000,preserveTimestamp:true),"-c:a","pcm_s16le",timed],default);
        string pack=await tools.Run(probe,["-v","error","-select_streams","a:0","-show_entries","packet=pts_time","-of","csv=p=0",timed],default);
        check(pack.TrimStart().StartsWith("0.031000"),"FFT delay compensation retains +31ms timestamp");
        string timedRaw=path+".timed.pcm";
        await tools.Run(ff,["-v","error","-i",timed,"-f","s16le",timedRaw],default);
        check(new FileInfo(timedRaw).Length==49776*2,"FFT delay compensation preserves exact sample count");
        await job.CompareAudio(source,comparison,1,2.5,compareLook,compareCleanup,_=>{},default);
        byte[][] pair=new byte[2][];
        for(int i=0;i<2;i++)
        {
            string dump=path+".ab"+i+".pcm";
            await tools.Run(ff,["-v","error","-i",comparison,"-map","0:a:"+i,"-f","s16le",dump],default);
            pair[i]=File.ReadAllBytes(dump);
        }
        check(pair[0].Length==72000*2 && pair[1].Length==72000*4 && pair[0].Any(x=>x!=0) && pair[1].Any(x=>x!=0),
            "Same 1.5-second A/B sample interval, mono original and stereo mapped draft");
        // Explicitly silent and inherited mapped/cleaned ranges must retain layout
        // and timing when joined, including a mono source expanded to stereo.
        string encoders=await tools.Run(ff,["-hide_banner","-encoders"],default);
        if(encoders.Contains("libx264"))
        {
            await tools.Run(ff,dualArgs.ToArray(),default);
            string layout=await tools.Run(probe,["-v","error","-select_streams","a","-show_entries",
                "stream=codec_name:stream_tags=handler_name:stream_disposition=default","-of","json",dual+".mp4"],default);
            using var layoutDoc=System.Text.Json.JsonDocument.Parse(layout);
            var tracks=layoutDoc.RootElement.GetProperty("streams");
            check(tracks.GetArrayLength()==2 &&
                tracks[0].GetProperty("disposition").GetProperty("default").GetInt32()==1 &&
                tracks[1].GetProperty("disposition").GetProperty("default").GetInt32()==0 &&
                tracks[1].GetProperty("tags").GetProperty("handler_name").GetString()=="Original Audio","Dual MP4 stream names and default");
            var dualInfo=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",dual],default));
            string staged=path+".primary.wav";
            await job.Sections(source,music,[partA with{Mode="mute"}],"",AudioAction.Extract,staged,0,4,50,_=>{},default,forMp4:true);
            var direct=new RangeExport(ff,probe,Console.WriteLine){PrimaryWave=staged,KeepOriginalAudio=true,
                PreferNvdec=false,Settings=new(VideoCodec.H264,3,Scan:ScanMode.Frame)};
            var inputInfo=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",path],default));
            foreach(bool reordered in new[]{false,true})
            {
                string name=reordered?"Reordered":"Direct";
                Cut[]? pieces=reordered?[new("Late",2,4),new("Early",0,2)]:null;
                await direct.One(source,new(name,0,4),root,OutputKind.Software,inputInfo,_=>{},default,
                    new(Mapping:AudioMapping.Silence),join:pieces);
                for(int n=0;n<2;n++)
                {
                    string directSamples=Path.Combine(root,name+n+".raw");
                    await tools.Run(ff,["-v","error","-i",Path.Combine(root,name+".mp4"),"-map","0:a:"+n,
                        "-ar","48000","-ac","1","-f","s16le",directSamples],default);
                    var directBytes=File.ReadAllBytes(directSamples);
                    bool Audible(int sec)=>Enumerable.Range(sec*48000+12000,12000).Any(i=>Math.Abs((int)BitConverter.ToInt16(directBytes,i*2))>500);
                    check(Audible(0) && Audible(reordered?3:1)==(n==1),"Saved mute follows source time, original retained · "+name+" track "+n);
                }
            }
            var cutsDual=new[]{new Cut("First",0,2),new Cut("Second",2,4)};
            foreach(bool cross in new[]{false,true})
            {
                string joinedDual=dual+(cross?".cross.mp4":".joined.mp4");
                var settings=new OutputSettings(Codec:VideoCodec.H264,Speed:3,Scan:ScanMode.Frame);
                var joinArgs=RangeExport.Joined(dual,cutsDual,OutputKind.Software,dualInfo,joinedDual,new(),
                    new Finishing(Between:cross ? .5 : 0,Cross:cross),settings,originalIndex:1);
                await tools.Run(ff,joinArgs.ToArray(),default);
                string trackCount=await tools.Run(probe,["-v","error","-select_streams","a","-show_entries","stream=codec_name","-of","csv=p=0",joinedDual],default);
                check(trackCount.Split('\n',StringSplitOptions.RemoveEmptyEntries).Length==2,"Joined dual MP4 "+cross);
            }
        }

        if(encoders.Contains("libx264"))
        {
            foreach(bool mono in new[]{false,true})
            {
                string input=Path.Combine(root,"join-clean-source-"+mono+".mkv");
                string tone=mono?"0.18*sin(2*PI*880*t)":"0.08*sin(2*PI*440*t)|0.18*sin(2*PI*880*t)+0.01*sin(2*PI*57*t)";
                await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=144x96:r=25:d=3",
                    "-f","lavfi","-i",$"aevalsrc={tone}:s=48000:d=3","-c:v","ffv1","-c:a","pcm_s16le",input],default);
                var info=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",input],default));
                Restoration clean=new Restoration(Mapping:AudioMapping.Right);
                Cut[] edits=[new Cut("Silent",0,1){Custom=stored with{Mapping=AudioMapping.Silence}},
                    new Cut("Restored",1,3){Custom=clean.AsRangeOverride() with{Eq=eq,Cleanup=compareCleanup}}];
                var args=RangeExport.Joined(input,edits,OutputKind.Software,info,input+".mp4",clean,new(),new OutputSettings(Codec:VideoCodec.H264,Speed:3));
                check(args.Any(x=>x.Contains("volume=0")&&x.Contains("pan=stereo|c0=c1|c1=c1")&&x.Contains("afftdn=")),
                    "Joined graph keeps silent and complete restored chains separate");
                await tools.Run(ff,args.ToArray(),default);
                var joinedInfo=PlaybackInfo.Parse(await tools.Run(probe,["-v","quiet","-show_streams","-show_format","-of","json",input+".mp4"],default));
                check(joinedInfo.AudioChannels==2&&Math.Abs(joinedInfo.Duration-3)<.08,"Joined restored MP4 duration and stereo layout "+mono);
                await tools.Run(ff,["-v","error","-i",input+".mp4","-map","0:a:0","-f","s16le",input+".pcm"],default);
                byte[] samples16=File.ReadAllBytes(input+".pcm");
                int L(int i)=>BitConverter.ToInt16(samples16,i*4);
                int R(int i)=>BitConverter.ToInt16(samples16,i*4+2);
                int quiet=Enumerable.Range(12000,24000).Max(i=>Math.Max(Math.Abs(L(i)),Math.Abs(R(i))));
                int peak=Enumerable.Range(72000,48000).Max(i=>Math.Abs(R(i)));
                int difference=Enumerable.Range(72000,48000).Max(i=>Math.Abs(L(i)-R(i)));
                check(samples16.Length>=48000*3*4&&quiet<10&&peak>300&&difference<peak*.05,
                    "Joined MP4 silence stays silent and restored right channel fills both channels "+mono);
                var working=RangeExport.Joined(input,edits,OutputKind.Working,info,input+".archive.mkv",clean,new());
                check(!working.Any(x=>x.Contains("volume=0")||x.Contains("afftdn=")||x.Contains("pan=")),
                    "Joined archival MKV keeps original audio");
            }
        }
        string sectionMovie=path+".sections.mkv";
        await job.Sections(source,music,[partA,partB],"",AudioAction.Remux,sectionMovie,0,4,50,_=>{},default);
        check(hash==await Hash(sectionMovie),"Restored sections preserve video bytes");
        async Task<byte[]> StereoBytes(string file,string leaf)
        {
            string dump=Path.Combine(root,leaf);
            await tools.Run(ff,["-v","error","-i",file,"-map","0:a","-ac","2","-f","s16le",dump],default);
            return File.ReadAllBytes(dump);
        }
        byte[] changedTrack=await StereoBytes(sectionMovie,"after.pcm"),baseTrack=await StereoBytes(output,"before.pcm");
        check(changedTrack.Length==4*192000 && changedTrack.Take(192000).SequenceEqual(baseTrack.Take(192000))
            && changedTrack.Skip(384000).SequenceEqual(baseTrack.Skip(384000)) && !changedTrack.SequenceEqual(baseTrack),
            "Only enabled audio changes, including source delay");
        var legacy=System.Text.Json.JsonSerializer.Deserialize<SoundSection>(
            """{"Name":"Old","In":1,"Out":2,"Mode":"strong","Enabled":true,"Filter":{}}""");
        check(legacy is {Policy:"Override",Fade:50},"Legacy section defaults");
        check(legacy!.Extra.Length==0,"Legacy sections load without additional filters");
        check(legacy.Filter.NoiseFloor==-45 && legacy.Filter.NoiseSmooth==0 && !legacy.Filter.TrackNoise,"Legacy noise defaults preserved");
        var noise=new AudioCleanup(Noise:12,NoiseFloor:-40,NoiseSmooth:8,TrackNoise:true);
        check(noise.Chain(48000).Contains("afftdn=nr=12:nf=-40:gs=8:tn=1") &&
            System.Text.Json.JsonSerializer.Deserialize<AudioCleanup>(System.Text.Json.JsonSerializer.Serialize(noise))==noise,
            "Broadband settings persist and reach FFmpeg");
        check(!(noise with{Noise=0}).Active && (noise with{Noise=0}).Chain(48000)=="","Disabled broadband emits no filter");
        try{(noise with{NoiseFloor=-81}).Chain(48000);check(false,"Invalid floor");}
        catch(InvalidDataException){check(true,"Invalid floor rejected");}
        var silenceMovie=path+".mapping-silence.mkv";
        await job.Sections(source,music,[partA],"",AudioAction.Remux,silenceMovie,0,4,50,_=>{},default,
            levels:new Restoration(Gain:12,Limiter:true,Mapping:AudioMapping.Silence));
        var silentTrack=await StereoBytes(silenceMovie,"mapping-silence.pcm");
        check(silentTrack.Length==baseTrack.Length && silentTrack.All(v=>v==0) && await Hash(silenceMovie)==hash,
            "Recording silence overrides section processing without changing video or duration");
        var stacked=partA with{Extra=["ffmpeg"]};
        var combined=path+".combined.mkv";
        await job.Sections(source,music,[stacked,partB with{Enabled=true,Mode="quiet20"}],"",
            AudioAction.Remux,combined,0,4,50,_=>{},default,levels:new Restoration(Gain:-2.5,Limiter:true,Mapping:AudioMapping.Left));
        var processed=await StereoBytes(combined,"combined.pcm");
        check(processed.Length==baseTrack.Length && await Hash(combined)==hash,"Stack, mapping and levels retain timing and video");
        static int Peak(byte[] track,int second)=>Enumerable.Range(second*48000+4800,38400)
            .Max(i=>Math.Abs((int)BitConverter.ToInt16(track,i*4)));
        check(Peak(processed,2)>0 && Peak(processed,2)<Peak(processed,0)*.12,"Static attenuation leaves quieter audio");
        SoundSection[] layers=[partA with{Policy="Bypass"},partB with{Enabled=true,Mode="mute"},
            partA with{In=3,Out=3.8,Policy="Stack",Mode="fade"}];
        var layered=path+".layered.mkv";
        await job.Sections(source,music,layers,"",AudioAction.Remux,layered,0,4,50,_=>{},default,partA);
        byte[] rendered=await StereoBytes(layered,"layered.pcm");
        check(rendered.Skip(192000).Take(192000).SequenceEqual(baseTrack.Skip(192000).Take(192000)),
            "Bypass restores the source through global filtering");
        check(rendered.Skip(384000).Take(192000).All(v=>v==0),"Instant silence");
        check(rendered.Skip(3*192000+9600).Take(134400).All(v=>v==0) &&
            rendered.Skip(3*192000).Take(9600).Any(v=>v!=0),"Faded silence has a ramp and silent center");
        var raw=Path.Combine(root,"delay.raw");
        await tools.Run(ff,["-v","error","-i",output,"-map","0:a","-f","s16le",raw],default);
        byte[] bytes=File.ReadAllBytes(raw);
        check(bytes.Length==384000 && bytes.Take(4800).All(x=>x==0) && bytes[4802]!=0,"Delay applied once");
        await job.AudioFile(AudioAction.Test,source,music,output+".mkv",1,4,-50,null,_=>{},default);
        check(File.Exists(output+".mkv"),"Sync test at playhead with negative offset");
        string silence=path+".quiet.wav";
        await tools.Run(ff,["-v","error","-f","lavfi","-i","anullsrc=r=44100:cl=stereo","-t","1.5",silence],default);
        async Task<byte[]> Render(string name,Clip audioClip,AudioPatch patch,int delay=0,double? playhead=null)
        {
            string result=path+name+".mkv";
            await job.AudioFile(playhead.HasValue?AudioAction.Test:AudioAction.Remux,source,audioClip,result,
                playhead??0,4,delay,null,_=>{},default,patch:patch);
            if(!playhead.HasValue)check(await Hash(result)==hash,name+" copies all video packets");
            await tools.Run(ff,["-v","error","-i",result,"-map","0:a","-f","s16le",result+".raw"],default);
            return File.ReadAllBytes(result+".raw");
        }
        var middle=new AudioPatch(1,2.5);
        var muted=await Render("middle",ClipOf(silence),middle);
        check(muted.Length==bytes.Length && muted[..96000].SequenceEqual(bytes[..96000]) &&
            muted[96000..240000].All(x=>x==0) && muted[240000..].SequenceEqual(bytes[240000..]),"Only middle changes, including with mismatched WAV format");
        var part=ClipOf(wav+".wav");
        var outer=await Render("outer",part,new(1,2.5,true));
        check(outer[..96000].All(x=>x==0) && outer[96000..240000].Any(x=>x!=0) && outer[240000..].All(x=>x==0),"Explicit silence outside range");
        var late=await Render("late",part,middle,100);
        check(late[96000..105600].All(x=>x==0) && late[105600..240000].SequenceEqual(outer[96000..230400]) &&
            late[240000..].SequenceEqual(bytes[240000..]),"Positive delay stops at Out");
        var early=await Render("early",part,middle,-100);
        check(early[96000..230400].SequenceEqual(outer[105600..240000]) && early[230400..240000].All(x=>x==0),"Advance pads inside range only");
        var preview=await Render("preview",part,middle,100,1.5);
        check(preview[..96000].SequenceEqual(late[144000..240000]),"Range sync test seeks relative to In");
        var projector=AudioCleanup.Presets[1].Settings;
        check(projector.Chain(48000)=="highpass=f=100,equalizer=f=216.8:t=h:w=12:g=-10","Exact projector treatment");
        check(new AudioCleanup().Chain(48000)=="","No default filtering");
        foreach(var preset in AudioCleanup.Presets.Skip(1).Append(("Combined",new AudioCleanup(80,12000,60,8,true,true,true,true))).Append(("Tracked noise",noise)))
        {
            string clean=path+preset.Item1+".wav";
            await job.AudioFile(AudioAction.Extract,source,music,clean,0,4,0,null,_=>{},default,cleanup:preset.Item2);
            var result=await TrackInfo.Read(probe,clean,Console.WriteLine,default);
            check(result.Rate==48000 && Math.Abs(result.Duration-audio.Duration)<.001,preset.Item1+" retains WAV timing");
        }
        string measured=await job.MeasureAudio(source,1,1.5,true,projector,_=>{},default);
        check(measured.Contains("LUFS") && measured.Contains("dBTP"),"Filtered range loudness");
        string patched=path+".filtered.mkv";
        await job.AudioFile(AudioAction.Remux,source,part,patched,0,4,0,null,_=>{},default,patch:middle,cleanup:projector);
        await tools.Run(ff,["-v","error","-i",patched,"-map","0:a","-f","s16le",patched+".raw"],default);
        var samplesOut=File.ReadAllBytes(patched+".raw");
        check(samplesOut[..96000].SequenceEqual(bytes[..96000]) && samplesOut[240000..].SequenceEqual(bytes[240000..]) &&
            !samplesOut[96000..240000].SequenceEqual(outer[96000..240000]) && await Hash(patched)==hash,"Filters affect only inserted audio");
        await job.AudioFile(AudioAction.Remux,source,music,patched+".mkv",0,4,50,null,_=>{},default,cleanup:projector);
        check(await Hash(patched+".mkv")==hash,"Filtered full remux copies video");
        await job.AudioFile(AudioAction.Test,source,music,patched+".test.mkv",1,4,50,null,_=>{},default,cleanup:projector);
        check(File.Exists(patched+".test.mkv"),"Filtered sync preview");
        try{await job.AudioFile(AudioAction.Remux,source,music,path,0,4,0,null,_=>{},default);check(false,"Source overwrite");}
        catch(IOException){check(true,"Audio tools protect original");}
        using var cancel=new CancellationTokenSource();
        try{await job.AudioFile(AudioAction.Remux,source,music,output,0,4,0,ReplaceConsent.Read(output),_=>cancel.Cancel(),cancel.Token);check(false,"Cancellation");}
        catch(OperationCanceledException){check(hash==await Hash(output),"Cancellation retains existing output");}
    }
}
