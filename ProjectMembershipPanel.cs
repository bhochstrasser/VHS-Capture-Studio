using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Studio;

public partial class MainWindow
{
    private sealed record RemovedSourceUndo(RemovedProjectSource Source,Clip Clip,EditorHistory Video,NamedHistory<AudioPlan> Audio);
    private readonly Stack<RemovedSourceUndo> removedProjectSources=new();
    private bool CanManageProjectSources=>CanSaveProject && !restoring && !projectRestoreFailed && !switchingSessionSource && !closing;

    private void RefreshSourceRestoreMenu()
    {
        if(RestoreSourceItem==null)return;
        RestoreSourceItem.Header=removedProjectSources.TryPeek(out var removed)?
            ("Restore removed source · "+removed.Clip.Name).Replace("_","__"):"Restore removed source";
        RestoreSourceItem.IsEnabled=CanManageProjectSources && removedProjectSources.Count>0;
    }

    private Dictionary<Guid,Clip> CurrentSourceClips(PortableProject model)
    {
        var clips=recordingSession?.Sources.ToArray()??[movieClip!];
        return model.Recordings.Select((r,i)=>(r.MediaId,Clip:clips[i])).ToDictionary(x=>x.MediaId,x=>x.Clip);
    }

    private static RecordingSession? MakeSession(PortableProject model,Dictionary<Guid,Clip> clips)
        =>model.Recordings.Length>1?ProjectWorkspace.RestoreSession(model,clips):null;

    private void SetMembership(PortableProject before,PortableProject after,RecordingSession? next,int index)
    {
        var indices=ProjectMembership.OldIndices(before,after);
        var oldHistories=sourceHistories.ToDictionary(x=>x.Key,x=>x.Value);
        sourceHistories.Clear();
        for(int i=0;i<indices.Length;i++)
            if(oldHistories.TryGetValue(indices[i],out var saved))sourceHistories[i]=saved;
        projectChanges.Remap(indices);
        portableProject=after;recordingSession=next;activeSourceIndex=next==null?-1:index;
        // Membership is a deliberate document change even if no sidecar changed.
        projectLinksDirty=projectDirty=true;
        UpdateProjectTitle();
    }

