using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Studio;

public partial class MainWindow
{
    private List<string> extraModes=[];
    private string? savedDraft;
    private string AudioSignature()=>System.Text.Json.JsonSerializer.Serialize(new {
        title=SectionTitle.Text,start=SectionIn.Text,end=SectionOut.Text,on=SectionOn.IsChecked,
        policy=SectionPolicy.SelectedIndex,mode=SectionMode.SelectedIndex,fade=SectionFade.SelectedIndex,extraModes,
        filters=SectionMode.SelectedIndex==7 || extraModes.Contains("ffmpeg") ? CleanupSettings:null
    });
    private bool DirtyAudio()
    {
        if(sectionLocked || savedDraft==null || savedDraft==AudioSignature())return false;
        int index=SectionList.SelectedIndex;
        if(index>=0 && index<sectionPlan.Length)
        {
            try{return !SoundSection.Same(sectionPlan[index],ReadSectionDraft());}
            catch(Exception ex) when(ex is IOException or InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException){}
        }
        return true;
    }
    private void RememberAudio(){savedDraft=AudioSignature();UpdateWarning();}
    private void UpdateWarning()
    {
        UnsavedAudio.Text=DirtyAudio()?"Unsaved changes · "+(SectionList.SelectedIndex<0?"Save new":"Update")+" to keep changes. Section A/B auditions the draft.":"";
        RefreshAudioCommandState();
    }
    private void SetupReview()
    {
        AppendMode.ItemsSource=SoundSection.Labels.Take(8).ToArray();AppendMode.SelectedIndex=0;
        AppendMode.SelectionChanged+=(_,_)=>UpdateAppend();
        SectionPolicy.SelectionChanged+=(_,_)=>UpdateAppend();
        UpdateAppend();
        MasterMap.ItemsSource=MappingNames;
        Sensitivity.ItemsSource=new[]{"Low sensitivity","Medium sensitivity","High sensitivity"};Sensitivity.SelectedIndex=1;
        MinStatic.ItemsSource=new[]{"Minimum 0.5 s","Minimum 1 s","Minimum 2 s"};MinStatic.SelectedIndex=1;
        Treatment.ItemsSource=SoundSection.Labels.Skip(8).ToArray();Treatment.SelectedIndex=0;
        OnlyCuts.Click+=(_,_)=>{if(noiseJob==null)StaticStatus.Text="";RefreshHits();};
        Hits.SelectionChanged+=(_,_)=>{
            HitStart.Text=Hits.SelectedItem is NoiseHit h?Transport.Clock(h.In):"";
            HitEnd.Text=Hits.SelectedItem is NoiseHit k?Transport.Clock(k.Out):"";
            DrawHits();
        };
        foreach(var box in new[]{SectionTitle,SectionIn,SectionOut})box.TextChanged+=(_,_)=>UpdateWarning();
        foreach(var box in new[]{SectionMode,SectionPolicy,SectionFade,CleanHigh,CleanLow,CleanNoise,CleanHum,CleanFloor,CleanSmooth})
            box.SelectionChanged+=(_,_)=>{if(box==SectionMode)ShowChain(0);UpdateWarning();};
        foreach(var check in new[]{SectionOn,CleanThump,CleanSpeech,CleanCompress,CleanClicks,CleanTrack})
        {check.Checked+=(_,_)=>UpdateWarning();check.Unchecked+=(_,_)=>UpdateWarning();}
    }
    private void SetChain(string[] extra,int selected)
    {
        extraModes=extra.ToList();ShowChain(selected);UpdateWarning();
    }
    private void ShowChain(int selected)
    {
        UpdateAppend();
        if(SectionMode.SelectedIndex<0)return;
        ChainOrder.ItemsSource=extraModes.Prepend(SoundSection.Keys[SectionMode.SelectedIndex])
            .Select((key,i)=>$"{i+1}. {SoundSection.Labels[Array.IndexOf(SoundSection.Keys,key)]}").ToArray();
        ChainOrder.SelectedIndex=Math.Clamp(selected,0,extraModes.Count);
    }
    private void UpdateAppend()
    {
        int choice=AppendMode.SelectedIndex;
        bool duplicate=choice>=0 && (choice==SectionMode.SelectedIndex || extraModes.Contains(SoundSection.Keys[choice]));
        AppendStep.IsEnabled=choice>=0 && SectionMode.SelectedIndex is >=0 and <8 && SectionPolicy.SelectedIndex!=2 && !duplicate;
        AppendStep.ToolTip=duplicate?"This filter is already in the section.":null;
    }
    private void ChainCommand(object sender,RoutedEventArgs e)
    {
        int i=ChainOrder.SelectedIndex;
        if(i<0 || SectionPolicy.SelectedIndex==2)return;
        var steps=extraModes.Prepend(SoundSection.Keys[SectionMode.SelectedIndex]).ToList();
        switch(((Button)sender).Tag)
        {
            case "Append":
                if(SectionMode.SelectedIndex>=8){SectionNote.Text="Choose a restoration preset first.";return;}
                if(!AppendStep.IsEnabled)return;
                steps.Add(SoundSection.Keys[AppendMode.SelectedIndex]);i=steps.Count-1;break;
            case "Delete": if(steps.Count==1)return;steps.RemoveAt(i);break;
            default:
                int j=Math.Clamp(i+(((Button)sender).Tag as string=="Up"?-1:1),0,steps.Count-1);
                (steps[i],steps[j])=(steps[j],steps[i]);i=j;break;
        }
        SectionMode.SelectedIndex=Array.IndexOf(SoundSection.Keys,steps[0]);
        SetChain(steps.Skip(1).ToArray(),i);
    }
    private void PlaySection(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left || e.OriginalSource is not DependencyObject src ||
            ItemsControl.ContainerFromElement(SectionList,src) is not ListBoxItem {DataContext:SoundSection item})return;
        reviewUntil=null;StopWave();NormalShuttle();atEnd=false;movie?.Send(Transport.Seek(item.In,true));PauseMovie(false);e.Handled=true;
    }
    private void DescribeMonitor()
    {
        bool replacement=wavePending||wavePlaying;
        MonitorAudio.IsEnabled=!replacement;
        var mode=(AudioMonitorMode)MonitorAudio.SelectedIndex;
        var effective=AudioMonitor.Select(mode,EffectiveLook,recordingLook,replacement);
        string mapping=effective.Mapping==AudioMapping.Original&&(sourceSound?.Channels==1)?"Original mono":MappingNames[(int)effective.Mapping];
        string scope=replacement?"Replacement audition · original filters bypassed":
            mode==AudioMonitorMode.Original?"Original audio · no restoration":
            mode==AudioMonitorMode.Recording?"Recording defaults":
            lookOff?"Current edit · restoration disabled":
            rangeLook!=null?"Current edit · range override":"Current edit · recording defaults";
        if(mode==AudioMonitorMode.CurrentEdit&&rangeLook!=null&&RangeMappingInherited)
            mapping+=" (recording)";
        string chain=effective.Mapping==AudioMapping.Silence?" · audio filters bypassed":
            (EqAuditionForMonitor!=null?(eqAuditionBypass?" · A: EQ bypass":" · B: draft EQ"):(effective.Eq?.Active==true?" · EQ":""))+
            (effective.Gain!=0?$" · {effective.Gain:+0.0;-0.0;0.0} dB":"")+(effective.Limiter?" · limiter":"")+
            (effective.Cleanup?.Active==true?" · "+effective.Cleanup.Label+" (A/B & MP4 only)":"");
        MonitorStatus.Text=replacement?scope:scope+" · "+mapping+chain;
    }
    private void LoadLevels()
    {
        MasterGain.Value=recordingLook.Gain;MasterMap.SelectedIndex=(int)recordingLook.Mapping;
        MasterLimit.IsChecked=recordingLook.Limiter;LevelNote.Text="Click Apply to save changes.";
    }
    private void ApplyLevels(object sender,RoutedEventArgs e)
    {
        if(movieClip==null || editReadFailed || exporting!=null)return;
        try{
            Edits.CheckSource(movieClip);
            var r=recordingLook with{Gain=MasterGain.Value,Limiter=MasterLimit.IsChecked==true,Mapping=(AudioMapping)MasterMap.SelectedIndex};
            r.Validate();Restoration.Save(LookPath,new(){{"Recording",r}});recordingLook=r;
            LevelNote.Text="Recording levels saved."+
                (MonitorAudio.SelectedIndex==0&&(rangeLook!=null||lookOff)?
                    (RangeMappingInherited?" Current edit follows recording mapping; other range settings remain custom.":
                    " Current edit has its own settings; choose Recording defaults to audition."):"");
            DescribeLook();PreviewLook();SoundState();
        }catch(Exception ex){LevelNote.Text=ex.Message;}
    }

    private sealed record NoiseHit(double In,double Out)
    {
        public override string ToString()=>Transport.Clock(In)+" – "+Transport.Clock(Out);
    }
    private string? scanOrigin;
    private List<NoiseHit> detected=[],reviewable=[];
    private NoiseHit[] pendingHits=[];
    private CancellationTokenSource? noiseJob;
    private double? reviewUntil;
    private bool reviewStarted;
    private double reviewFrom;
    private void EndReview()
    {
        if(reviewUntil is not double end)return;
        if(position>=reviewFrom-.1 && position<end)reviewStarted=true;
        if(reviewStarted && position>=end){reviewUntil=null;PauseMovie(true);}
    }
    private void ResetReview()
    {
        noiseJob?.Cancel();noiseJob=null;reviewUntil=null;
        scanOrigin=null;detected.Clear();reviewable.Clear();pendingHits=[];StaticStatus.Text="";
        FindStatic.Content="Scan for static";savedDraft=null;UnsavedAudio.Text="";
        OnlyCuts.IsChecked=false;RefreshHits();
    }
    private bool AlreadySilenced(NoiseHit h)=>sectionPlan.Any(a=>a.Enabled && a.Policy!="Bypass" &&
        (a.Mode=="mute" || a.Mode=="fade") && a.In<=h.In+1e-7 && a.Out>=h.Out-1e-7);

    private void RefreshHits()
    {
        var windows=new List<NoiseHit>();
        foreach(var hit in reviewable)
        {
            if(OnlyCuts.IsChecked!=true){windows.Add(hit);continue;}
            foreach(var cut in cuts.OrderBy(c=>c.Start))
            {
                double start=Math.Max(cut.Start,hit.In),end=Math.Min(cut.End,hit.Out);
                if(end-start<.1)continue;
                if(windows.Count>0 && start<=windows[^1].Out)
                    windows[^1]=windows[^1] with{Out=Math.Max(end,windows[^1].Out)};
                else windows.Add(new(start,end));
            }
        }
        int covered=windows.RemoveAll(AlreadySilenced);
        string noun=detected.Count==1?"transition":"transitions";
        string scope=OnlyCuts.IsChecked==true?" in saved ranges":"";
        string muted=covered==0?"":$" · {covered} already silenced";
        StaticCount.Text=scanOrigin==null?"":$"{detected.Count} possible {noun} · {windows.Count} visible{scope}{muted} · {scanOrigin}";
        Hits.ItemsSource=windows;
        Hits.SelectedIndex=windows.Count>0?0:-1;
        DrawHits();
    }
    private void DrawHits()
    {
        foreach(var child in SectionStrip.Children.OfType<Border>().Where(x=>x.Tag is NoiseHit).ToArray())
            SectionStrip.Children.Remove(child);
        if(!audioToolsActive || VideoDuration<=0)return;
        double scale=SectionStrip.ActualWidth/VideoDuration;
        foreach(NoiseHit hit in Hits.Items)
        {
            var tick=new Border{Tag=hit,Height=7,Width=Math.Max(3,(hit.Out-hit.In)*scale),
                Background=Equals(hit,Hits.SelectedItem)?Brushes.White:Brushes.DarkOrange};
            Canvas.SetLeft(tick,hit.In*scale);SectionStrip.Children.Add(tick);
        }
    }
    private async void StaticScan(object sender,RoutedEventArgs e)
    {
        if(noiseJob!=null){noiseJob.Cancel();return;}
        if(sectionLocked || sourceSound==null || movieClip is not Clip clip){StaticStatus.Text="Wait for source audio.";return;}
        if(!File.Exists(audioPython)){ConfigurePython("Check");StaticStatus.Text="Check Settings → Python setup, then scan again.";return;}
        using var job=new CancellationTokenSource();
        noiseJob=job;FindStatic.Content="Cancel static scan";StaticStatus.Text="Reading original audio…";
        try
        {
            Edits.CheckSource(clip);
            int offset=sourceSound.Offset;
            string cache=Path.Combine(App.Home,"ScanCache",Edits.Key(clip)+".static1.npy");
            var info=new ProcessStartInfo(audioPython){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string arg in new[]{"-I",Path.Combine(AppContext.BaseDirectory,"StaticWorker.py"),SoundTool("ffmpeg"),clip.FullPath,cache,
                StaticFresh.IsChecked==true?"1":"0",Sensitivity.SelectedIndex.ToString(),new[]{"500","1000","2000"}[MinStatic.SelectedIndex]})info.ArgumentList.Add(arg);
            using var proc=Process.Start(info)??throw new IOException("Cannot start scanner.");
            using var registration=job.Token.Register(()=>{try{proc.Kill(true);}catch(Exception err){App.Log(err.Message);}});
            var errors=proc.StandardError.ReadToEndAsync();
            List<NoiseHit> result=[];bool cached=false;
            while(await proc.StandardOutput.ReadLineAsync() is string line)
            {
                if(noiseJob!=job)return;
                var parts=line.Split(' ');
                if(line=="Cached")cached=true;
                if(parts[0]=="P")StaticStatus.Text="Full recording analyzed to "+Transport.Clock(Math.Min(VideoDuration,int.Parse(parts[1])));
                if(parts[0]!="Hit")continue;
                double a=Math.Max(0,(int.Parse(parts[1])+offset)/1000d),b=Math.Min(VideoDuration,(int.Parse(parts[2])+offset)/1000d);
                if(b-a>=.1)result.Add(new(a,b));
            }
            await proc.WaitForExitAsync();
            string error=await errors;
            if(noiseJob!=job)return;
            if(job.IsCancellationRequested){StaticStatus.Text="Canceled.";return;}
            if(proc.ExitCode!=0){App.Log(error);throw new IOException("Scan failed. Check Settings → Python setup and logs.");}
            Edits.CheckSource(clip);
            scanOrigin=cached?"cached":"scanned";
            StaticStatus.Text="";
            detected=result;reviewable=result.ToList();RefreshHits();StaticFresh.IsChecked=false;
        }
        catch(Exception ex){if(noiseJob==job)StaticStatus.Text=ex.Message;}
        finally{if(noiseJob==job){noiseJob=null;FindStatic.Content="Scan for static";}}
    }
    private void RemoveReviewed(NoiseHit[] selected)
    {
        foreach(var hit in selected)
            reviewable=reviewable.SelectMany(a=>Subtract(a,hit)).ToList();
        RefreshHits();
    }
    private static IEnumerable<NoiseHit> Subtract(NoiseHit a,NoiseHit b)
    {
        if(a.Out<=b.In || a.In>=b.Out){yield return a;yield break;}
        if(b.In-a.In>=.1)yield return new(a.In,b.In);
        if(a.Out-b.Out>=.1)yield return new(b.Out,a.Out);
    }
    private void ReviewAction(object sender,RoutedEventArgs e)
    {
        string cmd=(string)((Button)sender).Tag;
        reviewUntil=null;
        if(noiseJob!=null)return;
        StaticStatus.Text="";
        if(cmd=="Clear markers"){reviewable.Clear();RefreshHits();return;}
        if(cmd=="Reset review"){reviewable=detected.ToList();RefreshHits();return;}
        if(Hits.SelectedItem is not NoiseHit hit)return;
        if(cmd=="Ignore"){RemoveReviewed([hit]);return;}
        if(cmd is "Previous" or "Next")
        {
            Hits.SelectedIndex=(Hits.SelectedIndex+Hits.Items.Count+(cmd=="Next"?1:-1))%Hits.Items.Count;
            hit=(NoiseHit)Hits.SelectedItem;
        }
        try{
            double Read(string text)=>TimeSpan.ParseExact(text.Trim(),@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture).TotalSeconds;
            var current=cmd=="Accept all"?hit:new NoiseHit(Read(HitStart.Text),Read(HitEnd.Text));
            if(current.In<0 || current.Out>VideoDuration+.001 || current.Out-current.In<.099999)throw new IOException("Check transition times.");
            if(cmd is "Accept" or "Accept all")
            {
                if(DirtyAudio())throw new IOException("Save section changes first.");
                var originals=cmd=="Accept all"?Hits.Items.Cast<NoiseHit>().ToArray():new[]{hit};
                NoiseHit[] requested=cmd=="Accept all"?originals:[current];
                pendingHits=requested.Where(h=>!AlreadySilenced(h)).ToArray();
                int skipped=requested.Length-pendingHits.Length;
                string skipNote=skipped==0?"":$" Already silenced: {skipped}.";
                if(pendingHits.Length==0)
                {
                    RemoveReviewed(originals);
                    StaticStatus.Text="Already silenced. Existing sections kept.";
                    return;
                }
                if(MessageBox.Show(this,$"Apply {Treatment.SelectedItem} to {pendingHits.Length} {(pendingHits.Length==1?"interval":"intervals")}? Overlapping sections will be split or replaced. Undo is available.{skipNote}","Static review",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var prior=sectionPlan;
                SectionCommand(new Button{Tag="Static"},e);
                if(ReferenceEquals(prior,sectionPlan))StaticStatus.Text=SectionNote.Text;
                else
                {
                    if(Treatment.SelectedIndex<=1 && (cmd=="Accept all" || AlreadySilenced(hit)))RefreshHits();
                    else RemoveReviewed(originals);
                    StaticStatus.Text="Saved."+skipNote;
                }
                return;
            }
            StopWave();NormalShuttle();atEnd=false;reviewFrom=Math.Max(0,current.In-2);
            movie?.Send(Transport.Seek(reviewFrom,true));
            if(cmd=="Play ±2 s"){reviewStarted=false;reviewUntil=Math.Min(VideoDuration,current.Out+2);PauseMovie(false);}
        }catch(Exception ex){StaticStatus.Text=ex.Message;}
    }
    private void InsertHit(List<SoundSection> list,NoiseHit hit)
    {
        foreach(var a in list.Where(a=>a.In<hit.Out && a.Out>hit.In).ToArray())
        {
            double minimum=a.Policy!="Bypass" && a.Has("periodic")?15:.1;
            double left=hit.In-a.In,right=a.Out-hit.Out;
            if((left>0 && left<minimum-1e-7) || (right>0 && right<minimum-1e-7))
                throw new IOException($"Transition at {Transport.Clock(hit.In)} would leave less than {minimum} s of {a.Name}. Adjust the transition times or ignore it.");
            list.Remove(a);
            if(a.In<hit.In)list.Add(a with{Out=hit.In});
            if(a.Out>hit.Out)list.Add(a with{In=hit.Out});
        }
        int i=1;
        while(list.Any(a=>string.Equals(a.Name,"Static "+i,StringComparison.OrdinalIgnoreCase)))i++;
        list.Add(new SoundSection("Static "+i,hit.In,hit.Out,SoundSection.Keys[8+Treatment.SelectedIndex],true,new AudioCleanup()));
        list.Sort((a,b)=>a.In.CompareTo(b.In));
    }
}
