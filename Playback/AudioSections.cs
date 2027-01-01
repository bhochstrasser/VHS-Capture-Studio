using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed record SoundSection(string Name,double In,double Out,string Mode,bool Enabled,AudioCleanup Filter)
{
    public string Policy {get;init;}="Override";
    public int Fade {get;init;}=50;
    public string[] Extra {get;init;}=[];
    internal static bool Same(SoundSection? a,SoundSection? b)=>
        a==null || b==null?a==null && b==null:a.Extra.SequenceEqual(b.Extra) && (a with{Extra=b.Extra})==b;
    // Global sections span the whole current recording; bounds are resolved at render time.
    internal static bool SameGlobal(SoundSection? a,SoundSection? b)=>
        a==null || b==null?a==null && b==null:Same(a with{In=b.In,Out=b.Out},b);
    internal bool Has(string mode)=>Mode==mode || Extra.Contains(mode);
    internal bool Python=>Policy!="Bypass" && Keys.Take(7).Any(Has);
    internal string ChainLabel=>string.Join(" → ",Extra.Prepend(Mode).Select(m=>Labels[Array.IndexOf(Keys,m)]));
    internal static readonly string[] Labels=["VHS hiss · gentle","VHS hiss · balanced","VHS hiss · strong",
        "Road · protect speech","Road · voice lift","Projector · 5 s","PA speech · reduce ringing",
        "FFmpeg · custom","Silence · instant","Silence · faded","Attenuate · −20 dB","Attenuate · −30 dB","Attenuate · −40 dB"];
    public override string ToString() => $"{(Enabled?"":"Off · ")}{Name} · {Transport.Clock(In)} – {Transport.Clock(Out)}\n{Policy}{(Policy=="Bypass"?"":" · "+ChainLabel)}";
    internal static readonly string[] Keys=["gentle","balanced","strong","road5","road8","periodic","pa","ffmpeg","mute","fade","quiet20","quiet30","quiet40"];
    internal static void Validate(SoundSection[] list,double duration)
    {
        double end=0;
        foreach(var item in list)
        {
            if(item==null || !Keys.Contains(item.Mode)||item.Filter==null||!double.IsFinite(item.In)||!double.IsFinite(item.Out)||
               item.In<end||item.Out-item.In<.0999999||item.Out>duration+.001)
                throw new InvalidDataException("Sections must be separate, within the movie and at least 0.1 s long.");
            item.Filter.ValidateNoise();
            if(item.Policy is not ("Stack" or "Override" or "Bypass") || item.Fade is not (10 or 50 or 100 or 250 or 500 or 1000))
                throw new InvalidDataException("Invalid section policy or fade.");
            if(item.Extra==null || item.Extra.Any(m=>!Keys.Take(8).Contains(m)) || item.Extra.Length>0 && Array.IndexOf(Keys,item.Mode)>=8)
                throw new InvalidDataException("Silence and attenuation must be standalone treatments.");
            if(item.Policy!="Bypass" && item.Has("periodic") && item.Out-item.In<14.9999999)throw new InvalidDataException("Select at least 15 seconds for projector detection.");
            end=item.Out;
        }
    }
}

