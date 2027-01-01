using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Studio;

internal sealed partial class RangeExport
{
    internal bool KeepOriginalAudio {get;init;}
    internal const string RestoredTitle="Restored Audio", OriginalTitle="Original Audio";
    private sealed record AudioStream(string Codec,string Title,string Handler,bool Default);
    private async Task<AudioStream[]> AudioStreams(string path,CancellationToken token)
    {
        string data=await new MediaTools(log).Run(probe,["-v","error","-select_streams","a",
            "-show_entries","stream=codec_name:stream_tags=title,handler_name:stream_disposition=default","-of","json","-i",path],token);
        using var doc=JsonDocument.Parse(data);
        string Get(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(k,out var val)?val.ToString():"";
        return doc.RootElement.GetProperty("streams").EnumerateArray().Select(x=>{
            x.TryGetProperty("tags",out var tags); x.TryGetProperty("disposition",out var flags);
            return new AudioStream(Get(x,"codec_name"),Get(tags,"title"),Get(tags,"handler_name"),Get(flags,"default")=="1");
        }).ToArray();
    }
    private async Task<int> OriginalAudioIndex(string path,CancellationToken token)
    {
        var tracks=await AudioStreams(path,token);
        if(tracks.Length==0)return -1;
        // Only recognize a named original in a VCS-style restored/original pair.
        bool Named(AudioStream a,string name)=>string.Equals(a.Title,name,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.Handler,name,StringComparison.OrdinalIgnoreCase);
        if(Named(tracks[0],RestoredTitle))
            for(int i=1;i<tracks.Length;i++)if(Named(tracks[i],OriginalTitle))return i;
        return 0;
    }
    internal static void LabelDualAudio(List<string> args,bool mp4)
    {
        args.AddRange(["-metadata:s:a:0","title="+RestoredTitle,"-metadata:s:a:1","title="+OriginalTitle,
            "-disposition:a:0","default","-disposition:a:1","0"]);
        if(mp4)args.AddRange(["-metadata:s:a:0","handler_name="+RestoredTitle,"-metadata:s:a:1","handler_name="+OriginalTitle]);
    }
    private async Task VerifyDualAudio(string path,string? originalCodec,CancellationToken token)
    {
        var a=await AudioStreams(path,token);
        if(a.Length!=2 || !a[0].Default || a[1].Default ||
            !(a[0].Title==RestoredTitle || a[0].Handler==RestoredTitle) ||
            !(a[1].Title==OriginalTitle || a[1].Handler==OriginalTitle) ||
            (originalCodec!=null && a[1].Codec!=originalCodec))
            throw new InvalidDataException("Dual audio track verification failed.");
    }
}
