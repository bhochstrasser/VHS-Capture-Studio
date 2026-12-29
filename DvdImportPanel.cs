using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Studio;

public partial class MainWindow
{
    private async void OpenDvdImporter(object sender,RoutedEventArgs e)
    {
        if(closing || RecordingBusy)return;
        string? bin=prefs.ToolFolder;
        string Locate(string name)=>MediaTools.Locate(name,bin,AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("PATH")??"")??throw new FileNotFoundException("Choose "+name+" in Settings.");
        try
        {
            var importer=new RangeExport(Locate("ffmpeg"),Locate("ffprobe"),App.Log);
            var dialog=new Window{Owner=this,Title="Import DVD titles",WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=740,Height=690,MinWidth=620,MinHeight=590,ShowInTaskbar=true};
            foreach(var key in new[]{"Surface","CanvasBrush","Ink","OnAccent","Muted","Accent","ButtonBrush","Caution"})
                dialog.Resources[key]=Resources[key];
            System.Windows.Media.Brush Brush(string key)=>(System.Windows.Media.Brush)Resources[key];
            dialog.Background=Brush("Surface");dialog.Foreground=Brush("Ink");
            var root=new DockPanel{Margin=new Thickness(20)};
            Button Btn(string label,bool primary=false)=>new(){Content=label,Style=(Style)Resources[primary?(object)"Primary":typeof(Button)],
                Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};
            TextBlock Txt(string value)=>new(){Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
            StackPanel Row()=>new(){Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,8)};
            void Top(UIElement element){DockPanel.SetDock(element,Dock.Top);root.Children.Add(element);}
            void Bottom(UIElement element){DockPanel.SetDock(element,Dock.Bottom);root.Children.Add(element);}

            var intro=Txt("Choose an unencrypted DVD drive, folder or ISO. Import selected titles as separate MKVs without re-encoding. Chapter markers are retained.");
            Top(intro);
            var sourceRow=Row();var chooseFolder=Btn("DVD folder…");var chooseIso=Btn("ISO image…");
            sourceRow.Children.Add(chooseFolder);sourceRow.Children.Add(chooseIso);Top(sourceRow);
            var sourceLabel=Txt("No DVD selected.");sourceLabel.Foreground=Brush("Muted");Top(sourceLabel);
            var destRow=Row();var pickDest=Btn("Output folder…");destRow.Children.Add(pickDest);Top(destRow);
            string folder=prefs.Root!=null?Path.Combine(prefs.Root,"Exports"):Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if(string.IsNullOrWhiteSpace(folder))folder=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var destinationLabel=Txt(folder);destinationLabel.Foreground=Brush("Muted");Top(destinationLabel);
            var actions=Row();var all=Btn("Select all");var none=Btn("Select none");actions.Children.Add(all);actions.Children.Add(none);Top(actions);
            var recovery=new CheckBox{Content="Allow archival recovery (preserve known source decode errors)",Foreground=Brush("Ink"),
                IsChecked=false,Margin=new Thickness(0,0,0,4)};
            recovery.ToolTip="Strict verification is the default. Recovery requires identical compressed SHA-256 hashes, matching decoded frame counts, duration and chapters; outputs are labeled -source-errors.";
            Top(recovery);
            var hint=Txt("Recovered MKVs retain original defects and are labeled -source-errors. No re-encoding.");
            hint.Foreground=Brush("Muted");Top(hint);
            var heading=Txt("DVD titles");heading.FontWeight=FontWeights.SemiBold;Top(heading);
            var buttons=Row();buttons.HorizontalAlignment=HorizontalAlignment.Right;
            var openOutput=Btn("Open output folder");openOutput.IsEnabled=false;
            var import=Btn("Import selected",true);var close=Btn("Close");
            buttons.Children.Add(openOutput);buttons.Children.Add(import);buttons.Children.Add(close);Bottom(buttons);
            var progress=new ProgressBar{Height=9,Minimum=0,Maximum=100,Foreground=Brush("Accent"),Background=Brush("ButtonBrush"),Margin=new Thickness(0,5,0,10)};
            Bottom(progress);
            var status=Txt("Select a DVD source to scan its titles.");Bottom(status);
            var details=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brush("Muted"),Margin=new Thickness(0,3,0,0)};
            var detailScroll=new ScrollViewer{Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=120};Bottom(detailScroll);
            var list=new StackPanel{Margin=new Thickness(8)};
            var listBorder=new Border{Background=Brush("CanvasBrush"),CornerRadius=new CornerRadius(6),Margin=new Thickness(0,0,0,8),
                Child=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
            root.Children.Add(listBorder);dialog.Content=root;

            DvdSource? source=null;
            var rows=new List<(DvdTitle Title,CheckBox Box)>();
            CancellationTokenSource? pending=null;
            bool anySaved=false;string? lastSavedFolder=null;
            LatestProgress<ExportProgress>? updates=null;
            var refreshTimer=new DispatcherTimer(DispatcherPriority.Background,dialog.Dispatcher){Interval=TimeSpan.FromMilliseconds(125)};
            refreshTimer.Tick+=(_,_) =>
            {
                if(pending==null||pending.IsCancellationRequested||updates?.Take() is not ExportProgress p)return;
                status.Text=p.Stage;
                progress.IsIndeterminate=p.Fraction==null;progress.Value=(p.Fraction??0)*100;
            };
            LatestProgress<ExportProgress> BeginJob(CancellationTokenSource cancel,string message)
            {
                pending=cancel;updates=new();RefreshActions();
                status.Text=message;progress.Value=0;progress.IsIndeterminate=true;
                refreshTimer.Start();
                return updates;
            }
            void EndJob()
            {
                refreshTimer.Stop();updates=null;pending=null;progress.IsIndeterminate=false;
                RefreshActions();
                App.Log("DVD dialog returned to idle.");
            }
            async void RequestCancel()
            {
                var active=pending;
                if(active==null||active.IsCancellationRequested)return;
                close.IsEnabled=false;status.Text="Cancelling…";
                try{await active.CancelAsync();}
                catch(Exception ex){App.Log("DVD cancellation: "+ex);}
            }
            dialog.Closed+=(_,_)=>refreshTimer.Stop();
            void RefreshActions()
            {
                bool idle=pending==null;
                chooseFolder.IsEnabled=chooseIso.IsEnabled=pickDest.IsEnabled=recovery.IsEnabled=idle;
                all.IsEnabled=none.IsEnabled=idle&&rows.Count>0;
                import.IsEnabled=idle&&source!=null&&rows.Any(x=>x.Box.IsChecked==true);
                foreach(var r in rows)r.Box.IsEnabled=idle;
                openOutput.IsEnabled=idle&&lastSavedFolder!=null;
                close.Content=idle?"Close":"Cancel";
                close.IsEnabled=true;
            }
            async void ScanSource(string path)
            {
                if(pending!=null)return;
                rows.Clear();list.Children.Clear();source=null;sourceLabel.Text=path;
                details.Text="";progress.Value=0;
                using var cancel=new CancellationTokenSource();
                var mailbox=BeginJob(cancel,"Checking DVD support…");
                try
                {
                    var (dvd,result)=await Task.Run(async ()=>
                    {
                        var input=DvdSource.Open(path);
                        cancel.Token.ThrowIfCancellationRequested();
                        var scan=await importer.ScanDvd(input,n=>mailbox.Publish(new($"Reading title {n:00}…")),cancel.Token);
                        return (input,scan);
                    },cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                    sourceLabel.Text=dvd.PathName;
                    source=dvd;
                    // Preselect only the longest title. All other actual DVD titles
                    // remain visible and can be selected independently.
                    int longest=result.Titles.OrderByDescending(x=>x.Duration).First().Number;
                    foreach(var title in result.Titles)
                    {
                        var box=new CheckBox{Content=title.Display,Foreground=Brush("Ink"),IsChecked=title.Number==longest,
                            Margin=new Thickness(4,7,4,7),Padding=new Thickness(4,2,4,2)};
                        box.Checked+=(_,_)=>RefreshActions();box.Unchecked+=(_,_)=>RefreshActions();
                        rows.Add((title,box));list.Children.Add(box);
                    }
                    status.Text=$"{rows.Count} readable title(s) found. Select the titles to import.";
                    details.Text=result.Warnings.Count>0?$"{result.Warnings.Count} title(s) could not be read. "+string.Join("\n",result.Warnings):"Durations and markers are estimated during scanning; import indexes the chapter timing.";
                    progress.Value=100;
                }
                catch(OperationCanceledException){status.Text="Scan cancelled.";}
                catch(Exception ex){App.Log(ex.ToString());status.Text="DVD scan failed: "+ex.Message;}
                finally{EndJob();}
            }
            chooseFolder.Click+=(_,_)=>{var pick=new OpenFolderDialog{Title="Choose the DVD drive, DVD folder or VIDEO_TS"};if(pick.ShowDialog(dialog)==true)ScanSource(pick.FolderName);};
            chooseIso.Click+=(_,_)=>{var pick=new OpenFileDialog{Title="Choose an unencrypted DVD ISO",Filter="DVD ISO image (*.iso)|*.iso"};if(pick.ShowDialog(dialog)==true)ScanSource(pick.FileName);};
            pickDest.Click+=(_,_)=>{var pick=new OpenFolderDialog{Title="Choose output folder for DVD title MKVs",InitialDirectory=Directory.Exists(folder)?folder:null};
                if(pick.ShowDialog(dialog)==true){folder=pick.FolderName;destinationLabel.Text=folder;}};
            all.Click+=(_,_)=>{foreach(var row in rows)row.Box.IsChecked=true;};
            none.Click+=(_,_)=>{foreach(var row in rows)row.Box.IsChecked=false;};
            openOutput.Click+=(_,_)=>{if(lastSavedFolder!=null)Launch(lastSavedFolder,true);};
            close.Click+=(_,_)=>{if(pending==null)dialog.Close();else RequestCancel();};
            dialog.Closing+=(_,args)=>{if(pending!=null){args.Cancel=true;RequestCancel();}};
            import.Click+=async (_,_) =>
            {
                if(pending!=null||source==null)return;
                var dvd=source;var selected=rows.Where(r=>r.Box.IsChecked==true).Select(r=>r.Title).ToArray();
                if(selected.Length==0)return;
                bool allowRecovery=recovery.IsChecked==true;
                details.Text="";detailScroll.ScrollToTop();
                foreach(var row in rows.Where(r=>r.Box.IsChecked==true))
                {
                    row.Box.Content=row.Title.Display;row.Box.ToolTip=null;
                }
                using var cancel=new CancellationTokenSource();
                var mailbox=BeginJob(cancel,"Checking output destinations…");
                string destination=folder;
                var saved=new List<DvdImported>();
                var results=new List<string>();
                int failures=0;
                string Summary()=> $"{saved.Count(x=>!x.Recovered)} verified · {saved.Count(x=>x.Recovered)} recovered · {failures} failed";
                void Results()
                {
                    details.Text=string.Join("\n",results);
                    detailScroll.ScrollToEnd();
                }
                try
                {
                    int i=0;
                    foreach(var title in selected)
                    {
                        cancel.Token.ThrowIfCancellationRequested();
                        int ordinal=++i;
                        var row=rows.First(x=>x.Title.Number==title.Number).Box;
                        try
                        {
                            var outcome=await Task.Run(()=>importer.ImportDvdTitle(dvd,title,destination,p=>
                            {
                                if(cancel.IsCancellationRequested)return;
                                mailbox.Publish(p with{Stage=$"{ordinal}/{selected.Length} · Title {title.Number:00} · {p.Stage}"+(p.Speed>0?$" · {p.Speed:0.0}×":"")});
                            },cancel.Token,allowRecovery),cancel.Token);
                            saved.Add(outcome);anySaved=true;lastSavedFolder=destination;
                            App.Log($"DVD dialog received saved title {ordinal}/{selected.Length}: {outcome.Path}");
                            string verdict=outcome.Recovered?"RECOVERED — source errors; stream hashes matched":"VERIFIED";
                            row.Content=title.Display+" · "+(outcome.Recovered?"Recovered":"Verified");
                            row.ToolTip=verdict;
                            row.IsChecked=false;
                            results.Add($"{verdict}: {Path.GetFileName(outcome.Path)} · {Transport.Clock(outcome.Duration)} · {outcome.Frames:N0} frames · {outcome.Chapters} chapters");
                        }
                        catch(OperationCanceledException){throw;}
                        catch(Exception ex)
                        {
                            cancel.Token.ThrowIfCancellationRequested();
                            failures++;
                            App.Log($"DVD title {title.Number}: failed: "+ex);
                            row.Content=title.Display+" · Failed";
                            row.ToolTip=ex.Message;
                            results.Add($"FAILED: Title {title.Number:00} · "+ex.Message);
                        }
                        Results();
                    }
                    status.Text=Summary()+(failures>0||saved.Any(x=>x.Recovered)?". Review title results.":". Decode and chapter timing verified.");
                    progress.Value=100;
                    App.Log("DVD dialog completion message displayed. "+Summary());
                }
                catch(OperationCanceledException){status.Text="Cancelled. "+Summary()+". Completed titles retained.";progress.Value=0;Results();}
                catch(Exception ex){App.Log(ex.ToString());status.Text="Import stopped. "+Summary()+". "+ex.Message;progress.Value=0;Results();}
                finally{EndJob();}
            };
            RefreshActions();dialog.ShowDialog();
            if(anySaved&&!closing)await Scan();
        }
        catch(Exception ex){App.Log(ex.ToString());Notify(ex.Message);}
    }
}
