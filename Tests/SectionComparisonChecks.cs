using Studio;

internal static class SectionComparisonChecks
{
    internal static async Task Run(Action<bool,string> check,string root)
    {
        string ff=Environment.GetEnvironmentVariable("VCS_TEST_FFMPEG")??"/usr/bin/ffmpeg";
        string probe=Path.Combine(Path.GetDirectoryName(ff)!,OperatingSystem.IsWindows()?"ffprobe.exe":"ffprobe");
        if(!File.Exists(ff)||!File.Exists(probe))
        {Console.WriteLine("SKIP media comparison tests: FFmpeg/FFprobe unavailable");return;}
        var tools=new MediaTools(Console.WriteLine);
        var writer=new RangeExport(ff,probe,Console.WriteLine);
        string src=Path.Combine(root,"Section-test.mkv"),wav=Path.Combine(root,"Section-test.wav");
        string tone="aevalsrc=0|0.3*sin(2*PI*216.8*t):s=48000:d=23";
        await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=size=64x48:rate=5:duration=23",
            "-f","lavfi","-i",tone,"-c:v","ffv1","-c:a","pcm_s16le",src],default);
        await tools.Run(ff,["-v","error","-f","lavfi","-i",tone,"-c:a","pcm_s16le",wav],default);
        static Clip GetClip(string path){var f=new FileInfo(path);return new(f.Name,f.FullName,f.Length,f.LastWriteTime);}
        var video=GetClip(src);var replacement=GetClip(wav);
        static string Hash(string path)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        string videoHash=Hash(src),wavHash=Hash(wav);
        var section=new SoundSection("Projector",18,20,"ffmpeg",true,new AudioCleanup(Projector:true));
        var levels=new Restoration(Mapping:AudioMapping.Right,Gain:-3);
        int number=0;
        async Task<short[][]> Render(Clip input,SoundSection draft,double start,double end,int offset,bool matched,SoundSection? global=null)
        {
            string dest=Path.Combine(root,"ab-"+(++number)+".mkv");
            await writer.CompareSection(video,input,draft,"",dest,start,end,23,offset,global,levels,matched,_=>{},default);
            var result=new short[2][];
            for(int i=0;i<2;i++)
            {
                string raw=dest+"."+i+".pcm";
                await tools.Run(ff,["-v","error","-i",dest,"-map","0:a:"+i,"-f","s16le",raw],default);
                var data=File.ReadAllBytes(raw);
                result[i]=new short[data.Length/2];Buffer.BlockCopy(data,0,result[i],0,data.Length);
            }
            check(result.All(t=>t.Length==2*(long)Math.Round((end-start)*48000)),"Both section A/B tracks have exact interval samples · "+number);
            return result;
        }
        static bool Mapped(short[] samples)=>Enumerable.Range(0,samples.Length/2).All(i=>samples[i*2]==samples[i*2+1]);
        static double Rms(short[] samples,int channel)=>Math.Sqrt(Enumerable.Range(4800,samples.Length/2-9600)
            .Average(i=>Math.Pow(samples[i*2+channel],2)));
        var same=await Render(video,section,18.25,19.75,0,true);
        check(Mapped(same[0]) && Mapped(same[1]),"Matched audio-section A/B retains identical right-to-both channel mapping");
        check(Rms(same[1],1)<Rms(same[0],1)*.5 && Rms(same[1],1)>100,"Draft projector filter suppresses test frequency independently of mapping");
        var rawPair=await Render(video,section,18.25,19.75,0,false);
        check(Rms(rawPair[0],0)==0 && Rms(rawPair[0],1)>100 && Mapped(rawPair[1]),"Unmatched A retains original stereo input; B uses saved mapping");
        check(same[1].SequenceEqual(rawPair[1]),"Choosing a baseline does not change B");
        var early=section with{In=0,Out=2,Mode="mute",Filter=new()};
        var shifted=await Render(replacement,early,0,1.5,50,true);
        check(shifted[0].Take(2400*2).All(s=>s==0) && shifted[0].Skip(2400*2).Any(s=>s!=0) &&
            shifted[1].All(s=>s==0),"Chosen WAV positive offset is padded; draft mute uses section timestamps");
        var advanced=await Render(replacement,section,18.25,19.75,-97,true);
        check(Mapped(advanced[0]) && Mapped(advanced[1]) && !advanced[0].SequenceEqual(same[0]),"Chosen WAV offset advances both synchronized tracks");
        var global=new SoundSection("Global",0,23,"ffmpeg",true,new AudioCleanup(Projector:true));
        var bypass=section with{Policy="Bypass"};
        var bypassed=await Render(video,bypass,18.25,19.75,0,true,global);
        check(Rms(bypassed[1],1)>Rms(bypassed[0],1)*2,"Bypass draft removes global filtering only inside the section");
        var shortPair=await Render(video,section,19.8,20,0,true);
        check(shortPair[0].Length==19200,"Short comparison stops exactly at section Out");
        string bad=Path.Combine(root,"bad-ab.mkv");
        try{await writer.CompareSection(video,video,section,"",bad,17,19,23,0,null,levels,true,_=>{},default);check(false,"Reject interval outside section");}
        catch(InvalidDataException){check(!File.Exists(bad),"Reject interval outside section without output");}
        check(Hash(src)==videoHash && Hash(wav)==wavHash && GetClip(src).Modified==video.Modified && GetClip(wav).Modified==replacement.Modified,"Section previews leave source and WAV unchanged");
        check(!Directory.EnumerateDirectories(root,".vcs-*").Any(),"Private comparison work directories cleaned");
    }
}