internal sealed partial class RangeExport
{
    // Only edit a private PCM copy. Map video times to sample frames once.
    internal async Task Sections(Clip video,Clip input,SoundSection[] sections,string python,
        AudioAction action,string dest,double start,double length,int offset,Action<ExportProgress> report,CancellationToken token,SoundSection? global=null,Restoration? levels=null,ReplaceConsent? consent=null,bool forMp4=false,double? comparisonEnd=null)
    {
        SoundSection.Validate(sections,length);
        Edits.CheckSource(video); Edits.CheckSource(input);
        bool preview=action==AudioAction.Test;
        double previewEnd=comparisonEnd??Math.Min(length,start+30);
        if(comparisonEnd!=null && (!preview || forMp4 || !double.IsFinite(start) || !double.IsFinite(previewEnd) ||
            start<0 || previewEnd<=start || previewEnd>length+.001 || previewEnd-start>30.001))
            throw new InvalidDataException("Choose a valid audio-section comparison interval.");
        var jobs=sections.Where(a=>a.Enabled && (!preview || a.Out>start && a.In<previewEnd)).ToArray();
        if(global!=null)
        {
            global=global with{In=0,Out=length};
            SoundSection.Validate([global],length);
            jobs=[global,..jobs];
        }
        levels??=new Restoration();
        string map=new Restoration(Mapping:levels.Mapping).Audio();
        // Silence is authoritative: do not run section processors that can add noise.
        if(levels.Mapping==AudioMapping.Silence)jobs=[];
        string finish=levels.Mapping==AudioMapping.Silence?"":new Restoration(Gain:levels.Gain,Limiter:levels.Limiter,Eq:levels.Eq).Audio(sampleRate:48000);
        if(comparisonEnd==null && !forMp4 && jobs.Length==0 && map=="" && finish=="")throw new IOException("No enabled section here. Move to a section first.");
        if(consent!=null)consent.Check(dest);
        else if(File.Exists(dest))throw new IOException("Choose a new filename.");
        string dir=Path.GetDirectoryName(dest)!;
        CheckSpace(dir);
        string work=Directory.CreateDirectory(Path.Combine(dir,".vcs-"+Guid.NewGuid().ToString("N"))).FullName;
        string wave=Path.Combine(work,"track.wav"), raw=Path.Combine(work,"section.pcm");
        try
        {
            double context=comparisonEnd!=null || jobs.Any(a=>a.Has("periodic"))?16:3;
            double window=preview?Math.Max(0,Math.Floor(start-context-offset/1000d)):0;
            double span=preview?(comparisonEnd??(start+30))+context-window-offset/1000d:length;
            if(span<=0)throw new IOException("Preview precedes the audio track.");
            string stage=preview?"Preparing preview audio":"Preparing full audio track";
            report(new(stage));
            var clock=new ExportClock(stage,span,report);
            double seek=window+(input.FullPath==video.FullPath?Math.Max(0,offset/1000d):0);
            string[] slice=preview && window>0?["-ss",Seconds(seek)]:[];
            string[] limit=preview?["-t",Seconds(span)]:[];
            if(length>21000)throw new IOException("Audio sections support up to 5 h 50 min.");
            await Execute(ffmpeg,["-v","error","-nostdin","-xerror","-n","-progress","pipe:1",..slice,"-i",input.FullPath,..limit,
                "-map","0:a:0","-af",map==""?"anull":map,"-ar","48000","-ac","2","-c:a","pcm_s16le","-map_metadata","-1","-rf64","never",wave],clock.Add,token,true);
            long origin,frames;
            using(var reader=new BinaryReader(File.OpenRead(wave)))
            {
                var file=reader.BaseStream;file.Position=12;
                while(true)
                {
                    uint id=reader.ReadUInt32(),size=reader.ReadUInt32();
                    if(id==0x61746164)
                    {
                        if(size%4!=0 || file.Position+size>file.Length)throw new IOException("Invalid WAV size.");
                        origin=file.Position;frames=size/4;break;
                    }
                    file.Position+=size+(size&1);
                }
            }
            if(!preview && Math.Abs(frames/48000.0+offset/1000d-length)>.25)
                throw new IOException("Use a full-length track matching this video within 250 ms.");
            long Absolute(double time)=>(long)Math.Round((time-window)*48000)-48L*offset;
            long Frame(double time)=>Math.Clamp(Absolute(time),0,frames);
            string original=Path.Combine(work,"original.wav");
            if(global!=null && jobs.Skip(1).Any(a=>a.Policy!="Stack"))File.Copy(wave,original);
            double Weight(SoundSection a)=>Math.Max(0,Frame(a.Out)-Frame(a.In));
            double total=Math.Max(1,jobs.Sum(Weight)),done=0;
            int number=0;
            foreach(var job in jobs)
            {
              number++;
              double size=Weight(job);
              int passes=job.Policy=="Bypass"?1:1+job.Extra.Length;
              for(int step=0;step<passes;step++)
              {
                var item=step==0?job:job with{Mode=job.Extra[step-1],Policy="Stack",Extra=[]};
                void Progress(double value)
                {
                    double part=(step+value)/passes;
                    report(new($"Restoring {job.Name} ({number}/{jobs.Length}) · overall {(done+size*part)/total:P0}",part));
                }
                token.ThrowIfCancellationRequested();
                long first=Frame(item.In),count=Frame(item.Out)-first;
                bool whole=ReferenceEquals(item,global);
                if(whole){first=0;count=frames;}
                bool bypass=item.Policy=="Bypass";
                bool silence=!bypass && Array.IndexOf(SoundSection.Keys,item.Mode)>=8;
                if(bypass && global==null)continue;
                string source=!whole && global!=null && item.Policy!="Stack"?original:wave;
                if(count<480 && preview)continue;
                if(count<480)throw new IOException("Section falls outside the audio track.");
                Progress(0);
                if(!bypass && !silence && item.Mode=="ffmpeg")
                {
                    string chain=item.Filter.Chain(48000);
                    if(chain=="")throw new IOException("Select filters in Audio restoration before saving a section.");
                    await Execute(ffmpeg,["-v","error","-nostdin","-xerror","-n","-i",source,"-af",
                        $"atrim=start_sample={first}:end_sample={first+count},asetpts=N/SR/TB,{chain},apad,atrim=end_sample={count}",
                        "-f","s16le",raw],_=>{},token,true);
                }
                else if(!bypass && !silence)
                    await Execute(python,["-I",Path.Combine(AppContext.BaseDirectory,"AudioWorker.py"),item.Mode,source,raw,
                        first.ToString(),count.ToString()],line=>{
                            if(int.TryParse(line,out var pct))Progress(pct/100d);
                        },token);
                using(var data=bypass || silence ? (source==wave?null:File.OpenRead(source)):File.OpenRead(raw))
                using(var track=File.Open(wave,FileMode.Open,FileAccess.ReadWrite))
                {
                    if(data!=null && (bypass || silence))data.Position=origin+first*4;
                    else if(data!=null && data.Length!=count*4)throw new IOException("Restoration changed the sample count.");
                    track.Position=origin+first*4;
                    byte[] block=new byte[192000],old=new byte[192000];
                    for(long pos=0;pos<count;pos+=48000)
                    {
                        token.ThrowIfCancellationRequested();
                        int bytes=(int)Math.Min(count-pos,48000)*4;
                        if(data!=null)data.ReadExactly(block,0,bytes);
                        else {track.ReadExactly(block,0,bytes);track.Position-=bytes;}
                        if(silence)
                        {
                            double floor=item.Mode switch{"quiet20"=>.1,"quiet30"=>.0316227766,"quiet40"=>.01,_=>0};
                            long fade=item.Mode=="mute"?0:Math.Min(48L*(floor>0?10:item.Fade),(Absolute(item.Out)-Absolute(item.In))/2);
                            for(int i=0;i<bytes;i+=2)
                            {
                                long j=first+pos+i/4;
                                long distance=Math.Min(j-Absolute(item.In),Absolute(item.Out)-1-j);
                                double gain=distance>=fade?floor:floor+(1-floor)*(.5+.5*Math.Cos(Math.PI*distance/fade));
                                BitConverter.TryWriteBytes(block.AsSpan(i,2),(short)Math.Round(BitConverter.ToInt16(block,i)*gain));
                            }
                        }
                        else if(!whole && !bypass && (pos==0||pos+48000>count-960))
                        {
                            track.ReadExactly(old,0,bytes);track.Position-=bytes;
                            for(int i=0;i<bytes;i+=2)
                            {
                                long j=pos+i/4;
                                double mix=Math.Min(1,Math.Min(first+j-Absolute(item.In),Absolute(item.Out)-first-1-j)/960d);
                                if(mix>=1)continue;
                                short sample=(short)Math.Round(BitConverter.ToInt16(old,i)*(1-mix)+BitConverter.ToInt16(block,i)*mix);
                                BitConverter.TryWriteBytes(block.AsSpan(i,2),sample);
                            }
                        }
                        track.Write(block,0,bytes);
                    }
                }
                File.Delete(raw);
                Progress(1);
              }
              done+=size;
            }
            if(finish!="")
            {
                report(new("Applying gain and peak limiter"));
                string adjusted=Path.Combine(work,"levels.wav");
                await Execute(ffmpeg,["-v","error","-nostdin","-xerror","-n","-i",wave,"-af",
                    $"{finish},apad,atrim=end_sample={frames}","-c:a","pcm_s16le","-rf64","never",adjusted],_=>{},token,true);
                wave=adjusted;
            }
            Edits.CheckSource(video); Edits.CheckSource(input);
            var f=new FileInfo(wave);
            var replacement=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
            if(comparisonEnd!=null)
            {
                // Both A and B use the same decoded context, 48 kHz PCM and
                // exact video-time sample interval, including offset padding.
                long totalSamples=(long)Math.Round((previewEnd-start)*48000);
                long skip=Absolute(start);
                if(skip>=frames || skip+totalSamples<=0)throw new IOException("The input audio does not overlap this interval.");
                string align=skip<0?$"adelay={-skip}S:all=1":$"atrim=start_sample={skip}";
                await Execute(ffmpeg,["-v","error","-nostdin","-xerror","-n","-i",replacement.FullPath,
                    "-map","0:a:0","-af",$"{align},apad,atrim=end_sample={totalSamples},asetpts=N/SR/TB",
                    "-c:a","pcm_s16le","-rf64","never",dest],_=>{},token,true);
            }
            else if(forMp4)await AlignPrimary(replacement,dest,offset,length,report,token);
            else await AudioFile(action,video,replacement,dest,start,length,offset,consent,report,token,windowStart:window);
        }
        finally {try{Directory.Delete(work,true);}catch(Exception ex){log(ex.Message);}}
    }
}
