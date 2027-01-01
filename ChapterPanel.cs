using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

public sealed class ChapterMarks : FrameworkElement
{
    private MediaChapter[] chapters=[];
    private double duration;
    internal void Show(MediaChapter[] list,double seconds)
    {
        chapters=list;duration=seconds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(duration<=0 || ActualWidth<=1 || chapters.Length==0)return;
        // Above the scrub track, distinct from the red clipping indicators.
        var brush=TryFindResource("Muted") as Brush ?? Brushes.LightSlateGray;
        double previous=-2;
        foreach(var chapter in chapters)
        {
            double x=Math.Clamp(Math.Round(chapter.Start/duration*ActualWidth),0,ActualWidth-1);
            if(x-previous<1)continue;
            dc.DrawRectangle(brush,null,new Rect(x,0,1,6));
            previous=x;
        }
    }
}

public partial class MainWindow
{
    private MediaChapter[] sourceChapters=[], playableChapters=[];
    private bool chapterMetadataReady;

    private void ResetChapters()
    {
        sourceChapters=playableChapters=[];
        chapterMetadataReady=false;
        ChapterRow.Visibility=Visibility.Collapsed;
        ChapterInfoText.Text="Reading metadata…";
        CurrentChapterText.Text="";
        ChapterTicks.Show([],0);
    }

    private void RefreshChapters()
    {
        playableChapters=Chapters.Playable(sourceChapters,length);
        ChapterInfoText.Text=chapterMetadataReady
            ? $"{sourceChapters.Length:N0} chapter(s)"+(playableChapters.Length<sourceChapters.Length && length>0?$" · {playableChapters.Length:N0} within playback":"")
            : "Reading metadata…";
        ChapterRow.Visibility=playableChapters.Length>0?Visibility.Visible:Visibility.Collapsed;
        ChapterListButton.Content=$"Chapters ({playableChapters.Length:N0})…";
        ChapterTicks.Show(prefs.ShowChapterMarkers?playableChapters:[],length);
        UpdateChapterPosition(position);
    }

    private void ToggleChapterMarkers(object sender,RoutedEventArgs e)
    {
        prefs.ShowChapterMarkers=ChapterMarkersToggle.IsChecked==true;
        ChapterTicks.Show(prefs.ShowChapterMarkers?playableChapters:[],length);
        Save();
    }

    private void UpdateChapterPosition(double t)
    {
        if(playableChapters.Length==0)return;
        var current=playableChapters.LastOrDefault(c=>t>=c.Start && (t<c.End || atEnd && t<=c.End));
        CurrentChapterText.Text=current?.Display??"Between chapters";
        PreviousChapter.IsEnabled=movieReady && Chapters.Jump(playableChapters,t,false)!=null;
        NextChapter.IsEnabled=movieReady && Chapters.Jump(playableChapters,t,true)!=null;
        ChapterListButton.IsEnabled=movieReady;
    }

    private void NavigateChapter(object sender,RoutedEventArgs e)
    {
        if(!movieReady || dragging || exporting!=null)return;
        if(Chapters.Jump(playableChapters,position,sender==NextChapter) is double start)
            SeekChapter(start,!paused && !atEnd);
        PlayerPage.Focus();
    }

    // Chapter navigation is a transport operation, not an editor point seek.
    private void SeekChapter(double start,bool resume)
    {
        ResetMarkPosition();
        CancelPreviewRange();
        reviewUntil=null;
        atEnd=false;
        movie?.Send(Transport.Seek(start,true));
        PauseMovie(!resume);
        position=start;
        RenderMovie();
    }

