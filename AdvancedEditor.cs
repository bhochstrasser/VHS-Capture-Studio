using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Studio;

public partial class MainWindow
{
    private readonly HashSet<string> excluded=new(StringComparer.OrdinalIgnoreCase);
    private Point? dragStart;
    private Cut[] Included()=>cuts.Where(c=>!excluded.Contains(c.Name)).ToArray();

    private void LoadPick(object sender,RoutedEventArgs e)
    {
        if(sender is CheckBox box && box.DataContext is Cut c)
            box.IsChecked=!excluded.Contains(c.Name);
    }

    private void PickRange(object sender,RoutedEventArgs e)
    {
        if(sender is not CheckBox box || box.DataContext is not Cut c)return;
        if(box.IsChecked==true)excluded.Remove(c.Name); else excluded.Add(c.Name);
        UpdateAssembly();
    }

    private void UpdateAssembly()
    {
        bool ready=selectedRange>=0 && !draftChanged;
        Earlier.IsEnabled=ready && selectedRange>0;
        Later.IsEnabled=ready && selectedRange<cuts.Count-1;
        SplitButton.IsEnabled=ready && movieReady;
        RefreshOutput();
        UpdateFadeSummary();
        RefreshSessionAssemblyControls();
    }

    private void SetupFades()
    {
        ScanScope.ItemsSource=new[]{"Entire recording","Current range (In to Out)"};
        ScanScope.SelectedIndex=0;
        foreach(var box in new[]{StartFadeTime,EndFadeTime,JoinStartFadeTime,JoinEndFadeTime,BetweenFadeTime})
        {
            box.ItemsSource=new[]{"1 s","2 s","3 s"};
            box.SelectionChanged+=(_,_)=>UpdateFadeSummary();
        }
        foreach(var control in new System.Windows.Controls.Primitives.ToggleButton[]{StartFade,EndFade,JoinStartFade,JoinEndFade,BetweenFade,DipBlack,CrossFade})
            control.Click+=(_,_)=>UpdateFadeSummary();
    }

    private void ResetFades()
    {
        StartFade.IsChecked=EndFade.IsChecked=JoinStartFade.IsChecked=JoinEndFade.IsChecked=BetweenFade.IsChecked=false;
        DipBlack.IsChecked=true;
        StartFadeTime.SelectedIndex=EndFadeTime.SelectedIndex=JoinStartFadeTime.SelectedIndex=JoinEndFadeTime.SelectedIndex=BetweenFadeTime.SelectedIndex=0;
    }

    private Finishing Fades(bool join)=>CurrentKind==OutputKind.Working?new():
        join?new(JoinStartFade.IsChecked==true,JoinEndFade.IsChecked==true,
            InSeconds:JoinStartFadeTime.SelectedIndex+1,OutSeconds:JoinEndFadeTime.SelectedIndex+1,
            Between:BetweenFade.IsChecked==true?BetweenFadeTime.SelectedIndex+1:0,Cross:CrossFade.IsChecked==true):
        new(StartFade.IsChecked==true,EndFade.IsChecked==true,InSeconds:StartFadeTime.SelectedIndex+1,OutSeconds:EndFadeTime.SelectedIndex+1);

    private void UpdateFadeSummary()
    {
        var items=Included();
        JoinFades.Visibility=FinishBox.Visibility;
        BetweenPanel.IsEnabled=items.Length>=2;
        var plan=Fades(true).Plan(items);
        JoinHint.Text=plan.Adjusted && items.Length>=2?"Fades shortened to fit short ranges.":"";
        var separate=Fades(false);
        FadeHint.Text=cuts.Any(c=>separate.Plan([c]).Adjusted)?"Fades shorten to fit short ranges.":"";
        JoinSummary.Text=$"{items.Length} checked  ·  {Transport.Clock(plan.Duration)}";
        JoinButton.IsEnabled=items.Length>=2 && !draftChanged;
    }

