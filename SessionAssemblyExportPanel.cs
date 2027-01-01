using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Studio;

public partial class MainWindow
{
    private void OpenAssemblyExport(Window owner,RecordingSession session)
    {
        if(exporting!=null || session.Assembly.Count<2)return;
        var entries=session.Assembly.Rows().Select(r=>r.Entry).ToArray();
        string editFolder=projectWorkingFolder??Path.Combine(App.Home,"Edits");
        OutputSettings? initial=null;
        try{if(CurrentKind!=OutputKind.Working)initial=ReadOutput();}
        catch(InvalidDataException){initial=new OutputSettings(CurrentCodec,Speed:CurrentKind==OutputKind.Software&&CurrentCodec==VideoCodec.Av1?7:6);}
        var dialog=new AssemblyExportWindow(this,owner,entries,prefs.AssemblyExportFolder(),CurrentKind,initial,PreferGpu.IsChecked==true,
            prefs,folder=>{prefs.SetAssemblyOutputFolder(folder);Save();},
            (width,height)=>{prefs.SetAssemblyExportSize(width,height);Save();},
            async (folder,name,kind,options,videoOutput,finish,nvdec,progress,token)=>{
                string Locate(string tool)=>MediaTools.Locate(tool,prefs.ToolFolder,AppContext.BaseDirectory,Environment.GetEnvironmentVariable("PATH")??"")
                    ??throw new FileNotFoundException("Choose the FFmpeg and FFprobe folder in Settings.");
                var writer=new RangeExport(Locate("ffmpeg"),Locate("ffprobe"),App.Log){Settings=options,PreferNvdec=nvdec};
                using var operation=CancellationTokenSource.CreateLinkedTokenSource(token);
                exporting=operation;
                try
                {
                    string result=await Task.Run(()=>writer.ExportAssembly(entries,session.Sources,editFolder,
                        folder,name,kind,progress,operation.Token,videoOutput,finish));
                    lastExportFolder=folder;
                    prefs.SetAssemblyOutputFolder(folder);Save();
                    if(string.Equals(CurrentPath,folder,StringComparison.OrdinalIgnoreCase))_=Scan();
                    return $"Decode verified · {writer.Decoder}\nEncoding {ElapsedClock(writer.EncodeSeconds)} · Verification {ElapsedClock(writer.VerifySeconds)}"+
                        (result==""?"":"\n"+result);
                }
                finally{exporting=null;}
            });
        dialog.ShowDialog();
    }
}

internal sealed class AssemblyExportWindow : Window
{
    private readonly TextBox name=new(),quality=new(),bitrate=new(),audioRate=new(),audioOffset=new();
    private readonly ComboBox format=new(),speed=new(),rate=new(),cadence=new(),canvas=new(),transition=new(),
        fadeInTime=new(),fadeOutTime=new(),transitionTime=new();
    private readonly CheckBox fadeIn=new(){Content="Fade in"},fadeOut=new(){Content="Fade out"},
        normalize=new(){Content="Normalize audio to −16 LUFS"};
    private readonly TextBlock finishSummary=new();
    private readonly Cut[] cuts;
    private readonly CheckBox nvdec=new(){Content="Use NVDEC for MP4 verification"};
    private readonly StackPanel fields=new(),mp4=new();
    private readonly TextBlock folderText=new(),notice=new(),stage=new(),elapsedText=new();
    private readonly ProgressBar progress=new(){Height=10,Minimum=0,Maximum=1};
    private readonly Button run,cancel,close,openFolder;
    private readonly Func<string,string,OutputKind,OutputSettings?,AssemblyVideoOutput?,Finishing?,bool,Action<ExportProgress>,CancellationToken,Task<string>> export;
    private string folder;
    private CancellationTokenSource? stop;
    private readonly Stopwatch elapsed=new();
    private readonly DispatcherTimer ticker=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private bool initialized;
    private OutputKind Kind=>format.SelectedIndex<=0?OutputKind.Working:format.SelectedIndex%2==1?OutputKind.Nvidia:OutputKind.Software;
    private VideoCodec Codec=>(VideoCodec)(Math.Max(0,format.SelectedIndex-1)/2);

