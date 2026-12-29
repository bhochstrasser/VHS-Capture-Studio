using Studio;

internal static class MonitorViewportChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var recording=new Restoration(Gain:-3,Mapping:AudioMapping.Left,Limiter:true);
        var custom=new Restoration(Gain:2,Mapping:AudioMapping.Right);
        var neutral=new Restoration();
        string Monitor(AudioMonitorMode mode,Restoration effective,bool replacement=false)=>
            AudioMonitor.Select(mode,effective,recording,replacement).Audio();
        check(Monitor(AudioMonitorMode.CurrentEdit,custom)==custom.Audio(),"Audio Tools current edit uses range mapping/gain");
        check(Monitor(AudioMonitorMode.CurrentEdit,recording)==recording.Audio(),"Audio Tools inherited recording mapping/gain/limiter");
        check(Monitor(AudioMonitorMode.CurrentEdit,neutral)==""&&Monitor(AudioMonitorMode.Original,custom)=="",
            "Disabled restoration stays disabled; original monitor bypasses processing");
        check(Monitor(AudioMonitorMode.Recording,custom)==recording.Audio(),"Recording monitor ignores selected range override");
        check(Enum.GetValues<AudioMonitorMode>().All(mode=>Monitor(mode,custom,true)==""),"Replacement audition bypasses source audio filters");
        check(custom.Mapping==AudioMapping.Right&&recording.Mapping==AudioMapping.Left,"Monitoring does not mutate saved restoration");
        var linked=new Cut("Linked",0,1){Custom=custom.AsRangeOverride()};
        check(Monitor(AudioMonitorMode.CurrentEdit,linked.Effective(recording))==
              (custom with{Mapping=AudioMapping.Left}).Audio()&&
              Monitor(AudioMonitorMode.Original,linked.Effective(recording))=="",
              "Inherited mapping resolves in current-edit monitor; original bypass remains raw");
        check(WaveformViewport.Follow(100,20,30,40)==30,"Follow keeps viewport stationary while head is visible");
        check(WaveformViewport.Follow(100,20,30,51)==41&&WaveformViewport.Follow(100,20,30,29)==19,
            "Follow recenters after either edge is crossed");
        check(WaveformViewport.Follow(100,20,15,100.01)==80&&WaveformViewport.Follow(100,20,50,-1)==0,
            "Follow clamps at recording boundaries");
        check(WaveformViewport.Follow(100,100,0,50)==0,"Fit recording stays stationary");
        check(WaveformViewport.TryRange(100,22,51,out var start,out var span)&&start==22&&span==29,
            "Fit range uses exact marks, not power-of-two zoom steps");
        check(WaveformViewport.TryRange(100,99.75,100.1,out start,out span)&&start==99.75&&span==.25,
            "Fit range supports short spans and clamps to duration");
        check(!WaveformViewport.TryRange(100,50,40,out _,out _),"Fit range rejects reversed selection");
        check(WaveformViewport.Zoom(100,29,1,true)==14.5&&WaveformViewport.Zoom(100,29,1,false)==58
            &&WaveformViewport.Zoom(100,1.2,1,true)==1&&WaveformViewport.Zoom(100,60,1,false)==100,
            "Zoom from fitted range preserves proportional zoom and bounds");
        check(WaveformViewport.Center(100,10,1)==0&&WaveformViewport.Center(100,10,99)==90,
            "Zoom centered on playhead respects edges");
    }
}
