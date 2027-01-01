using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private RecordingSession? recordingSession;
    private int activeSourceIndex=-1;
    private bool openingSessionEditor;
    private readonly Dictionary<int,(EditorHistory Video,NamedHistory<AudioPlan> Audio)> sourceHistories=new();
    private bool updatingSessionSelector, switchingSessionSource, sessionSelectionQueued;
    private RecordingViewState? ActiveSessionView=>recordingSession is RecordingSession session && activeSourceIndex>=0
        ?session.View(activeSourceIndex):PortableView;

    // Only called after the leave/discard prompts succeed, and never after an
    // unsuccessful source load. The draft and all sidecar writes remain separate.
    private void RememberSessionView()
    {
        if(recordingSession is not RecordingSession session || activeSourceIndex<0 || !movieReady || length<=0)return;
        double playhead=RecordingViewState.Bookmark(position,length,atEnd,reversePlayback);
        var previous=session.View(activeSourceIndex);
        var view=editing && !editReadFailed
            ?new RecordingViewState(playhead,selectedRange>=0 && selectedRange<cuts.Count?cuts[selectedRange].Name:null,
                cuts.Where(c=>excluded.Contains(c.Name)).Select(c=>c.Name))
            :previous.WithPosition(playhead);
        session.Remember(activeSourceIndex,view);
    }

    private void OpenRecordingSession(Clip[] selected)
    {
        if(closing || ProjectBusy || movieClip!=null || !WorkspacePanel.IsVisible)return;
        try
        {
            var session=new RecordingSession(selected);
            foreach(var source in session.Sources)Edits.CheckSource(source);
            if(!BeginUntitledSession(session))return;
            StartPlayer(session.Sources[0]);
        }
        catch(Exception ex){Notify(ex.Message);}
    }

    private void ShowSessionHeader()
    {
        bool active=recordingSession!=null || ProjectActive;
        SessionHeader.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        SessionScope.Visibility=AssemblyAddPanel.Visibility=recordingSession!=null?Visibility.Visible:Visibility.Collapsed;
        AssemblyAddStatus.Text="";
        updatingSessionSelector=true;
        try
        {
            if(recordingSession is RecordingSession session)
            {
                SessionSources.ItemsSource=session.Sources.Select((c,i)=>$"{i+1}. {c.Name}").ToArray();
                SessionSources.SelectedIndex=activeSourceIndex;
                SessionStatus.Text=$"Source {activeSourceIndex+1} of {session.Sources.Count}";
                SessionSources.ToolTip="Choose a recording to open it.\n"+movieClip?.FullPath;
            }
            else
            {
                SessionSources.ItemsSource=active && movieClip!=null?new[]{"1. "+movieClip.Name}:null;
                SessionSources.SelectedIndex=active && movieClip!=null?0:-1;
                SessionStatus.Text=active?"Source 1 of 1":"";
                SessionSources.ToolTip=movieClip?.FullPath;
            }
        }
        finally{updatingSessionSelector=false;}
        UpdateSessionSourceButton();
    }

    private bool CanSwitchSessionSource=>recordingSession!=null && !closing && !ProjectBusy &&
        !switchingSessionSource && (movieReady || movie==null);

    private void UpdateSessionSourceButton()
    {
        if(SessionSources==null)return;
        SessionSources.IsEnabled=CanSwitchSessionSource;
        AddSourceButton.IsEnabled=CanManageProjectSources && movieClip!=null && RecordingSession.SupportedContainer(movieClip.FullPath);
        RemoveSourceButton.IsEnabled=CanManageProjectSources && recordingSession!=null;
        RefreshSourceRestoreMenu();
        RefreshSessionAssemblyControls();
        RefreshSectionComparison();
        RefreshHistoryAvailability();
    }

    private void SessionSourceSelected(object sender,SelectionChangedEventArgs e)
    {
        if(SessionSources==null || SessionSources.IsDropDownOpen)return;
        QueueSessionSwitch();
    }

    // Wait for the selection to be committed: browsing with arrow keys in the
    // open dropdown must not repeatedly tear down and reload recordings.
    private void SessionSourceDropDownClosed(object sender,EventArgs e)=>QueueSessionSwitch();

    private void QueueSessionSwitch()
    {
        if(updatingSessionSelector || switchingSessionSource || sessionSelectionQueued || recordingSession==null)return;
        sessionSelectionQueued=true;
        var originalSession=recordingSession;
        Dispatcher.BeginInvoke(new Action(()=>{
            sessionSelectionQueued=false;
            if(!ReferenceEquals(recordingSession,originalSession) || SessionSources.IsDropDownOpen)return;
            SwitchSessionSource();
        }));
    }

    private void SelectActiveSessionSource()
    {
        updatingSessionSelector=true;
        try{SessionSources.SelectedIndex=activeSourceIndex;}
        finally{updatingSessionSelector=false;}
    }

    private void SwitchSessionSource()
    {
        if(recordingSession is not RecordingSession session)return;
        int index=SessionSources.SelectedIndex;
        if(index==activeSourceIndex)return;
        if(!CanSwitchSessionSource || index<0 || index>=session.Sources.Count)
        {SelectActiveSessionSource();return;}
        switchingSessionSource=true;
        try
        {
            Edits.CheckSource(session.Sources[index]);
            if(!CanLeaveSession() || !RememberProjectSource())
            {SelectActiveSessionSource();return;}
            // Reuse the existing teardown and persisted source-local state.
            RememberSessionView();
            // Applied audio history is independent of video draft history.
            // Do not resurrect video drafts the user explicitly discarded.
            sourceHistories[activeSourceIndex]=(draftChanged?new EditorHistory():history,audioHistory);
            history=new();audioHistory=new();
            ClosePlayer(keepSession:true);
            activeSourceIndex=index;
            if(sourceHistories.TryGetValue(index,out var savedHistory))
            {history=savedHistory.Video;audioHistory=savedHistory.Audio;sourceHistories.Remove(index);}
            MarkTab(LibraryTab);
            StartPlayer(session.Sources[index]);
        }
        catch(Exception ex){Notify(ex.Message);SelectActiveSessionSource();}
        finally{switchingSessionSource=false;UpdateSessionSourceButton();}
    }

    private bool CanLeaveSession(bool endSession=false)=>!projectResolving && !projectLoading && CanLeaveEditor() &&
        (recordingSession==null && !ProjectActive || ConfirmSessionAudioDiscard()) &&
        (!endSession || (ProjectActive || ConfirmAssemblyDiscard()) && ConfirmProjectLeave());

    private bool ConfirmSessionAudioDiscard()
    {
        if(sourceSound==null && sectionLocked)return true;
        bool dirty=DirtyAudio() || (sourceSound!=null &&
            (MasterGain.Value!=recordingLook.Gain || MasterMap.SelectedIndex!=(int)recordingLook.Mapping ||
             (MasterLimit.IsChecked==true)!=recordingLook.Limiter)) ||
            (!sectionLocked && GlobalPreset.SelectedIndex!=(globalSound==null?0:Array.IndexOf(SoundSection.Keys,globalSound.Mode)+1));
        return !dirty || MessageBox.Show(this,ProjectActive?"Discard unapplied audio changes? Applied edits remain in the project until saved or discarded.":"Discard unapplied audio changes for this recording? Saved settings remain on disk.",
            "Unsaved audio changes",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }

    private void ClearRecordingSession()
    {
        recordingSession=null;
        sourceHistories.Clear();
        activeSourceIndex=-1;
        openingSessionEditor=false;
        ShowSessionHeader();
    }

    private Clip? ProtectedInput(string destination)
    {
        if(movieClip is Clip clip && RangeExport.MatchesSource(clip.FullPath,destination))return clip;
        var source=recordingSession?.ProtectedSource(destination);
        if(source!=null)return source;
        // A removed source remains recoverable for the current open project.
        var removed=removedProjectSources.Select(r=>r.Clip).FirstOrDefault(c=>RangeExport.MatchesSource(c.FullPath,destination));
        if(removed!=null)return removed;
        // Include replacement WAVs belonging to inactive project recordings.
        var media=(portableProject?.Media??[]).Concat(removedProjectSources.SelectMany(r=>r.Source.Media)).FirstOrDefault(m=>m.LastKnownPath!=null &&
            RangeExport.MatchesSource(m.LastKnownPath,destination));
        return media==null?null:new Clip(media.Name,media.LastKnownPath!,media.Bytes,media.ModifiedUtc.LocalDateTime);
    }
}