    private void SplitRange(object sender,RoutedEventArgs e)
    {
        if(draftChanged || selectedRange<0 || dragging)return;
        try
        {
            PauseMovie(true);
            var list=Sequence.Split(cuts,selectedRange,CurrentEditTime);
            bool skip=excluded.Contains(cuts[selectedRange].Name);
            int next=selectedRange+1;
            if(skip)excluded.Add(list[next].Name);
            else excluded.Remove(list[next].Name);
            CommitRanges(list,next,"Split range");
        }
        catch(InvalidDataException ex){EditStatus.Text=ex.Message;}
    }
    private void MoveRange(object sender,RoutedEventArgs e)=>Reorder(selectedRange,selectedRange+(sender==Earlier?-1:1));
    private void Reorder(int from,int to)
    {
        if(draftChanged || exporting!=null || from<0 || to<0 || to>=cuts.Count || from==to)return;
        CommitRanges(Sequence.Move(cuts,from,to),to,"Reorder ranges");
    }
    private void ArmRange(object sender,MouseButtonEventArgs e)
    {
        dragStart=e.GetPosition(RangeList);
        e.Handled=true;
    }
    private void DragRange(object sender,MouseEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed){dragStart=null;return;}
        if(dragStart is not Point start || sender is not TextBlock {DataContext:Cut cut} handle ||
           Math.Abs(start.Y-e.GetPosition(RangeList).Y)<SystemParameters.MinimumVerticalDragDistance)return;
        dragStart=null;
        if(draftChanged){EditStatus.Text="Save this range before reordering.";return;}
        DragDrop.DoDragDrop(handle,new DataObject(typeof(Cut),cut),DragDropEffects.Move);
    }
    private void OverRange(object sender,DragEventArgs e)
    {
        e.Effects=e.Data.GetDataPresent(typeof(Cut))?DragDropEffects.Move:DragDropEffects.None;
        e.Handled=true;
    }
    private void DropRange(object sender,DragEventArgs e)
    {
        if(e.Data.GetData(typeof(Cut)) is not Cut cut || e.OriginalSource is not DependencyObject element)return;
        if(ItemsControl.ContainerFromElement(RangeList,element) is ListBoxItem {DataContext:Cut target})
            Reorder(cuts.IndexOf(cut),cuts.IndexOf(target));
        e.Handled=true;
    }

    private Finishing ReadFinish(OutputKind kind,bool join)
    {
        if(kind==OutputKind.Working)return new();
        if(!int.TryParse(AudioOffset.Text,out int offset) || offset is <-5000 or >5000)
            throw new InvalidDataException("Enter a whole number from −5000 to 5000 ms for audio offset.");
        return Fades(join) with {Normalize=Normalize.IsChecked==true,Offset=offset};
    }

    private MessageBoxResult AskBatch(string[] paths)
    {
        var panel=new StackPanel{Margin=new Thickness(18)};
        var dialog=new Window{Owner=this,Title="Existing exports",Width=480,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
            Background=Background,Foreground=Foreground,Content=panel};
        foreach(string key in new[]{"Ink","ButtonBrush","Accent","Selected","Muted"})
            dialog.Resources[key]=FindResource(key);
        panel.Children.Add(new TextBlock{Text=$"{paths.Length} exports already exist",FontWeight=FontWeights.SemiBold,FontSize=17});
        panel.Children.Add(new ListBox{Background=Background,Foreground=Foreground,ItemsSource=paths.Select(x=>Path.GetFileName(x)).ToArray(),MaxHeight=170,Margin=new Thickness(0,10,0,10)});
        panel.Children.Add(new TextBlock{Text="Each replacement is published only after verification. Completed files stay saved if a later export stops.",TextWrapping=TextWrapping.Wrap});
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
        var result=MessageBoxResult.Cancel;
        void Add(string title,MessageBoxResult choice)
        {
            var b=new Button{Content=title,Margin=new Thickness(4,0,0,0),Style=(Style)FindResource(typeof(Button)),IsCancel=choice==MessageBoxResult.Cancel,IsDefault=choice==MessageBoxResult.Cancel};
            b.Click+=(_,_)=>{result=choice;dialog.Close();};
            buttons.Children.Add(b);
        }
        Add("Skip existing",MessageBoxResult.No);
        Add("Replace all",MessageBoxResult.Yes);
        Add("Cancel",MessageBoxResult.Cancel);
        panel.Children.Add(buttons);
        dialog.ShowDialog();
        return result;
    }
}