    private async void AddProjectSources(object sender,RoutedEventArgs e)
    {
        if(!CanManageProjectSources || movieClip==null || !RecordingSession.SupportedContainer(movieClip.FullPath))return;
        var picker=new OpenFileDialog{Title="Add recordings to project",Filter="Recordings (*.mkv;*.mp4;*.vob)|*.mkv;*.mp4;*.vob",
            Multiselect=true,CheckFileExists=true,InitialDirectory=Path.GetDirectoryName(movieClip.FullPath)};
        if(picker.ShowDialog(this)!=true)return;
        if(!CanManageProjectSources)return;
        var current=movieClip;
        projectResolving=true;EditorPanel.IsEnabled=false;ProjectMenu.IsEnabled=false;
        UpdateSessionSourceButton();EditStatus.Text="Checking selected recordings…";
        try
        {
            // Collect all choices before committing anything. Canceling any
            // prompt abandons the whole selection, including earlier choices.
            var additions=new List<(Clip Clip,RemovedSourceUndo? Previous,bool Restore)>();
            var paths=(recordingSession?.Sources??new[]{current}).Select(c=>c.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(string path in picker.FileNames)
            {
                var f=new FileInfo(path);
                if(!f.Exists || f.Length<=0 || !RecordingSession.SupportedContainer(f.FullName))
                    throw new IOException("Choose an available MKV, MP4 or standalone VOB recording.");
                if(!paths.Add(f.FullName))throw new IOException("Already in this project: "+f.Name);
                var previous=removedProjectSources.FirstOrDefault(r=>RangeExport.MatchesSource(r.Clip.FullPath,f.FullName));
                bool restore=false;
                if(previous!=null)
                {
                    var choice=MessageBox.Show(this,$"‘{f.Name}’ was previously removed from this project.\n\nRestore its previous edits and settings?\n\nYes · Restore previous edits\nNo · Add as a fresh source (no previous edits)\nCancel · Leave the project unchanged",
                        "Re-add removed source?",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
                    if(choice==MessageBoxResult.Cancel){EditStatus.Text="Add sources canceled. No changes made.";return;}
                    restore=choice==MessageBoxResult.Yes;
                }
                if(restore)
                {
                    var prior=previous??throw new InvalidOperationException("Removed source is no longer available.");
                    Edits.CheckSource(prior.Clip);
                    additions.Add((prior.Clip,prior,true));
                    continue;
                }
                var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
                var info=await PlaybackInfo.Read(new MediaTools(App.Log),prefs.ToolFolder,clip.FullPath,CancellationToken.None,inspectFields:false);
                if(info.Frame.Width<=0 || info.Frame.Height<=0 || info.Duration<=0)
                    throw new IOException("No usable video was found in "+clip.Name);
                clip.SetDuration(info.Duration);Edits.CheckSource(clip);additions.Add((clip,previous,false));
            }
            if(additions.Count==0)return;
            var before=CaptureWorkingProject();
            var after=before;
            var resolved=CurrentSourceClips(before);
            var staged=new List<(Clip Clip,ProjectRecording Record)>();
            var restored=new List<RemovedSourceUndo>();
            int skipped=0;
            // Restore newest removals first, as if using the Edit shortcut
            // repeatedly, so original source and assembly ordering is retained.
            foreach(var undo in removedProjectSources.Where(u=>additions.Any(a=>a.Restore && ReferenceEquals(a.Previous,u))))
            {
                after=ProjectMembership.Restore(after,RebindRemovedSource(undo),out int omitted);
                skipped+=omitted;
                resolved.Add(undo.Source.Recording.MediaId,undo.Clip);
                staged.Add((undo.Clip,undo.Source.Recording));
                restored.Add(undo);
            }
            foreach(var addition in additions.Where(a=>!a.Restore))
            {
                var imported=addition.Previous!=null
                    ?ProjectMembership.Fresh(addition.Clip,WorkingProjectPath,AppVersion.Text.TrimStart('v'))
                    :ProjectImport.FromLegacy("Added recordings",[addition.Clip],Path.Combine(App.Home,"Edits"),
                        WorkingProjectPath,AppVersion.Text.TrimStart('v'));
                after=ProjectMembership.Add(after,imported);
                var record=imported.Recordings[0];
                resolved.Add(record.MediaId,addition.Clip);
                staged.Add((addition.Clip,record));
            }
            int index=Array.FindIndex(after.Recordings,r=>r.MediaId==before.Recordings[ProjectSourceIndex].MediaId);
            var next=MakeSession(after,resolved);
            // Only new/re-added sources have their private sidecars staged.
            // No removed-source recovery record is consumed before commit.
            foreach(var entry in staged)ProjectWorkspace.Stage(projectWorkingFolder!,entry.Clip,entry.Record);
            SetMembership(before,after,next,index);
            foreach(var undo in restored)RestoreSourceHistory(after,undo);
            ForgetRemovedSources(additions.Select(a=>a.Previous).OfType<RemovedSourceUndo>());
            ShowSessionHeader();
            EditStatus.Text=$"Added {additions.Count} source(s) · {restored.Count} restored · save project to keep changes.";
            if(skipped>0)Notify($"{skipped} earlier Assembly entries were not restored because their source is absent or an entry already exists. Current Assembly entries were retained.");
        }
        catch(Exception ex){Notify("Could not add sources. "+ex.Message);}
        finally{projectResolving=false;EditorPanel.IsEnabled=true;ProjectMenu.IsEnabled=true;UpdateSessionSourceButton();}
    }

    private void RemoveProjectSource(object sender,RoutedEventArgs e)
    {
        if(!CanManageProjectSources || recordingSession is not RecordingSession session || movieClip is not Clip clip)return;
        int index=activeSourceIndex;
        try
        {
            int entries=session.Assembly.Rows().Count(r=>r.Entry.SourceIndex==index);
            string assemblyNote=session.Sources.Count==2 && session.Assembly.Count>0?
                $"\nThe project will return to one source; all {session.Assembly.Count} assembly entries will be removed.":
                entries>0?$"\n{entries} assembly entries for this source will be removed.":"";
            if(MessageBox.Show(this,$"Remove ‘{clip.Name}’ from this project?\n\nIts saved video ranges, audio sections, restoration and WAV link will be removed from the project.{assemblyNote}\n\nNo media or exported files will be deleted. Re-add the recording or use Edit > Restore removed source to restore its edits during this session.",
                "Remove source?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!CanLeaveSession())return;
            var before=CaptureWorkingProject();
            var (after,removed)=ProjectMembership.Remove(before,index);
            var resolved=CurrentSourceClips(before);resolved.Remove(removed.Recording.MediaId);
            int nextIndex=Array.FindIndex(after.Recordings,r=>r.MediaId==after.ActiveRecordingId);
            var nextClip=resolved[after.Recordings[nextIndex].MediaId];Edits.CheckSource(nextClip);
            var next=MakeSession(after,resolved);
            var undo=new RemovedSourceUndo(removed,clip,draftChanged?new EditorHistory():history,audioHistory);
            history=new();audioHistory=new();
            ClosePlayer(keepSession:true);
            SetMembership(before,after,next,nextIndex);
            removedProjectSources.Push(undo);
            if(sourceHistories.Remove(nextIndex,out var saved)){history=saved.Video;audioHistory=saved.Audio;}
            MarkTab(LibraryTab);StartPlayer(nextClip);
        }
        catch(Exception ex){Notify("Could not remove source. "+ex.Message);}
        finally{UpdateSessionSourceButton();}
    }

    private RemovedProjectSource RebindRemovedSource(RemovedSourceUndo undo)
    {
        Edits.CheckSource(undo.Clip);
        var rebound=undo.Source.Media.Select(m=>ProjectWorkspace.Rebind(m,
            m.Role==ProjectMediaRole.Recording?undo.Clip:ProjectWorkspace.Resolve(m,WorkingProjectPath),WorkingProjectPath)).ToArray();
        return undo.Source with{Media=rebound};
    }

    private void RestoreSourceHistory(PortableProject after,RemovedSourceUndo undo)
    {
        int index=Array.FindIndex(after.Recordings,r=>r.MediaId==undo.Source.Recording.MediaId);
        sourceHistories[index]=(undo.Video,undo.Audio);
    }

    private void ForgetRemovedSources(IEnumerable<RemovedSourceUndo> consumed)
    {
        var ids=consumed.Select(r=>r.Source.Recording.MediaId).ToHashSet();
        var retained=removedProjectSources.Where(r=>!ids.Contains(r.Source.Recording.MediaId)).Reverse().ToArray();
        removedProjectSources.Clear();
        foreach(var undo in retained)removedProjectSources.Push(undo);
    }

    private void RestoreRemovedProjectSource(object sender,RoutedEventArgs e)
    {
        if(!CanManageProjectSources || !removedProjectSources.TryPeek(out var undo))return;
        try
        {
            var restored=RebindRemovedSource(undo);
            var before=CaptureWorkingProject();
            var after=ProjectMembership.Restore(before,restored,out int skipped);
            var resolved=CurrentSourceClips(before);resolved.Add(undo.Source.Recording.MediaId,undo.Clip);
            int index=Array.FindIndex(after.Recordings,r=>r.MediaId==before.Recordings[ProjectSourceIndex].MediaId);
            var next=MakeSession(after,resolved);
            ProjectWorkspace.Stage(projectWorkingFolder!,undo.Clip,undo.Source.Recording);
            SetMembership(before,after,next,index);
            RestoreSourceHistory(after,undo);
            removedProjectSources.Pop();
            ShowSessionHeader();
            EditStatus.Text="Removed source restored · save project to keep changes.";
            if(skipped>0)Notify($"{skipped} earlier Assembly entries were not restored because their source is absent or an entry already exists. Current Assembly entries were retained.");
        }
        catch(Exception ex){Notify("Could not restore removed source. "+ex.Message);}
        finally{UpdateSessionSourceButton();}
    }
}
