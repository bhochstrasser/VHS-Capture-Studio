using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Studio;

public partial class MainWindow
{
    private async void RemuxSelectedVob(object sender,RoutedEventArgs e)
    {
        if(SelectedVideo is not Clip clip || !RangeExport.IsVob(clip.FullPath))return;
        string? bin=prefs.ToolFolder;
        string Locate(string name)=>MediaTools.Locate(name,bin,AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH")??"")??
            throw new FileNotFoundException("Choose "+name+" in Settings.");
        try
        {
            var writer=new RangeExport(Locate("ffmpeg"),Locate("ffprobe"),App.Log);
            Edits.CheckSource(clip);
            var picker=new SaveFileDialog{
                Title="Losslessly remux VOB to new MKV",Filter="Matroska video (*.mkv)|*.mkv",
                DefaultExt=".mkv",AddExtension=true,OverwritePrompt=false,
                InitialDirectory=Path.GetDirectoryName(clip.FullPath),
                FileName=Path.GetFileNameWithoutExtension(clip.Name)+".mkv"};
            if(picker.ShowDialog(this)!=true)return;
            if(File.Exists(picker.FileName))
            {Notify("Choose a new MKV name. VOB remux never overwrites an existing file.");return;}
            using var cancel=new CancellationTokenSource();
            var dialog=new Window{Owner=this,Title="Remux VOB to MKV",WindowStartupLocation=WindowStartupLocation.CenterOwner,
                SizeToContent=SizeToContent.Height,Width=480,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
            foreach(var key in new[]{"Surface","CanvasBrush","Ink","OnAccent","Muted","Accent","ButtonBrush"})
                dialog.Resources[key]=Resources[key];
            dialog.Background=(System.Windows.Media.Brush)Resources["Surface"];
            dialog.Foreground=(System.Windows.Media.Brush)Resources["Ink"];
            var panel=new StackPanel{Margin=new Thickness(20)};
            var caption=new TextBlock{Text=clip.Name,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
            var detail=new TextBlock{Text="Copy video and all detected audio tracks without re-encoding. DVD subtitles and navigation are not imported.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,10)};
            var status=new TextBlock{Text="Ready to remux.",TextWrapping=TextWrapping.Wrap};
            var bar=new ProgressBar{Height=12,Minimum=0,Maximum=100,IsIndeterminate=false,Margin=new Thickness(0,8,0,12),
                Foreground=(System.Windows.Media.Brush)Resources["Accent"],Background=(System.Windows.Media.Brush)Resources["ButtonBrush"]};
            var recovery=new CheckBox{Content="Allow recovery of recognized source errors",IsChecked=false,Margin=new Thickness(0,0,0,6),
                Foreground=(System.Windows.Media.Brush)Resources["Ink"]};
            recovery.ToolTip="Strict verification is the default. Recovery retains compressed data and errors, requires matching checksums and decoded timing, and saves a -source-errors MKV.";
            var recoveryNote=new TextBlock{Text="Optional archival recovery retains existing damage; it does not repair the recording.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,10)};
            var start=new Button{Content="Remux",Margin=new Thickness(0,0,8,0),Padding=new Thickness(16,7,16,7),Style=(Style)Resources["Primary"]};
            var button=new Button{Content="Close",Padding=new Thickness(16,7,16,7),Style=(Style)Resources[typeof(Button)]};
            var openFolder=new Button{Content="Open output folder",Margin=new Thickness(0,0,8,0),
                Visibility=Visibility.Collapsed,Padding=new Thickness(12,7,12,7),Style=(Style)Resources[typeof(Button)]};
            openFolder.Click+=(_,_)=>Launch(Path.GetDirectoryName(picker.FileName)!,true);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            buttons.Children.Add(openFolder);buttons.Children.Add(start);buttons.Children.Add(button);
            panel.Children.Add(caption);panel.Children.Add(detail);panel.Children.Add(recovery);panel.Children.Add(recoveryNote);panel.Children.Add(status);panel.Children.Add(bar);panel.Children.Add(buttons);
            dialog.Content=panel;
            bool running=false,saved=false;
            button.Click+=(_,_)=>{if(!running)dialog.Close();else {cancel.Cancel();button.IsEnabled=false;status.Text="Cancelling…";}};
            dialog.Closing+=(_,args)=>{if(running){args.Cancel=true;cancel.Cancel();button.IsEnabled=false;status.Text="Cancelling…";}};
            start.Click+=async (_,_) =>
            {
                running=true;start.IsEnabled=false;recovery.IsEnabled=false;button.Content="Cancel";bar.IsIndeterminate=true;
                try
                {
                    var result=await writer.RemuxVob(clip,picker.FileName,p=>
                    {
                        if(cancel.IsCancellationRequested)return;
                        status.Text=p.Stage+(p.Speed>0?$" · {p.Speed:0.0}×":"");
                        bar.IsIndeterminate=p.Fraction==null;bar.Value=100*(p.Fraction??0);
                    },cancel.Token,recovery.IsChecked==true);
                    saved=true;status.Text=(result.Recovered?"Recovered with source errors retained. Compressed stream checksums matched. ":"Saved and decode verified. ")+result.Message+"\n\n"+result.Path;bar.Value=100;
                    openFolder.Visibility=Visibility.Visible;
                }
                catch(OperationCanceledException){status.Text="Cancelled. No MKV saved.";}
                catch(Exception ex){App.Log(ex.ToString());status.Text="Remux failed: "+ex.Message;}
                finally{running=false;start.Visibility=Visibility.Collapsed;bar.IsIndeterminate=false;if(!saved)bar.Value=0;button.Content="Close";button.IsEnabled=true;}
            };
            dialog.ShowDialog();
            if(saved && !closing)await Scan();
        }
        catch(Exception ex){App.Log(ex.ToString());Notify(ex.Message);}
    }
}
