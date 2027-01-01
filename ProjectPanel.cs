using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private PortableProject? portableProject;
    private string? portablePath,projectWorkingFolder;
    private bool projectLoading,newProjectPending,projectRestoreFailed,untitledProject,projectResolving,projectLinksDirty;
    private bool ProjectActive=>portableProject!=null || untitledProject;
    private readonly Dictionary<Guid,ProjectMedia> projectWaveCacheSources=new();
    private ProjectMedia? projectWaveCacheSource=>PortableRecording is ProjectRecording r?
        projectWaveCacheSources.GetValueOrDefault(r.MediaId):null;
    private readonly ProjectSessionChanges projectChanges=new();
    private int ProjectSourceIndex=>recordingSession!=null?activeSourceIndex:0;
    private string WorkingProjectPath=>portablePath??Path.Combine(projectWorkingFolder!,"Untitled"+ProjectFile.Extension);
    private string AssemblyStamp()=>recordingSession is RecordingSession session && portableProject!=null
        ?JsonSerializer.Serialize(ProjectWorkspace.CaptureAssembly(portableProject,session.Assembly)):"";
    private Task? untitledInitialization;
    private bool projectDirty;
    private readonly DispatcherTimer projectChangeTimer=new(){Interval=TimeSpan.FromMilliseconds(120)};
    private ProjectRecording? PortableRecording=>portableProject!=null && ProjectSourceIndex>=0 &&
        ProjectSourceIndex<portableProject.Recordings.Length?portableProject.Recordings[ProjectSourceIndex]:null;
    private RecordingViewState? PortableView
    {
        get
        {
            if(portableProject==null)return null;
            var v=PortableRecording?.View??new ProjectView();
            double bookmark=(portablePath==null || projectLinksDirty?null:RecentProjectHistory.Bookmark(prefs.RecentProjects,portablePath,
                portableProject.ProjectId,portableProject.Revision))??v.Position;
            double? duration=portableProject.Media.FirstOrDefault(m=>m.Id==PortableRecording?.MediaId)?.Duration;
            if(duration is double end && bookmark>=end)bookmark=Math.Max(0,end-.05);
            return new RecordingViewState(bookmark,v.SelectedName,v.ExcludedNames);
        }
    }

    private bool ProjectBusy=>projectResolving || projectLoading || exporting!=null || RecordingBusy || preview!=null || writingGain || dragging || wavePending || trackRead!=null;
    private bool CanSaveProject=>!ProjectBusy && ProjectActive && editing && movieReady && movieClip!=null && !editReadFailed;
    private void SetupProjectMenu()
    {
        projectChangeTimer.Tick+=(_,_)=>{projectChangeTimer.Stop();RefreshProjectDirty();};
        PopulateRecentProjects();
        SetupProjectRecovery();
        // Queue after the command/event: applied sidecars may be written by
        // the originating handler. Text edits are debounced, not polled.
        AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,_)=>QueueProjectChangeCheck()),true);
        AddHandler(ToggleButton.CheckedEvent,new RoutedEventHandler((_,_)=>QueueProjectChangeCheck()),true);
        AddHandler(ToggleButton.UncheckedEvent,new RoutedEventHandler((_,_)=>QueueProjectChangeCheck()),true);
        AddHandler(TextBoxBase.TextChangedEvent,new TextChangedEventHandler((_,_)=>QueueProjectChangeCheck()),true);
        AddHandler(Selector.SelectionChangedEvent,new SelectionChangedEventHandler((_,_)=>QueueProjectChangeCheck()),true);
        PreviewKeyDown+=(_,e)=>{
            QueueProjectChangeCheck();
            if(Keyboard.Modifiers==ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                // Native text fields keep their own text undo/redo.
                if(e.OriginalSource is TextBoxBase || Keyboard.FocusedElement is TextBoxBase || SessionSources.IsDropDownOpen)return;
                if(editing){e.Handled=true;if(!e.IsRepeat)RestoreActiveHistory(e.Key==Key.Y);}
                return;
            }
            if((Keyboard.Modifiers & ModifierKeys.Control)==0 || e.IsRepeat)return;
            if(e.Key==Key.O){e.Handled=true;OpenProjectClick(this,new());}
            else if(e.Key==Key.N){e.Handled=true;NewProjectClick(this,new());}
            else if(e.Key==Key.S){e.Handled=true;SavePortableProject((Keyboard.Modifiers & ModifierKeys.Shift)!=0);}
        };
    }
    private void ProjectMenuOpened(object sender,RoutedEventArgs e)
    {
        if(!ReferenceEquals(sender,e.OriginalSource))return;
        NewProjectItem.IsEnabled=!ProjectBusy && !ProjectActive && recordingSession==null && (
            !editing && movieReady && movieClip!=null || movieClip==null && WorkspacePanel.IsVisible &&
            (SelectedVideo!=null || RecordingSession.Supports(SelectedVideos)));
        SaveProjectItem.IsEnabled=CanSaveProject && (portablePath==null || RefreshProjectDirty());
        SaveAsProjectItem.IsEnabled=CanSaveProject;
        CloseProjectItem.IsEnabled=ProjectActive && !ProjectBusy;
        OpenProjectItem.IsEnabled=!ProjectBusy;
        PopulateRecentProjects();
        PopulateRecoveries();
    }
    private void UpdateProjectTitle()
    {
        string name=!ProjectActive?"No project open":(portableProject?.Title??"Untitled project")+(projectDirty?"*":"");
        ProjectTitleItem.Header=name;
        ProjectTitleItem.ToolTip=portablePath;
        Title=!ProjectActive?"VHS Capture Studio":$"VHS Capture Studio — {name}";
        if(editing)EditButton.Content=ProjectActive?"Close project":"Close editor";
    }
    private void NewProjectClick(object sender,RoutedEventArgs e)
    {
        if(ProjectBusy)return;
        if(ProjectActive){Notify("A project is already open. Use Save project as to create a copy.");return;}
        if(movieClip==null && WorkspacePanel.IsVisible && RecordingSession.Supports(SelectedVideos))
        {
            OpenRecordingSession(SelectedVideos);
            return;
        }
        if(movieClip==null && WorkspacePanel.IsVisible && SelectedVideo is Clip clip)
        {
            newProjectPending=true;
            StartPlayer(clip);
        }
        else if(movieReady && !editing)ToggleEditor(this,new());
    }
    private void SaveProjectClick(object sender,RoutedEventArgs e)=>SavePortableProject(false);
    private void SaveAsProjectClick(object sender,RoutedEventArgs e)=>SavePortableProject(true);
    private void CloseProjectClick(object sender,RoutedEventArgs e)
    {
        if(ProjectActive && !ProjectBusy)BackToFiles(sender,e);
    }
    private void ExitProjectClick(object sender,RoutedEventArgs e)=>Close();

    private string CreateProjectFolder()=>Path.Combine(App.Home,"ProjectWork",Guid.NewGuid().ToString("N"));
    private void ClearPortableProject()
    {
        var folder=projectWorkingFolder;
        projectChangeTimer.Stop();
        ClearRecovery();
        // Only remember a bookmark when the existing recent entry is still
        // present (Clear recent projects must stay cleared).
        if(portableProject!=null && portablePath!=null && movieReady &&
            prefs.RecentProjects.Any(e=>string.Equals(e.Path,portablePath,StringComparison.OrdinalIgnoreCase)))
            RememberRecentProject(persist:false);
        projectChanges.Reset();projectDirty=untitledProject=projectLinksDirty=false;
        projectWaveCacheSources.Clear();removedProjectSources.Clear();
        portableProject=null;portablePath=projectWorkingFolder=null;
        newProjectPending=projectLoading=projectRestoreFailed=false;
        untitledInitialization=null;
        UpdateProjectTitle();
        RemoveProjectFolder(folder);
    }
    private static void RemoveProjectFolder(string? folder)
    {
        if(folder==null)return;
        try{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        catch(Exception ex){App.Log("Could not remove project working copy: "+ex.Message);}
    }

    private ProjectOutput CaptureProjectOutput()
    {
        if(!int.TryParse(AudioOffset.Text,out int offset) || offset is <-5000 or >5000)
            throw new InvalidDataException("Enter a valid MP4 finishing audio offset.");
        Finishing Finish(bool join)=>new(join?JoinStartFade.IsChecked==true:StartFade.IsChecked==true,
            join?JoinEndFade.IsChecked==true:EndFade.IsChecked==true,Normalize.IsChecked==true,offset,
            (join?JoinStartFadeTime:StartFadeTime).SelectedIndex+1,
            (join?JoinEndFadeTime:EndFadeTime).SelectedIndex+1,
            join && BetweenFade.IsChecked==true?BetweenFadeTime.SelectedIndex+1:0,
            join && CrossFade.IsChecked==true);
        return new(CurrentKind,CurrentKind==OutputKind.Working?new OutputSettings():ReadOutput(),
            PreferGpu.IsChecked==true,Finish(false),Finish(true),JoinName.Text,
            KeepOriginalSection.IsChecked==true,KeepOriginalWave.IsChecked==true);
    }
    private PortableProject CaptureWorkingProject()
    {
        if(movieClip is not Clip video)throw new IOException("Open a recording first.");
        string path=WorkingProjectPath;
        if(projectRestoreFailed && (sourceSound==null || sectionLocked || PortableRecording?.Audio.ReplacementMediaId!=null && waveFile==null))
            throw new IOException("The saved WAV could not be loaded. Select a valid WAV before saving.");
        var old=PortableRecording;
        var priorMedia=portableProject?.Media.FirstOrDefault(m=>m.Id==old?.MediaId);
        var source=ProjectWorkspace.Reference(video,ProjectMediaRole.Recording,path,priorMedia)
            with{Duration=Math.Max(length,VideoDuration)};
        var media=new List<ProjectMedia>{source};
        Guid? wavId=null;
        if(waveFile is Clip wav)
        {
            var priorWave=portableProject?.Media.FirstOrDefault(m=>m.Id==old?.Audio.ReplacementMediaId);
            // A shared WAV reference must not be redirected for other sources.
            if(priorWave!=null && portableProject!.Recordings.Count(r=>r.Audio.ReplacementMediaId==priorWave.Id)>1 &&
                !string.Equals(priorWave.LastKnownPath,wav.FullPath,StringComparison.OrdinalIgnoreCase))priorWave=null;
            var reference=ProjectWorkspace.Reference(wav,ProjectMediaRole.ReplacementWave,path,priorWave)
                with{Duration=replacementSound?.Duration};
            media.Add(reference);wavId=reference.Id;
        }
        if(!int.TryParse(WaveOffset.Text,out int waveOffset) || Math.Abs((long)waveOffset)>60000)
            throw new InvalidDataException("Enter a valid replacement WAV offset.");
        if(ReplaceRange && waveFile!=null && draftChanged)
            throw new InvalidDataException("Save the current range before saving its WAV replacement.");
        var audio=new ProjectAudio(wavId,waveOffset,SectionBase.SelectedIndex==1,
            (ProjectAudioPrimary)Mp4Primary.SelectedIndex,KeepOriginalMp4.IsChecked==true,
            ReplaceRange && wavId!=null?new AudioPatch(pointIn,RangeEnd,MuteOutside.IsChecked==true):null,ReplaceRange,ReplaceRange && MuteOutside.IsChecked==true);
        var saved=Edits.Read(ProjectPath);
        var defaults=Restoration.Read(LookPath).GetValueOrDefault("Recording")??new();
        var plan=LegacyAudioPlan.Read(ProjectPath+".audio.json");
        var view=new ProjectView(RecordingViewState.Bookmark(position,length,atEnd,reversePlayback),
            selectedRange>=0 && selectedRange<cuts.Count?cuts[selectedRange].Name:null,
            saved.Where(c=>excluded.Contains(c.Name)).Select(c=>c.Name).ToArray());
        var record=new ProjectRecording(source.Id,ProjectWorkspace.Ranges(saved,old),defaults,plan.Sections,plan.Global,audio,view,CaptureProjectOutput());
        var now=DateTimeOffset.UtcNow;
        var snapshot=portableProject==null
            ?new PortableProject(PortableProject.FormatName,PortableProject.CurrentSchema,Guid.NewGuid(),
                Path.GetFileNameWithoutExtension(video.Name),now,now,AppVersion.Text.TrimStart('v'),0,media.ToArray(),[record])
            :ProjectWorkspace.UpdateRecording(portableProject,ProjectSourceIndex,record,media)
                with{VcsVersion=AppVersion.Text.TrimStart('v')};
        if(recordingSession!=null)snapshot=snapshot with
        {
            Assembly=ProjectWorkspace.CaptureAssembly(snapshot,recordingSession.Assembly),
            ActiveRecordingId=record.MediaId
        };
        snapshot.Validate();
        return snapshot;
    }

    private PortableProject CapturePortableProject(string path,bool newIdentity)
    {
        var working=CaptureWorkingProject();
        if(newIdentity)
        {
            var now=DateTimeOffset.UtcNow;
            working=working with{ProjectId=Guid.NewGuid(),Title=Path.GetFileNameWithoutExtension(path),
                Revision=0,CreatedUtc=now,ModifiedUtc=now};
        }
        return ProjectWorkspace.Rebase(working,path);
    }

    // The source-local controls disappear on player teardown. Preserve the
    // applied recipe and view before switching. No project file is written.
    private bool RememberProjectSource()
    {
        if(!ProjectActive || recordingSession==null || !movieReady || !editing || editReadFailed)return true;
        try
        {
            RefreshProjectDirty();
            portableProject=CaptureWorkingProject();
            return true;
        }
        catch(Exception ex){Notify("Could not preserve this recording's settings. "+ex.Message);return false;}
    }

    private bool SavePortableProject(bool saveAs)
    {
        if(!CanSaveProject)
        {
            Notify("Open a recording in the editor and wait for background audio or export work to finish.");
            return false;
        }
        if(!saveAs && portablePath!=null && !RefreshProjectDirty()){ClearRecovery();return true;}
        string? staged=null;
        try
        {
            string? path=portablePath;
            ProjectReplacementConsent? consent=null;
            if(saveAs || path==null)
            {
                var picker=new SaveFileDialog{Title="Save VCS project",Filter="VCS project (*.vhs)|*.vhs",
                    DefaultExt=ProjectFile.Extension,AddExtension=true,OverwritePrompt=false,
                    FileName=!saveAs && recoveryOriginalPath!=null?Path.GetFileNameWithoutExtension(recoveryOriginalPath):
                        portableProject?.Title??Path.GetFileNameWithoutExtension(movieClip!.Name),
                    InitialDirectory=Path.GetDirectoryName(portablePath??recoveryOriginalPath??movieClip!.FullPath)};
                while(true)
                {
                    if(picker.ShowDialog(this)!=true)return false;
                    path=ProjectFile.NewPath(picker.FileName);
                    bool originalRecovery=recoveryOriginalPath!=null && string.Equals(path,recoveryOriginalPath,StringComparison.OrdinalIgnoreCase);
                    if(originalRecovery)
                    {
                        try
                        {
                            if(!File.Exists(path))throw new IOException("The original project is no longer available.");
                            consent=ProjectFile.PrepareRecoveryReplacement(path,portableProject!);
                        }
                        catch(Exception ex)
                        {
                            Notify("Cannot replace the original project. "+ex.Message+" Choose a different filename.");
                            consent=null;continue;
                        }
                    }
                    else
                    {
                        if(!File.Exists(path) || string.Equals(path,portablePath,StringComparison.OrdinalIgnoreCase))break;
                        consent=ProjectFile.PrepareReplacement(path);
                    }
                    var answer=MessageBox.Show(this,$"{(originalRecovery?"Save recovered changes over":"Replace")} the existing project ‘{consent.Previous.Title}’?\n\n{path}\n\nThe previous version will be kept as a .bak file.",
                        "Replace existing project?",MessageBoxButton.YesNoCancel,MessageBoxImage.Warning,MessageBoxResult.No);
                    if(answer==MessageBoxResult.Yes)break;
                    consent=null;
                    if(answer==MessageBoxResult.Cancel)return false;
                }
            }
            bool fresh=portablePath==null || !string.Equals(path,portablePath,StringComparison.OrdinalIgnoreCase);
            var snapshot=CapturePortableProject(path!,fresh);
            if(projectWorkingFolder==null)
            {
                staged=CreateProjectFolder();
                ProjectWorkspace.Stage(staged,movieClip!,snapshot.Recordings[0]);
            }
            if(consent!=null)snapshot=ProjectFile.ReplaceConfirmed(path!,snapshot,consent);
            else if(fresh)ProjectFile.SaveNew(path!,snapshot);
            else snapshot=ProjectFile.SaveChanges(path!,snapshot);
            if(staged!=null){projectWorkingFolder=staged;staged=null;}
            portableProject=snapshot;portablePath=Path.GetFullPath(path!);
            untitledProject=projectLinksDirty=projectRestoreFailed=false;
            AcceptProjectChanges(saved:true);
            ClearRecovery();
            RememberRecentProject();
            EditStatus.Text="Project saved · applied edits · "+portablePath;
            App.Log("Project saved: "+portablePath);
            return true;
        }
        catch(Exception ex){Notify("Could not save project. "+ex.Message);return false;}
        finally{RemoveProjectFolder(staged);}
    }

    private bool ConfirmProjectLeave()
    {
        if(!ProjectActive)return true;
        if(projectLoading || projectResolving)return false;
        if(!RefreshProjectDirty())return true;
        var result=MessageBox.Show(this,"Save changes to this project before closing? Only applied edits are included.",
            "Close VCS project",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
        return result==MessageBoxResult.No || result==MessageBoxResult.Yes && SavePortableProject(false);
    }

    private void OpenProjectClick(object sender,RoutedEventArgs e)
    {
        if(ProjectBusy)return;
        var picker=new OpenFileDialog{Title="Open VCS project",Filter="VCS projects (*.vhs;*.vcs)|*.vhs;*.vcs|VCS project (*.vhs)|*.vhs|Legacy VCS project (*.vcs)|*.vcs"};
        if(picker.ShowDialog(this)!=true)return;
        OpenProjectPath(picker.FileName);
    }
    private async void OpenProjectPath(string path)=>await OpenProjectModel(path);

    private async Task OpenProjectModel(string path,ProjectRecoverySnapshot? recovery=null,ProjectRecovery? recoveryLease=null)
    {
        if(ProjectBusy){recoveryLease?.Dispose();return;}
        if(recovery==null && string.Equals(path,portablePath,StringComparison.OrdinalIgnoreCase)){Notify("This project is already open.");return;}
        string? staged=null;
        projectResolving=true;
        try
        {
            bool recovered=recovery!=null;
            PortableProject loaded;
            if(recovery!=null)loaded=recovery.Project;
            else
            {
                try{loaded=ProjectFile.Read(path);}
                catch(Exception failure) when(failure is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {
                    PortableProject backup;
                    try{backup=ProjectFile.ReadBackup(path);}
                    catch{throw new IOException("Project could not be read and no valid backup was found. "+failure.Message,failure);}
                    if(MessageBox.Show(this,$"The project could not be opened. {failure.Message}\n\nA valid backup exists from {backup.ModifiedUtc.ToLocalTime():g}. Open it as an unsaved recovered copy? The original and its backup will not be changed.",
                        "Recover project backup?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    loaded=backup;recovered=true;
                }
            }
            var media=new List<ProjectMedia>();
            var matchedMedia=new Dictionary<Guid,Clip>();
            var priorWaveCaches=new Dictionary<Guid,ProjectMedia>();
            bool linksChanged=false;
            foreach(var expected in loaded.Media)
            {
                Clip? matched=await LocateProjectMedia(expected,path);
                if(matched==null)return; // No sidecars or project file changed on cancel.
                var rebound=ProjectWorkspace.Rebind(expected,matched,path);
                bool changed=!string.Equals(expected.LastKnownPath,rebound.LastKnownPath,StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(expected.RelativePath,rebound.RelativePath,StringComparison.OrdinalIgnoreCase) ||
                    expected.ModifiedUtc!=rebound.ModifiedUtc || expected.Name!=rebound.Name;
                linksChanged|=changed;
                media.Add(changed?rebound:expected);
                matchedMedia.Add(expected.Id,matched);
                if(changed && expected.Role==ProjectMediaRole.Recording &&
                    Path.IsPathFullyQualified(expected.LastKnownPath??""))
                    priorWaveCaches.Add(expected.Id,expected);
            }
            var resolved=loaded with{Media=media.ToArray()};
            resolved.Validate();
            RecordingSession? session=resolved.Recordings.Length>1?ProjectWorkspace.RestoreSession(resolved,matchedMedia):null;
            int startIndex=resolved.ActiveRecordingId is Guid id?Array.FindIndex(resolved.Recordings,r=>r.MediaId==id):0;
            var source=matchedMedia[resolved.Recordings[startIndex].MediaId];
            staged=CreateProjectFolder();
            if(recovered)
            {
                string working=Path.Combine(staged,"Untitled"+ProjectFile.Extension);
                resolved=resolved with
                {
                    Title=resolved.Title.EndsWith(" (recovered)",StringComparison.Ordinal)?resolved.Title:resolved.Title+" (recovered)",
                    Media=resolved.Media.Select(m=>ProjectWorkspace.Rebind(m,matchedMedia[m.Id],working)).ToArray()
                };
            }
            ProjectWorkspace.StageAll(staged,resolved,matchedMedia);
            projectResolving=false;
            if(!CanLeaveSession(endSession:true))return;
            ClosePlayer();
            portableProject=resolved;portablePath=recovered?null:Path.GetFullPath(path);projectWorkingFolder=staged;staged=null;
            if(recovered)
            {
                untitledProject=true;
                activeRecovery=recoveryLease;recoveryLease=null;
                recoveryOriginalPath=recovery!=null?recovery.OriginalPath:Path.GetFullPath(path);
            }
            recordingSession=session;activeSourceIndex=session==null?-1:startIndex;
            projectLinksDirty=projectDirty=linksChanged || recovered;
            foreach(var cache in priorWaveCaches)projectWaveCacheSources.Add(cache.Key,cache.Value);
            projectChanges.Reset(AssemblyStamp());
            UpdateProjectTitle();
            MarkTab(LibraryTab);
            StartPlayer(source);
        }
        catch(Exception ex){Notify("Could not open project. "+ex.Message);}
        finally{projectResolving=false;RemoveProjectFolder(staged);recoveryLease?.Dispose();}
    }

    private async Task<Clip?> LocateProjectMedia(ProjectMedia expected,string projectPath)
    {
        try
        {
            return await Task.Run(()=>ProjectWorkspace.Resolve(expected,projectPath));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            string kind=expected.Role==ProjectMediaRole.Recording?"recording":"replacement WAV";
            string message=$"VCS cannot locate the saved {kind}.\n\n{expected.Name}\nLast known: {expected.LastKnownPath??"(none)"}"+
                $"\nExpected size: {expected.Bytes:N0} bytes\nModified (local): {expected.ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}"+
                "\n\nLocate the file now? Cancel leaves the current project and disk files untouched.";
            if(MessageBox.Show(this,message,"Locate missing media",MessageBoxButton.OKCancel,MessageBoxImage.Warning)!=MessageBoxResult.OK)return null;
            while(true)
            {
                var picker=new OpenFileDialog
                {
                    Title="Locate "+kind+" — "+expected.Name,
                    Filter=expected.Role==ProjectMediaRole.ReplacementWave?"PCM WAV (*.wav)|*.wav":"Matching recording (*"+Path.GetExtension(expected.Name)+")|*"+Path.GetExtension(expected.Name),
                    FileName=expected.Name,CheckFileExists=true,Multiselect=false
                };
                if(picker.ShowDialog(this)!=true)return null;
                try
                {
                    Mouse.OverrideCursor=Cursors.Wait;
                    var matched=await Task.Run(()=>ProjectWorkspace.Match(expected,picker.FileName));
                    return matched;
                }
                catch(Exception mismatch)
                {
                    Mouse.OverrideCursor=null;
                    if(MessageBox.Show(this,"The selected file could not be verified.\n\n"+mismatch.Message+"\n\nTry another file?",
                        "Locate missing media",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.Yes)!=MessageBoxResult.Yes)return null;
                }
                finally{Mouse.OverrideCursor=null;}
            }
        }
    }

    private bool BeginUntitledProject(Clip clip)
    {
        string? staged=CreateProjectFolder();
        try
        {
            ProjectWorkspace.StageLegacy(staged,clip,Path.Combine(App.Home,"Edits"),AppVersion.Text.TrimStart('v'));
            projectWorkingFolder=staged;staged=null;
            untitledProject=true;projectDirty=projectLinksDirty=false;
            projectChanges.Reset();
            UpdateProjectTitle();
            return true;
        }
        catch(Exception ex){Notify("Could not start the editing project. "+ex.Message);return false;}
        finally{RemoveProjectFolder(staged);}
    }

    private bool BeginUntitledSession(RecordingSession session)
    {
        string? staged=CreateProjectFolder();
        try
        {
            string temporaryPath=Path.Combine(staged,"Untitled"+ProjectFile.Extension);
            var model=ProjectImport.FromLegacy("Untitled project",session.Sources,Path.Combine(App.Home,"Edits"),
                temporaryPath,AppVersion.Text.TrimStart('v'));
            var matched=model.Recordings.Select((r,i)=>(r.MediaId,Clip:session.Sources[i])).ToDictionary(x=>x.MediaId,x=>x.Clip);
            ProjectWorkspace.StageAll(staged,model,matched);
            portableProject=model;projectWorkingFolder=staged;staged=null;
            recordingSession=session;activeSourceIndex=0;
            untitledProject=true;projectDirty=projectLinksDirty=false;
            projectChanges.Reset(AssemblyStamp());
            UpdateProjectTitle();
            return true;
        }
        catch(Exception ex){Notify("Could not start the multi-recording project. "+ex.Message);return false;}
        finally{RemoveProjectFolder(staged);}
    }

    private async Task InitializeUntitledControls()
    {
        if(movieClip is not Clip source || !untitledProject)return;
        projectLoading=true;EditorPanel.IsEnabled=EditButton.IsEnabled=false;
        try
        {
            LoadLevels();
            await InspectSound(source,false);
        }
        catch(Exception ex){Notify("Could not initialize project audio. "+ex.Message);}
        finally
        {
            projectLoading=false;EditorPanel.IsEnabled=EditButton.IsEnabled=true;
            AcceptProjectChanges();
            UpdateSessionSourceButton();
        }
    }

    private async Task RestoreProjectControls()
    {
        if(PortableRecording is not ProjectRecording record || movieClip is not Clip source || projectWorkingFolder==null)return;
        projectLoading=true;projectRestoreFailed=false;
        EditorPanel.IsEnabled=EditButton.IsEnabled=false;
        try
        {
            // Unvisited imported sources have no export recipe. Initialize
            // independently rather than inheriting the prior source controls.
            if(record.Output==null)
            {
                ExportFormat.SelectedIndex=0;SetFormat(true);PreferGpu.IsChecked=true;
                KeepOriginalSection.IsChecked=KeepOriginalWave.IsChecked=false;
            }
            var a=record.Audio;
            // Source inspection loads saved sections and establishes the default offset.
            LoadLevels();
            await InspectSound(source,false);
            if(sourceSound==null || sectionLocked)throw new IOException("Could not load the project recording audio or saved sections.");
            if(record.Output==null && a==new ProjectAudio())
                record=record with{Audio=a=a with{WaveOffsetMs=DefaultOffset}};
            if(a.ReplacementMediaId is Guid id)
            {
                var wave=ProjectWorkspace.Resolve(portableProject!.Media.Single(m=>m.Id==id),WorkingProjectPath);
                await InspectSound(wave,true);
                if(replacementSound==null)throw new IOException("Could not load the saved replacement WAV.");
            }
            ApplyProjectControls(record);
            EditStatus.Text=untitledProject && projectLinksDirty?"Recovered project · save to keep changes":
                projectLinksDirty?"Media located · save project to keep updated paths":
                portablePath==null?"Untitled project · applied edits remain isolated":"Project loaded · "+portablePath;
        }
        catch(Exception ex)
        {
            projectRestoreFailed=true;
            // Do not silently switch to the original track on failure.
            ApplyProjectControls(record);
            Notify("Project audio could not be restored. "+ex.Message+" Close without saving to retain the original project settings.");
        }
        finally
        {
            projectLoading=false;EditorPanel.IsEnabled=EditButton.IsEnabled=true;
            AcceptProjectChanges();
            UpdateSessionSourceButton();
            if(!projectRestoreFailed)RememberRecentProject();
        }
    }

    private void PopulateRecentProjects()
    {
        RecentProjectsItem.Items.Clear();
        var entries=RecentProjectHistory.Normalize(prefs.RecentProjects);
        for(int i=0;i<entries.Length;i++)
        {
            string path=entries[i].Path;
            var item=new MenuItem
            {
                Header=$"{i+1}. {path.Replace("_","__")}",ToolTip=path,IsEnabled=!ProjectBusy
            };
            item.Click+=(_,_)=>OpenProjectPath(path);
            RecentProjectsItem.Items.Add(item);
        }
        if(entries.Length==0)
            RecentProjectsItem.Items.Add(new MenuItem{Header="No recent projects",IsEnabled=false});
        else
        {
            RecentProjectsItem.Items.Add(new Separator());
            var clear=new MenuItem{Header="Clear recent projects"};
            clear.Click+=(_,_)=>{prefs.RecentProjects=[];Save();PopulateRecentProjects();};
            RecentProjectsItem.Items.Add(clear);
        }
    }

    private void RememberRecentProject(bool persist=true)
    {
        if(portableProject==null || portablePath==null)return;
        prefs.RecentProjects=RecentProjectHistory.Touch(prefs.RecentProjects,portablePath,portableProject.ProjectId,
            portableProject.Revision,RecordingViewState.Bookmark(position,length,atEnd,reversePlayback));
        if(persist)Save();
    }

    private void QueueProjectChangeCheck()
    {
        if(!ProjectActive || projectLoading || !movieReady || !projectChanges.Initialized(ProjectSourceIndex))return;
        projectChangeTimer.Stop();projectChangeTimer.Start();
    }

    private string ProjectStamp()
    {
        // No source/WAV filesystem checks here. Only small local applied
        // sidecars and the effective choices; Save revalidates actual media.
        var saved=Edits.Read(ProjectPath);
        var defaults=Restoration.Read(LookPath).GetValueOrDefault("Recording")??new();
        var plan=LegacyAudioPlan.Read(ProjectPath+".audio.json");
        var audio=new
        {
            Wave=waveFile?.FullPath,Bytes=waveFile?.Bytes,Modified=waveFile?.Modified,
            Offset=WaveOffset.Text,Scope=ReplaceScope.SelectedIndex,Mute=ReplaceRange && MuteOutside.IsChecked==true,
            Patch=ReplaceRange && waveFile!=null?new AudioPatch(pointIn,RangeEnd,MuteOutside.IsChecked==true):null,
            SectionBase=SectionBase.SelectedIndex,Primary=Mp4Primary.SelectedIndex,Original=KeepOriginalMp4.IsChecked==true
        };
        // Capture text rather than parsing it: an invalid value is still an
        // unsaved change and Save must report the validation failure.
        var options=new
        {
            Format=ExportFormat.SelectedIndex,
            Speed=CurrentKind==OutputKind.Working?-1:SpeedChoice.SelectedIndex,
            Rate=CurrentKind==OutputKind.Working?-1:RateChoice.SelectedIndex,
            Quality=CurrentKind!=OutputKind.Working && RateChoice.SelectedIndex==0?QualityValue.Text:null,
            VideoRate=CurrentKind!=OutputKind.Working && RateChoice.SelectedIndex==1?VideoRate.Text:null,
            AudioRate=CurrentKind==OutputKind.Working?null:AudioRate.Text,
            Scan=CurrentKind==OutputKind.Working?-1:ScanChoice.SelectedIndex,
            Nvdec=PreferGpu.IsChecked==true,Normalize=Normalize.IsChecked==true,Offset=AudioOffset.Text,
            Start=StartFade.IsChecked==true,End=EndFade.IsChecked==true,
            StartTime=StartFadeTime.SelectedIndex,EndTime=EndFadeTime.SelectedIndex,
            JoinStart=JoinStartFade.IsChecked==true,JoinEnd=JoinEndFade.IsChecked==true,
            JoinStartTime=JoinStartFadeTime.SelectedIndex,JoinEndTime=JoinEndFadeTime.SelectedIndex,
            Between=BetweenFade.IsChecked==true,BetweenTime=BetweenFade.IsChecked==true?BetweenFadeTime.SelectedIndex:-1,
            Cross=CrossFade.IsChecked==true,Join=JoinName.Text,
            SectionOriginal=KeepOriginalSection.IsChecked==true,WaveOriginal=KeepOriginalWave.IsChecked==true
        };
        return ProjectChangeTracking.Stamp(saved,defaults,plan,saved.Where(c=>excluded.Contains(c.Name)).Select(c=>c.Name),audio,options);
    }

    private void AcceptProjectChanges(bool saved=false)
    {
        projectChangeTimer.Stop();
        try
        {
            // Never replace another source's original baseline just because
            // it was reopened. Only a successful project save accepts edits.
            projectChanges.Initialize(ProjectSourceIndex,ProjectStamp());
            if(saved)projectChanges.Accept(AssemblyStamp());
            projectDirty=projectLinksDirty || projectChanges.Dirty(AssemblyStamp());
        }
        catch(Exception ex)
        {
            projectChanges.Observe(ProjectSourceIndex,null);projectDirty=true;
            App.Log("Cannot establish saved project state: "+ex.Message);
        }
        UpdateProjectTitle();
    }

    private bool RefreshProjectDirty()
    {
        if(!ProjectActive)return false;
        if(projectLoading)return projectDirty;
        if(movieReady && editing)
        {
            try{projectChanges.Observe(ProjectSourceIndex,ProjectStamp());}
            catch(Exception ex){projectChanges.Observe(ProjectSourceIndex,null);App.Log("Cannot compare project state: "+ex.Message);}
        }
        bool dirty=projectLinksDirty || projectChanges.Dirty(AssemblyStamp());
        if(dirty!=projectDirty){projectDirty=dirty;UpdateProjectTitle();}
        return dirty;
    }

    private void ApplyProjectControls(ProjectRecording record)
    {
        var a=record.Audio;
        ReplaceScope.SelectedIndex=a.Patch!=null || a.ReplaceCurrentRange?1:0;
        MuteOutside.IsChecked=a.Patch?.SilenceOutside??a.SilenceOutside;
        if(a.Patch is AudioPatch patch)
        {
            pointIn=patch.In;pointOut=patch.Out;defaultMarkOut=false;
            MuteOutside.IsChecked=patch.SilenceOutside;
            RenderRange();
        }
        WaveOffset.Text=a.WaveOffsetMs.ToString();
        SectionBase.SelectedIndex=a.UseWaveForSections?1:0;
        Mp4Primary.SelectedIndex=(int)a.Primary;
        KeepOriginalMp4.IsChecked=a.KeepOriginalMp4;
        if(record.Output is ProjectOutput o)RestoreProjectOutput(o);
        RefreshOutput();SoundState();
    }

    private void RestoreProjectOutput(ProjectOutput o)
    {
        var s=o.Settings;
        ExportFormat.SelectedIndex=o.Kind==OutputKind.Working?0:2*(int)s.Codec+(int)o.Kind;
        if(o.Kind!=OutputKind.Working)
        {
            SpeedChoice.SelectedIndex=s.Speed-1;
            RateChoice.SelectedIndex=s.TargetKbps==0?0:1;
            QualityValue.Text=s.Quality.ToString();VideoRate.Text=(s.TargetKbps==0?5000:s.TargetKbps).ToString();
            AudioRate.Text=s.AudioKbps.ToString();ScanChoice.SelectedIndex=(int)s.Scan;
        }
        PreferGpu.IsChecked=o.Nvdec;
        Normalize.IsChecked=o.Separate.Normalize;AudioOffset.Text=o.Separate.Offset.ToString();
        StartFade.IsChecked=o.Separate.FadeIn;EndFade.IsChecked=o.Separate.FadeOut;
        StartFadeTime.SelectedIndex=(int)o.Separate.InSeconds-1;EndFadeTime.SelectedIndex=(int)o.Separate.OutSeconds-1;
        JoinStartFade.IsChecked=o.Join.FadeIn;JoinEndFade.IsChecked=o.Join.FadeOut;
        JoinStartFadeTime.SelectedIndex=(int)o.Join.InSeconds-1;JoinEndFadeTime.SelectedIndex=(int)o.Join.OutSeconds-1;
        BetweenFade.IsChecked=o.Join.Between>0;BetweenFadeTime.SelectedIndex=Math.Max(0,(int)o.Join.Between-1);
        CrossFade.IsChecked=o.Join.Cross;DipBlack.IsChecked=!o.Join.Cross;
        JoinName.Text=o.JoinName;
        KeepOriginalSection.IsChecked=o.KeepOriginalSection;KeepOriginalWave.IsChecked=o.KeepOriginalWave;
        UpdateFadeSummary();
    }
}
