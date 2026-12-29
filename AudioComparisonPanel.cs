using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private async void CompareCompleteAudio(object sender,RoutedEventArgs e)
    {
        if(exporting!=null||movieClip is not Clip clip||!movieReady||sourceSound is not {Rate:>0} source)return;
        double scroll=AudioToolView.VerticalOffset;
        double start=position,end=Math.Min(VideoDuration,start+30);
        string scope=EqRange?(RangeMappingInherited?"Selected range · recording mapping":"Selected range"):"Recording defaults";
        Restoration look;
        AudioCleanup cleanup=CleanupSettings;
        try
        {
            if(EqRange)
            {
                if(!EqRangeReady)throw new IOException("Save or select a video range before comparing range restoration.");
                start=position>=pointIn&&position<RangeEnd?position:pointIn;
                end=Math.Min(RangeEnd,start+30);
            }
            if(end<=start)throw new IOException("Move the playhead before the end of the interval.");
            look=(EqRange?EffectiveLook:recordingLook) with{Eq=EqProfile.Normalize(ReadEq())};
            _=AudioComparison.Chain(look,cleanup,source.Rate);
        }
        catch(Exception ex){DraftPreviewStatus.Text=ex.Message;return;}
        CancelPreviewRange();
        CancelEqAudition();
        StopWave();
        PauseMovie(true);
        string path=Path.Combine(Path.GetTempPath(),"VCS-AB-"+Guid.NewGuid().ToString("N")+".mkv");
        using var job=new CancellationTokenSource();
        bool ready=false;
        try
        {
            var writer=new RangeExport(SoundTool("ffmpeg"),SoundTool("ffprobe"),App.Log);
            exporting=job;
            TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=EditorTabs.IsEnabled=AudioActions.IsEnabled=false;
            ExportFooter.Visibility=Visibility.Visible;
            CancelExport.IsEnabled=true;
            ExportFile.Text="Complete audio comparison";
            ExportElapsed.Text="";
            DraftPreviewStatus.Text="Preparing A/B audio…";
            ShowStage(new("Rendering same interval"));
            IProgress<ExportProgress> progress=new Progress<ExportProgress>(s=>{
                if(exporting==job&&!job.IsCancellationRequested)ShowStage(s);
            });
            await Task.Run(()=>writer.CompareAudio(clip,path,start,end,look,cleanup,progress.Report,job.Token));
            job.Token.ThrowIfCancellationRequested();
            ready=true;
        }
        catch(OperationCanceledException){DraftPreviewStatus.Text="Preview canceled.";}
        catch(Exception ex){App.Log(ex.ToString());DraftPreviewStatus.Text=ex.Message;}
        finally
        {
            if(exporting==job)
            {
                exporting=null;
                ExportFooter.Visibility=Visibility.Collapsed;
                ExportBar.IsIndeterminate=false;
                TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=EditorTabs.IsEnabled=AudioActions.IsEnabled=true;
                SoundState();
                UpdateLayout();
                AudioToolView.ScrollToVerticalOffset(scroll);
            }
        }
        try
        {
            if(ready)
            {
                DraftPreviewStatus.Text="Comparing original and complete draft chain.";
                await ListenComparison(path,scope,start,end,look,cleanup);
                DraftPreviewStatus.Text="Comparison closed. No settings changed.";
            }
        }
        catch(Exception ex){App.Log(ex.ToString());DraftPreviewStatus.Text=ex.Message;}
        finally
        {
            try{File.Delete(path);}catch(Exception ex){App.Log(ex.Message);}
            UpdateLayout();
            AudioToolView.ScrollToVerticalOffset(scroll);
        }
    }

    // One mpv instance, one clock, two synchronized PCM tracks. The actual
    // selected track is observed rather than assuming the switch succeeded.
    private async Task ListenComparison(string path,string scope,double start,double end,Restoration look,AudioCleanup cleanup)
    {
        using var session=new MpvSession(App.Log);
        var dialog=new Window{Title="VHS Capture Studio · Complete audio A/B",Owner=this,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,SizeToContent=SizeToContent.Height,
            Width=470,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,FontSize=14,
            Background=Background,Foreground=Foreground};
        foreach(string key in new[]{"CanvasBrush","Surface","Ink","Muted","Accent","OnAccent","ButtonBrush"})
            dialog.Resources[key]=FindResource(key);
        var panel=new StackPanel{Margin=new Thickness(20)};
        dialog.Content=panel;
        TextBlock Line(string value,double size=14)
        {
            var label=new TextBlock{Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
            label.Foreground=Foreground;panel.Children.Add(label);return label;
        }
        Line("Compare original and complete restoration",18).FontWeight=FontWeights.SemiBold;
        Line(scope+" · "+Transport.Clock(start)+" – "+Transport.Clock(end),12);
        string chain=look.Mapping==AudioMapping.Silence?"Silence audio":
            MappingNames[(int)look.Mapping]+(look.Eq?.Active==true?" → EQ":"")+
            (cleanup.Active?" → "+cleanup.Label:"")+(look.Gain!=0?$" → {look.Gain:+0.0;-0.0} dB":"")+(look.Limiter?" → limiter":"");
        Line("B: "+chain,12);
        Line("A and B share a looping sample interval. Switching does not restart it. Draft preview only; no settings are saved.",12);
        if(prefs.PlayerMuted)Line("VCS is muted. Close and unmute the main player to listen.",12);
        var status=Line("Opening preview…");
        var clock=Line("00:00:00 / "+ElapsedClock(end-start),12);
        var buttons=new UniformGrid{Columns=2,Margin=new Thickness(0,2,0,8)};
        panel.Children.Add(buttons);
        Button Make(Panel host,string title,Action click)
        {
            var button=new Button{Content=title,Margin=new Thickness(2),Padding=new Thickness(8)};
            button.Style=(Style)FindResource(typeof(Button));
            button.Click+=(_,_)=>click();host.Children.Add(button);return button;
        }
        var a=Make(buttons,"A · Original",()=>session.Send("set_property","aid",1));
        var b=Make(buttons,"B · Complete",()=>session.Send("set_property","aid",2));
        var actions=new UniformGrid{Columns=3};panel.Children.Add(actions);
        bool pausedNow=false,closed=false;
        var play=Make(actions,"Pause",()=>session.Send("set_property","pause",!pausedNow));
        var replay=Make(actions,"Replay",()=>session.Send("seek",0,"absolute+exact"));
        Make(actions,"Close",()=>dialog.Close());
        a.IsEnabled=b.IsEnabled=play.IsEnabled=replay.IsEnabled=false;
        session.Message+=message=>Dispatcher.BeginInvoke(new Action(()=>{
            if(closed)return;
            if(message.TryGetProperty("event",out var ev)&&ev.GetString()=="property-change"&&
               message.TryGetProperty("name",out var key)&&message.TryGetProperty("data",out var data))
            {
                switch(key.GetString())
                {
                    case "aid":
                        if(data.ToString() is "1" or "2")
                        {
                            bool original=data.ToString()=="1";
                            status.Text=original?"Listening to A · Original":"Listening to B · Complete restoration";
                            a.Style=(Style)FindResource(original?"Primary":(object)typeof(Button));
                            b.Style=(Style)FindResource(original?(object)typeof(Button):"Primary");
                            a.IsEnabled=b.IsEnabled=play.IsEnabled=replay.IsEnabled=true;
                        }
                        break;
                    case "pause":
                        if(data.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                        {pausedNow=data.GetBoolean();play.Content=pausedNow?"Play":"Pause";}
                        break;
                    case "time-pos":
                        if(data.ValueKind==System.Text.Json.JsonValueKind.Number&&data.TryGetDouble(out double seconds))
                            clock.Text=ElapsedClock(seconds)+" / "+ElapsedClock(end-start);
                        break;
                }
            }
            else if(message.TryGetProperty("error",out var error)&&error.GetString()!="success")
                status.Text="mpv: "+error.GetString();
        }));
        session.Send("observe_property",20,"aid");
        Task? runner=null;
        Exception? failed=null;
        async Task Run()
        {
            try{await session.Run(prefs.MpvPath,0,path,prefs.PlayerVolume,prefs.PlayerMuted,audioOnly:true);}
            catch(Exception ex)
            {
                failed=ex;
                if(!closed)
                {
                    status.Text="Preview unavailable: "+ex.Message;
                    a.IsEnabled=b.IsEnabled=play.IsEnabled=replay.IsEnabled=false;
                }
            }
        }
        dialog.Loaded+=(_,_)=>runner=Run();
        dialog.Closed+=(_,_)=>{closed=true;session.Dispose();};
        dialog.ShowDialog();
        if(runner!=null)await runner;
        if(failed!=null)throw new IOException("Audio comparison unavailable: "+failed.Message,failed);
    }
}
