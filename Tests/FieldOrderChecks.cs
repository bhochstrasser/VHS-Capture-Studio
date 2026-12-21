using Studio;

internal static class FieldOrderChecks
{
    internal static async Task Run(Action<bool,string> check, MediaTools tools, string ff, string probe, string root)
    {
        string folder=Path.GetDirectoryName(probe)!;
        if (OperatingSystem.IsLinux())
        {
            folder=root;
            File.CreateSymbolicLink(Path.Combine(root,"ffprobe.exe"),probe);
        }
        var encoders=await tools.Run(ff,["-hide_banner","-encoders"],default);
        foreach (bool top in new[]{true,false})
        {
            var field=top?"tff":"bff";
            var input=Path.Combine(root,field+".mkv");
            var method=top?"interleave_top":"interleave_bottom";
            await tools.Run(ff,["-v","error","-f","lavfi","-i","testsrc2=s=192x128:r=60000/1001:d=1",
                "-vf",$"tinterlace=mode={method},setfield={field}","-c:v","ffv1","-level","3","-g","1","-pix_fmt","yuv422p",input],default);
            var info=await PlaybackInfo.Read(tools,folder,input,default);
            check(info.Interlaced==true && info.Format.Contains(top?"Top field first":"Bottom field first"),
                field+" FFV1 Recording info agrees with known field order");
            var args=RangeExport.Arguments(input,new Cut("Test",0,1),OutputKind.Software,info.Interlaced,"test.mp4",audio:false);
            var filter=args[args.IndexOf("-vf")+1];
            async Task<string> Hash(string parity) => await tools.Run(ff,["-v","quiet","-i",input,
                "-vf",filter.Replace("parity=auto","parity="+parity),"-f","hash","-"],default);
            var auto=await Hash("auto");
            check(auto.StartsWith("SHA256=") && auto==await Hash(field) && auto!=await Hash(top?"bff":"tff"),
                field+" Auto export frames match explicit parity and differ from reversed parity");

            if (!encoders.Contains("libx264")) continue;
            foreach (bool join in new[]{false,true})
            {
                var name=field+(join?"-joined":"-single");
                var output=Path.Combine(root,name+".mp4");
                var options=new OutputSettings(VideoCodec.H264,1);
                var job=join
                    ? RangeExport.Joined(input,[new Cut("A",0,.5),new Cut("B",.5,1)],OutputKind.Software,info,output,new(),new(),options)
                    : RangeExport.Arguments(input,new Cut("Full",0,1),OutputKind.Software,info.Interlaced,output,audio:false,options:options);
                check(job.Any(a=>a.Contains("parity=auto")),name+" uses automatic parity");
                await tools.Run(ff,job.ToArray(),default);
                var result=await PlaybackInfo.Read(tools,folder,output,default);
                check(result.Interlaced==false && Math.Abs(result.SourceRate-60000d/1001)<.01 &&
                    Math.Abs(result.Duration-1)<.06,name+" encodes progressive 59.94 fps");
            }
        }
    }
}
