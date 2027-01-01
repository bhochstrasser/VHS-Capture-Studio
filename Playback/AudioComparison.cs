using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

// Offline comparison, not an export or a change to the saved restoration.
internal static class AudioComparison
{
    internal static string Chain(Restoration look,AudioCleanup cleanup,int rate)
    {
        return (look with{Cleanup=cleanup}).Audio(sampleRate:rate,includeCleanup:true);
    }
    internal static string Graph(Restoration look,AudioCleanup cleanup,int rate,int channels,long samples)
    {
        if(rate<=0||channels is <1 or >2||samples<=0)throw new InvalidDataException("No valid audio interval.");
        string chain=Chain(look,cleanup,rate);
        string extent=$"apad,atrim=end_sample={samples},asetpts=N/SR/TB";
        string originalLayout=channels==1?"mono":"stereo";
        string draftLayout=look.StereoMapping?"stereo":originalLayout;
        // Make the layout explicit before splitting: otherwise FFmpeg may
        // negotiate a stereo input for both branches when B contains pan.
        string Format(string layout)=>$"aformat=sample_fmts=flt:sample_rates={rate}:channel_layouts={layout}";
        return $"[0:a:0]aresample=async=1:first_pts=0,{Format(originalLayout)},{extent},asplit=2[a][draft];"+
            $"[draft]{(chain.Length==0?"anull":chain)},{Format(draftLayout)},{extent}[b]";
    }
}

internal sealed partial class RangeExport
{
    internal async Task CompareSection(Clip video,Clip input,SoundSection draft,string python,string dest,
        double start,double end,double length,int offset,SoundSection? global,Restoration levels,bool matched,
        Action<ExportProgress> report,CancellationToken token)
    {
        SoundSection.Validate([draft],length);
        if(!draft.Enabled || !double.IsFinite(start) || !double.IsFinite(end) || start<draft.In ||
            end>draft.Out+.000001 || end<=start || end-start>30.001)
            throw new InvalidDataException("Choose an enabled section and a sample interval inside it.");
        if(Math.Abs((long)offset)>60000 || MatchesSource(video.FullPath,dest) ||
            MatchesSource(input.FullPath,dest) || File.Exists(dest))
            throw new IOException("Check the input offset and choose a new comparison file.");
        string work=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dest)!,".vcs-ab-"+Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string a=Path.Combine(work,"a.wav"),b=Path.Combine(work,"b.wav");
            report(new("Rendering A · "+(matched?"Without section":"Original input")));
            await Sections(video,input,[],python,AudioAction.Test,a,start,length,offset,report,token,
                matched?global:null,matched?levels:new Restoration(),comparisonEnd:end);
            report(new("Rendering B · Draft section"));
            await Sections(video,input,[draft],python,AudioAction.Test,b,start,length,offset,report,token,
                global,levels,comparisonEnd:end);
            long samples=(long)Math.Round((end-start)*48000);
            foreach(string path in new[]{a,b})
            {
                var info=await TrackInfo.Read(probe,path,log,token);
                if(info.Rate!=48000 || info.Channels!=2 || Math.Abs(info.Duration*48000-samples)>1)
                    throw new IOException("Comparison tracks have different sample intervals.");
            }
            var clock=new ExportClock("Preparing synchronized comparison",end-start,report);
            await Execute(ffmpeg,["-nostdin","-v","error","-xerror","-n","-progress","pipe:1","-i",a,"-i",b,
                "-map","0:a:0","-map","1:a:0","-c:a","copy","-map_metadata","-1",
                "-metadata:s:a:0",matched?"title=A · Without section":"title=A · Original input",
                "-metadata:s:a:1","title=B · Draft section","-f","matroska",dest],clock.Add,token,true);
            if(!clock.Ended)throw new IOException("Comparison render did not finish.");
            var verify=new ExportClock("Verifying both preview tracks",end-start,report);
            await Execute(ffmpeg,["-nostdin","-v","error","-xerror","-progress","pipe:1","-i",dest,
                "-map","0:a:0","-map","0:a:1","-f","null","-"],verify.Add,token,true);
            if(!verify.Ended)throw new IOException("Comparison verification did not finish.");
            Edits.CheckSource(video);Edits.CheckSource(input);
        }
        catch{try{File.Delete(dest);}catch(IOException){}throw;}
        finally{try{Directory.Delete(work,true);}catch(Exception ex){log(ex.Message);}}
    }

    internal async Task CompareAudio(Clip source,string dest,double start,double end,Restoration look,AudioCleanup cleanup,
        Action<ExportProgress> report,CancellationToken token)
    {
        if(MatchesSource(source.FullPath,dest)||File.Exists(dest))throw new IOException("Choose a new temporary preview file.");
        Edits.CheckSource(source);
        var track=await TrackInfo.Read(probe,source.FullPath,log,token);
        if(track.Rate<=0||track.Channels is <1 or >2||!double.IsFinite(start)||!double.IsFinite(end)||
            start<0||end<=start||end-start>30.001||end>track.VideoLength+.25)
            throw new InvalidDataException("Select up to 30 seconds of mono/stereo source audio.");
        long samples=(long)Math.Round((end-start)*track.Rate);
        string graph=AudioComparison.Graph(look,cleanup,track.Rate,track.Channels,samples);
        var clock=new ExportClock("Rendering A/B audio",end-start,report);
        try
        {
            await Execute(ffmpeg,["-nostdin","-v","error","-xerror","-n","-progress","pipe:1",
                "-ss",Seconds(start),"-i",source.FullPath,"-filter_complex",graph,
                "-map","[a]","-map","[b]","-c:a","pcm_f32le","-map_metadata","-1","-map_chapters","-1",
                "-metadata:s:a:0","title=A · Original","-metadata:s:a:1","title=B · Complete restoration","-f","matroska",dest],
                clock.Add,token,true);
            if(!clock.Ended)throw new IOException("Preview render did not finish.");
            var verify=new ExportClock("Verifying both preview tracks",end-start,report);
            await Execute(ffmpeg,["-nostdin","-v","error","-xerror","-progress","pipe:1","-i",dest,
                "-map","0:a:0","-map","0:a:1","-f","null","-"],verify.Add,token,true);
            if(!verify.Ended)throw new IOException("Preview verification did not finish.");
            Edits.CheckSource(source);
        }
        catch{try{File.Delete(dest);}catch(IOException){}throw;}
    }
}
