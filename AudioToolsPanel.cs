using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private bool audioToolsActive, wavePlaying, wavePending, waveCanceled;
    private int? originalAudioId;
    private Clip? waveFile;
    private TrackInfo? sourceSound, replacementSound;
    private CancellationTokenSource? trackRead;
    private string? soundFolder;

    private string SoundTool(string name)=>MediaTools.Locate(name,prefs.ToolFolder,AppContext.BaseDirectory,
        Environment.GetEnvironmentVariable("PATH")??"")??throw new FileNotFoundException("Choose FFmpeg and FFprobe in Settings.");

    private void SetupAudioTools()
    {
        SetupCleanup();
        SetupSections();
        MonitorAudio.ItemsSource=new[]{"Current edit","Recording defaults","Original audio"};
        MonitorAudio.SelectedIndex=0;
        MonitorAudio.SelectionChanged+=(_,_)=>MonitorSelectionChanged();
        SetupEq();
        SetupSpectrum();
        ReplaceScope.ItemsSource=new[]{"Entire video","Current range (In to Out)"};
        ReplaceScope.SelectionChanged+=(_,_)=>{
            StopWave();
            MuteOutside.IsChecked=false;
            WaveOffset.Text=DefaultOffset.ToString();
            SoundState();
        };
        MuteOutside.Checked+=(_,_)=>SoundState();
        MuteOutside.Unchecked+=(_,_)=>SoundState();
        ReplaceScope.SelectedIndex=0;
        WavScope.ItemsSource=new[]{"Entire audio track","Current range (In to Out)"};
        WavScope.SelectionChanged+=(_,_)=>{CleanReading.Text="";SoundState();};
        WaveOffset.TextChanged+=(_,_)=>{
            SoundState();
            if(wavePlaying && int.TryParse(WaveOffset.Text,out int ms) && Math.Abs((long)ms)<=60000)
                movie?.Send("set_property","audio-delay",ms/1000d);
        };
        WavScope.SelectedIndex=0;
    }

    private void SelectToolPage(bool sound)
    {
        reviewUntil=null;audioToolsActive=sound;
        ShowWaveform(sound);
        if(!sound){CancelEqAudition();CancelSpectrum();}
        HistoryButtons();DrawRange();
        DrawSections();
        if(sound){LoadLevels();RefreshHits();OpenEqTools();}
        if(!sound)RefreshOutput();
        VideoEditView.Visibility=sound?Visibility.Collapsed:Visibility.Visible;
        AudioToolView.Visibility=sound?Visibility.Visible:Visibility.Collapsed;
        VideoTab.Style=(Style)FindResource(sound?(object)typeof(Button):"Primary");
        SoundTab.Style=(Style)FindResource(sound?"Primary":(object)typeof(Button));
    }

    private void ResetAudioTools()
    {
        Mp4Primary.SelectedIndex=0;
        ResetWaveform();
        ResetSpectrum();
        ResetEq();
        ClearSections();
        trackRead?.Cancel();
        trackRead=null;
        StopWave();
        SelectToolPage(false);
        MonitorAudio.SelectedIndex=0;
        CleanReading.Text=DraftPreviewStatus.Text="";
        waveFile=null;
        sourceSound=replacementSound=null;
        CleanTarget.SelectedIndex=0;
        cleanupScopeKey=null;lastSavedCleanup=null;
        FillCleanup(new AudioCleanup());
        CleanupBox.IsExpanded=false;
        WavScope.SelectedIndex=0;
        ReplaceScope.SelectedIndex=0;
        MuteOutside.IsChecked=false;
        WaveOffset.Text="0";
        SourceTrack.Text=ReplacementTrack.Text=ToolMessage.Text="";
        OpenSectionOutput.Visibility=OpenAudioFolder.Visibility=Visibility.Collapsed;
        OpenSectionOutput.Tag=null;
        soundFolder=null;
    }

    private async void SwitchEditorTab(object sender,RoutedEventArgs e)
    {
        if(exporting!=null || !editing || movieClip==null)return;
        bool sound=sender==SoundTab;
        if(sound==audioToolsActive && (!sound || sourceSound!=null || trackRead!=null))return;
        CancelPreviewRange();
        CleanReading.Text="";
        if(!sound)
        {
            trackRead?.Cancel();
            trackRead=null;
            StopWave();
        }
        SelectToolPage(sound);
        PreviewLook();
        SoundState();
        if(sound && sourceSound==null)await InspectSound(movieClip,false);
    }

    private async Task InspectSound(Clip file,bool replacement)
    {
        trackRead?.Cancel();
        using var read=new CancellationTokenSource();
        trackRead=read;
        ToolMessage.Text="Reading audio information…";
        SoundState();
        try
        {
            string probe=SoundTool("ffprobe");
            var info=await Task.Run(()=>TrackInfo.Read(probe,file.FullPath,App.Log,read.Token));
            if(trackRead!=read)return;
            Edits.CheckSource(file);
            if(replacement)
            {
                if(info.Video!="" || !info.Codec.StartsWith("pcm_") || info.Duration<=0)
                    throw new InvalidDataException("Choose an uncompressed PCM WAV file.");
                waveFile=file;
                replacementSound=info;
                ReplacementTrack.Text=file.Name+"\n"+info.Description;
                ReplacementTrack.ToolTip=file.FullPath;
            }
            else
            {
                sourceSound=info;
                if(audioToolsActive)SyncCleanupScope(true);
                LoadSections();
                SourceTrack.Text=(info.Codec==""?"No original audio":info.Description+
                    $" · offset {info.Offset:+0;-0;0} ms")+$"\nVideo · {Transport.Clock(VideoDuration)}";
                if(!ProjectActive || projectLoading)WaveOffset.Text=DefaultOffset.ToString();
            }
            ToolMessage.Text="";
        }
        catch(Exception ex){if(trackRead==read)ToolMessage.Text=ex.Message;}
        finally{if(trackRead==read){trackRead=null;SoundState();QueueProjectChangeCheck();}}
    }

    private double VideoDuration=>sourceSound is {VideoLength:>0} source?source.VideoLength:length;
    private bool ReplaceRange=>ReplaceScope.SelectedIndex==1;
    private double RangeEnd=>Math.Min(VideoDuration,pointOut);
    private int DefaultOffset=>!ReplaceRange && sourceSound is {Rate:>0} s?s.Offset:0;
    private void OriginalOffset(object sender,RoutedEventArgs e)=>WaveOffset.Text=DefaultOffset.ToString();
    private void SoundState()
    {
        RefreshWaveformState();
        RefreshSpectrumState();
        if(audioToolsActive)DescribeMonitor();
        RefreshEqButtons();
        bool ready=trackRead==null && sourceSound!=null && !wavePending;
        bool range=WavScope.SelectedIndex==1;
        WavTiming.Text=range?Transport.Clock(pointIn)+" – "+Transport.Clock(pointOut):
            (!OnReplacement && CleanupSettings.Active?"Filtered audio without added silence.":"Original audio without restoration or added silence.");
        ExtractWave.IsEnabled=ready && sourceSound!.Rate>0 && (!range || pointOut>pointIn);
        CleanupState(ready);
        RefreshSectionComparison();
        BrowseWave.IsEnabled=ready;
        ReplaceScope.IsEnabled=!wavePending;
        bool local=ReplaceRange;
        bool bounds=pointIn>=0 && RangeEnd>pointIn && pointOut<=VideoDuration+.3;
        MuteOutside.Visibility=local?Visibility.Visible:Visibility.Collapsed;
        ReplaceTiming.Text=local?(bounds?$"{Transport.Clock(pointIn)} – {Transport.Clock(RangeEnd)} · offset from In":"Set valid In and Out points in Video Editing."):"Offset from the start of the video.";
        RemuxHint.Text=(local?(MuteOutside.IsChecked==true?"Silence before In and after Out.":"Keep original audio before In and after Out."):"Replace the entire soundtrack.")+" The new MKV copies the full video. The original stays intact.";
        double target=local?RangeEnd-pointIn:VideoDuration;
        bool valid=int.TryParse(WaveOffset.Text,out int ms) && Math.Abs((long)ms)<=60000;
        bool canUse=ready && waveFile!=null && replacementSound!=null && valid &&
            (!local || bounds && sourceSound!.Rate>0 && ms/1000d<target && replacementSound.Duration+ms/1000d>0);
        TestWave.IsEnabled=RemuxWave.IsEnabled=canUse;
        KeepOriginalSection.IsEnabled=KeepOriginalWave.IsEnabled=ready && sourceSound!.Rate>0;
        LiveReplacementWave.Visibility=!local && FilterReplacement && !wavePlaying?Visibility.Visible:Visibility.Collapsed;
        LiveReplacementWave.IsEnabled=canUse;
        AuditionWave.IsEnabled=wavePlaying || canUse;
        AuditionWave.Content=wavePlaying?"Return to original audio":local?"Preview range in mpv (30 s)":FilterReplacement?"WAV + draft filters · 30 s":"Listen to WAV · live, unfiltered";
        TestWave.ToolTip=AuditionWave.ToolTip=local?"Start at the playhead inside the range, or two seconds before In if outside.":"Check sync from the playhead.";
        WaveDifference.Text=!valid?"Enter a whole offset within ±60,000 ms.":"";
        if(valid && replacementSound is TrackInfo wav)
        {
            double delta=wav.Duration+ms/1000d-target;
            WaveDifference.Text=$"End difference {delta:+0.000;-0.000;0.000} s"+
                (Math.Abs(delta)<.001?"":delta>0?" · trim excess audio":" · fill end with silence");
            if(local && valid && !canUse && ready)WaveDifference.Text="Check the range, original audio and WAV offset.";
        }
        UpdateSessionSourceButton();
    }

    private async void ChooseWave(object sender,RoutedEventArgs e)
    {
        var pick=new OpenFileDialog{Title=ReplaceRange?"Choose a WAV for the current range":"Choose the cleaned full-length WAV",Filter="PCM audio (*.wav)|*.wav"};
        if(soundFolder!=null)pick.InitialDirectory=soundFolder;
        if(pick.ShowDialog(this)!=true)return;
        StopWave();
        CleanReading.Text="";
        waveFile=null;
        replacementSound=null;
        ReplacementTrack.Text="";
        try
        {
            var f=new FileInfo(pick.FileName);
            await InspectSound(new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime),true);
        }
        catch(Exception ex){ToolMessage.Text=ex.Message;SoundState();}
    }

    private void StopWave()
    {
        // An in-flight audio-add must finish before we can remove its selected WAV.
        if(wavePending)waveCanceled=true;
        if(!wavePlaying)return;
        movie?.Send("audio-remove");
        movie?.Send("set_property","audio-delay",0);
        // After audio-remove, "auto" can leave mpv with no selected track.
        if(originalAudioId is int id)movie?.Send("set_property","aid",id);
        originalAudioId=null;
        wavePlaying=false;
        PreviewLook();
        ToolMessage.Text="";
        SoundState();
    }

    private void Audition(object sender,RoutedEventArgs e)
    {
        if(wavePlaying){StopWave();StartLiveAudioPlayback();return;}
        if(ReplaceRange || (FilterReplacement && sender!=LiveReplacementWave)){WriteAudio(AuditionWave,e);return;}
        if(waveFile==null || movie==null || !movieReady || wavePending)return;
        try
        {
            Edits.CheckSource(waveFile);
            originalAudioId=null;
            waveCanceled=false;
            wavePending=true;
            PreviewLook();
            SoundState();
            ToolMessage.Text="Loading replacement…";
            movie.ReadAudioTracks();
        }
        catch(Exception ex){wavePending=false;PreviewLook();ToolMessage.Text=ex.Message;SoundState();}
    }

    private void AudioTracksReady(JsonElement reply)
    {
        if(!wavePending)return;
        if(waveCanceled || !editing || !audioToolsActive || movie==null || waveFile==null)
        {
            wavePending=false;
            PreviewLook();
            ToolMessage.Text="";
            SoundState();
            return;
        }
        if(!reply.TryGetProperty("data",out var tracks) || tracks.ValueKind!=JsonValueKind.Array)
        {
            PreviewResponse("Could not identify the original audio track.");
            return;
        }
        foreach(var track in tracks.EnumerateArray())
        {
            if(track.TryGetProperty("type",out var type) && type.ToString()=="audio" &&
               track.TryGetProperty("selected",out var selected) && selected.ValueKind==JsonValueKind.True &&
               track.TryGetProperty("id",out var id) && id.ValueKind==JsonValueKind.Number && id.TryGetInt32(out int number))
            {
                originalAudioId=number;
                break;
            }
        }
        movie.PreviewWave(waveFile.FullPath);
    }

    private void PreviewResponse(string error)
    {
        bool wanted=wavePending && !waveCanceled && audioToolsActive && editing;
        wavePending=false;
        if(error!="success"){PreviewLook();ToolMessage.Text="Preview unavailable. "+error;SoundState();return;}
        wavePlaying=true;
        PreviewLook();
        if(!wanted || !int.TryParse(WaveOffset.Text,out int ms) || Math.Abs((long)ms)>60000){StopWave();return;}
        if(!atEnd)NormalShuttle();
        movie?.Send("set_property","audio-delay",ms/1000d);
        ToolMessage.Text="Replacement WAV selected. Use the timeline to check sync.";
        SoundState();
        StartLiveAudioPlayback();
    }

    private void StartLiveAudioPlayback()
    {
        if(!movieReady || dragging || movie==null)return;
        // At EOF do not silently rewind; move the playhead to audition.
        if(atEnd){ToolMessage.Text="Move the playhead before the end to listen.";return;}
        CancelPreviewRange();reviewUntil=null;
        if(paused)PauseMovie(false);
        RenderMovie();
    }

    private void OpenSoundFolder(object sender,RoutedEventArgs e)
    {
        if(soundFolder!=null)Launch(soundFolder,true);
    }

    private async void PlayRangeTest(string path)
    {
        try
        {
            var start=new ProcessStartInfo(prefs.MpvPath){UseShellExecute=false,CreateNoWindow=true};
            foreach(string arg in new[]{"--no-config","--deinterlace=yes","--force-window=yes","--no-resume-playback","--volume="+prefs.PlayerVolume,
                prefs.PlayerMuted?"--mute=yes":"--mute=no","--",path})start.ArgumentList.Add(arg);
            using var process=Process.Start(start)??throw new IOException("Cannot open mpv.");
            await process.WaitForExitAsync();
            if(process.ExitCode!=0)App.Log("Range preview exited with code "+process.ExitCode);
        }
        catch(Exception ex){App.Log(ex.ToString());ToolMessage.Text="Preview unavailable. "+ex.Message;}
        finally {try{File.Delete(path);}catch(Exception ex){App.Log(ex.Message);}}
    }

    private async void WriteAudio(object sender,RoutedEventArgs e)
    {
        if(exporting!=null || movieClip is not Clip clip || !movieReady || sourceSound==null)return;
        bool sourcePreview=sender==ListenSource, saveClean=sender==SaveClean, measure=sender==MeasureClean;
        double previewScroll=AudioToolView.VerticalOffset;
        bool sections=sender==SectionPreview || sender==SectionWav || sender==SectionMux;
        bool preview=sender==SectionPreview || sender==AuditionWave || sourcePreview;
        bool useFile=saveClean || (measure && OnReplacement);
        if(useFile && (waveFile==null || replacementSound==null))return;
        var action=(sender==SectionWav || sender==ExtractWave || saveClean || measure || sourcePreview)?AudioAction.Extract:(sender==TestWave || preview)?AudioAction.Test:AudioAction.Remux;
        bool wav=action==AudioAction.Extract,range=!sections && wav && !useFile && WavScope.SelectedIndex==1;
        AudioCleanup settings=CleanupSettings;
        bool useFilters=sourcePreview || measure || saveClean || (wav ? !OnReplacement : OnReplacement);
        AudioCleanup? filters=!sections && useFilters && settings.Active ? settings : null;
        double from=range?pointIn:action==AudioAction.Test?position:0;
        double to=useFile?replacementSound!.Duration:range?pointOut:VideoDuration;
        if(sourcePreview)
        {
            if(position>=from && position<to)from=position;
            to=Math.Min(to,from+30);
            range=true;
        }
        AudioPatch? patch=!sections && !wav && ReplaceRange?new(pointIn,RangeEnd,MuteOutside.IsChecked==true):null;
        if(patch!=null && action==AudioAction.Test && (position<patch.In || position>=patch.Out))
            from=Math.Max(0,patch.In-2);
        double target=patch==null?to:patch.Out-patch.In;
        if(to<=from){ToolMessage.Text="Move the playhead before the end or check the range.";return;}
        int ms=0;
        Clip sectionInput=clip;
        var plan=sectionPlan;
        var global=globalSound;
        var levels=recordingLook;
        string interpreter=audioPython;
        if(sections)
        {
            if((MasterGain.Value!=levels.Gain || MasterMap.SelectedIndex!=(int)levels.Mapping || (MasterLimit.IsChecked==true)!=levels.Limiter)){SectionNote.Text="Apply recording levels before preview or export.";return;}
            if(DirtyAudio() && MessageBox.Show(this,"Unsaved section changes will be excluded. Continue with saved settings?","Audio",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(GlobalPreset.SelectedIndex!=(global==null?0:Array.IndexOf(SoundSection.Keys,global.Mode)+1))
            { SectionNote.Text="Click Apply to save the global preset first.";return; }
            if(trackRead!=null || wavePending || sectionLocked)
            { SectionNote.Text="Audio or saved sections are unavailable. Check source audio and section status.";return; }
            if(global==null && levels.Audio()=="" && !Array.Exists(plan,a=>a.Enabled))
            { SectionNote.Text="Apply a global preset or recording levels, or save an enabled audio section.";return; }
            ms=sourceSound.Offset;
            if(SectionBase.SelectedIndex==1)
            {
                if(ReplaceRange || waveFile==null || replacementSound==null || !int.TryParse(WaveOffset.Text,out ms) || Math.Abs((long)ms)>60000)
                { SectionNote.Text="Choose Entire video and a matching WAV with a valid offset below.";return; }
                if(Math.Abs(replacementSound.Duration+ms/1000d-to)>.25)
                { SectionNote.Text="The WAV must match the full video within 250 ms including offset.";return; }
                sectionInput=waveFile;
            }
            if(levels.Mapping!=AudioMapping.Silence && (global?.Python==true || Array.Exists(plan,a=>a.Enabled && a.Python)) && !File.Exists(interpreter))
            { SectionNote.Text="Open Settings → Python setup and choose an interpreter.";return; }
            SectionNote.Text="Using saved sections, presets and recording levels.";
        }
        if(!sections && !wav && (waveFile==null || replacementSound==null || !int.TryParse(WaveOffset.Text,out ms)))return;
        CancelEqAudition();
        StopWave();
        PauseMovie(true);
        using var job=new CancellationTokenSource();
        try
        {
            if(!sections && !wav && Math.Abs(replacementSound!.Duration+ms/1000d-target)>.25 &&
                MessageBox.Show(this,WaveDifference.Text+".\nThe WAV should cover "+(patch==null?"the entire video":"the current range")+". Continue?",
                    "Check replacement length",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            string folder=soundFolder??prefs.ExportFolder();
            string suffix=sections && wav?"-restored.wav":filters!=null && wav?(range?"-range-filtered.wav":"-filtered.wav"):wav?(range?"-range.wav":"-audio.wav"):action==AudioAction.Test?"-sync-test.mkv":"-restored.mkv";
            var save=new SaveFileDialog{Title=wav?"Save PCM WAV":"Save new MKV",DefaultExt=wav?".wav":".mkv",
                Filter=wav?"Wave audio|*.wav":"Matroska video|*.mkv",FileName=Path.GetFileNameWithoutExtension(clip.Name)+suffix,
                OverwritePrompt=false,InitialDirectory=Directory.Exists(folder)?folder:Path.GetDirectoryName(clip.FullPath)!};
            if(!measure && !preview && save.ShowDialog(this)!=true)return;
            string dest=preview || measure?Path.Combine(Path.GetTempPath(),"VCS-preview-"+Guid.NewGuid().ToString("N")+(wav?".wav":".mkv")):save.FileName;
            if(ProtectedInput(dest)!=null || waveFile!=null && RangeExport.MatchesSource(dest,waveFile.FullPath))
            {
                MessageBox.Show(this,"This file is being used as an input and cannot be overwritten.\n\n"+dest+
                    "\n\nChoose a different output filename or folder.","Protected input file",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            ReplaceConsent? consent=null;
            if(File.Exists(dest))
            {
                if(sections && (wav || preview))throw new IOException("Choose a new filename for restored sections.");
                consent=ReplaceConsent.Read(dest);
                if(MessageBox.Show(this,"Replace "+dest+" after verification?","Replace output",MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            var writer=new RangeExport(SoundTool("ffmpeg"),SoundTool("ffprobe"),App.Log){
                KeepOriginalAudio=action==AudioAction.Remux && sourceSound!.Rate>0 &&
                    (sections?KeepOriginalSection.IsChecked==true:KeepOriginalWave.IsChecked==true)};
            var music=wav && !useFile?null:waveFile;
            exporting=job;
            TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=EditorTabs.IsEnabled=AudioActions.IsEnabled=false;
            ExportFooter.Visibility=Visibility.Visible;
            OpenSectionOutput.Visibility=OpenAudioFolder.Visibility=Visibility.Collapsed;
            CancelExport.IsEnabled=true;
            ExportFile.Text=measure?"Loudness analysis":Path.GetFileName(dest);
            ExportElapsed.Text=ToolMessage.Text="";
            ShowStage(new("Preparing audio…"));
            var watch=Stopwatch.StartNew();
            IProgress<ExportProgress> progress=new Progress<ExportProgress>(s=>{
                if(exporting!=job || job.IsCancellationRequested)return;
                ShowStage(s);
                ExportElapsed.Text="Total elapsed  "+ElapsedClock(watch.Elapsed.TotalSeconds);
            });
            if(measure)
            {
                CleanReading.Text="";
                string reading=await Task.Run(()=>writer.MeasureAudio(music??clip,from,to-from,range,settings,progress.Report,job.Token));
                CleanReading.Text=(useFile?"WAV":range?"Current range":"Entire track")+
                    (settings.Active?" · filtered":" · original")+"\n"+reading;
                return;
            }
            if(sections)
                await Task.Run(()=>writer.Sections(clip,sectionInput,plan,interpreter,action,dest,from,to,ms,progress.Report,job.Token,global,levels,consent));
            else await Task.Run(()=>writer.AudioFile(action,clip,music,dest,from,to,ms,consent,progress.Report,job.Token,range,patch,filters));
            if(preview)
            {
                ToolMessage.Text="Opening preview in mpv…";
                PlayRangeTest(dest);
                return;
            }
            soundFolder=Path.GetDirectoryName(dest);
            ToolMessage.Text="Verified and saved · "+ElapsedClock(watch.Elapsed.TotalSeconds)+"\n"+dest;
            OpenAudioFolder.Visibility=Visibility.Visible;
            if(sections && !wav)
            {
                OpenSectionOutput.Tag=dest;
                OpenSectionOutput.Visibility=Visibility.Visible;
            }
            if(string.Equals(CurrentPath,soundFolder,StringComparison.OrdinalIgnoreCase))_=Scan();
        }
        catch(OperationCanceledException){ToolMessage.Text="Canceled. No output published.";}
        catch(Exception ex){App.Log(ex.ToString());ToolMessage.Text=ex.Message;}
        finally
        {
            if(exporting==job)
            {
                exporting=null;
                ExportFooter.Visibility=Visibility.Collapsed;
                ExportBar.IsIndeterminate=false;
                TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=EditorTabs.IsEnabled=AudioActions.IsEnabled=true;
                UpdateSessionSourceButton();
                if(preview)
                {
                    if(sourcePreview)DraftPreviewStatus.Text=ToolMessage.Text;
                    else if(sections)SectionNote.Text=ToolMessage.Text;
                    else WaveDifference.Text=ToolMessage.Text;
                    UpdateLayout();
                    AudioToolView.ScrollToVerticalOffset(previewScroll);
                }
                else if(measure && CleanReading.Text.Length>0)CleanReading.BringIntoView();
                else ToolMessage.BringIntoView();
            }
        }
    }
}
