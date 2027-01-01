using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private SoundSection[] sectionPlan=[];
    private sealed record AudioPlan(SoundSection[] Sections,SoundSection? Global);
    private SoundSection? globalSound;
    private bool pythonChecked;
    private static readonly int[] fadeTimes=[10,50,100,250,500,1000];
    private static readonly string[] policies=["Override","Stack","Bypass"];
    private void ShowGlobal()
    {
        GlobalPreset.SelectedIndex=globalSound==null?0:Array.IndexOf(SoundSection.Keys,globalSound.Mode)+1;
        GlobalSummary.Text="Saved global · "+GlobalPreset.SelectedItem;
        RefreshAudioCommandState();
    }
    private string NextSoundName()
    {
        int i=1;
        while(sectionPlan.Any(a=>a.Name=="Section "+i))i++;
        return "Section "+i;
    }
    private void DraftSound(double start)
    {
        SectionList.SelectedIndex=-1;
        SectionABStatus.Text="";
        SetChain([],0);
        SectionTitle.Text=NextSoundName();
        SectionIn.Text=Transport.Clock(start);
        SectionOut.Text=Transport.Clock(sectionPlan.FirstOrDefault(a=>a.In>=start)?.In??VideoDuration);
        SectionOn.IsChecked=true;
        SectionPolicy.SelectedIndex=0;
        SaveSound.IsEnabled=true;UpdateSound.IsEnabled=false;
        SectionNote.Text=SectionIn.Text==SectionOut.Text?"No gap here. Split a saved section or mark a free interval.":"Draft · set times and preset, then Save new.";
        RememberAudio();DrawSections();RefreshSectionComparison();
    }
    private NamedHistory<AudioPlan> audioHistory=new();
    private bool sectionLocked=true;
    private static string PrivatePython=>Path.Combine(AppContext.BaseDirectory,"Tools","Python","python.exe");
    private string audioPython="";
    private static string PythonChoice=>Path.Combine(App.Home,"audio-python.txt");
    private static string PythonEnv=>Path.Combine(App.Home,"AudioEnv");

    private void OpenRestoredMovie(object sender,RoutedEventArgs e)
    {
        if(OpenSectionOutput.Tag is not string path || !CanLeaveSession(endSession:true))return;
        try
        {
            var f=new FileInfo(path);
            var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
            ClosePlayer();
            MarkTab(LibraryTab);
            StartPlayer(clip);
        }
        catch(Exception ex){Notify(ex.Message);}
    }

    private void SetupSections()
    {
        SectionBase.ItemsSource=new[]{"Original recording","Chosen WAV · entire video"};
        SectionBase.SelectionChanged+=(_,_)=>{SectionWaveHint.Visibility=SectionBase.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;RefreshSectionComparison();};
        SectionMode.ItemsSource=SoundSection.Labels;
        GlobalPreset.ItemsSource=new[]{"Off"}.Concat(SoundSection.Labels.Take(8)).ToArray();
        GlobalPreset.SelectionChanged+=(_,_)=>RefreshAudioCommandState();
        SectionPolicy.ItemsSource=new[]{"Override · use input","Stack · after global","Bypass · keep input"};
        SectionFade.ItemsSource=fadeTimes.Select(t=>$"Fade · {t} ms").ToArray();
        void State()
        {
            SectionMode.IsEnabled=SectionPolicy.SelectedIndex!=2;
            SectionFade.Visibility=SectionMode.IsEnabled && SectionMode.SelectedIndex==9?Visibility.Visible:Visibility.Collapsed;
        }
        SectionMode.SelectionChanged+=(_,_)=>State();
        SectionPolicy.SelectionChanged+=(_,_)=>State();
        PythonSetup.IsVisibleChanged+=(_,_)=>{
            if(PythonSetup.IsVisible && !pythonChecked && PythonSetup.IsEnabled)ConfigurePython("Check");
        };
        SectionsBox.Expanded+=(sender,args)=>{if(!pythonChecked && PythonSetup.IsEnabled && ReferenceEquals(args.OriginalSource,SectionsBox))ConfigurePython("Check");};
        SectionStrip.SizeChanged+=(_,_)=>DrawSections();
        // WPF focuses and scrolls partially visible rows on mouse down.
        // Select directly so the second click still lands on the same item.
        SectionList.MouseDoubleClick-=PlaySection;
        SectionList.PreviewMouseLeftButtonDown+=(_,click)=>
        {
            if(click.OriginalSource is not DependencyObject source ||
               ItemsControl.ContainerFromElement(SectionList,source) is not ListBoxItem {DataContext:SoundSection row})return;
            click.Handled=true;
            if(click.ClickCount==1)SectionList.SelectedItem=row;
            else if(click.ClickCount==2 && ReferenceEquals(SectionList.SelectedItem,row))
                PlaySection(SectionList,click);
        };
        SetupReview();ClearSections();
        try
        {
            string path=Environment.GetEnvironmentVariable("PATH")??"";
            string? Find(string name)=>MediaTools.Locate(name,null,AppContext.BaseDirectory,path);
            string saved=File.Exists(PythonChoice)?File.ReadAllText(PythonChoice):"";
            BundledPythonButton.Visibility=File.Exists(PrivatePython)?Visibility.Visible:Visibility.Collapsed;
            audioPython=File.Exists(saved)?saved:File.Exists(PrivatePython)?PrivatePython:Find("py")??Find("python")??"";
            PythonStatus.Text=audioPython==""?"Choose Python or download it first.":audioPython;
        }
        catch(Exception e){PythonStatus.Text=e.Message;}
    }

    private void ClearSections()
    {
        ResetReview();sectionLocked=true;
        audioHistory.Clear();
        sectionPlan=[];globalSound=null;ShowGlobal();SectionFade.SelectedIndex=1;SectionPolicy.SelectedIndex=0;
        SectionList.ItemsSource=null;
        SectionBase.SelectedIndex=0;
        SectionMode.SelectedIndex=1;
        SectionOn.IsChecked=true;
        SectionTitle.Text=SectionIn.Text=SectionOut.Text="";
        SectionNote.Text="Reading audio…";
        SectionABStatus.Text="";
        RefreshSectionComparison();
        SectionsBox.IsExpanded=false;
    }

    private void LoadSections()
    {
        try
        {
            string file=ProjectPath+".audio.json";
            string json=File.Exists(file)?File.ReadAllText(file):"[]";
            bool legacy=json.TrimStart().StartsWith("[");
            var saved=legacy?new AudioPlan(JsonSerializer.Deserialize<SoundSection[]>(json)!,null):
                JsonSerializer.Deserialize<AudioPlan>(json);
            var plan=saved?.Sections??throw new IOException("Empty audio project.");
            if(saved!.Global is SoundSection g)SoundSection.Validate([g],VideoDuration);
            globalSound=saved.Global;ShowGlobal();
            SoundSection.Validate(plan,VideoDuration);
            sectionPlan=plan;
            SectionIn.Text=Transport.Clock(0);
            SectionOut.Text=Transport.Clock(VideoDuration);
            SectionList.ItemsSource=plan;
            SectionList.SelectedIndex=plan.Length==0?-1:0;
            sectionLocked=false;
            SectionNote.Text=$"Saved · {plan.Count(a=>a.Enabled)} of {plan.Length} enabled";
            RefreshSectionComparison();
            if(plan.Length==0)DraftSound(0);
            DrawSections();
            RefreshAudioCommandState();
        }
        catch(Exception e){sectionLocked=true;SectionNote.Text="Cannot load audio sections. "+e.Message;RefreshAudioCommandState();}
    }

    private void DrawSections()
    {
        SectionStrip.Children.Clear();DrawHits();
        if(!audioToolsActive || VideoDuration<=0)return;
        double scale=SectionStrip.ActualWidth/VideoDuration;
        foreach(var a in sectionPlan)
        {
            var bar=new Border{Height=ReferenceEquals(a,SectionList.SelectedItem)?7:4,Width=Math.Max(1,(a.Out-a.In)*scale-1),Opacity=a.Enabled?1:.4};
            bar.SetResourceReference(Border.BackgroundProperty,ReferenceEquals(a,SectionList.SelectedItem)?"Accent":"Muted");
            Canvas.SetLeft(bar,scale*a.In);
            SectionStrip.Children.Add(bar);
        }
    }

    private void PickSection(object sender,SelectionChangedEventArgs e)
    {
        if(SectionList.SelectedItem is not SoundSection item)return;
        SectionABStatus.Text="";

        SaveSound.IsEnabled=false;
        SectionPolicy.SelectedIndex=Array.IndexOf(policies,item.Policy);
        SectionFade.SelectedIndex=Array.IndexOf(fadeTimes,item.Fade);
        SectionTitle.Text=item.Name;
        SectionIn.Text=Transport.Clock(item.In);
        SectionOut.Text=Transport.Clock(item.Out);
        SectionOn.IsChecked=item.Enabled;
        SectionMode.SelectedIndex=Array.IndexOf(SoundSection.Keys,item.Mode);
        SetChain(item.Extra,0);
        if(item.Has("ffmpeg"))
        {
            StopWave();
            FillCleanup(item.Filter);
            CleanReading.Text=DraftPreviewStatus.Text="";
            SoundState();
        }
        RememberAudio();DrawSections();RefreshSectionComparison();
    }

    // Read the very same draft for saving and for non-destructive audition.
    private SoundSection ReadSectionDraft()
    {
        double Read(TextBox box)=>TimeSpan.ParseExact(box.Text.Trim(),@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture).TotalSeconds;
        string mode=SoundSection.Keys[SectionMode.SelectedIndex];
        if(SectionPolicy.SelectedIndex!=2 && extraModes.Prepend(mode).Distinct().Count()!=extraModes.Count+1)
            throw new IOException("Each filter can appear only once. Remove the duplicate under Filter order.");
        bool custom=mode=="ffmpeg" || extraModes.Contains("ffmpeg");
        var filter=custom?CleanupSettings:new AudioCleanup();
        if(SectionPolicy.SelectedIndex!=2 && custom && !filter.Active)throw new IOException("Choose filters under Audio restoration below.");
        return new SoundSection(string.IsNullOrWhiteSpace(SectionTitle.Text)?NextSoundName():SectionTitle.Text.Trim(),
            Read(SectionIn),Read(SectionOut),mode,SectionOn.IsChecked==true,filter)
            {Extra=extraModes.ToArray(),Policy=policies[SectionPolicy.SelectedIndex],Fade=fadeTimes[SectionFade.SelectedIndex]};
    }

    private SoundSection? ReadGlobalDraft(bool forceFFmpeg=false)
    {
        int choice=forceFFmpeg?7:GlobalPreset.SelectedIndex-1;
        if(choice<0)return null;
        if(choice==7 && !CleanupSettings.Active)throw new IOException("Configure FFmpeg restoration below first.");
        return new SoundSection("Global",0,VideoDuration,SoundSection.Keys[choice],true,
            choice==7?CleanupSettings:new AudioCleanup());
    }

    private void RefreshAudioCommandState()
    {
        if(UpdateSound==null || ApplyGlobal==null || UndoAudioButton==null)return;
        bool ready=CanAudioHistory && audioToolsActive;
        bool update=false,applyGlobal=false,saveGlobal=false;
        UndoAudioButton.IsEnabled=ready && audioHistory.CanUndo;
        RedoAudioButton.IsEnabled=ready && audioHistory.CanRedo;
        UndoAudioButton.ToolTip=HistoryLabel(false,audioHistory.UndoLabel)+" (Ctrl+Z)";
        RedoAudioButton.ToolTip=HistoryLabel(true,audioHistory.RedoLabel)+" (Ctrl+Y)";
        if(ready)
        {
            int index=SectionList.SelectedIndex;
            if(index>=0 && index<sectionPlan.Length && DirtyAudio())
            {
                try
                {
                    var draft=ReadSectionDraft();
                    var test=sectionPlan.Where((_,i)=>i!=index).Append(draft).OrderBy(a=>a.In).ToArray();
                    SoundSection.Validate(test,VideoDuration);
                    update=!SoundSection.Same(sectionPlan[index],draft);
                }
                catch(Exception ex) when(ex is IOException or InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException){}
            }
            try
            {
                var draft=ReadGlobalDraft();
                if(draft!=null)SoundSection.Validate([draft],VideoDuration);
                applyGlobal=!SoundSection.SameGlobal(globalSound,draft);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException){}
            try
            {
                var draft=ReadGlobalDraft(true);
                if(draft!=null)SoundSection.Validate([draft],VideoDuration);
                saveGlobal=!SoundSection.SameGlobal(globalSound,draft);
            }
            catch(Exception ex) when(ex is IOException or InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException){}
        }
        UpdateSound.IsEnabled=update;
        ApplyGlobal.IsEnabled=applyGlobal;
        SaveGlobalFFmpeg.IsEnabled=saveGlobal;
        RefreshEditMenu();
    }

    private void SectionCommand(object sender,RoutedEventArgs e)=>RunSectionCommand((string)((Button)sender).Tag);

    private void RunSectionCommand(string cmd)
    {
        if(exporting!=null)return;
        if(cmd is "Use bundled Python" or "Browse…" or "Check" or "Get Python" or "Set up NumPy and SciPy…"){ConfigurePython(cmd);return;}
        if(sectionLocked || movieClip==null || ProjectBusy)return;
        try
        {
            int index=SectionList.SelectedIndex;
            var list=sectionPlan.ToList();
            var nextGlobal=globalSound;
            bool moving=cmd is "Undo" or "Redo",redo=cmd=="Redo";
            string label=cmd switch{"Static"=>"Accept static detection","Split"=>"Split audio section","Remove"=>"Remove audio section","Update"=>"Update audio section","Add"=>"Add audio section","Global" or "ApplyFFmpeg"=>"Apply global preset",_=>cmd};
            switch(cmd)
            {
                case "Static":
                    foreach(var hit in pendingHits) InsertHit(list,hit);
                    index=list.FindIndex(a=>a.In==pendingHits[0].In);
                    break;
                case "New":
                    DraftSound(index<0?list.LastOrDefault()?.Out??0:list[index].Out);return;
                case "Split":
                    if(index<0 || position<=list[index].In || position>=list[index].Out)
                        throw new IOException("Move inside the selected saved section first.");
                    double cut=Math.Round(position,3);
                    var before=list[index];
                    list[index]=before with{Out=cut};
                    list.Insert(++index,before with{In=cut,Name=NextSoundName()});break;
                case "ApplyFFmpeg":
                    nextGlobal=ReadGlobalDraft(true);
                    cmd="Global";
                    break;
                case "Global":
                    nextGlobal=ReadGlobalDraft();
                    break;
                case "Mark In": SectionIn.Text=Transport.Clock(position);return;
                case "Mark Out": SectionOut.Text=Transport.Clock(position);return;
                case "Whole track": SectionIn.Text=Transport.Clock(0);SectionOut.Text=Transport.Clock(VideoDuration);return;
                case "Copy video In/Out": SectionIn.Text=Transport.Clock(pointIn);SectionOut.Text=Transport.Clock(RangeEnd);return;
                case "Previous": case "Next": case "Go to In":
                    if(list.Count==0)return;
                    index=Math.Clamp(index+(cmd=="Previous"?-1:cmd=="Next"?1:0),0,list.Count-1);
                    SectionList.SelectedIndex=index;
                    SectionList.ScrollIntoView(list[index]);
                    reviewUntil=null;StopWave();NormalShuttle();atEnd=false;
                    movie?.Send(Transport.Seek(list[index].In,true));return;
                case "Undo": case "Redo":
                    if(!CanAudioHistory || !(redo?audioHistory.CanRedo:audioHistory.CanUndo))return;
                    if((DirtyAudio() || GlobalPreset.SelectedIndex!=(globalSound==null?0:Array.IndexOf(SoundSection.Keys,globalSound.Mode)+1)) &&
                        MessageBox.Show(this,"Discard unapplied audio-section changes before "+cmd.ToLowerInvariant()+"?","Audio history",
                            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    var state=audioHistory.Peek(redo);
                    list=state.Sections.ToList();nextGlobal=state.Global;break;
                case "Remove":
                    if(index<0)return;
                    list.RemoveAt(index);break;
                case "Update": case "Add":
                    if(cmd=="Update" && index<0)throw new IOException("Select a saved section first.");
                    var item=ReadSectionDraft();
                    if(cmd=="Update")list.RemoveAt(index);
                    list.Add(item);list.Sort((a,b)=>a.In.CompareTo(b.In));index=list.IndexOf(item);break;
                default:return;
            }
            if(!moving && cmd!="Global")
            {
                int n=0;
                for(int i=0;i<list.Count;i++)
                    if(System.Text.RegularExpressions.Regex.IsMatch(list[i].Name??"",@"^Section [1-9][0-9]*$"))
                        list[i]=list[i] with{Name="Section "+(++n)};
            }
            var next=list.ToArray();
            SoundSection.Validate(next,VideoDuration);
            if(nextGlobal!=null)SoundSection.Validate([nextGlobal],VideoDuration);
            if(!moving && next.Length==sectionPlan.Length && next.Zip(sectionPlan).All(pair=>SoundSection.Same(pair.First,pair.Second)) &&
                SoundSection.SameGlobal(nextGlobal,globalSound))
            {SectionNote.Text="No applied changes.";return;}
            Edits.CheckSource(movieClip);
            string file=ProjectPath+".audio.json",tmp=file+"."+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if(File.Exists(file) && !File.Exists(file+".dev02.bak"))File.Copy(file,file+".dev02.bak");
            if(File.Exists(file) && !File.Exists(file+".dev01.bak") && File.ReadAllText(file).TrimStart().StartsWith("["))
                File.Copy(file,file+".dev01.bak");
            try{File.WriteAllText(tmp,JsonSerializer.Serialize(new AudioPlan(next,nextGlobal)));File.Move(tmp,file,true);}
            finally{try{File.Delete(tmp);}catch(IOException){}}
            if(moving)audioHistory.Move(redo,new(sectionPlan,globalSound),_=>{});
            else audioHistory.Remember(new(sectionPlan,globalSound),label);
            globalSound=nextGlobal;ShowGlobal();
            if(cmd=="Global"){SectionNote.Text="Global preset saved.";return;}
            sectionPlan=next;
            if(scanOrigin!=null && noiseJob==null){StaticStatus.Text="";RefreshHits();}
            SectionList.ItemsSource=next;
            SectionList.SelectedIndex=next.Length==0?-1:Math.Clamp(index,0,next.Length-1);
            if(next.Length==0)DraftSound(0);
            else SectionList.ScrollIntoView(SectionList.SelectedItem);
            SectionNote.Text=$"Saved · {next.Count(a=>a.Enabled)} of {next.Length} enabled";
            DrawSections();
        }
        catch(FormatException){SectionNote.Text="Use hh:mm:ss.fff for both times.";}
        catch(Exception ex){SectionNote.Text=ex.Message;}
        finally{RefreshAudioCommandState();QueueProjectChangeCheck();}
    }

    private async void ConfigurePython(string cmd)
    {
        if(!PythonSetup.IsEnabled)return;
        PythonSetup.IsEnabled=false;
        try
        {
            if(cmd=="Get Python"){Process.Start(new ProcessStartInfo("https://www.python.org/downloads/windows/"){UseShellExecute=true});return;}
            string exe=cmd=="Use bundled Python"?PrivatePython:audioPython;
            if(cmd=="Set up NumPy and SciPy…" && string.Equals(exe,PrivatePython,StringComparison.OrdinalIgnoreCase))
            {
                cmd="Check";
            }
            if(cmd=="Browse…")
            {
                var pick=new OpenFileDialog{Filter="Python|python.exe;py.exe",Title="Choose Python"};
                if(pick.ShowDialog(this)!=true)return;
                exe=pick.FileName;
            }
            if(cmd!="Check" && !File.Exists(exe))throw new IOException("Choose python.exe or py.exe first.");
            Directory.CreateDirectory(App.Home);
            using var timer=new CancellationTokenSource(TimeSpan.FromMinutes(10));
            async Task<string> Run(string app,params string[] args)
            {
                var info=new ProcessStartInfo(app){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
                info.ArgumentList.Add("-I");
                foreach(string arg in args)info.ArgumentList.Add(arg);
                using var p=Process.Start(info)??throw new IOException("Cannot start Python.");
                using var cancel=timer.Token.Register(()=>{try{p.Kill(true);}catch(Exception ex){App.Log(ex.Message);}});
                var err=p.StandardError.ReadToEndAsync();
                var output=p.StandardOutput.ReadToEndAsync();
                await p.WaitForExitAsync();
                string result=await output;
                string message=await err;
                if(p.ExitCode!=0){App.Log(message);throw new IOException("Python check or setup failed. Check the log and use Set up if packages are missing.");}
                return result.Trim();
            }
            if(cmd=="Set up NumPy and SciPy…")
            {
                if(MessageBox.Show(this,"Create a local VCS environment and download NumPy and SciPy into it?","Python setup",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                PythonStatus.Text="Preparing local environment…";
                string local=Path.Combine(PythonEnv,"Scripts","python.exe");
                if(!File.Exists(local))await Run(exe,"-m","venv",PythonEnv);
                exe=local;
                await Run(exe,"-m","pip","install","--only-binary=:all:","numpy","scipy");
            }
            PythonStatus.Text="Checking Python and audio libraries…";
            var paths=new List<string>{exe};
            if(cmd=="Check")
            {
                paths.Add(PrivatePython);
                paths.Add(Path.Combine(PythonEnv,"Scripts","python.exe"));
                foreach(string folder in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
                {
                    string dir=folder.Trim().Trim('"');
                    if(Path.IsPathFullyQualified(dir) && !dir.EndsWith("WindowsApps",StringComparison.OrdinalIgnoreCase))
                        paths.Add(Path.Combine(dir,"python.exe"));
                }
                foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine})
                {
                    try
                    {
                        using var core=root.OpenSubKey(@"Software\Python\PythonCore");
                        if(core==null)continue;
                        foreach(string version in core.GetSubKeyNames().OrderDescending())
                        {
                            using var key=core.OpenSubKey(version+@"\InstallPath");
                            if(key?.GetValue("ExecutablePath") is string path)paths.Add(path);
                            else if(key?.GetValue(null) is string home)paths.Add(Path.Combine(home,"python.exe"));
                        }
                    }
                    catch(Exception err){App.Log(err.Message);}
                }
            }
            foreach(string candidate in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if(!Path.IsPathFullyQualified(candidate) || !File.Exists(candidate))continue;
                try
                {
                    const string probe="import json, sys, numpy, scipy.signal, scipy.ndimage, scipy.io.wavfile; print(json.dumps([sys.executable,sys.version.split()[0],numpy.__version__,scipy.__version__]))";
                    var details=JsonSerializer.Deserialize<string[]>(await Run(candidate,"-c",probe));
                    if(details==null || details.Length!=4 || !File.Exists(details[0]))continue;
                    File.WriteAllText(PythonChoice,details[0]);audioPython=details[0];
                    pythonChecked=true;
                    PythonStatus.Text=$"Ready · Python {details[1]}\nNumPy {details[2]} · SciPy {details[3]}\n{audioPython}";
                    return;
                }
                catch(Exception err){App.Log(err.Message);}
            }
            if(cmd=="Browse…")audioPython=exe;
            pythonChecked=false;
            PythonStatus.Text="No compatible Python found. Browse or set up packages.\n"+audioPython;
        }
        catch(Exception ex){PythonStatus.Text=ex.Message;}
        finally
        {
            PythonPackages.Visibility=string.Equals(audioPython,PrivatePython,StringComparison.OrdinalIgnoreCase)
                ?Visibility.Collapsed:Visibility.Visible;
            PythonSetup.IsEnabled=true;
        }
    }
}
