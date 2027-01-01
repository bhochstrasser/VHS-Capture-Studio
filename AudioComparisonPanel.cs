using System;
using System.IO;
using System.Linq;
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
        string chain=look.Mapping==AudioMapping.Silence?"Silence audio":
            MappingNames[(int)look.Mapping]+(look.Eq?.Active==true?" → EQ":"")+
            (cleanup.Active?" → "+cleanup.Label:"")+(look.Gain!=0?$" → {look.Gain:+0.0;-0.0} dB":"")+(look.Limiter?" → limiter":"");
        await RunAudioComparison(DraftPreviewStatus,scope,start,end,"Original","Complete restoration",
            "B: "+chain,(writer,path,progress,token)=>writer.CompareAudio(clip,path,start,end,look,cleanup,progress,token));
    }

    private void RefreshSectionComparison()
    {
        if(CompareSection==null)return;
        CompareSection.IsEnabled=audioToolsActive && movieReady && !sectionLocked && !editReadFailed &&
            !ProjectBusy && sourceSound!=null && (SectionBase.SelectedIndex==1?replacementSound is {Rate:>0}:sourceSound.Rate>0);
    }

    private async void CompareSectionAudio(object sender,RoutedEventArgs e)
    {
        if(!CompareSection.IsEnabled || movieClip is not Clip clip || sourceSound is not TrackInfo source)return;
        try
        {
            var draft=ReadSectionDraft();
            var plan=sectionPlan.Where((_,i)=>i!=SectionList.SelectedIndex).Append(draft).OrderBy(a=>a.In).ToArray();
            SoundSection.Validate(plan,VideoDuration);
            if(!draft.Enabled)throw new IOException("Enable this section to compare its draft restoration.");
            var levels=recordingLook;
            if(MasterGain.Value!=levels.Gain || MasterMap.SelectedIndex!=(int)levels.Mapping || (MasterLimit.IsChecked==true)!=levels.Limiter)
                throw new IOException("Apply recording levels before comparing.");
            var global=globalSound;
            if(GlobalPreset.SelectedIndex!=(global==null?0:Array.IndexOf(SoundSection.Keys,global.Mode)+1))
                throw new IOException("Apply the global preset first.");
            if(levels.Mapping!=AudioMapping.Silence && (draft.Python || global?.Python==true) && !File.Exists(audioPython))
                throw new IOException("Choose Python in Settings → Python setup first.");
            Clip input=clip;
            int offset=source.Offset;
            double length=VideoDuration;
            if(SectionBase.SelectedIndex==1)
            {
                if(ReplaceRange || waveFile==null || replacementSound==null ||
                    !int.TryParse(WaveOffset.Text,out offset) || Math.Abs((long)offset)>60000)
                    throw new IOException("Choose Entire video and a matching WAV with a valid offset below.");
                if(Math.Abs(replacementSound.Duration+offset/1000d-length)>.25)
                    throw new IOException("The WAV must match the full video within 250 ms including offset.");
                input=waveFile;
            }
            // Start inside the section even if the video playhead is elsewhere.
            double start=position>=draft.In && position<draft.Out-.001?position:draft.In;
            double end=Math.Min(draft.Out,start+30);
            bool matched=SectionMatchAB.IsChecked==true;
            string baseline=matched?"Without section":"Original input";
            string scope=draft.Name+" · "+(input==clip?"Original recording":"Chosen WAV");
            string summary=(matched?"A: saved recording mapping, EQ, levels and global preset, without this section.":"A: unprocessed input.")+
                "\nB: "+draft.Policy+(draft.Policy=="Bypass"?"":" · "+draft.ChainLabel)+
                " · saved recording mapping, EQ, levels and global preset as applicable.";
            string interpreter=audioPython;
            await RunAudioComparison(SectionABStatus,scope,start,end,baseline,"Draft section",summary,
                (writer,path,progress,token)=>writer.CompareSection(clip,input,draft,interpreter,path,start,end,length,offset,global,levels,matched,progress,token));
        }
        catch(FormatException){SectionABStatus.Text="Use hh:mm:ss.fff for both times.";}
        catch(Exception ex){SectionABStatus.Text=ex.Message;App.Log(ex.ToString());}
    }

    private async Task RunAudioComparison(TextBlock feedback,string scope,double start,double end,string aLabel,string bLabel,string summary,
        Func<RangeExport,string,Action<ExportProgress>,CancellationToken,Task> render)
    {
        double scroll=AudioToolView.VerticalOffset;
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
            feedback.Text="Preparing A/B audio…";
            ShowStage(new("Rendering same interval"));
            IProgress<ExportProgress> progress=new Progress<ExportProgress>(s=>{
                if(exporting==job&&!job.IsCancellationRequested)ShowStage(s);
            });
            await Task.Run(()=>render(writer,path,progress.Report,job.Token));
            job.Token.ThrowIfCancellationRequested();
            ready=true;
        }
        catch(OperationCanceledException){feedback.Text="Preview canceled.";}
        catch(Exception ex){App.Log(ex.ToString());feedback.Text=ex.Message;}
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
                feedback.Text="Comparing synchronized audio samples.";
                await ListenComparison(path,scope,start,end,aLabel,bLabel,summary);
                feedback.Text="Comparison closed. No settings changed.";
            }
        }
        catch(Exception ex){App.Log(ex.ToString());feedback.Text=ex.Message;}
        finally
        {
            try{File.Delete(path);}catch(Exception ex){App.Log(ex.Message);}
            UpdateLayout();
            AudioToolView.ScrollToVerticalOffset(scroll);
        }
    }

    // One mpv instance, one clock, two synchronized PCM tracks. The actual
    // selected track is observed rather than assuming the switch succeeded.
    private async Task ListenComparison(string path,string scope,double start,double end,string aLabel,string bLabel,string summary)
    {
        using var session=new MpvSession(App.Log);
        var dialog=new Window{Title="VHS Capture Studio · Audio A/B",Owner=this,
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
        Line("Compare audio restoration",18).FontWeight=FontWeights.SemiBold;
        Line(scope+" · "+Transport.Clock(start)+" – "+Transport.Clock(end),12);
        Line(summary,12);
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
        var a=Make(buttons,"A · "+aLabel,()=>session.Send("set_property","aid",1));
        var b=Make(buttons,"B · "+bLabel,()=>session.Send("set_property","aid",2));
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
                            status.Text=original?"Listening to A · "+aLabel:"Listening to B · "+bLabel;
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
