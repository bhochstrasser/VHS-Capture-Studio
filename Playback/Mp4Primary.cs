using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed partial class RangeExport
{
    internal string? PrimaryWave {get;set;}

    // Align once on the video timeline before any range seeks, including reordered joins.
    internal async Task AlignPrimary(Clip input,string dest,int offset,double duration,
        Action<ExportProgress> report,CancellationToken token)
    {
        Edits.CheckSource(input);
        if(!double.IsFinite(duration) || duration<=0 || Math.Abs((long)offset)>60000 ||
            offset/1000d>=duration)
            throw new InvalidDataException("Check the primary audio duration and offset.");
        const string stage="Aligning MP4 audio";
        report(new(stage));
        var clock=new ExportClock(stage,duration,report);
        string adjust=offset<0?$"atrim=start_sample={-48L*offset}":$"adelay={offset}:all=1";
        long samples=checked((long)Math.Round(duration*48000));
        string filter=$"aresample=48000,{adjust},apad,atrim=end_sample={samples},asetpts=N/SR/TB";
        await Execute(ffmpeg,["-nostdin","-v","error","-xerror","-n","-progress","pipe:1","-i",input.FullPath,
            "-map","0:a:0","-af",filter,"-ar","48000","-c:a","pcm_s16le","-rf64","auto","-f","wav",dest],clock.Add,token,true);
        Edits.CheckSource(input);
    }
}
