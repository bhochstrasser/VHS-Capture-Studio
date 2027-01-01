using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Studio;

public partial class MainWindow
{
    private bool editing, draftChanged, loadingRange, rangePreview, previewStarted, editReadFailed;
    private double pointIn,pointOut;
    private bool defaultMarkOut;
    private double DefaultMarkOut=>Edits.DefaultEnd(length,probedLength);
    private int selectedRange=-1;
    private int rangeWheelRemainder;
    private List<Cut> cuts=new();
    private CancellationTokenSource? exporting;
    private string ProjectPath => ProjectWorkspace.EditPath(projectWorkingFolder??Path.Combine(App.Home,"Edits"),movieClip!);
    private string? lastExportFolder;

    private void SetupEditor()
    {
        SetupRestoration();
        SetupAudioTools();
        SetupFades();
        SetupOutput();
    }

    private bool CanLeaveEditor()
    {
        if(exporting!=null)return false;
        if(restoring && !ConfirmRestoreDiscard())return false;
        return !draftChanged || MessageBox.Show(this,ProjectActive?"Discard unapplied changes to this range? Applied edits remain in the project until saved or discarded.":"Discard unsaved changes to this range? Saved ranges will stay on disk.",
            "Unsaved range",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }

    private void ResetEditor()
    {
        editing=draftChanged=editReadFailed=defaultMarkOut=false;
        ResetAudioTools();
        ResetScan();
        ResetRestoration();
        history.Clear();
        HistoryButtons();
        CancelPreviewRange();
        EditorPanel.Visibility=SelectionBand.Visibility=Visibility.Collapsed;
        EditButton.Content="Edit";
        ShowExports.Visibility=Visibility.Collapsed;
        EditStatus.Text="";
        RangeList.ItemsSource=null;
        rangeWheelRemainder=0;
        selectedRange=-1;
        excluded.Clear();
        cuts=new();
    }

    private void ToggleEditor(object sender,RoutedEventArgs e)
    {
        if(editing)
        {
            if(ProjectActive){BackToFiles(sender,e);return;}
            if(!CanLeaveSession())return;
            RememberSessionView();
            ResetEditor();
        }
        else
        {
            if(!movieReady || movieClip==null || length<=0)return;
            if(!ProjectActive && recordingSession==null && !BeginUntitledProject(movieClip))return;
            PauseMovie(true);
            showInfo=false;
            editing=true;
            ShowSessionHeader();
            excluded.Clear();
            ResetFades();
            Normalize.IsChecked=false;
            AudioOffset.Text="0";
            string stem=Path.GetFileNameWithoutExtension(movieClip.Name);
            JoinName.Text=stem[..Math.Min(stem.Length,125)]+"_joined";
            EditButton.Content=ProjectActive?"Close project":"Close editor";
            try { Edits.CheckSource(movieClip); recordingLook=Restoration.Read(LookPath).GetValueOrDefault("Recording")??new(); cuts=Edits.Read(ProjectPath); Edits.Validate(cuts,length); }
            catch(Exception ex) { editReadFailed=true; cuts=new(); EditStatus.Text="Editing unavailable. "+ex.Message; }
            var view=ActiveSessionView;
            if(view!=null && !editReadFailed)
                excluded.UnionWith(view.ExcludedIn(cuts));
            loadingRange=true;
            RangeList.ItemsSource=cuts;
            LoadRange(editReadFailed?-1:view?.SelectedIndex(cuts)??-1);
            newProjectPending=false;
            if(portableProject!=null)untitledInitialization=RestoreProjectControls();
            else if(untitledProject)untitledInitialization=InitializeUntitledControls();
        }
        UpdateInfoPanel();
        PlayerPage.Focus();
    }

    private void LoadRange(int index)
    {
        CancelPreviewRange();
        loadingRange=true;
        selectedRange=index;
        defaultMarkOut=index<0;
        RangeList.SelectedIndex=index;
        if(index>=0)
        {
            var cut=cuts[index];
            CutName.Text=cut.Name;
            pointIn=cut.Start;
            pointOut=cut.End;
            RangeList.ScrollIntoView(cut);
        }
        else
        {
            var stem=Path.GetFileNameWithoutExtension(movieClip!.Name);
            stem=stem[..Math.Min(stem.Length,110)];
            int n=1;
            string name;
            do {name=$"{stem}_{n++:00}";} while(cuts.Any(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)));
            CutName.Text=name;
            pointIn=0;
            pointOut=DefaultMarkOut;
        }
        LoadLookDraft(index>=0?cuts[index]:null);
        loadingRange=draftChanged=false;
        RenderRange();
    }

