using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private RecordingSession? recordingSession;
    private int activeSourceIndex=-1;
    private bool openingSessionEditor;
    private RecordingViewState? ActiveSessionView=>recordingSession is RecordingSession session && activeSourceIndex>=0
        ?session.View(activeSourceIndex):null;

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
        if(closing || movieClip!=null || RecordingBusy || preview!=null || !WorkspacePanel.IsVisible)return;
        try
        {
            var session=new RecordingSession(selected);
            foreach(var source in session.Sources)Edits.CheckSource(source);
            recordingSession=session;
            activeSourceIndex=0;
            StartPlayer(session.Sources[0]);
        }
        catch(Exception ex){Notify(ex.Message);}
    }

    private void ShowSessionHeader()
    {
        bool active=recordingSession!=null;
        SessionHeader.Visibility=SessionScope.Visibility=AssemblyAddPanel.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        AssemblyAddStatus.Text="";
        if(recordingSession is RecordingSession session)
        {
            SessionSources.ItemsSource=session.Sources.Select((c,i)=>$"{i+1}. {c.Name}").ToArray();
            SessionSources.SelectedIndex=activeSourceIndex;
            SessionStatus.Text=$"Source {activeSourceIndex+1} of {session.Sources.Count}";
            SessionSources.ToolTip=movieClip?.FullPath;
        }
        else
        {
            SessionSources.ItemsSource=null;
            SessionStatus.Text="";
        }
        UpdateSessionSourceButton();
    }

    private void UpdateSessionSourceButton()
    {
        OpenSessionSource.IsEnabled=recordingSession!=null &&
            (movieReady || movie==null) && SessionSources.SelectedIndex>=0 &&
            SessionSources.SelectedIndex!=activeSourceIndex;
        RefreshSessionAssemblyControls();
    }

    private void SessionSourceSelected(object sender,SelectionChangedEventArgs e)
    {
        if(OpenSessionSource!=null)UpdateSessionSourceButton();
    }

    private void SwitchSessionSource(object sender,RoutedEventArgs e)
    {
        if(recordingSession is not RecordingSession session || exporting!=null || dragging ||
           (!movieReady && movie!=null))return;
        int index=SessionSources.SelectedIndex;
        if(index<0 || index>=session.Sources.Count || index==activeSourceIndex)return;
        try {Edits.CheckSource(session.Sources[index]);}
        catch(Exception ex){Notify(ex.Message);SessionSources.SelectedIndex=activeSourceIndex;return;}
        if(!CanLeaveSession())
        {SessionSources.SelectedIndex=activeSourceIndex;return;}

        // Reuse the full single-source teardown, including scan/preview cancellation.
        // The list is held separately from workspace refreshes and sorting.
        RememberSessionView();
        ClosePlayer(keepSession:true);
        activeSourceIndex=index;
        MarkTab(LibraryTab);
        StartPlayer(session.Sources[index]);
    }

    private bool CanLeaveSession(bool endSession=false)=>CanLeaveEditor() &&
        (recordingSession==null || ConfirmSessionAudioDiscard()) &&
        (!endSession || ConfirmAssemblyDiscard());

    private bool ConfirmSessionAudioDiscard()
    {
        if(sourceSound==null && sectionLocked)return true;
        bool dirty=DirtyAudio() || (sourceSound!=null &&
            (MasterGain.Value!=recordingLook.Gain || MasterMap.SelectedIndex!=(int)recordingLook.Mapping ||
             (MasterLimit.IsChecked==true)!=recordingLook.Limiter)) ||
            (!sectionLocked && GlobalPreset.SelectedIndex!=(globalSound==null?0:Array.IndexOf(SoundSection.Keys,globalSound.Mode)+1));
        return !dirty || MessageBox.Show(this,"Discard unapplied audio changes for this recording? Saved settings remain on disk.",
            "Unsaved audio changes",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }

    private void ClearRecordingSession()
    {
        recordingSession=null;
        activeSourceIndex=-1;
        openingSessionEditor=false;
        ShowSessionHeader();
    }

    private Clip? ProtectedInput(string destination)
    {
        if(movieClip is Clip clip && RangeExport.MatchesSource(clip.FullPath,destination))return clip;
        return recordingSession?.ProtectedSource(destination);
    }
}
