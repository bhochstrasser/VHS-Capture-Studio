using System.IO;
using System.Linq;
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

    private bool waveAttempted,checkingWaveCache;
    private int cacheGeneration;

    private void ShowCacheUsage(object sender,RoutedEventArgs e)
    {
        try
        {
            string root=WaveformEnvelope.CacheRoot;
            var entries=Directory.Exists(root)?new DirectoryInfo(root).GetFiles("*.vcswave"):Array.Empty<FileInfo>();
            WaveCacheUsage.Text=$"{root}\n{entries.Length} files · {entries.Sum(f=>f.Length)/1048576d:0.00} MiB";
        }
        catch(Exception ex){WaveCacheUsage.Text=ex.Message;}
    }

    private void ClearWaveCache(object sender,RoutedEventArgs e)
    {
        if(MessageBox.Show(this,"Clear all saved waveform previews? Recordings and edits are unaffected.",
            "Waveform cache",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        try
        {
            Interlocked.Increment(ref cacheGeneration);
            string root=WaveformEnvelope.CacheRoot;
            if(Directory.Exists(root))
                foreach(var file in Directory.GetFiles(root,"*.vcswave"))
                    if(Path.GetFileNameWithoutExtension(file).Length==64 &&
                       Path.GetFileNameWithoutExtension(file).All(Uri.IsHexDigit))File.Delete(file);
            ShowCacheUsage(sender,e);
        }
        catch(Exception ex){WaveCacheUsage.Text=ex.Message;}
    }

    private void RefreshWaveformState()
    {
        if(!audioToolsActive)return;
        WaveformBuild.IsEnabled=waveformJob!=null||movieReady&&sourceSound is {Rate:>0,Channels:1 or 2}&&length>0&&exporting==null;
        if(waveformJob==null&&waveform==null&&(WaveformStatus.Text==""||WaveformStatus.Text=="Reading audio information…"||WaveformStatus.Text=="Generate the original audio waveform."))
            WaveformStatus.Text=sourceSound==null?"Reading audio information…":
                sourceSound.Rate<=0?"No source audio.":sourceSound.Channels is <1 or >2?"Waveform supports mono/stereo.":"Generate the original audio waveform.";
        if(!waveAttempted && waveform==null && waveformJob==null && WaveformBuild.IsEnabled)
            RunWaveform(cacheOnly:true);
    }
    private void CancelWaveform(){waveformJob?.Cancel();}
    private void ResetWaveform()
    {
        CancelWaveform();waveAttempted=false;waveformJob=null;waveform=null;lastWaveformTime=double.NaN;
        WaveformGraph.SetData(null);WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Collapsed;
        WaveformBuild.Content="Generate waveform";WaveformStatus.Text="";WaveformZoomLabel.Text="1×";
        WaveformPanelBox.Visibility=Visibility.Collapsed;
    }
    private void ShowWaveform(bool show)
    {
        WaveformPanelBox.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show){if(!checkingWaveCache)CancelWaveform();}
        else RefreshWaveformState();
    }
    private void BuildWaveform(object sender,RoutedEventArgs e)=>RunWaveform(cacheOnly:false);

    private async void RunWaveform(bool cacheOnly)
    {
        if(waveformJob!=null){CancelWaveform();return;}
        if(!audioToolsActive||!movieReady||movieClip is not Clip clip||sourceSound is not TrackInfo track||
            length<=0||exporting!=null)return;
        using var cts=new CancellationTokenSource();
        bool force=waveform!=null;
        waveAttempted=true;checkingWaveCache=cacheOnly;
        int generation=Volatile.Read(ref cacheGeneration);
        waveformJob=cts;
        waveform=null;WaveformGraph.SetData(null);
        WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Collapsed;
        WaveformBuild.Content="Cancel";
        WaveformStatus.Text=cacheOnly?"Checking waveform cache…":force?"Regenerating waveform…":"Generating waveform…";
        double duration=length;
        var previous=projectWaveCacheSource;
        var timer=Stopwatch.StartNew();
        var progress=new Progress<int>(p=>{if(waveformJob==cts&&!cts.IsCancellationRequested)
            WaveformStatus.Text=$"Generating waveform · {p}% · {timer.Elapsed.TotalSeconds:0.0} s";});
        try
        {
            string? ff=cacheOnly?null:SoundTool("ffmpeg");
            bool invalid=false;
            string status="Generated";
            var result=await Task.Run(async ()=>
            {
                Edits.CheckSource(clip);
                string key=WaveformEnvelope.Identity(clip.FullPath,track,duration);
                string path=WaveformEnvelope.CachePath(key);
                if(cacheOnly && File.Exists(path))
                {
                    try
                    {
                        var hit=WaveformEnvelope.LoadCache(path,key,track,duration);
                        Edits.CheckSource(clip);
                        status="Cached";
                        return hit;
                    }
                    catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
                    {invalid=true;App.Log("Waveform cache unavailable: "+ex.Message);}
                }
                if(cacheOnly && previous?.LastKnownPath is string oldSource && Path.IsPathFullyQualified(oldSource))
                {
                    try
                    {
                        string oldKey=WaveformEnvelope.Identity(oldSource,previous.Bytes,previous.ModifiedUtc.UtcDateTime.Ticks,track,duration);
                        string oldPath=WaveformEnvelope.CachePath(oldKey);
                        if(oldKey!=key && File.Exists(oldPath))
                        {
                            var hit=WaveformEnvelope.LoadCache(oldPath,oldKey,track,duration);
                            Edits.CheckSource(clip);
                            status="Cached · relinked";
                            try
                            {
                                if(generation==Volatile.Read(ref cacheGeneration))hit.SaveCache(path,key,cts.Token);
                            }
                            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                            {App.Log("Could not migrate waveform cache: "+ex.Message);}
                            return hit;
                        }
                    }
                    catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
                    {invalid=true;App.Log("Relinked waveform cache unavailable: "+ex.Message);}
                }
                // Only an explicit Generate or Regenerate click can start decoding.
                if(cacheOnly || ff==null)return null;
                var built=await WaveformEnvelope.Read(ff,clip,track,duration,App.Log,progress,cts.Token);
                try
                {
                    if(generation==Volatile.Read(ref cacheGeneration) &&
                       key==WaveformEnvelope.Identity(clip.FullPath,track,duration))
                        built.SaveCache(path,key,cts.Token);
                }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
                {status="Generated (cache unavailable)";App.Log(ex.Message);}
                return built;
            });
            if(waveformJob!=cts||cts.IsCancellationRequested||movieClip!=clip)return;
            if(result==null)
            {
                WaveformStatus.Text=invalid?"Saved waveform unreadable. Choose Generate waveform to rebuild.":"No saved waveform. Generate when needed.";
                return;
            }
            waveform=result;waveformStart=0;waveformSpan=result.Duration;
            WaveformGraph.SetData(result);
            WaveformGraph.Visibility=WaveformNavigation.Visibility=Visibility.Visible;
            UpdateWaveformViewport();
            WaveformStatus.Text=$"{(result.Channels==2?"Stereo · L above / R below":"Mono")} · {result.FramesPerBin*1000d/result.Rate:0.#} ms peak bins · {status} · {timer.Elapsed.TotalSeconds:0.00} s";
        }
        catch(OperationCanceledException){if(waveformJob==cts)WaveformStatus.Text="Waveform canceled.";}
        catch(Exception ex){if(waveformJob==cts){WaveformStatus.Text=ex.Message;App.Log(ex.ToString());}}
        finally{if(waveformJob==cts){checkingWaveCache=false;waveformJob=null;WaveformBuild.Content=waveform==null?"Generate waveform":"Regenerate";WaveformBuild.IsEnabled=movieReady&&exporting==null;}}
    }
    private double WaveformTime=>dragging?target:position;
    private void UpdateWaveformViewport()
    {
        if(waveform==null)return;
        waveformSpan=Math.Min(waveform.Duration,waveformSpan);
        waveformStart=WaveformViewport.ClampStart(waveform.Duration,waveformSpan,waveformStart);
        WaveformGraph.SetViewport(waveformStart,waveformStart+waveformSpan);
        WaveformWindow.Text=Transport.Clock(waveformStart)+" – "+Transport.Clock(waveformStart+waveformSpan);
        WaveformZoomLabel.Text=WaveformViewport.ZoomLabel(waveform.Duration,waveformSpan);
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
        // Seek like the main scrub bar. Keep the active audio track and offset.
        CancelPreviewRange();
        reviewUntil=null;
        ResetMarkPosition();
        if(atEnd)PauseMovie(true);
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
