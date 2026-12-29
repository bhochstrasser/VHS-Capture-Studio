using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Studio;

public partial class MainWindow
{
    private CancellationTokenSource? waveformJob;
    private WaveformEnvelope? waveform;
    private double waveformStart,waveformSpan;
    private double lastWaveformTime=double.NaN;

    private void RefreshWaveformState()
    {
        if(!audioToolsActive)return;
        WaveformBuild.IsEnabled=waveformJob!=null||movieReady&&sourceSound is {Rate:>0,Channels:1 or 2}&&length>0&&exporting==null;
        if(waveformJob==null&&waveform==null&&(WaveformStatus.Text==""||WaveformStatus.Text=="Reading audio information…"||WaveformStatus.Text=="Generate the original audio waveform."))
            WaveformStatus.Text=sourceSound==null?"Reading audio information…":
                sourceSound.Rate<=0?"No source audio.":sourceSound.Channels is <1 or >2?"Waveform supports mono/stereo.":"Generate the original audio waveform.";
    }
    private void CancelWaveform(){waveformJob?.Cancel();}
    private void ResetWaveform()
    {
        CancelWaveform();waveformJob=null;waveform=null;lastWaveformTime=double.NaN;
        WaveformGraph.SetData(null);WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Collapsed;
        WaveformBuild.Content="Generate waveform";WaveformStatus.Text="";
        WaveformPanelBox.Visibility=Visibility.Collapsed;
    }
    private void ShowWaveform(bool show)
    {
        WaveformPanelBox.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show)CancelWaveform();
        else RefreshWaveformState();
    }
    private async void BuildWaveform(object sender,RoutedEventArgs e)
    {
        if(waveformJob!=null){CancelWaveform();return;}
        if(!audioToolsActive||!movieReady||movieClip is not Clip clip||sourceSound is not TrackInfo track||
            length<=0||exporting!=null)return;
        using var cts=new CancellationTokenSource();
        waveformJob=cts;
        waveform=null;WaveformGraph.SetData(null);
        WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Collapsed;
        WaveformBuild.Content="Cancel";WaveformStatus.Text="Decoding original audio…";
        double duration=length;
        var timer=Stopwatch.StartNew();
        var progress=new Progress<int>(p=>{if(waveformJob==cts&&!cts.IsCancellationRequested)
            WaveformStatus.Text=$"Generating waveform · {p}% · {timer.Elapsed.TotalSeconds:0.0} s";});
        try
        {
            string ff=SoundTool("ffmpeg");
            var result=await Task.Run(()=>WaveformEnvelope.Read(ff,clip,track,duration,App.Log,progress,cts.Token));
            if(waveformJob!=cts||cts.IsCancellationRequested||movieClip!=clip)return;
            waveform=result;waveformStart=0;waveformSpan=result.Duration;
            WaveformGraph.SetData(result);
            WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Visible;
            UpdateWaveformViewport();
            WaveformStatus.Text=$"{(result.Channels==2?"Stereo · L above / R below":"Mono")} · {result.FramesPerBin*1000d/result.Rate:0.#} ms peak bins · {timer.Elapsed.TotalSeconds:0.0} s";
        }
        catch(OperationCanceledException){if(waveformJob==cts)WaveformStatus.Text="Waveform canceled.";}
        catch(Exception ex){if(waveformJob==cts){WaveformStatus.Text=ex.Message;App.Log(ex.ToString());}}
        finally{if(waveformJob==cts){waveformJob=null;WaveformBuild.Content=waveform==null?"Generate waveform":"Regenerate";WaveformBuild.IsEnabled=movieReady&&exporting==null;}}
    }
    private double WaveformTime=>dragging?target:position;
    private void UpdateWaveformViewport()
    {
        if(waveform==null)return;
        waveformSpan=Math.Min(waveform.Duration,waveformSpan);
        waveformStart=WaveformViewport.ClampStart(waveform.Duration,waveformSpan,waveformStart);
        WaveformGraph.SetViewport(waveformStart,waveformStart+waveformSpan);
        WaveformWindow.Text=Transport.Clock(waveformStart)+" – "+Transport.Clock(waveformStart+waveformSpan);
        WaveformZoomOut.IsEnabled=waveformSpan<waveform.Duration;
        WaveformZoomIn.IsEnabled=waveformSpan>Math.Max(1,waveform.FramesPerBin/(double)waveform.Rate*20);
        WaveformPrevious.IsEnabled=waveformStart>0;
        WaveformNext.IsEnabled=waveformStart+waveformSpan<waveform.Duration-.001;
        WaveformFitRange.IsEnabled=WaveformViewport.TryRange(waveform.Duration,pointIn,pointOut,out _,out _);
        // A user may inspect another portion while paused. Do not snap back until time moves.
        lastWaveformTime=WaveformTime;
        WaveformGraph.SetPosition(Math.Clamp(lastWaveformTime,0,waveform.Duration),pointIn,pointOut);
    }
    private void WaveformNavigate(object sender,RoutedEventArgs e)
    {
        if(waveform==null)return;
        if(sender==WaveformPrevious)waveformStart-=waveformSpan*.8;
        else if(sender==WaveformNext)waveformStart+=waveformSpan*.8;
        else if(sender==WaveformFitRange)
        {
            if(!WaveformViewport.TryRange(waveform.Duration,pointIn,pointOut,out double start,out double span))return;
            waveformStart=start;waveformSpan=span;
        }
        else if(sender==WaveformFit){waveformStart=0;waveformSpan=waveform.Duration;}
        else
        {
            waveformSpan=WaveformViewport.Zoom(waveform.Duration,waveformSpan,
                Math.Max(1,waveform.FramesPerBin/(double)waveform.Rate*20),sender==WaveformZoomIn);
            waveformStart=WaveformViewport.Center(waveform.Duration,waveformSpan,WaveformTime);
        }
        UpdateWaveformViewport();
    }
    private void WaveformFollowChanged(object sender,RoutedEventArgs e)
    {
        if(waveform==null||WaveformFollow.IsChecked!=true)return;
        waveformStart=WaveformViewport.Follow(waveform.Duration,waveformSpan,waveformStart,WaveformTime);
        UpdateWaveformViewport();
    }
    private void WaveformClick(object sender,MouseButtonEventArgs e)
    {
        if(waveform==null||!movieReady||dragging||exporting!=null||WaveformGraph.ActualWidth<=0)return;
        double time=waveformStart+waveformSpan*Math.Clamp(e.GetPosition(WaveformGraph).X/WaveformGraph.ActualWidth,0,1);
        CancelShuttleReview();ResetMarkPosition();NormalShuttle();PauseMovie(true);
        atEnd=false;
        position=Math.Clamp(time,0,length);
        movie?.Send(Transport.Seek(position,true));
        DrawTimeline();e.Handled=true;
    }
    private void WaveformHover(object sender,MouseEventArgs e)
    {
        if(waveform!=null&&WaveformGraph.ActualWidth>0)
            WaveformGraph.ToolTip=Transport.Clock(waveformStart+waveformSpan*Math.Clamp(e.GetPosition(WaveformGraph).X/WaveformGraph.ActualWidth,0,1));
    }
    private void DrawWaveformHead()
    {
        if(!audioToolsActive||waveform==null)return;
        double time=WaveformTime;
        WaveformFitRange.IsEnabled=WaveformViewport.TryRange(waveform.Duration,pointIn,pointOut,out _,out _);
        if(WaveformFollow.IsChecked==true&&time!=lastWaveformTime)
        {
            double start=WaveformViewport.Follow(waveform.Duration,waveformSpan,waveformStart,time);
            if(start!=waveformStart)
            {
                waveformStart=start;UpdateWaveformViewport();return;
            }
        }
        lastWaveformTime=time;
        WaveformGraph.SetPosition(Math.Clamp(time,0,waveform.Duration),pointIn,pointOut);
    }
}