    // Follow duration refinements only for an unsaved, untouched end mark.
    // Naming/restoration changes and Mark In do not turn it into a fixed end.
    private void RefreshDefaultMarkOut()
    {
        if(!editing || selectedRange>=0 || !defaultMarkOut || pointOut==DefaultMarkOut)return;
        pointOut=DefaultMarkOut;
        RenderRange();
    }

    private void NewRange(object sender,RoutedEventArgs e)
    {
        if(CanLeaveEditor()){ LoadRange(-1); EditStatus.Text=""; }
    }

    private void RangeMouseWheel(object sender,MouseWheelEventArgs e)
    {
        // A saved-range row is much taller than a normal text line. Use one
        // logical item per 120-unit wheel detent, independent of system line count.
        if(RangeList.Template.FindName("RangeScroll",RangeList) is not ScrollViewer scroll || scroll.ScrollableHeight<=0)
        {
            rangeWheelRemainder=0;
            return; // Let the surrounding panel scroll if the list fits.
        }
        if(rangeWheelRemainder!=0 && Math.Sign(rangeWheelRemainder)!=Math.Sign(e.Delta))
            rangeWheelRemainder=0;
        rangeWheelRemainder+=e.Delta;
        int detents=rangeWheelRemainder/120;
        rangeWheelRemainder%=120;
        for(int i=0;i<Math.Abs(detents);i++)
        {
            if(detents>0)scroll.LineUp();
            else scroll.LineDown();
        }
        e.Handled=true; // Keep the wheel inside the list, including at its ends.
    }

    private void RangeSelected(object sender,SelectionChangedEventArgs e)
    {
        if(loadingRange || RangeList.SelectedIndex<0 || RangeList.SelectedIndex==selectedRange)return;
        if(!CanLeaveEditor())
        {
            loadingRange=true;
            RangeList.SelectedIndex=selectedRange;
            loadingRange=false;
            return;
        }
        LoadRange(RangeList.SelectedIndex);
        EditStatus.Text="";
        SeekPoint(pointIn);
    }

    private void NameEdited(object sender,TextChangedEventArgs e)
    {
        if(!editing || loadingRange)return;
        draftChanged=true;
        RenderRange();
    }

    private void SetPoint(bool start)
    {
        if(editReadFailed || !movieReady || dragging || !editing || movieFull || exporting!=null)return;
        CancelPreviewRange();
        PauseMovie(true);
        double t=CurrentEditTime;
        if((start?pointIn:pointOut)==t && (start || !defaultMarkOut))return;
        history.Remember(Snapshot(),start?"Mark In":"Mark Out");
        if(start) pointIn=t; else { pointOut=t; defaultMarkOut=false; }
        draftChanged=true;
        EditStatus.Text="";
        RenderRange();
    }

    private void MarkPoint(object sender,RoutedEventArgs e)=>SetPoint((string)((Button)sender).Tag=="in");
    private void GoPoint(object sender,RoutedEventArgs e)=>SeekPoint((string)((Button)sender).Tag=="in"?pointIn:pointOut);
    private void SeekPoint(double t)
    {
        ResetMarkPosition();
        CancelPreviewRange();
        PauseMovie(true);
        movie?.Send(Transport.Seek(t,true));
    }

