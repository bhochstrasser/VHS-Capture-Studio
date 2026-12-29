using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Studio;

public partial class MainWindow
{
    private CancellationTokenSource? spectrumJob;
    private AudioSpectrum? spectrum,filteredSpectrum;
    private bool comparingSpectrum;
    private double spectrumStart,spectrumEnd,spectrumDuration;
    private double SpectrumUpper=>SpectrumViewRange.SelectedIndex==1?500:20000;

    private void SetupSpectrum()
    {
        SpectrumSeconds.ItemsSource=new[]{"2 seconds","5 seconds","10 seconds"};
        SpectrumSeconds.SelectedIndex=1;
        SpectrumViewRange.ItemsSource=new[]{"Full · 20 Hz–20 kHz","Low · 20–500 Hz"};
        SpectrumViewRange.SelectedIndex=0;
        SpectrumChannel.SelectionChanged+=(_,_)=>DrawSpectrum();
        SpectrumViewRange.SelectionChanged+=(_,_)=>DrawSpectrum();
        SpectrumBox.Collapsed+=(_,_)=>CancelSpectrum();
    }
    private void CancelSpectrum()=>spectrumJob?.Cancel();
    private void ResetSpectrum()
    {
        CancelSpectrum();spectrumJob=null;spectrum=filteredSpectrum=null;comparingSpectrum=false;
        SpectrumBox.IsExpanded=false;SpectrumGraph.Show(null,0,20000);
        SpectrumResults.Visibility=Visibility.Collapsed;
        SpectrumStatus.Text="";SpectrumBuild.Content="Analyze from playhead";
        SpectrumChannel.ItemsSource=null;
        SpectrumCompareStatus.Text="";SpectrumLegend.Visibility=Visibility.Collapsed;
    }
    private void RefreshSpectrumState()
    {
        bool ready=audioToolsActive&&movieReady&&sourceSound is {Rate:>=1000 and <=AudioSpectrum.MaxRate,Channels:1 or 2}
            &&length>0&&exporting==null&&!wavePending&&!wavePlaying;
        SpectrumBuild.IsEnabled=spectrumJob!=null?!comparingSpectrum:ready;
        SpectrumSeconds.IsEnabled=spectrumJob==null;
        bool valid=false;
        if(ready&&spectrum!=null&&eqRows.Count==5&&!editReadFailed&&(!EqRange||EqRangeReady))
        {
            try{ReadEq();valid=true;}catch(System.IO.InvalidDataException){}
        }
        SpectrumCompare.IsEnabled=comparingSpectrum&&spectrumJob!=null||spectrumJob==null&&valid;
        SpectrumCompare.Content=comparingSpectrum&&spectrumJob!=null?"Cancel EQ measurement":"Measure draft EQ · same interval";
        if(spectrumJob==null&&spectrum==null&&(SpectrumStatus.Text==""||SpectrumStatus.Text=="Reading source audio…"||SpectrumStatus.Text=="Choose a quiet passage or speech to measure."))
            SpectrumStatus.Text=sourceSound==null?"Reading source audio…":sourceSound.Rate<=0?"No source audio.":
                sourceSound.Channels is <1 or >2||sourceSound.Rate>AudioSpectrum.MaxRate||sourceSound.Rate<1000?
                "Available for mono/stereo source audio up to 192 kHz.":"Choose a quiet passage or speech to measure.";
    }
    private async void BuildSpectrum(object sender,RoutedEventArgs e)
    {
        if(spectrumJob!=null){CancelSpectrum();return;}
        if(!SpectrumBuild.IsEnabled||movieClip is not Clip clip||sourceSound is not TrackInfo track)return;
        double start=Math.Clamp(WaveformTime,0,length);
        double duration=Math.Min(length-start,SpectrumSeconds.SelectedIndex switch{0=>2,2=>10,_=>5});
        if(duration<.1){SpectrumStatus.Text="Move the playhead earlier to analyze audio.";return;}
        using var cts=new CancellationTokenSource();
        spectrumJob=cts;spectrum=filteredSpectrum=null;comparingSpectrum=false;SpectrumResults.Visibility=Visibility.Collapsed;
        SpectrumCompareStatus.Text="";SpectrumLegend.Visibility=Visibility.Collapsed;
        SpectrumBuild.Content="Cancel analysis";SpectrumStatus.Text="Decoding original audio…";
        RefreshSpectrumState();
        var timer=Stopwatch.StartNew();
        try
        {
            string ff=SoundTool("ffmpeg");
            var result=await Task.Run(()=>AudioSpectrum.Read(ff,clip,track,start,duration,App.Log,cts.Token));
            if(spectrumJob!=cts||cts.IsCancellationRequested||movieClip!=clip)return;
            spectrum=result;spectrumStart=start;spectrumEnd=start+duration;spectrumDuration=duration;
            SpectrumChannel.ItemsSource=result.Channels==2?new[]{"Left · original","Right · original"}:new[]{"Mono · original"};
            SpectrumChannel.SelectedIndex=result.StrongestChannel;
            SpectrumResults.Visibility=Visibility.Visible;
            SpectrumStatus.Text=$"{Transport.Clock(spectrumStart)} – {Transport.Clock(spectrumEnd)}\n{result.Frames/(double)result.Rate:0.00} s decoded · {result.BinHz:0.00} Hz/bin · {timer.Elapsed.TotalSeconds:0.0} s";
            DrawSpectrum();
        }
        catch(OperationCanceledException){if(spectrumJob==cts)SpectrumStatus.Text="Spectrum canceled.";}
        catch(Exception ex){if(spectrumJob==cts){SpectrumStatus.Text=ex.Message;App.Log(ex.ToString());}}
        finally
        {
            if(spectrumJob==cts){spectrumJob=null;SpectrumBuild.Content="Analyze from playhead";RefreshSpectrumState();}
        }
    }
    private void InvalidateEqMeasurement()
    {
        if(comparingSpectrum)CancelSpectrum();
        if(filteredSpectrum!=null||comparingSpectrum)
        {
            filteredSpectrum=null;
            SpectrumCompareStatus.Text="EQ changed. Measure draft again.";
            DrawSpectrum();
        }
        RefreshSpectrumState();
    }
    private async void CompareSpectrum(object sender,RoutedEventArgs e)
    {
        if(spectrumJob!=null){if(comparingSpectrum)CancelSpectrum();return;}
        if(!SpectrumCompare.IsEnabled||spectrum is not AudioSpectrum original||
            movieClip is not Clip clip||sourceSound is not TrackInfo track)return;
        EqProfile draft;
        try{draft=ReadEq();}catch(Exception ex){SpectrumCompareStatus.Text=ex.Message;return;}
        bool range=EqRange;
        using var cts=new CancellationTokenSource();
        spectrumJob=cts;comparingSpectrum=true;filteredSpectrum=null;
        DrawSpectrum();
        SpectrumCompareStatus.Text="Measuring draft EQ on original channels…";
        RefreshSpectrumState();
        var timer=Stopwatch.StartNew();
        try
        {
            string ff=SoundTool("ffmpeg");
            double start=spectrumStart,duration=spectrumDuration;
            var result=await Task.Run(()=>AudioSpectrum.Read(ff,clip,track,start,duration,App.Log,cts.Token,draft));
            if(spectrumJob!=cts||cts.IsCancellationRequested||movieClip!=clip||spectrum!=original)return;
            if(!original.Comparable(result))throw new System.IO.InvalidDataException("EQ measurement did not match the original sample count.");
            if(EqRange!=range||ReadEq()!=draft)return;
            filteredSpectrum=result;
            SpectrumCompareStatus.Text=$"Measured {(range?"range":"recording")} draft EQ · {timer.Elapsed.TotalSeconds:0.0} s. Mapping, gain and limiter excluded.";
            DrawSpectrum();
        }
        catch(OperationCanceledException){if(spectrumJob==cts)SpectrumCompareStatus.Text="EQ measurement canceled. Original retained.";}
        catch(Exception ex){if(spectrumJob==cts){SpectrumCompareStatus.Text=ex.Message;App.Log(ex.ToString());}}
        finally
        {
            if(spectrumJob==cts){spectrumJob=null;comparingSpectrum=false;RefreshSpectrumState();}
        }
    }
    private void DrawSpectrum()
    {
        if(spectrum==null||SpectrumChannel.SelectedIndex<0||SpectrumChannel.SelectedIndex>=spectrum.Channels)return;
        int c=SpectrumChannel.SelectedIndex;
        double top=Math.Min(SpectrumUpper,spectrum.Rate/2d);
        SpectrumGraph.Show(spectrum,c,top,filteredSpectrum);
        SpectrumLegend.Visibility=filteredSpectrum==null?Visibility.Collapsed:Visibility.Visible;
        var peaks=spectrum.Peaks(c,top);
        SpectrumPeakLabel.Text=filteredSpectrum==null?"STRONGEST PEAKS · Hz / dBFS":"ORIGINAL PEAKS · Hz / dBFS / Δ dB";
        SpectrumPeaks.Text=peaks.Length==0?"No peaks above −100 dBFS.":string.Join("\n",peaks.Select(p=>
        {
            if(filteredSpectrum==null)return $"{p.Hz,9:0.0} Hz    {p.Db,7:0.0} dBFS";
            double a=spectrum.BinLevel(c,p.Hz),b=filteredSpectrum.BinLevel(c,p.Hz);
            return $"{p.Hz,7:0.0} {a,6:0.0} → {b,6:0.0} {b-a,6:+0.0;-0.0;0.0}";
        }));
    }
}
