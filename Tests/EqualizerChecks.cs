using Studio;
using System.Text.Json;

internal static class EqualizerChecks
{
    internal static void Run(Action<bool,string> check,string root)
    {
        var flat=EqProfile.Flat;
        var profile=flat with{B2=new(true,120,-18,8)};
        check(flat==EqProfile.Flat&&profile!=flat&&(profile with{B2=new(true,120,-18,8)})==profile,
            "EQ draft comparisons use band values rather than object identity");
        check((flat with{B1=flat.B1 with{Gain=-12}})!=flat,
            "Changes to disabled band settings are still saveable");
        var r=new Restoration(Gain:-2,Limiter:true,Mapping:AudioMapping.Right,Eq:profile);
        string filter=r.Audio(meter:true,sampleRate:48000);
        var a=r with{Eq=AudioMonitor.AuditionEq(profile,true)};
        var b=r with{Eq=AudioMonitor.AuditionEq(profile,false)};
        check(a.Mapping==b.Mapping&&a.Gain==b.Gain&&a.Limiter==b.Limiter&&
            !a.Audio().Contains("equalizer=")&&b.Audio().Contains("equalizer="),"A/B toggles EQ alone without changing mapping or levels");
        using var filterRequest=JsonDocument.Parse(MpvSession.EncodeAudioFilters("@vcs:lavfi=["+filter+"]",10001));
        check(MpvSession.IsAudioFilterRequest(filterRequest.RootElement)&&
            filterRequest.RootElement.GetProperty("command")[0].GetString()=="af"&&
            filterRequest.RootElement.GetProperty("request_id").GetInt64()==10001,"mpv audio filter request has correlated identifier");
        using var unrelated=JsonDocument.Parse("""{"request_id":701,"error":"success"}""");
        check(!MpvSession.IsAudioFilterRequest(unrelated.RootElement),"Filter acknowledgments do not consume meter replies");
        check(flat.Filter()==""&&EqProfile.Normalize(flat)==null&&new Restoration().Audio()=="","Flat EQ is neutral");
        check(filter.Contains("equalizer=f=120:width_type=q:width=8:g=-18:precision=f64")&&
            filter.IndexOf("pan=",StringComparison.Ordinal)<filter.IndexOf("equalizer=",StringComparison.Ordinal)&&
            filter.IndexOf("equalizer=",StringComparison.Ordinal)<filter.IndexOf("volume=",StringComparison.Ordinal)&&
            filter.IndexOf("volume=",StringComparison.Ordinal)<filter.IndexOf("alimiter=",StringComparison.Ordinal),
            "EQ uses typed FFmpeg biquads after channel mapping and before gain/limiting");
        check(Math.Abs(profile.Response(120,48000)+18)<.00001&&Math.Abs(profile.Response(1000,48000))<.05,
            "Narrow EQ response attenuates target and preserves distant frequencies");
        check((profile with{B2=profile.B2 with{Enabled=false}}).Filter()=="","Disabled EQ bands have no effect");
        var stacked=profile with{B3=new(true,120,-6,8)};
        check(Math.Abs(stacked.Response(120,48000)+24)<.0001,"Cascaded EQ magnitude response adds in dB");
        var old=JsonSerializer.Deserialize<Restoration>("{}")!;
        check(old.Eq==null&&old.Audio()=="","Legacy JSON is neutral without EQ");
        string path=Path.Combine(root,"Eq presets.json");
        Restoration.Save(path,new(){{"Noise test",r}});
        check(Restoration.Read(path)["Noise test"]==r,"EQ records survive persistence and value equality");
        bool rejected=false;
        try{(profile with{B1=new(true,17000,-8,1)}).Filter(32000);}catch(InvalidDataException){rejected=true;}
        check(rejected,"EQ rejects an active band at or above source Nyquist");
        rejected=false;
        try{(profile with{B1=new(true,200,double.NaN,1)}).Validate();}catch(InvalidDataException){rejected=true;}
        check(rejected,"EQ rejects non-finite parameters");
        var cut=new Cut("Eq range",0,1){Custom=r};
        var mp4=RangeExport.Arguments("source.mkv",cut,OutputKind.Software,false,"out.mp4",sampleRate:48000);
        var mkv=RangeExport.Arguments("source.mkv",cut,OutputKind.Working,false,"out.mkv",sampleRate:48000);
        check(mp4.Any(x=>x.Contains("equalizer=f=120"))&&!mkv.Any(x=>x.Contains("equalizer=")),
            "Restored MP4 receives EQ while lossless master ignores restoration");
        check((cut with{Bypass=true,Custom=null}).Effective(r).Audio()=="","Bypass excludes EQ");
    }
}
