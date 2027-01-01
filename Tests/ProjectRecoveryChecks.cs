using Studio;
using System.Text.Json;

internal static class ProjectRecoveryChecks
{
    internal static void Run(Action<bool,string> check,string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"Recovery tests")).FullName;
        string recoveryRoot=Path.Combine(folder,"Recovery");
        string source=Path.Combine(folder,"Tape.mkv"),path=Path.Combine(folder,"Family.vhs");
        File.WriteAllText(source,"original recording");
        var f=new FileInfo(source);
        var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
        clip.SetDuration(100);
        var first=ProjectImport.FromLegacy("Family",[clip],Path.Combine(folder,"Legacy"),path,"1.6.0-dev05");
        ProjectFile.SaveNew(path,first);
        var saved=ProjectFile.SaveChanges(path,first with{Title="Saved"});
        byte[] main=File.ReadAllBytes(path),backup=File.ReadAllBytes(path+".bak"),media=File.ReadAllBytes(source);
        var changed=saved with{Recordings=[saved.Recordings[0] with{
            Ranges=[new(Guid.NewGuid(),new Cut("Applied range",2,20))],View=new(10)}]};
        var snapshot=new ProjectRecoverySnapshot(1,DateTimeOffset.UtcNow,path,path,changed);
        string crashFolder;
        using(var active=ProjectRecovery.Create(recoveryRoot))
        {
            crashFolder=active.Folder;
            active.Write(snapshot);
            check(ProjectRecovery.Find(recoveryRoot).Length==0,"Live instance's recovery is not offered to another instance");
            try{using var blocked=ProjectRecovery.Open(crashFolder);check(false,"Exclusive recovery lease");}
            catch(IOException){check(true,"Exclusive recovery lease");}
            var newer=snapshot with{SavedUtc=snapshot.SavedUtc.AddSeconds(10),Project=changed with{Title="Latest"}};
            active.Write(newer);
            check(active.Read().Project.Title=="Latest" && active.Read().Project.Recordings[0].Ranges[0].Cut.Name=="Applied range",
                "Atomic checkpoint replaces prior recovery with latest applied ranges");
            try{active.Write(newer with{Project=changed with{Title=""}});check(false,"Invalid checkpoint rejected");}
            catch(InvalidDataException){check(true,"Invalid checkpoint rejected");}
            check(active.Read().Project.Title=="Latest","Failed checkpoint preserves last good recovery");
            check(!Directory.GetFiles(crashFolder,"*.tmp").Any(),"Successful checkpoint leaves no temporary files");
            File.WriteAllText(Path.Combine(crashFolder,"snapshot.json.interrupted.tmp"),"{partial");
            check(File.ReadAllBytes(path).SequenceEqual(main) && File.ReadAllBytes(path+".bak").SequenceEqual(backup) &&
                File.ReadAllBytes(source).SequenceEqual(media),"Checkpoints never modify main project, backup or source");
        }
        var offered=ProjectRecovery.Find(recoveryRoot);
        check(offered.Length==1 && offered[0].Folder==crashFolder && offered[0].Snapshot.Project.Title=="Latest",
            "Released lease makes interrupted project available, ignoring partial temp file");
        check(offered[0].Snapshot.OriginalPath==path && offered[0].Snapshot.Project.Revision==saved.Revision,
            "Recovery carries original path and base revision");
        using(var opened=ProjectRecovery.Open(crashFolder))
        {
            var recovered=opened.Read();
            check(ProjectWorkspace.Resolve(recovered.Project.Media[0],recovered.ResolutionPath).FullPath==source,
                "Recovered relative reference resolves against original project folder");
            check(recovered.Project.Recordings[0].View?.Position==10,"Recovery preserves saved playhead");
            // Canceling media resolution/open only releases the lease.
        }
        check(ProjectRecovery.Find(recoveryRoot).Length==1,"Canceled recovery remains available");
        using(var opened=ProjectRecovery.Open(crashFolder))
        {
            var recovered=opened.Read();
            var now=DateTimeOffset.UtcNow;
            string copy=Path.Combine(folder,"Recovered.vhs");
            var model=ProjectWorkspace.Rebase(recovered.Project with{ProjectId=Guid.NewGuid(),Revision=0,
                CreatedUtc=now,ModifiedUtc=now,Title="Recovered copy"},copy);
            ProjectFile.SaveNew(copy,model);
            opened.Discard();
            check(ProjectFile.Read(copy).Recordings[0].Ranges[0].Cut.Name=="Applied range" &&
                ProjectFile.Read(copy).ProjectId!=saved.ProjectId,"Recovered copy saves independently");
        }
        check(ProjectRecovery.Find(recoveryRoot).Length==0 && File.ReadAllBytes(path).SequenceEqual(main) &&
            File.ReadAllBytes(path+".bak").SequenceEqual(backup),"Explicit save/discard removes recovery without touching original");
        using(var untitled=ProjectRecovery.Create(recoveryRoot))
        {
            untitled.Write(snapshot with{OriginalPath=null});
            check(untitled.Read().OriginalPath==null,"Untitled recovery requires no existing project file");
            untitled.Discard();
        }
        check(ProjectRecovery.Find(recoveryRoot).Length==0,"Normal discard removes unsaved untitled recovery");
        string otherPath=Path.Combine(folder,"Second.mp4"),wavPath=Path.Combine(folder,"Restored.wav");
        File.WriteAllText(otherPath,"second recording");File.WriteAllText(wavPath,"cleaned audio");
        Clip MakeClip(string p,double duration)
        {
            var info=new FileInfo(p);
            var result=new Clip(info.Name,info.FullName,info.Length,info.LastWriteTime);
            result.SetDuration(duration);
            return result;
        }
        var second=MakeClip(otherPath,80);
        var wav=ProjectMedia.FromClip(MakeClip(wavPath,100),ProjectMediaRole.ReplacementWave,path);
        var multi=ProjectImport.FromLegacy("Multi-source recovery",[clip,second],Path.Combine(folder,"Legacy"),path,"1.6.0-dev05");
        var cut=new Cut("First source",1,10);
        multi=multi with{Media=[..multi.Media,wav],Recordings=[
            multi.Recordings[0] with{Ranges=[new(Guid.NewGuid(),cut)],Audio=new(wav.Id,97,true,ProjectAudioPrimary.ReplacementWave)},
            multi.Recordings[1] with{View=new(15),Ranges=[new(Guid.NewGuid(),new Cut("Second source",3,20))]}],
            ActiveRecordingId=multi.Recordings[1].MediaId,
            Assembly=[new(multi.Recordings[0].MediaId,cut,new())]};
        using(var multiRecovery=ProjectRecovery.Create(recoveryRoot))
        {
            multiRecovery.Write(snapshot with{Project=multi,OriginalPath=null});
            var model=multiRecovery.Read().Project;
            var resolved=model.Media.ToDictionary(m=>m.Id,m=>ProjectWorkspace.Resolve(m,path));
            var session=ProjectWorkspace.RestoreSession(model,resolved);
            check(model.ActiveRecordingId==multi.ActiveRecordingId && model.Recordings[0].Audio.WaveOffsetMs==97 &&
                model.Recordings[0].Audio.ReplacementMediaId==wav.Id && model.Recordings[1].View?.Position==15 &&
                session.Assembly.Rows().Count()==1,"Multi-source recovery preserves inactive WAV, active source, views and assembly");
            multiRecovery.Discard();
        }
        string corrupt;
        using(var bad=ProjectRecovery.Create(recoveryRoot)){corrupt=bad.Folder;bad.Write(snapshot);}
        File.WriteAllText(Path.Combine(corrupt,"snapshot.json"),"{invalid");
        var errors=new List<string>();
        check(ProjectRecovery.Find(recoveryRoot,errors.Add).Length==0 && errors.Count==1 &&
            File.Exists(Path.Combine(corrupt,"snapshot.json")),"Malformed recovery is logged and retained, not offered or deleted");
        using(var empty=ProjectRecovery.Create(recoveryRoot)){}
        check(ProjectRecovery.Find(recoveryRoot).Length==0,"Unfinished first checkpoint is ignored");
    }
}