    private async void OpenChapterList(object sender,RoutedEventArgs e)
    {
        if(projectLoading || projectResolving || !movieReady || exporting!=null || dragging || playableChapters.Length==0)return;
        var session=movie;
        bool resume=!paused && !atEnd;
        PauseMovie(true);
        CancelPreviewRange();
        var chapterList=playableChapters;
        var dialog=new Window{Owner=this,Title="Recording chapters",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=760,Height=550,MinWidth=640,MinHeight=400,ShowInTaskbar=false};
        foreach(var key in new[]{"Surface","CanvasBrush","Ink","OnAccent","Muted","Accent","ButtonBrush","Caution","Selected"})
            dialog.Resources[key]=Resources[key];
        Brush ThemeBrush(string key)=>(Brush)Resources[key];
        dialog.Background=ThemeBrush("Surface");
        dialog.Foreground=ThemeBrush("Ink");
        Button Btn(string label,bool primary=false)=>new(){Content=label,Style=(Style)Resources[primary?(object)"Primary":typeof(Button)],
            Padding=new Thickness(10,7,10,7),Margin=new Thickness(0,0,6,0)};
        var panel=new DockPanel{Margin=new Thickness(18)};
        void Top(UIElement child){DockPanel.SetDock(child,Dock.Top);panel.Children.Add(child);}
        void Bottom(UIElement child){DockPanel.SetDock(child,Dock.Bottom);panel.Children.Add(child);}
        Top(new TextBlock{Text="Select chapters to navigate or turn into saved editing ranges. Ctrl/Shift-click to select multiple.",
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)});
        var selects=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,8)};
        var all=Btn("Select all");var none=Btn("Select none");
        selects.Children.Add(all);selects.Children.Add(none);Top(selects);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};
        var jump=Btn("Go to chapter");var separate=Btn("Create separate ranges",true);var merge=Btn("Create one range");var close=Btn("Close");
        foreach(var button in new[]{jump,separate,merge,close})actions.Children.Add(button);
        Bottom(actions);
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=ThemeBrush("Muted"),Margin=new Thickness(0,8,0,0)};
        Bottom(status);
        var list=new ListBox{ItemsSource=chapterList,SelectionMode=SelectionMode.Extended,DisplayMemberPath=nameof(MediaChapter.RowLabel),
            Style=(Style)Resources[typeof(ListBox)],ItemContainerStyle=(Style)Resources[typeof(ListBoxItem)],
            Background=ThemeBrush("CanvasBrush"),Foreground=ThemeBrush("Ink")};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Auto);
        panel.Children.Add(list);dialog.Content=panel;
        MediaChapter[] Selection()=>list.SelectedItems.Cast<MediaChapter>().OrderBy(c=>c.Start).ThenBy(c=>c.Number).ToArray();
        bool canCreate=!movieFull && !restoring && !audioToolsActive && !editReadFailed;
        void Update()
        {
            var selected=Selection();
            jump.IsEnabled=selected.Length==1;
            separate.IsEnabled=canCreate&&selected.Length>0;
            merge.IsEnabled=canCreate&&Chapters.Consecutive(chapterList,selected);
            status.Text=$"{selected.Length:N0} selected · Start time and duration shown for each chapter."
                +(canCreate?"  New ranges are appended; existing ranges are unchanged.":"  Return to Video Editing to create ranges.");
        }
        MediaChapter[] chosen=[];bool combine=false;double? seek=null;
        void Choose(bool joined){chosen=Selection();combine=joined;dialog.Close();}
        all.Click+=(_,_)=>list.SelectAll();none.Click+=(_,_)=>list.UnselectAll();
        list.SelectionChanged+=(_,_)=>Update();
        jump.Click+=(_,_)=>{if(Selection() is {Length:1} a){seek=a[0].Start;dialog.Close();}};
        separate.Click+=(_,_)=>Choose(false);merge.Click+=(_,_)=>Choose(true);close.Click+=(_,_)=>dialog.Close();
        var current=chapterList.LastOrDefault(c=>position>=c.Start && position<c.End);
        if(current!=null){list.SelectedItem=current;list.ScrollIntoView(current);}
        Update();
        dialog.ShowDialog();
        if(!movieReady || movieClip==null || movie!=session)return;
        if(seek is double t){SeekChapter(t,resume);PlayerPage.Focus();return;}
        if(chosen.Length==0)
        {
            if(resume){PauseMovie(false);RenderMovie();}
            PlayerPage.Focus();
            return;
        }
        if(!editing)ToggleEditor(this,new RoutedEventArgs());
        if(untitledInitialization!=null)await untitledInitialization;
        if(movie!=session || !editing || editReadFailed || movieFull || restoring || audioToolsActive || !CanLeaveEditor())return;
        try
        {
            var newCuts=Chapters.AddRanges(cuts,chapterList,chosen,Path.GetFileNameWithoutExtension(movieClip.Name),length,combine);
            int first=cuts.Count;
            if(CommitRanges(newCuts,first,"Import chapter ranges"))
            {
                showInfo=false;UpdateInfoPanel();
                EditStatus.Text=$"Added {newCuts.Count-first:N0} chapter range(s). Undo removes the batch.";
                atEnd=false;SeekPoint(pointIn);
            }
        }
        catch(Exception ex){Notify(ex.Message);}
        PlayerPage.Focus();
    }
}
