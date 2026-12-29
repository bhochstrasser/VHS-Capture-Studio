using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace Studio;

public sealed class ClipMarks : FrameworkElement
{
    private ClippingScan? scan;
    private double duration;
    internal bool Yellow, Red=true;
    internal void Show(ClippingScan? value,double seconds)
    {
        scan=value;
        duration=seconds;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(scan is not {} result || duration<=0 || ActualWidth<1) return;
        double scale=ActualWidth/duration;
        void Draw(System.Collections.Generic.List<(int First,int Last)> bins,double y,Brush color)
        {
            double left=-1,right=-1;
            void Flush()
            {
                if(left>=0) dc.DrawRectangle(color,null,new Rect(left,y,right-left,5));
            }
            foreach(var (first,last) in bins)
            {
                double x=Math.Clamp(Math.Floor((result.Start+first*.01)*scale),0,ActualWidth-1);
                double end=Math.Min(ActualWidth,Math.Max(x+2,Math.Ceiling((result.Start+(last+1)*.01)*scale)));
                if(x>right) { Flush(); left=x; }
                right=Math.Max(right,end);
            }
            Flush();
        }
        if(Yellow)
        {
            Draw(result.Left.Yellow,0,Brushes.Gold);
            if(result.Stereo)Draw(result.Right.Yellow,ActualHeight-5,Brushes.Gold);
        }
        if(Red)
        {
            Draw(result.Left.Bins,0,Brushes.Red);
            if(result.Stereo)Draw(result.Right.Bins,ActualHeight-5,Brushes.Red);
        }
    }
}

public partial class MainWindow
{
    private CancellationTokenSource? scanJob;

    private ClipNavigation? navigation;

    private void ToggleMarks(object sender,RoutedEventArgs e)
    {
        ClipTicks.Yellow=ShowYellow.IsChecked==true;
        ClipTicks.Red=ShowRed.IsChecked==true;
        ClipTicks.InvalidateVisual();
        MarkPanel.Visibility=ClipTicks.Red && navigation is {Count:>0}?Visibility.Visible:Visibility.Collapsed;
    }

    private void ResetMarkPosition()
    {
        if(navigation is not {Count:>0} marks)return;
        marks.Reset();
        MarkInfo.Text=$"{marks.Count:N0} {(marks.Count==1?"mark":"marks")} · 2 s lead-in";
    }

    private void NavigateMark(object sender,RoutedEventArgs e)
    {
        if(!movieReady || dragging || exporting!=null || navigation is not {Count:>0} marks)return;
        CancelPreviewRange();
        NormalShuttle();
        var mark=marks.Move(position,sender==NextMark);
        atEnd=false;
        movie?.Send(Transport.Seek(marks.SeekTime,true));
        MarkInfo.Text=$"Mark {marks.Index+1:N0} of {marks.Count:N0} · {Transport.Clock(mark.Time)} · {mark.Channel}";
    }

    private void ResetScan()
    {
        scanJob?.Cancel();
        scanJob=null;
        navigation=null;
        MarkOptions.Visibility=Visibility.Collapsed;
        MarkPanel.Visibility=Visibility.Collapsed;
        MarkInfo.Text="";
        ClipTicks.Show(null,0);
        ScanReport.Text="";
        ScanButton.Content="Scan for clipping";
        FreshScan.IsEnabled=ScanScope.IsEnabled=true;
        ScanClear.Visibility=Visibility.Collapsed;
    }

    private void ClearScan(object sender,RoutedEventArgs e)=>ResetScan();

    private async void ScanAudio(object sender,RoutedEventArgs e)
    {
        if(scanJob!=null) { scanJob.Cancel(); return; }
        if(movieClip is not Clip clip || !movieReady) return;
        bool all=ScanScope.SelectedIndex==0;
        double from=all?0:pointIn, to=all?length:pointOut;
        bool fresh=FreshScan.IsChecked==true;
        ResetScan();
        if(to<=from) { ScanReport.Text="Mark In before Out to scan a range."; return; }
        using var job=new CancellationTokenSource();
        scanJob=job;
        FreshScan.IsEnabled=ScanScope.IsEnabled=false;
        ScanButton.Content="Cancel scan";
        ScanReport.Text="Reading original audio…";
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var progress=new Progress<int>(p=>{if(scanJob==job) ScanReport.Text=$"Scanning original audio… {p}% · {ClipNavigation.Elapsed(timer.Elapsed)}";});
        try
        {
            Edits.CheckSource(clip);
            string Find(string name)=>MediaTools.Locate(name,prefs.ToolFolder,AppContext.BaseDirectory,
                Environment.GetEnvironmentVariable("PATH")??"")??throw new FileNotFoundException("Choose FFmpeg and FFprobe in Settings.");
            string cache=ScanCache.FileFor(Path.Combine(App.Home,"ScanCache"),clip,from,to);
            var result=fresh?null:await Task.Run(()=>ScanCache.Load(cache,from,to));
            bool cached=result!=null;
            if(result==null)
            {
                job.Token.ThrowIfCancellationRequested();
                string probe=Find("ffprobe"),ff=Find("ffmpeg");
                result=await Task.Run(()=>ClippingScan.Read(probe,ff,clip.FullPath,from,to,App.Log,progress,job.Token));
                Edits.CheckSource(clip);
                await Task.Run(()=>ScanCache.Save(cache,result,job.Token,App.Log));
            }
            if(scanJob!=job || job.IsCancellationRequested) return;
            Edits.CheckSource(clip);
            timer.Stop();
            FreshScan.IsChecked=false;
            MarkOptions.Visibility=Visibility.Visible;
            ClipTicks.Show(result,length);
            navigation=new ClipNavigation(result);
            if(navigation.Count>0)
            {
                ResetMarkPosition();
                MarkPanel.Visibility=Visibility.Visible;
            }
            ToggleMarks(sender,e);
            static string Row(string side,ClipLane lane)=>
                $"{side}   {lane.Runs:N0} {(lane.Runs==1?"run":"runs")} · {lane.Hits:N0} full scale\n      {lane.Singles:N0} isolated · longest {lane.Longest:N0} samples";
            ScanReport.Text=(all?"Entire recording":Transport.Clock(from)+" – "+Transport.Clock(to))+(cached?" (cached)\n":$" (scan time {ClipNavigation.Elapsed(timer.Elapsed)})\n")+
                (result.Stereo?"L above · R below":"Mono above")+" · red marks runs of 3+\n"+
                Row(result.Stereo?"L":"Mono",result.Left)+(result.Stereo?"\n"+Row("R",result.Right):"");
            ScanClear.Visibility=Visibility.Visible;
        }
        catch(Exception ex)
        {
            if(scanJob==job && !job.IsCancellationRequested) ScanReport.Text=ex.Message;
        }
        finally
        {
            if(scanJob==job)
            {
                if(job.IsCancellationRequested) ScanReport.Text="Scan canceled.";
                scanJob=null;
                ScanButton.Content="Scan for clipping";
                FreshScan.IsEnabled=ScanScope.IsEnabled=true;
            }
        }
    }
}
