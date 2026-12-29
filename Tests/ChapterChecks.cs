using Studio;

internal static class ChapterChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var mailbox=new LatestProgress<ExportProgress>();
        check(mailbox.Take()==null,"Progress mailbox initially empty");
        Task.Run(()=>{for(int i=0;i<10000;i++)mailbox.Publish(new("scan",i));}).GetAwaiter().GetResult();
        check(mailbox.Take()?.Fraction==9999&&mailbox.Take()==null,"Background progress coalesces to latest update without queuing all messages");
        const string json="""
        {"streams":[{"codec_type":"video","codec_name":"mpeg2video"}],"format":{"duration":"30.0"},
        "chapters":[{"id":8,"start_time":"0","end_time":"10","tags":{"TITLE":"Reel A"}},
          {"id":9,"start_time":"10","end_time":"20","tags":{"title":"Reel B"}},
          {"id":10,"start_time":"20","end_time":"35"},
          {"id":11,"start_time":"40","end_time":"50"},
          {"id":12,"start_time":"NaN","end_time":"60"}]}
        """;
        var info=PlaybackInfo.Parse(json);
        check(info.ChapterList.Length==4&&info.ChapterList[0].Title=="Reel A"&&info.ChapterList[1].Title=="Reel B",
            "Read chapter metadata and ignore invalid time");
        var playable=Chapters.Playable(info.ChapterList,info.Duration);
        check(playable.Length==3 && playable[2].End==30 && info.ChapterList[2].End==35,"Clamp only editor copies to playback duration");
        check(Chapters.Jump(playable,10.01,true)==20 && Chapters.Jump(playable,10.01,false)==0 &&
            Chapters.Jump(playable,17,false)==10 && Chapters.Jump(playable,0,false)==null && Chapters.Jump(playable,20,true)==null,
            "Navigate boundaries without repeating or wrapping");
        var existing=new[]{new Cut("Tape_Ch01",0,2){Bypass=true}};
        var separate=Chapters.AddRanges(existing,playable,new[]{playable[2],playable[0]},"Tape",30,false);
        check(separate.Count==3 && separate[0]==existing[0] && separate[1].Name=="Tape_Ch01_02" && separate[2].End==30,
            "Append selected chapters in timeline order, unique names, preserve old settings");
        var merged=Chapters.AddRanges(existing,playable,playable.Take(2),"Tape",30,true);
        check(merged.Count==2 && merged[1]==new Cut("Tape_Ch01-02",0,20),"Combine consecutive chapters in one range");
        check(!Chapters.Consecutive(playable,new[]{playable[0],playable[2]}),"Disjoint selection cannot merge");
        try{Chapters.AddRanges(existing,playable,new[]{playable[0],playable[2]},"Tape",30,true);throw new Exception("Expected rejection");}
        catch(InvalidDataException){check(true,"Reject merging disjoint chapters");}
        Chapters.Verify(playable,3,playable.Select(c=>c with{Start=c.Start+.04,End=c.End+.04}).ToArray(),3);
        check(true,"Allow small mux timestamp rounding");
        try{Chapters.Verify(playable,3,playable[..2],2);throw new Exception("Expected count rejection");}
        catch(InvalidDataException){check(true,"Detect missing output chapters");}
        try{Chapters.Verify(playable,3,playable.Select(c=>c with{Start=c.Start+.4}).ToArray(),3);throw new Exception("Expected timing rejection");}
        catch(InvalidDataException){check(true,"Detect incorrect output chapter timing");}
        var args=RangeExport.DvdProbeArgs("DVD",1,true);
        check(args[Array.IndexOf(args,"-preindex")+1]=="1","Verification reads indexed chapter timestamps");
        var clock=new ExportClock("test",30,_=>{});
        clock.Add("out_time_us=31000000");
        check(clock.MediaEnd==31,"Verification retains unclamped decoded media end");
        RangeExport.CheckDvdDuration(606.405,606.431);
        check(true,"Accept decoded duration with small mux rounding");
        try{RangeExport.CheckDvdDuration(610.867,606.431);throw new Exception("Expected duration rejection");}
        catch(InvalidDataException){check(true,"Reject a genuine decoded duration mismatch");}
    }
}