    internal AssemblyExportWindow(MainWindow theme,Window owner,AssemblyEntry[] entries,string folder,OutputKind kind,
        OutputSettings? options,bool gpuVerification,Preferences preferences,Action<string> rememberFolder,Action<double,double> rememberSize,
        Func<string,string,OutputKind,OutputSettings?,AssemblyVideoOutput?,Finishing?,bool,Action<ExportProgress>,CancellationToken,Task<string>> export)
    {
        this.export=export;this.folder=folder;cuts=entries.Select(e=>e.Range).ToArray();
        Owner=owner;Title="Export session assembly";
        var work=OwnerWorkArea(owner);
        MinWidth=Math.Min(490,work.Width);MinHeight=Math.Min(480,work.Height);
        var size=preferences.AssemblyExportSize(work.Width,work.Height);
        Width=size.Width;Height=size.Height;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FontFamily=theme.FontFamily;FontSize=theme.FontSize;UseLayoutRounding=true;
        foreach(string key in new[]{"Surface","CanvasBrush","Ink","OnAccent","Muted","Accent","ButtonBrush","Caution","Selected"})
            Resources[key]=theme.FindResource(key);
        foreach(var type in new[]{typeof(Button),typeof(ComboBox),typeof(ComboBoxItem)})
            Resources[type]=theme.FindResource(type);
        SetResourceReference(BackgroundProperty,"CanvasBrush");
        SetResourceReference(ForegroundProperty,"Ink");
        var root=new DockPanel{Margin=new Thickness(18)};Content=root;

        Button Make(string title,Action action)
        {
            var b=new Button{Content=title,Padding=new Thickness(12,7,12,7),Margin=new Thickness(4,0,0,0)};
            b.Click+=(_,_)=>action();return b;
        }
        var bottom=new DockPanel{Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        close=Make("Close",Close);DockPanel.SetDock(close,Dock.Right);bottom.Children.Add(close);
        run=Make("Export",()=>_=Start());run.Style=(Style)theme.FindResource("Primary");DockPanel.SetDock(run,Dock.Right);bottom.Children.Add(run);
        cancel=Make("Cancel export",CancelCurrentExport);
        cancel.IsEnabled=false;DockPanel.SetDock(cancel,Dock.Right);bottom.Children.Add(cancel);
        openFolder=Make("Open folder",()=>{try{Process.Start(new ProcessStartInfo(this.folder){UseShellExecute=true});}catch(Exception ex){stage.Text=ex.Message;}});
        openFolder.IsEnabled=false;bottom.Children.Add(openFolder);

        var statusPanel=new StackPanel();
        DockPanel.SetDock(statusPanel,Dock.Bottom);root.Children.Add(statusPanel);
        var scroller=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        root.Children.Add(scroller);
        var body=new StackPanel();scroller.Content=body;
        var summary=new TextBlock{Text=$"{entries.Length} ranges · {Transport.Clock(entries.Sum(e=>e.Range.End-e.Range.Start))}",FontSize=18,FontWeight=FontWeights.SemiBold};
        summary.SetResourceReference(TextBlock.ForegroundProperty,"Accent");body.Children.Add(summary);
        body.Children.Add(fields);
        void Label(Panel p,string text)
        {
            var label=new TextBlock{Text=text,Margin=new Thickness(0,10,0,4),FontSize=12,FontWeight=FontWeights.SemiBold};
            label.SetResourceReference(TextBlock.ForegroundProperty,"Muted");p.Children.Add(label);
        }
        void Input(Panel p,string label,TextBox box,string value)
        {
            Label(p,label);
            box.Text=value;box.Padding=new Thickness(8,6,8,6);
            box.SetResourceReference(BackgroundProperty,"Surface");
            box.SetResourceReference(ForegroundProperty,"Ink");
            box.SetResourceReference(BorderBrushProperty,"Muted");
            box.SetResourceReference(TextBox.CaretBrushProperty,"Ink");
            System.Windows.Automation.AutomationProperties.SetName(box,label);
            p.Children.Add(box);
        }
        void Choice(Panel p,string label,ComboBox box)
        {
            Label(p,label);box.Margin=new Thickness(0);box.Padding=new Thickness(8,6,8,6);
            System.Windows.Automation.AutomationProperties.SetName(box,label);p.Children.Add(box);
        }
        Input(fields,"OUTPUT NAME (without extension)",name,"Assembly");
        Label(fields,"OUTPUT FOLDER");
        var folderRow=new DockPanel();
        var choose=Make("Choose…",()=>{
            var picker=new OpenFolderDialog{Title="Choose assembly export folder"};
            if(Directory.Exists(this.folder))picker.InitialDirectory=this.folder;
            if(picker.ShowDialog(this)==true)
            {
                this.folder=picker.FolderName;folderText.Text=this.folder;openFolder.IsEnabled=false;
                rememberFolder(this.folder);
            }
        });
        DockPanel.SetDock(choose,Dock.Right);folderRow.Children.Add(choose);
        folderText.Text=folder;folderText.TextWrapping=TextWrapping.Wrap;folderText.VerticalAlignment=VerticalAlignment.Center;
        folderRow.Children.Add(folderText);fields.Children.Add(folderRow);
        Choice(fields,"EXPORT FORMAT",format);
        format.ItemsSource=new[]{"Lossless MKV · FFV1 / PCM","AV1 MP4 · NVIDIA / AAC","AV1 MP4 · CPU / AAC",
            "H.264 MP4 · NVIDIA / AAC","H.264 MP4 · CPU / AAC","H.265 HEVC MP4 · NVIDIA / AAC","H.265 HEVC MP4 · CPU / AAC"};
        notice.TextWrapping=TextWrapping.Wrap;notice.Margin=new Thickness(0,8,0,0);
        notice.SetResourceReference(TextBlock.ForegroundProperty,"Muted");fields.Children.Add(notice);
        fields.Children.Add(mp4);
        Choice(mp4,"ENCODER PRESET",speed);
        Choice(mp4,"RATE CONTROL",rate);
        rate.ItemsSource=new[]{"Constant quality · CQ / CRF","Target bitrate · VBR"};
        Input(mp4,"QUALITY (CQ / CRF)",quality,(options?.Quality??24).ToString());
        Input(mp4,"VIDEO BITRATE (kbps)",bitrate,(options is {TargetKbps:>0}?options.TargetKbps:5000).ToString());
        Input(mp4,"AAC BITRATE (kbps)",audioRate,(options?.AudioKbps??192).ToString());
        Choice(mp4,"OUTPUT CADENCE (progressive)",cadence);
        cadence.ItemsSource=new[]{"Auto · highest source motion cadence","59.94p · NTSC field rate","29.97p · NTSC frame rate",
            "50p · PAL field rate","25p · PAL frame rate","23.976p · film","24p","30p","60p"};
        Choice(mp4,"OUTPUT CANVAS (fit / black padding)",canvas);
        canvas.ItemsSource=new[]{"Auto · source / first restored range","640 × 480 · 4:3 square pixels","720 × 480 · 4:3 NTSC",
            "1280 × 720 · 16:9","1920 × 1080 · 16:9"};
        nvdec.IsChecked=gpuVerification;nvdec.Margin=new Thickness(0,10,0,0);
        nvdec.SetResourceReference(ForegroundProperty,"Ink");mp4.Children.Add(nvdec);
        Label(mp4,"ASSEMBLY FINISHING");
        var finishBox=new StackPanel{Margin=new Thickness(0,2,0,0)};
        mp4.Children.Add(finishBox);
        foreach(var box in new[]{fadeInTime,fadeOutTime,transitionTime})
        {
            box.ItemsSource=new[]{"1 s","2 s","3 s"};box.SelectedIndex=0;
            box.Width=82;box.Margin=new Thickness(6,0,0,0);box.Padding=new Thickness(6,4,6,4);
        }
        void FinishRow(CheckBox toggle,ComboBox seconds)
        {
            var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
            toggle.SetResourceReference(ForegroundProperty,"Ink");
            toggle.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(seconds,Dock.Right);row.Children.Add(seconds);row.Children.Add(toggle);
            finishBox.Children.Add(row);
        }
        FinishRow(fadeIn,fadeInTime);FinishRow(fadeOut,fadeOutTime);
        System.Windows.Automation.AutomationProperties.SetName(fadeInTime,"Assembly fade-in duration");
        System.Windows.Automation.AutomationProperties.SetName(fadeOutTime,"Assembly fade-out duration");
        Choice(finishBox,"BETWEEN RANGES",transition);
        transition.ItemsSource=new[]{"Direct cuts","Fade to black","Crossfade"};
        transition.SelectedIndex=0;
        var transitionRow=new DockPanel{Margin=new Thickness(0,5,0,3)};
        DockPanel.SetDock(transitionTime,Dock.Right);transitionRow.Children.Add(transitionTime);
        transitionRow.Children.Add(new TextBlock{Text="Transition duration",VerticalAlignment=VerticalAlignment.Center});
        finishBox.Children.Add(transitionRow);
        System.Windows.Automation.AutomationProperties.SetName(transitionTime,"Assembly transition duration");
        normalize.SetResourceReference(ForegroundProperty,"Ink");normalize.Margin=new Thickness(0,10,0,0);
        normalize.ToolTip="Normalize the finished audio as a whole, before outer fades.";
        finishBox.Children.Add(normalize);
        Input(finishBox,"AUDIO OFFSET (ms)",audioOffset,"0");
        audioOffset.ToolTip="Positive delays the assembled audio, negative advances it (±5000 ms). Leave at 0 for no shift.";
        finishSummary.TextWrapping=TextWrapping.Wrap;finishSummary.Margin=new Thickness(0,8,0,0);
        finishSummary.SetResourceReference(TextBlock.ForegroundProperty,"Muted");finishBox.Children.Add(finishSummary);
        foreach(var toggle in new[]{fadeIn,fadeOut}) {toggle.Checked+=(_,_)=>UpdateFinish();toggle.Unchecked+=(_,_)=>UpdateFinish();}
        foreach(var box in new[]{fadeInTime,fadeOutTime,transition,transitionTime})box.SelectionChanged+=(_,_)=>UpdateFinish();
        UpdateFinish();
        // Keep the label visible so the rate control choices are clear;
        // disable the unused value rather than accidentally reading it.
        rate.SelectionChanged+=(_,_)=>{quality.IsEnabled=rate.SelectedIndex==0;bitrate.IsEnabled=rate.SelectedIndex==1;};
        rate.SelectedIndex=options is {TargetKbps:>0}?1:0;
        cadence.SelectedIndex=0;canvas.SelectedIndex=0;
        format.SelectionChanged+=(_,_)=>ChangeFormat();
        format.SelectedIndex=kind==OutputKind.Working?0:2*(int)(options?.Codec??VideoCodec.Av1)+(int)kind;
        if(options!=null && kind!=OutputKind.Working && options.Speed<=speed.Items.Count)speed.SelectedIndex=options.Speed-1;
        initialized=true;
        stage.TextWrapping=TextWrapping.Wrap;stage.Margin=new Thickness(0,16,0,6);statusPanel.Children.Add(stage);
        progress.SetResourceReference(ForegroundProperty,"Accent");progress.Visibility=Visibility.Collapsed;statusPanel.Children.Add(progress);
        elapsedText.Margin=new Thickness(0,6,0,0);statusPanel.Children.Add(elapsedText);
        ticker.Tick+=(_,_)=>elapsedText.Text="Total elapsed "+Clock(elapsed.Elapsed.TotalSeconds);
        Closing+=OnClosingExport;
        Closing+=(_,args)=>{
            if(args.Cancel)return;
            if(WindowState==WindowState.Normal)
                rememberSize(ActualWidth,ActualHeight);
            else
            {
                var bounds=RestoreBounds;
                if(bounds.Width>0&&bounds.Height>0)rememberSize(bounds.Width,bounds.Height);
            }
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left,Top,Right,Bottom;public NativeRect(){Left=Top=Right=Bottom=0;} }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size;public NativeRect Monitor,Work;public uint Flags; }
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);