    private void RenderRange()
    {
        HistoryButtons();
        UpdateAssembly();
        DescribeLook();
        if(audioToolsActive)SoundState();
        InClock.Text=Transport.Clock(pointIn);
        OutClock.Text=Transport.Clock(pointOut);
        bool valid=pointOut>pointIn;
        CutDuration.Text=valid ? "Length  "+Transport.Clock(pointOut-pointIn) : "Out must follow In";
        SaveRangeButton.Content=selectedRange<0?"Add range":"Update range";
        SaveRangeButton.IsEnabled=valid && !string.IsNullOrWhiteSpace(CutName.Text);
        PreviewRangeButton.IsEnabled=valid && movieReady;
        RemoveRangeButton.IsEnabled=selectedRange>=0;
        ExportOne.IsEnabled=selectedRange>=0 && !draftChanged;
        ExportAll.IsEnabled=cuts.Count>0 && !draftChanged;
        CutControls.IsEnabled=!editReadFailed && exporting==null;
        RangeCount.Text=$"SAVED RANGES  ·  {cuts.Count}"+(draftChanged?"     UNSAVED CHANGES":"");
        DrawRange();
    }

    private void DrawRange()
    {
        DrawWaveformHead();
        if(audioToolsActive || !editing || movieFull || pointOut<=pointIn || length<=0)
        {SelectionBand.Visibility=Visibility.Collapsed;return;}
        double scale=SeekBar.ActualWidth/length;
        SelectionBand.Visibility=Visibility.Visible;
        SelectionBand.Margin=new Thickness(pointIn*scale,0,0,0);
        SelectionBand.Width=Math.Max(2,(pointOut-pointIn)*scale);
    }

    private void SaveRange(object sender,RoutedEventArgs e)
    {
        var list=new List<Cut>(cuts);
        var cut=DraftCut() with{Name=CutName.Text.Trim()};
        if(selectedRange<0) list.Add(cut); else list[selectedRange]=cut;
        if(selectedRange>=0 && excluded.Contains(cuts[selectedRange].Name))excluded.Add(cut.Name);
        else excluded.Remove(cut.Name);
        CommitRanges(list,selectedRange<0?list.Count-1:selectedRange,selectedRange<0?"Add range":"Update range");
    }

