using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Studio;

public partial class MainWindow
{
    private ClipOrder order=new("Modified",true);
    private EditorHistory history=new();
    private void ChangeSort(object sender,RoutedEventArgs e)
    {
        string column=(string)((Button)sender).Tag;
        order=new(column,order.Column==column?!order.Descending:column!="Name");
        ApplyOrder();
    }

    private void ApplyOrder()
    {
        foreach(Button header in SortHeaders.Children.OfType<Button>())
        {
            string column=(string)header.Tag;
            bool active=order.Column==column;
            header.Content=(column=="Name"?"FILE NAME":column.ToUpperInvariant())+(active?(order.Descending?" ▼":" ▲"):"");
            header.SetResourceReference(ForegroundProperty,active?"Accent":"Muted");
        }
        if(Videos.ItemsSource==null)return;
        var selected=SelectedVideos;
        if(CollectionViewSource.GetDefaultView(Videos.ItemsSource) is ListCollectionView view)
            view.CustomSort=order;
        foreach(var clip in selected)
            if(!Videos.SelectedItems.Contains(clip))Videos.SelectedItems.Add(clip);
        if(selected.Length>0)Videos.ScrollIntoView(selected[0]);
    }

    private EditState Snapshot()=>new(cuts.ToArray(),selectedRange,DraftCut(),draftChanged,defaultMarkOut);
    private void TransportResize(object sender,SizeChangedEventArgs e)=>FitControls();
    private void FitControls()
    {
        // Leave space for the full scrub time and the optional undo/redo pair.
        double room=TransportRow.ActualWidth-(!audioToolsActive && editing && !restoring && !movieFull && !showInfo ? 1125 : 1035);
        bool wrap=room<160;
        TransportPeaks.Width=wrap ? 240 : Math.Min(room,300);
        DockPanel.SetDock(SoundControls,wrap ? Dock.Bottom:Dock.Right);
        SoundControls.Margin=new Thickness(0,wrap ? 5 : 0,0,0);
        SoundControls.HorizontalAlignment=HorizontalAlignment.Right;
    }
    private void HistoryButtons()
    {
        FitControls();
        HistoryPanel.Visibility=!audioToolsActive && editing && !restoring && !movieFull && !showInfo?Visibility.Visible:Visibility.Collapsed;
        RefreshHistoryAvailability();
    }
    private void RefreshHistoryAvailability()
    {
        if(UndoButton==null || RedoButton==null)return;
        UndoButton.IsEnabled=CanRangeHistory && history.CanUndo;
        RedoButton.IsEnabled=CanRangeHistory && history.CanRedo;
        UndoButton.ToolTip=HistoryLabel(false,history.UndoLabel)+" (Ctrl+Z)";
        RedoButton.ToolTip=HistoryLabel(true,history.RedoLabel)+" (Ctrl+Y)";
        RefreshAudioCommandState();
        RefreshEditMenu();
    }

    private bool CanRangeHistory=>movieReady && editing && !restoring && !movieFull && !showInfo && !ProjectBusy && !editReadFailed;
    private bool CanAudioHistory=>CanRangeHistory && !sectionLocked;
    private static string HistoryLabel(bool redo,string? label)=>(redo?"Redo":"Undo")+(label==null?"":" "+label);
    private void RefreshEditMenu()
    {
        if(UndoMenuItem==null)return;
        string? undo=audioToolsActive?audioHistory.UndoLabel:history.UndoLabel;
        string? redo=audioToolsActive?audioHistory.RedoLabel:history.RedoLabel;
        bool enabled=audioToolsActive?CanAudioHistory:CanRangeHistory;
        UndoMenuItem.Header="_"+HistoryLabel(false,undo);
        RedoMenuItem.Header="_"+HistoryLabel(true,redo);
        UndoMenuItem.IsEnabled=enabled&&undo!=null;
        RedoMenuItem.IsEnabled=enabled&&redo!=null;
    }
    private void EditMenuOpened(object sender,RoutedEventArgs e)
    {
        if(ReferenceEquals(sender,e.OriginalSource)){RefreshEditMenu();RefreshSourceRestoreMenu();}
    }
    private void EditHistoryClick(object sender,RoutedEventArgs e)=>RestoreActiveHistory(sender==RedoMenuItem);
    private void RestoreActiveHistory(bool redo)
    {
        if(audioToolsActive)
        {
            if(CanAudioHistory && (redo?audioHistory.CanRedo:audioHistory.CanUndo))RunSectionCommand(redo?"Redo":"Undo");
        }
        else RestoreEdit(redo);
        QueueProjectChangeCheck();
        RefreshEditMenu();
    }

    private void HistoryClick(object sender,RoutedEventArgs e)=>RestoreEdit(sender==RedoButton);
    private void RestoreEdit(bool redo)
    {
        if(!CanRangeHistory || audioToolsActive ||
            !(redo?history.CanRedo:history.CanUndo))return;
        try
        {
            Edits.CheckSource(movieClip!);
            var state=history.Move(redo,Snapshot(),list=>Edits.Save(ProjectPath,list));
            CancelPreviewRange();
            PauseMovie(true);
            loadingRange=true;
            cuts=state.Saved.ToList();
            RangeList.ItemsSource=cuts;
            RangeList.SelectedIndex=selectedRange=state.Index;
            if(selectedRange>=0)RangeList.ScrollIntoView(cuts[selectedRange]);
            CutName.Text=state.Draft.Name;
            pointIn=state.Draft.Start;
            defaultMarkOut=state.Index<0 && state.DefaultMarkOut;
            pointOut=defaultMarkOut?DefaultMarkOut:state.Draft.End;
            LoadLookDraft(state.Draft);
            draftChanged=state.Dirty;
            EditStatus.Text=redo?"Edit redone.":"Edit undone.";
            RenderRange();
        }
        catch(Exception ex){Notify(ex.Message);}
        finally {loadingRange=false;}
    }
}