    private static Size OwnerWorkArea(Window owner)
    {
        var monitor=MonitorFromWindow(new WindowInteropHelper(owner).Handle,2);
        var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>(),Monitor=new(),Work=new(),Flags=0};
        if(monitor!=IntPtr.Zero&&GetMonitorInfo(monitor,ref info))
        {
            var dpi=VisualTreeHelper.GetDpi(owner);
            double width=(info.Work.Right-info.Work.Left)/dpi.DpiScaleX;
            double height=(info.Work.Bottom-info.Work.Top)/dpi.DpiScaleY;
            if(width>0&&height>0)return new(width,height);
        }
        return SystemParameters.WorkArea.Size;
    }

    private void CancelCurrentExport()
    {
        stop?.Cancel();cancel.IsEnabled=false;stage.Text="Canceling · cleaning up…";
    }

    private static string Clock(double t)=>TimeSpan.FromSeconds(Math.Max(0,t)).ToString(@"hh\:mm\:ss");

    private void ChangeFormat()
    {
        mp4.Visibility=Kind==OutputKind.Working?Visibility.Collapsed:Visibility.Visible;
        notice.Text=Kind==OutputKind.Working
            ?"Source cadence · FFV1 and 16-bit PCM. Restoration is bypassed. First audio track only. Compatible recordings only."
            :"Apply each range’s saved restoration. Mixed video formats use a common progressive cadence and canvas; fit without stretching. Matching mono/stereo audio or all sources silent. Optional assembly finishing below.";
        if(Kind==OutputKind.Working)return;
        speed.ItemsSource=Kind==OutputKind.Nvidia?Enumerable.Range(1,7).Select(i=>"P"+i).ToArray():
            Codec==VideoCodec.Av1?Enumerable.Range(1,12).Select(i=>"SVT "+i).ToArray():OutputSettings.CpuSpeeds;
        speed.SelectedIndex=Kind==OutputKind.Software && Codec==VideoCodec.Av1?6:5;
    }

    private Finishing FinishChoices(int offset=0)=>new(fadeIn.IsChecked==true,fadeOut.IsChecked==true,
        normalize.IsChecked==true,offset,Math.Max(1,fadeInTime.SelectedIndex+1),Math.Max(1,fadeOutTime.SelectedIndex+1),
        transition.SelectedIndex>0?Math.Max(1,transitionTime.SelectedIndex+1):0,transition.SelectedIndex==2);

    private void UpdateFinish()
    {
        fadeInTime.IsEnabled=fadeIn.IsChecked==true;fadeOutTime.IsEnabled=fadeOut.IsChecked==true;
        transitionTime.IsEnabled=transition.SelectedIndex>0;
        var estimate=FinishChoices().Plan(cuts);
        finishSummary.Text="Estimated finished duration · "+Transport.Clock(estimate.Duration)+
            (estimate.Adjusted?"\nFades shortened to fit short ranges.":"")+
            "\nExact timing follows the output frame clock. Audio options require audio in all sources.";
    }

    private void OnClosingExport(object? sender,CancelEventArgs e)
    {
        if(stop==null)return;
        e.Cancel=true;
        if(!stop.IsCancellationRequested && MessageBox.Show(this,"Cancel this export? No partial output will be published.",
            "Export in progress",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
        {CancelCurrentExport();}
    }

    private async Task Start()
    {
        if(stop!=null || !initialized)return;
        string outputName=name.Text.Trim(),target=folder;
        OutputKind kind=Kind;
        OutputSettings? options=null;
        AssemblyVideoOutput? videoOutput=null;
        Finishing? finish=null;
        try
        {
            static int Number(string value,string label)=>int.TryParse(value,out int n)&&n>0?n:throw new InvalidDataException("Enter a positive whole number for "+label+".");
            if(kind!=OutputKind.Working)
            {
                options=new(Codec,speed.SelectedIndex+1,rate.SelectedIndex==0?Number(quality.Text,"quality"):24,
                    rate.SelectedIndex==1?Number(bitrate.Text,"bitrate"):0,Number(audioRate.Text,"AAC bitrate"),ScanMode.Auto);
                videoOutput=new((AssemblyCadence)cadence.SelectedIndex,(AssemblyCanvas)canvas.SelectedIndex);
                options.Validate(kind);
                if(!int.TryParse(audioOffset.Text,out int offset) || offset is <-5000 or >5000)
                    throw new InvalidDataException("Enter a whole number from −5000 to 5000 ms for audio offset.");
                finish=FinishChoices(offset);
            }
            if(!Path.IsPathFullyQualified(target))throw new InvalidDataException("Choose an output folder.");
            if(!Directory.Exists(target) && !Directory.Exists(Path.GetDirectoryName(target)))
                throw new IOException("Output folder unavailable. Choose a connected drive.");
        }
        catch(Exception ex){stage.Text=ex.Message;return;}
        using var source=new CancellationTokenSource();
        stop=source;fields.IsEnabled=run.IsEnabled=close.IsEnabled=openFolder.IsEnabled=false;
        cancel.IsEnabled=true;progress.Visibility=Visibility.Visible;progress.IsIndeterminate=true;
        elapsed.Restart();ticker.Start();stage.Text="Preparing export…";
        var reporter=new Progress<ExportProgress>(state=>{
            if(stop!=source || source.IsCancellationRequested)return;
            stage.Text=state.Stage+(state.Fraction is double f?$" · {f:P0}":"")+
                (state.Speed>0?$" · {state.Speed:0.0}×":"")+(state.Remaining is double seconds?" · Remaining "+Clock(seconds):"");
            progress.IsIndeterminate=state.Fraction==null;
            progress.Value=state.Fraction??0;
        });
        try
        {
            string report=await export(target,outputName,kind,options,videoOutput,finish,nvdec.IsChecked==true,((IProgress<ExportProgress>)reporter).Report,source.Token);
            stage.Text="Saved "+outputName+(kind==OutputKind.Working?".mkv":".mp4")+"\n"+report;
            progress.IsIndeterminate=false;progress.Value=1;openFolder.IsEnabled=true;
        }
        catch(OperationCanceledException){stage.Text="Canceled. Temporary output removed; no file published.";progress.Visibility=Visibility.Collapsed;}
        catch(Exception ex){App.Log(ex.ToString());stage.Text="Export stopped. "+ex.Message;progress.Visibility=Visibility.Collapsed;}
        finally
        {
            stop=null;ticker.Stop();elapsed.Stop();progress.IsIndeterminate=false;
            elapsedText.Text="Total elapsed "+Clock(elapsed.Elapsed.TotalSeconds);
            fields.IsEnabled=run.IsEnabled=close.IsEnabled=true;cancel.IsEnabled=false;
        }
    }
}
