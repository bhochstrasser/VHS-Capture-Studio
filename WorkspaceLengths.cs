using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

public partial class MainWindow
{
    private readonly LengthCache lengths = new();
    private async Task LoadLengths(List<Clip> clips,CancellationToken token)
    {
        if(clips.Count==0)return;
        string summary=Summary.Text;
        string? folder=prefs.ToolFolder;
        double total=0;
        int known=0;
        var pending = new Queue<Clip>(clips);
        async Task Worker()
        {
            while(pending.TryDequeue(out var clip))
            {
                token.ThrowIfCancellationRequested();
                double seconds=lengths.Get(clip);
                if(seconds<=0)
                {
                    try
                    {
                        var info=await Task.Run(()=>PlaybackInfo.Read(tools,folder,clip.FullPath,token,inspectFields:false),token);
                        seconds=info.Duration;
                        lengths.Store(clip,seconds);
                    }
                    catch(Exception ex) when(!token.IsCancellationRequested) {App.Log("Duration unavailable: "+ex.Message);}
                }
                token.ThrowIfCancellationRequested();
                clip.SetDuration(seconds);
                if(seconds>0){known++; total+=seconds;}
            }
        }
        await Task.WhenAll(Worker(),Worker());
        token.ThrowIfCancellationRequested();
        Summary.Text=summary+"   ·   "+LengthCache.Display(total)+(known<clips.Count ? $" ({known}/{clips.Count} known)" : "");
        Summary.ToolTip=Summary.Text;
    }
}
