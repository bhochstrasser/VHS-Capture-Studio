using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

public partial class MainWindow
{
    private bool CanAddAssembly=>recordingSession!=null && activeSourceIndex>=0 && editing && movieReady &&
        !editReadFailed && !draftChanged && !restoring && !audioToolsActive && !ProjectBusy;

    private void RefreshSessionAssemblyControls()
    {
        if(AssemblyButton==null || AddAssemblySelected==null || AddAssemblyChecked==null)return;
        string title=$"Assembly ({recordingSession?.Assembly.Count??0})";
        if(!Equals(AssemblyButton.Content,title))AssemblyButton.Content=title;
        AssemblyButton.IsEnabled=recordingSession!=null && !ProjectBusy && (movieReady || movie==null);
        AddAssemblySelected.IsEnabled=CanAddAssembly && selectedRange>=0 && selectedRange<cuts.Count;
        AddAssemblyChecked.IsEnabled=CanAddAssembly && cuts.Any(c=>!excluded.Contains(c.Name));
    }

    private void AddToSessionAssembly(object sender,RoutedEventArgs e)
    {
        if(!CanAddAssembly || recordingSession is not RecordingSession session || movieClip is not Clip clip)return;
        Cut[] chosen=sender==AddAssemblySelected
            ? (selectedRange>=0 && selectedRange<cuts.Count ? new[]{cuts[selectedRange]} : Array.Empty<Cut>())
            :Included();
        if(chosen.Length==0)return;
        try
        {
            Edits.CheckSource(clip);
            var saved=Edits.Read(ProjectPath);
            var defaults=Restoration.Read(Path.ChangeExtension(ProjectPath,"restore.json")).GetValueOrDefault("Recording")??new();
            if(chosen.Any(c=>!saved.Contains(c)))
                throw new InvalidDataException("Saved ranges changed. Reopen this recording before adding them.");
            int added=session.Assembly.Add(activeSourceIndex,chosen,defaults,length);
            int skipped=chosen.Length-added;
            AssemblyAddStatus.Text=added==0?"Already in assembly. Remove and re-add to update.":
                $"Added {added} range{(added==1?"":"s")}."+(skipped>0?$" {skipped} already included.":"");
            RefreshSessionAssemblyControls();
            RefreshProjectDirty();
        }
        catch(Exception ex){AssemblyAddStatus.Text=ex.Message;}
    }

    private bool ConfirmAssemblyDiscard()=>recordingSession?.Assembly.Count is not >0 ||
        MessageBox.Show(this,"Leave this session and discard its temporary assembly? Saved ranges and recordings will remain unchanged.",
            "Discard session assembly",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;

    private void OpenSessionAssembly(object sender,RoutedEventArgs e)
    {
        if(recordingSession is not RecordingSession session || ProjectBusy)return;
        CancelShuttleReview();
        PauseMovie(true);
        var dialog=new SessionAssemblyWindow(this,session.Assembly,projectWorkingFolder??Path.Combine(App.Home,"Edits"),
            window=>OpenAssemblyExport(window,session));
        dialog.ShowDialog();
        UpdateSessionSourceButton();
        RefreshProjectDirty();
        AssemblyAddStatus.Text="";
    }
}

internal sealed class SessionAssemblyWindow : Window
{
    private readonly SessionAssembly assembly;
    private readonly ListBox list=new();
    private readonly Grid timeline=new(){Height=34,ClipToBounds=true};
    private readonly TextBlock total=new(),end=new(),empty=new();
    private readonly Button up,down,remove,clear,export;
    private readonly Dictionary<int,(List<Cut> Cuts,Restoration Defaults,string Error)> saved=new();
    private AssemblyRow[] rows=Array.Empty<AssemblyRow>();

