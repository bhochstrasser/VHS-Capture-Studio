using Studio;

internal static class DvdChecks
{
    internal static void Run(Action<bool,string> check,string temp)
    {
        string root=Path.Combine(temp,"Family DVD"),content=Path.Combine(root,"VIDEO_TS");
        Directory.CreateDirectory(content);
        string ifo=Path.Combine(content,"VIDEO_TS.IFO");
        File.WriteAllText(ifo,"test metadata");
        var source=DvdSource.Open(content);
        check(source.PathName==root && !source.IsIso && DvdSource.Open(root).PathName==root,"DVD root and VIDEO_TS normalize identically");
        var flat=Path.Combine(temp,"Flat DVD");Directory.CreateDirectory(flat);
        File.WriteAllText(Path.Combine(flat,"VIDEO_TS.IFO"),"test metadata");
        check(DvdSource.Open(flat).PathName==flat,"Flat DVD backup supported");
        var iso=Path.Combine(temp,"Family disk.ISO");File.WriteAllText(iso,"test fixture");
        check(DvdSource.Open(iso).IsIso,"ISO source accepted case-insensitively");
        check(source.Destination(temp,3)==Path.Combine(temp,"Family DVD-Title03.mkv"),"Deterministic separate title filename");
        try { source.Destination(content,1);throw new Exception("expected original DVD guard"); }
        catch(IOException){check(true,"Protect original DVD directory");}
        try { DvdSource.Open(temp);throw new Exception("expected non-DVD rejection"); }
        catch(InvalidDataException){check(true,"Reject folder without VIDEO_TS.IFO");}
        File.AppendAllText(ifo," changed");
        try { source.Check();throw new Exception("expected source change rejection"); }
        catch(IOException){check(true,"Reject DVD changed since scan");}
        var probe=RangeExport.DvdProbeArgs(root,4);
        check(probe.Contains(root)&&probe.Contains("dvdvideo")&&probe.Contains("4")&&probe.Contains("-show_chapters"),"Probe selects logical title, not VOB file");
        var copy=RangeExport.DvdCopyArgs(root,4,"output.partial");
        check(copy.Contains("copy")&&copy.Contains("-map_chapters")&&copy.Contains("0:a?")&&copy.Contains("-preindex")&&
            copy[Array.IndexOf(copy,"-preindex")+1]=="1"&&copy.Contains("-n"),"DVD remux preindexes chapters and preserves streams");
        check(RangeExport.DvdEndOfTitles("[dvdvideo @ x] Title 5 not found",5)&&!RangeExport.DvdEndOfTitles("Title 5 has invalid headers",5)&&
            !RangeExport.DvdEndOfTitles("Title 15 not found",5),"Enumeration stops only at genuine title limit");
        check(RangeExport.DvdCapability("Demuxer dvdvideo [DVD-Video]\n-title\n-preindex")&&!RangeExport.DvdCapability("Unknown format"),"DVD capability detection");
        var title=DvdTitle.Parse(4,"""{"streams":[{"codec_type":"video","codec_name":"mpeg2video"},{"codec_type":"audio","codec_name":"ac3"}],"chapters":[{"id":0},{"id":1}],"format":{"duration":"100.125"}}""");
        check(title.Number==4&&title.Chapters==2&&title.Duration==100.125&&title.Streams.Audio.Length==1,"Title metadata and chapter count");
        check(source.Destination(temp,3,true)==Path.Combine(temp,"Family DVD-Title03-source-errors.mkv"),"Recovered output explicitly labeled");
        const string opening="[in#0 @ x] libdvdread: Could not open X: with libdvdcss.";
        const string damaged="[mpeg2video @ x] ac-tex damaged at 0 5";
        const string corrupt="[vist#0:0/mpeg2video @ x] corrupt decoded frame";
        string diagnostic=opening+"\n"+damaged+"\n"+corrupt;
        check(DvdRecovery.KnownDamage(diagnostic)&&!DvdRecovery.KnownDamage(opening)&&
            !DvdRecovery.KnownDamage(diagnostic+"\nInput/output error"),"Recover only known MPEG-2 decoder damage");
        check(RangeExport.MediaFailureMessage(diagnostic,1).Contains("ac-tex damaged")&&
            !RangeExport.MediaFailureMessage(diagnostic,1).Contains("libdvdread"),"Expose decoder error, not preliminary DVD diagnostics");
        DvdRecovery.CheckDiagnostics(diagnostic,true,true);
        try{DvdRecovery.CheckDiagnostics(diagnostic,false,true);throw new Exception("Expected strict error");}
        catch(InvalidDataException){check(true,"Strict diagnostics never accept known corruption");}
        string hash=new string('a',64),hash2=new string('b',64);
        var hashes=DvdRecovery.ParseHashes(new[]{$"0,v,SHA256={hash}",$"1,a,SHA256={hash2}"},1);
        DvdRecovery.CompareHashes(hashes,hashes.ToArray());
        check(hashes.Length==2,"Independent compressed stream hashes include every mapped track");
        try{DvdRecovery.CompareHashes(hashes,new[]{hash,hash});throw new Exception("Expected mismatch");}
        catch(InvalidDataException){check(true,"Reject a single changed audio stream");}
        try{DvdRecovery.ParseHashes(new[]{$"0,v,SHA256={hash}"},1);throw new Exception("Expected missing track");}
        catch(InvalidDataException){check(true,"Reject missing hashes");}
        try{DvdRecovery.ParseHashes(new[]{"0,v,SHA256=e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"},0);throw new Exception("Expected empty stream");}
        catch(InvalidDataException){check(true,"Reject empty compressed stream");}
        const string v2="""
        #format: stream checksums
        #version: 2
        #hash: SHA256
        #extradata 0,                             164, 967dd5a3596322fdf42c6dcb13d0d8737bb5cd55784087ce214b4f52a4166088
        #software: Lavf63.16.100
        #tb 0: 1/90000
        #media_type 0: video
        #codec_id 0: mpeg2video
        #dimensions 0: 720x480
        #sar 0: 8/9
        #tb 1: 1/90000
        #media_type 1: audio
        #codec_id 1: ac3
        #sample_rate 1: 48000
        #channel_layout_name 1: stereo
        #stream#, size, hash
        0,  1773511762, d5bc38642625df747d6c78a52e9837e7a1484072facdc88c21efafbe97436c77, S=1,       40, 0cc380383dcff0b20e777e0aa1c67ffd41ccf5094d33d3c0d7fbded5ae48e48a
        1,    86348544, 229172f8d1bab4a5c462b6bc009e6c09c7a6522f86c1732116b010155ce4e80b
        """;
        var newer=DvdRecovery.ParseHashes(DvdRecovery.Lines(v2),1);
        check(newer.Length==2&&newer[0].StartsWith("1773511762:d5bc")&&newer[1].StartsWith("86348544:2291"),
            "Parse actual FFmpeg 9.1 v2 DVD stream checksum report");
        var remux=v2.Replace("1/90000","1/1000").Replace(", S=1,       40, 0cc380383dcff0b20e777e0aa1c67ffd41ccf5094d33d3c0d7fbded5ae48e48a","");
        DvdRecovery.CompareHashes(newer,DvdRecovery.ParseHashes(DvdRecovery.Lines(remux),1));
        check(true,"Container timebase and side-data differences do not affect payload verification");
        try{DvdRecovery.CompareHashes(newer,DvdRecovery.ParseHashes(DvdRecovery.Lines(v2.Replace("1773511762","1773511763")),1));throw new Exception("Expected size mismatch");}
        catch(InvalidDataException){check(true,"Reject v2 payload byte count mismatch");}
        try{DvdRecovery.CompareHashes(newer,DvdRecovery.ParseHashes(DvdRecovery.Lines(v2.Replace("967dd5a3596322fdf42c6dcb13d0d8737bb5cd55784087ce214b4f52a4166088",hash)),1));throw new Exception("Expected codec data mismatch");}
        catch(InvalidDataException){check(true,"Reject v2 codec initialization mismatch");}
        try{DvdRecovery.ParseHashes(DvdRecovery.Lines(v2.Replace("#version: 2","#version: 3")),1);throw new Exception("Expected version rejection");}
        catch(InvalidDataException){check(true,"Reject unknown checksum format");}
        try{DvdRecovery.ParseHashes(DvdRecovery.Lines(v2.Replace("#media_type 1: audio","#media_type 1: video")),1);throw new Exception("Expected type rejection");}
        catch(InvalidDataException){check(true,"Reject unexpected stream type");}
        var hashArgs=RangeExport.DvdHashArgs(RangeExport.DvdInput(root,1,false));
        check(hashArgs.Contains("-xerror")&&hashArgs.Contains("streamhash")&&hashArgs.Contains("sha256")&&hashArgs.Contains("copy"),"Hash compressed streams without decoder or relaxed input errors");
        var tolerant=RangeExport.RecoveryDecodeArgs(new[]{"-i","test.mkv"});
        check(!tolerant.Contains("-xerror")&&tolerant.Contains("passthrough")&&tolerant.Contains("null"),"Recovery decode is read-only and permits concealment");
    }
}