    private void RemoveRange(object sender,RoutedEventArgs e)
    {
        if(selectedRange<0 || MessageBox.Show(this,"Remove this range from the list? Video files will stay in place.",
            "Remove range",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var list=new List<Cut>(cuts);
        list.RemoveAt(selectedRange);
        CommitRanges(list,-1,"Remove range");
    }

    private bool CommitRanges(List<Cut> list,int index,string label)
    {
        try
        {
            Edits.CheckSource(movieClip!);
            Edits.Validate(list,length);
            Edits.Save(ProjectPath,list);
            history.Remember(Snapshot(),label);
            cuts=list;
            loadingRange=true;
            RangeList.ItemsSource=cuts;
            LoadRange(index);
            EditStatus.Text=index<0?"Range removed.":"Saved. Choose New range to mark another clip.";
            return true;
        }
        catch(Exception ex){Notify(ex.Message);return false;}
    }

    private void CancelPreviewRange()
    {
        rangePreview=previewStarted=false;
        PreviewRangeButton.Content="Preview";
    }

    private void PreviewRange(object sender,RoutedEventArgs e)
    {
        if(rangePreview){CancelPreviewRange();PauseMovie(true);return;}
        PauseMovie(true);
        NormalShuttle();
        SeekPoint(pointIn);
        rangePreview=true;
        PreviewRangeButton.Content="Stop";
        PauseMovie(false);
    }

    private void PreviewPosition()
    {
        if(!rangePreview)return;
        if(position>=pointIn-.1 && position<pointOut)previewStarted=true;
        if(atEnd || (previewStarted && position>=pointOut))
        {
            CancelPreviewRange();
            PauseMovie(true);
        }
    }

    private static string ElapsedClock(double seconds)
    {
        long n=(long)Math.Clamp(Math.Round(seconds),0,360000000);
        return $"{n/3600:00}:{n/60%60:00}:{n%60:00}";
    }

    private void ShowStage(ExportProgress state)
    {
        ExportStage.Text=state.Stage;
        ExportBar.IsIndeterminate=state.Fraction==null;
        ExportBar.Value=state.Fraction??0;
        ExportPercent.Text=state.Fraction is double n?$"{(int)Math.Round(n*100)}%":"";
        ExportSpeed.Text=state.Speed>0?$"Speed  {state.Speed:0.0}×":"";
        if(state.Remaining is double eta)ExportSpeed.Text+="   ·   Stage remaining  "+ElapsedClock(eta);
    }

    private void StopExport(object sender,RoutedEventArgs e)
    {
        exporting?.Cancel();
        CancelExport.IsEnabled=false;
        ExportStage.Text="Canceling…";
        ExportBar.IsIndeterminate=true;
        ExportPercent.Text=ExportSpeed.Text="";
    }
    private void OpenExports(object sender,RoutedEventArgs e)
    {
        if (lastExportFolder != null) Launch(lastExportFolder,true);
    }

    private async void ExportRanges(object sender,RoutedEventArgs e)
    {
        if(exporting!=null || draftChanged || movieClip is not Clip clip || !movieReady)return;
        var join=sender==JoinButton?Included():null;
        if(join!=null && join.Length<2)return;
        var batch=join!=null?new[]{new Cut(JoinName.Text.Trim(),0,Fades(true).Plan(join).Duration)}:
            sender==ExportOne ? new[]{cuts[selectedRange]} : cuts.ToArray();
        var kind=CurrentKind;
        string folder=prefs.ExportFolder();
        // Check the entire selection before pausing playback or asking about replacements.
        foreach (var cut in batch)
        {
            if (ProtectedInput(RangeExport.Destination(folder,cut,kind)) is not Clip protectedClip) continue;
            string name = protectedClip.Name;
            string field = join == null ? "output name for this range" : "joined output name";
            EditStatus.Text = $"Export blocked. This would overwrite {name}.";
            MessageBox.Show(this, $"This export would overwrite a source recording.\n{protectedClip.FullPath}\n\n" +
                $"Choose another output folder, change the {field}, or select a format with a different extension. " +
                "No files were written.",
                "Source recording protected", MessageBoxButton.OK, MessageBoxImage.Warning);
            if (join != null) { JoinName.Focus(); JoinName.SelectAll(); }
            else if (selectedRange >= 0 && selectedRange < cuts.Count && cuts[selectedRange] == cut)
            { CutName.Focus(); CutName.SelectAll(); }
            return;
        }
        string? bin=prefs.ToolFolder;
        string Locate(string name)=>MediaTools.Locate(name,bin,AppContext.BaseDirectory,Environment.GetEnvironmentVariable("PATH")??"")
            ?? throw new FileNotFoundException("Choose the FFmpeg and FFprobe folder in Settings.");
        using var stop=new CancellationTokenSource();
        exporting=stop;
        CancelPreviewRange();
        PauseMovie(true);
        EditorTabs.IsEnabled=TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=CutControls.IsEnabled=false;
        EditStatus.Text="";
        ExportFile.Text=ExportElapsed.Text="";
        ExportFooter.Visibility=Visibility.Visible;
        CancelExport.IsEnabled=true;
        ShowStage(new("Checking destinations…"));
        var elapsed=new System.Diagnostics.Stopwatch();
        var ticker=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        ticker.Tick+=(_,_)=>ExportElapsed.Text="Total elapsed  "+ElapsedClock(elapsed.Elapsed.TotalSeconds);
        ShowExports.Visibility=Visibility.Collapsed;
        int done=0;
        string? audioWork=null;
        var reports=new List<string>();
        try
        {

            if(prefs.OutputFolder!=null && !Directory.Exists(folder))
                throw new IOException("Output folder unavailable. Reconnect the drive or choose another folder.");
            var finish=ReadFinish(kind,join!=null);
            var settings=kind==OutputKind.Working?null:ReadOutput();
            var choices=new Dictionary<string,ReplaceConsent>(StringComparer.OrdinalIgnoreCase);
            foreach(var cut in batch)
            {
                cut.Validate(double.MaxValue);
                var path=RangeExport.Destination(folder,cut,kind);
                if(File.Exists(path))choices.Add(path,ReplaceConsent.Read(path));
            }
            if(choices.Count>0)
            {
                var answer=sender==ExportAll?AskBatch(choices.Keys.ToArray()):
                    MessageBox.Show(this,"Replace "+Path.GetFileName(choices.Keys.First())+"?\n\nThe existing export stays in place until verification succeeds.",
                    "Replace export?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
                if(answer==MessageBoxResult.Cancel || (sender!=ExportAll && answer!=MessageBoxResult.Yes))
                {EditStatus.Text="Export canceled.";return;}
                if(answer==MessageBoxResult.No)
                {
                    batch=batch.Where(c=>!choices.ContainsKey(RangeExport.Destination(folder,c,kind))).ToArray();
                    reports.Add($"Skipped {choices.Count} existing exports.");
                    if(batch.Length==0){EditStatus.Text="No new exports.";return;}
                }
            }
            elapsed.Start();
            ticker.Start();
            ShowStage(new("Reading recording info…"));
            var writer=new RangeExport(Locate("ffmpeg"),Locate("ffprobe"),App.Log){Settings=settings,PreferNvdec=PreferGpu.IsChecked==true,KeepOriginalAudio=kind!=OutputKind.Working && KeepOriginalMp4.IsChecked==true};
            var info=await Task.Run(()=>PlaybackInfo.Read(tools,bin,clip.FullPath,stop.Token,inspectFields:false));
            if(kind!=OutputKind.Working && Mp4Primary.SelectedIndex>0)
            {
                if(info.Audio=="No audio stream")throw new IOException("This export requires a recording with audio.");
                Directory.CreateDirectory(folder);
                audioWork=Directory.CreateDirectory(Path.Combine(folder,".vcs-audio-"+Guid.NewGuid().ToString("N"))).FullName;
                await PrepareMp4Audio(writer,clip,Path.Combine(audioWork,"primary.wav"),stop);
            }
            foreach(var cut in batch)
            {
                int current=done+1;
                ExportFile.Text=$"{current}/{batch.Length}   {cut.Name}";
                ExportFile.ToolTip=cut.Name;
                ShowStage(new("Preparing export…"));
                var progress=new Progress<ExportProgress>(s=>{
                    if(exporting==stop && current==done+1 && !stop.IsCancellationRequested)
                        ShowStage(s);
                });
                string notice=await Task.Run(()=>writer.One(clip,cut,folder,kind,info,
                    ((IProgress<ExportProgress>)progress).Report,stop.Token,recordingLook,
                    choices.GetValueOrDefault(RangeExport.Destination(folder,cut,kind)),join,finish));
                lastExportFolder=folder;
                done++;
                if(notice.Length>0)reports.Add(cut.Name+" · "+notice);
            }
            elapsed.Stop();
            string Summary(double seconds)=>$"{ElapsedClock(seconds)}  ·  {writer.MediaSeconds/Math.Max(.001,seconds):0.0}×";
            EditStatus.Text=$"Saved {done} to {folder}. Decode verified.\nEncoding  {Summary(writer.EncodeSeconds)}"+
                $"\nVerification · {writer.Decoder}  {Summary(writer.VerifySeconds)}\nTotal elapsed  {ElapsedClock(elapsed.Elapsed.TotalSeconds)}";
            App.Log(EditStatus.Text);
        }
        catch(OperationCanceledException){EditStatus.Text=$"Canceled. {done} saved.";}
        catch(Exception ex){ App.Log(ex.ToString()); EditStatus.Text=$"Stopped. {done} saved.\n"+ex.Message;}
        finally
        {
            if(audioWork!=null)try{Directory.Delete(audioWork,true);}catch(Exception ex){App.Log(ex.Message);}
            exporting=null;
            if(reports.Count>0)EditStatus.Text+="\n"+string.Join("\n",reports);
            ticker.Stop();
            ExportBar.IsIndeterminate=false;
            ExportFooter.Visibility=Visibility.Collapsed;
            ShowExports.Visibility=done>0?Visibility.Visible:Visibility.Collapsed;
            EditorTabs.IsEnabled=TopBar.IsEnabled=PlayerHeader.IsEnabled=TransportPanel.IsEnabled=CutControls.IsEnabled=true;
            UpdateSessionSourceButton();
            EditStatus.BringIntoView();
            if(done>0 && string.Equals(CurrentPath,folder,StringComparison.OrdinalIgnoreCase)) _=Scan();
        }
    }
}