    internal SessionAssemblyWindow(MainWindow owner,SessionAssembly assembly,string editFolder,Action<Window> openExport)
    {
        this.assembly=assembly;
        Owner=owner;
        Title="Session assembly";
        Width=860; Height=560; MinWidth=600; MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=owner.FontFamily; FontSize=owner.FontSize;
        UseLayoutRounding=true;
        foreach(string key in new[]{"Surface","CanvasBrush","Ink","OnAccent","Muted","Accent","ButtonBrush","Caution","Selected"})
            if(owner.TryFindResource(key) is object resource)Resources[key]=resource;
        Resources[typeof(Button)]=owner.FindResource(typeof(Button));
        Resources[typeof(ListBox)]=owner.FindResource(typeof(ListBox));
        Resources[typeof(ListBoxItem)]=owner.FindResource(typeof(ListBoxItem));
        SetResourceReference(BackgroundProperty,"CanvasBrush");
        SetResourceReference(ForegroundProperty,"Ink");

        var root=new DockPanel{Margin=new Thickness(18)};
        Content=root;
        var header=new StackPanel();
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);
        var heading=new DockPanel();
        header.Children.Add(heading);
        total.FontWeight=FontWeights.SemiBold; total.VerticalAlignment=VerticalAlignment.Center;
        total.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        DockPanel.SetDock(total,Dock.Right); heading.Children.Add(total);
        heading.Children.Add(new TextBlock{Text="Assembly order",FontSize=19,FontWeight=FontWeights.SemiBold});
        var note=new TextBlock{Text="Review and arrange saved ranges from your selected recordings. Export the assembly in this order.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,14)};
        note.SetResourceReference(TextBlock.ForegroundProperty,"Muted"); header.Children.Add(note);
        timeline.SetResourceReference(Panel.BackgroundProperty,"Surface");
        header.Children.Add(timeline);
        var clock=new DockPanel{Margin=new Thickness(0,4,0,12)};
        DockPanel.SetDock(end,Dock.Right); clock.Children.Add(end);
        clock.Children.Add(new TextBlock{Text="00:00:00.000"});
        header.Children.Add(clock);

        var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        Button Make(string title,Action action)
        {
            var button=new Button{Content=title,Margin=new Thickness(0,0,6,0),Padding=new Thickness(12,7,12,7)};
            button.Click+=(_,_)=>action();return button;
        }
        var close=Make("Close",Close);close.Margin=new Thickness(0);close.IsCancel=true;
        DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);
        export=Make("Export assembly…",()=>openExport(this));
        export.Style=(Style)owner.FindResource("Primary");
        DockPanel.SetDock(export,Dock.Right);footer.Children.Add(export);
        var commands=new WrapPanel();footer.Children.Add(commands);
        up=Make("↑ Move up",()=>Move(-1)); down=Make("↓ Move down",()=>Move(1));
        remove=Make("Remove",()=>{int i=list.SelectedIndex;if(assembly.RemoveAt(i))Refresh(Math.Min(i,assembly.Count-1));});
        clear=Make("Clear assembly",()=>{
            if(MessageBox.Show(this,"Remove all entries from this assembly? Saved ranges will not change.","Clear assembly",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
            {assembly.Clear();Refresh(-1);}
        });
        foreach(var b in new[]{up,down,remove,clear})commands.Children.Add(b);

        var box=new Border{CornerRadius=new CornerRadius(6),Padding=new Thickness(6)};
        box.SetResourceReference(Border.BackgroundProperty,"Surface");root.Children.Add(box);
        var content=new Grid();box.Child=content;
        list.SelectionMode=SelectionMode.Single;
        System.Windows.Automation.AutomationProperties.SetName(list,"Assembly ranges");
        content.Children.Add(list);
        empty.Text="No ranges added. Close this window, select a saved range or check several ranges, and use Add to assembly.";
        empty.TextWrapping=TextWrapping.Wrap;empty.Margin=new Thickness(20);
        empty.VerticalAlignment=VerticalAlignment.Center;empty.HorizontalAlignment=HorizontalAlignment.Center;
        empty.SetResourceReference(TextBlock.ForegroundProperty,"Muted");content.Children.Add(empty);
        foreach(var entry in assembly.Rows().Select(r=>r.Entry).DistinctBy(e=>e.SourceIndex))
        {
            try
            {
                Edits.CheckSource(entry.Source);
                string path=ProjectWorkspace.EditPath(editFolder,entry.Source);
                saved[entry.SourceIndex]=(Edits.Read(path),Restoration.Read(Path.ChangeExtension(path,"restore.json")).GetValueOrDefault("Recording")??new(),"");
            }
            catch(Exception){saved[entry.SourceIndex]=(new(),new(),"Source or saved edits unavailable.");}
        }
        list.SelectionChanged+=(_,_)=>Selection();
        Refresh(assembly.Count>0?0:-1);
    }

    private string Status(AssemblyEntry entry)
    {
        var state=saved[entry.SourceIndex];
        return state.Error.Length>0?state.Error:entry.StaleReason(state.Cuts,state.Defaults);
    }

    private void Move(int delta)
    {
        int i=list.SelectedIndex;
        if(assembly.Move(i,i+delta))Refresh(i+delta);
    }

    private void Refresh(int index)
    {
        rows=assembly.Rows();
        list.Items.Clear();
        foreach(var row in rows)
        {
            var e=row.Entry;
            var status=Status(e);
            var block=new StackPanel();
            block.Children.Add(new TextBlock{Text=$"{row.Index+1}.  {e.Range.Name}",FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
            block.Children.Add(new TextBlock{Text=$"Source {e.SourceIndex+1} · {e.Source.Name}",TextWrapping=TextWrapping.Wrap,FontSize=12,Margin=new Thickness(0,3,0,0)});
            var look=e.Range.Bypass?"Bypassed":e.Range.Custom!=null?"Custom restoration":"Recording defaults";
            block.Children.Add(new TextBlock{Text=$"Source: {e.Range.Timing}   ·   Length {e.Range.DurationText}\nAssembly: {Transport.Clock(row.Start)} – {Transport.Clock(row.End)}   ·   {look}",
                FontFamily=new FontFamily("Consolas"),FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)});
            if(status!="")
            {
                var warning=new TextBlock{Text=status+" Remove and re-add to update.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};
                warning.SetResourceReference(TextBlock.ForegroundProperty,"Caution");
                block.Children.Add(warning);
            }
            list.Items.Add(new ListBoxItem{Content=block,ToolTip=e.Source.FullPath,Padding=new Thickness(10,8,10,8)});
        }
        empty.Visibility=rows.Length==0?Visibility.Visible:Visibility.Collapsed;
        total.Text=$"{rows.Length} range{(rows.Length==1?"":"s")} · {Transport.Clock(assembly.Total)}";
        end.Text=Transport.Clock(assembly.Total);
        list.SelectedIndex=index;
        if(index>=0)list.ScrollIntoView(list.Items[index]);
        Selection();
    }

    private void Selection()
    {
        int selected=list.SelectedIndex;
        up.IsEnabled=selected>0;down.IsEnabled=selected>=0 && selected<rows.Length-1;
        remove.IsEnabled=selected>=0;clear.IsEnabled=rows.Length>0;
        export.IsEnabled=rows.Length>=2;
        timeline.Children.Clear();timeline.ColumnDefinitions.Clear();
        foreach(var row in rows)
        {
            int index=row.Index;
            timeline.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(row.End-row.Start,GridUnitType.Star)});
            var segment=new Border{BorderThickness=new Thickness(index==selected?2:1),ClipToBounds=true,
                Cursor=System.Windows.Input.Cursors.Hand,ToolTip=$"{row.Entry.Range.Name}\n{Transport.Clock(row.Start)} – {Transport.Clock(row.End)}"};
            segment.SetResourceReference(Border.BackgroundProperty,index==selected?"Accent":index%2==0?"ButtonBrush":"Selected");
            segment.SetResourceReference(Border.BorderBrushProperty,index==selected?"Ink":"CanvasBrush");
            var label=new TextBlock{Text=$"{index+1}. {row.Entry.Range.Name}",TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)};
            label.SetResourceReference(TextBlock.ForegroundProperty,index==selected?"OnAccent":"Ink");
            segment.Child=label;
            segment.MouseLeftButtonDown+=(_,e)=>{list.SelectedIndex=index;list.ScrollIntoView(list.Items[index]);e.Handled=true;};
            Grid.SetColumn(segment,index);timeline.Children.Add(segment);
        }
    }
}
