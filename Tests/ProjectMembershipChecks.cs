using Studio;

internal static class ProjectMembershipChecks
{
    internal static void Run(Action<bool,string> check,string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"Membership")).FullName;
        string path=Path.Combine(folder,"Original.vhs");
        Clip Media(string name,double duration)
        {
            string p=Path.Combine(folder,name);File.WriteAllText(p,"test "+name);
            var f=new FileInfo(p);var c=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);c.SetDuration(duration);return c;
        }
        void Reject(Action a,string label)
        {
            try{a();}
            catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException){check(true,label);return;}
            check(false,label);
        }
        var a=Media("First.mkv",100);var b=Media("Second.mp4",80);var c=Media("Third.vob",50);
        var wav=ProjectMedia.FromClip(Media("Cleaned.wav",100),ProjectMediaRole.ReplacementWave,path);
        string legacy=Path.Combine(folder,"Legacy");
        PortableProject Import(params Clip[] clips)=>ProjectImport.FromLegacy("Test",clips,legacy,path,"1.6.0-dev05a");
        var first=Import(a);
        var cut=new Cut("Retained",1,10);
        var original=first with{Media=[..first.Media,wav],Recordings=[first.Recordings[0] with{
            Ranges=[new(Guid.NewGuid(),cut)],Defaults=new(Gain:-3),Audio=new(wav.Id,97),
            View=new(9,"Retained"),Sections=[new("Quiet",2,3,"mute",true,new())]}]};
        ProjectFile.SaveNew(path,original);
        byte[] bytes=File.ReadAllBytes(path);
        var add=ProjectMembership.Add(original,Import(b,c));
        check(add.ProjectId==original.ProjectId && add.Revision==original.Revision && add.Recordings.Length==3 &&
            ReferenceEquals(add.Recordings[0],original.Recordings[0]) && add.ActiveRecordingId==original.Recordings[0].MediaId,
            "Add sources retains project identity, active range/recipe/WAV and old recording IDs");
        check(File.ReadAllBytes(path).SequenceEqual(bytes),"Membership changes need an explicit save");
        Reject(()=>ProjectMembership.Add(original,Import(a)),"Duplicate source add rejected");
        Reject(()=>ProjectMembership.Remove(original,0),"Cannot remove final source");
        var unsupported=Media("Other.avi",40);
        Reject(()=>ProjectMembership.Add(original,Import(unsupported)),"Unsupported multi-source container rejected");
        var ids=add.Recordings.Select(r=>r.MediaId).ToArray();
        add=add with{Recordings=[add.Recordings[0],add.Recordings[1] with{Audio=new(wav.Id,0),View=new(13)},add.Recordings[2]],
            ActiveRecordingId=ids[1],Assembly=[new(ids[0],cut,new()),new(ids[1],new("B",2,12),new()),new(ids[2],new("C",4,20),new())]};
        var (after,tomb)=ProjectMembership.Remove(add,1);
        check(after.Recordings.Select(r=>r.MediaId).SequenceEqual(new[]{ids[0],ids[2]}) &&
            after.ActiveRecordingId==ids[2] && after.Assembly!.Select(x=>x.MediaId).SequenceEqual(new[]{ids[0],ids[2]}) &&
            after.Media.Any(m=>m.Id==wav.Id),"Removal remaps active source and assembly, preserves shared WAV");
        check(ProjectMembership.OldIndices(add,after).SequenceEqual(new[]{0,2}),"Removal remap retains per-source state indices");
        var edited=after with{Recordings=[after.Recordings[0] with{Defaults=new(Gain:-6)},after.Recordings[1]]};
        var restored=ProjectMembership.Restore(edited,tomb);
        check(restored.Recordings.Select(r=>r.MediaId).SequenceEqual(ids) &&
            restored.Recordings[0].Defaults.Gain==-6 && restored.Recordings[1].View?.Position==13 &&
            restored.Recordings[1].Audio.ReplacementMediaId==wav.Id && restored.ActiveRecordingId==ids[2] &&
            restored.Assembly!.Select(x=>x.MediaId).SequenceEqual(ids),"Restore removed source preserves later edits and original assembly order");
        check(ProjectMembership.OldIndices(edited,restored).SequenceEqual(new[]{0,-1,1}),"Restore remap leaves new source baseline separate");
        var (single,last)=ProjectMembership.Remove(after,0);
        check(single.Recordings.Length==1 && single.Assembly!.Length==0 && single.Media.All(m=>m.Id!=wav.Id) &&
            last.Assembly.Length==2,"Conversion to single source clears assembly with recoverable entries and drops unused WAV reference");
        var two=ProjectMembership.Restore(single,last);
        check(two.Recordings.Length==2 && two.Assembly!.Length==2 && two.Media.Any(m=>m.Id==wav.Id),
            "Restore into single source reconstructs multi-source assembly and WAV");
        var freshSource=ProjectMembership.Fresh(b,path,"1.6.0-dev05b");
        var clean=ProjectMembership.Add(edited,freshSource);
        var cleanRecord=clean.Recordings[^1];
        check(cleanRecord.MediaId!=tomb.Recording.MediaId && cleanRecord.Ranges.Length==0 &&
            cleanRecord.Sections.Length==0 && cleanRecord.Global==null && cleanRecord.Audio.ReplacementMediaId==null &&
            cleanRecord.Defaults==new Restoration() && clean.Assembly!.All(e=>e.MediaId!=cleanRecord.MediaId),
            "Fresh re-add creates a new identity with clean settings and no old assembly entries");
        check(clean.Recordings[0].Defaults.Gain==-6 && clean.ActiveRecordingId==ids[2],
            "Fresh re-add preserves other source edits and active recording");
        var multiple=ProjectMembership.Restore(two,tomb,out int skipped);
        check(skipped==0 && multiple.Recordings.Select(r=>r.MediaId).SequenceEqual(ids) &&
            multiple.Assembly!.Select(e=>e.MediaId).SequenceEqual(ids),"Multiple restores in reverse removal order reconstruct sources and assembly");
        var extra=Media("Fourth.mkv",50);
        var onlyExtra=ProjectMembership.Remove(ProjectMembership.Add(single,Import(extra)),0).Project;
        var partial=ProjectMembership.Restore(onlyExtra,last,out skipped);
        check(skipped==1 && partial.Recordings.Any(r=>r.MediaId==ids[0]) &&
            partial.Assembly!.Length==1 && partial.Assembly[0].MediaId==ids[0],
            "Non-LIFO restore omits assembly entries for absent sources");
        var existing=ProjectMembership.Add(single,Import(extra));
        var newerEntry=new ProjectAssemblyEntry(ids[2],new("C",5,21),new());
        existing=existing with{Assembly=[newerEntry]};
        var retained=ProjectMembership.Restore(existing,last,out skipped);
        check(skipped==1 && retained.Assembly!.Contains(newerEntry) && retained.Assembly.Length==2,
            "Restore never overwrites a newly added assembly entry");
        Reject(()=>ProjectMembership.Restore(restored,tomb),"Cannot restore an already present source");
        var changes=new ProjectSessionChanges();changes.Initialize(0,"A");changes.Initialize(1,"B");changes.Initialize(2,"C");
        changes.Observe(2,"C changed");changes.Remap([0,2]);
        check(changes.Initialized(1) && !changes.Initialized(2) && changes.Dirty(""),"Dirty remaining source remaps with removal");
        changes.Initialize(1,"C changed");changes.Observe(1,"C");
        check(!changes.Dirty(""),"Remap preserved remaining baseline");
        changes.Remap([0,-1,1]);
        check(!changes.Initialized(1) && changes.Initialized(2) && !changes.Dirty(""),"Restored source initializes independently");
        var chosen=ProjectWorkspace.Rebase(restored,path);
        var revision=ProjectFile.SaveChanges(path,chosen);
        check(revision.Revision==1 && ProjectFile.Read(path).Recordings.Length==3 && ProjectFile.ReadBackup(path).Recordings.Length==1,
            "Membership saved in existing project with previous revision backup");
        var recovered=revision with{Title="Recovered",Recordings=[revision.Recordings[0] with{Defaults=new(Gain:-8)},..revision.Recordings.Skip(1)]};
        var consent=ProjectFile.PrepareRecoveryReplacement(path,recovered);
        var fresh=recovered with{ProjectId=Guid.NewGuid(),Revision=0};
        byte[] prior=File.ReadAllBytes(path);
        var updated=ProjectFile.ReplaceConfirmed(path,fresh,consent);
        check(updated.ProjectId==revision.ProjectId && updated.Revision==2 && updated.Recordings[0].Defaults.Gain==-8 &&
            File.ReadAllBytes(path+".bak").SequenceEqual(prior),"Recovered overwrite retains identity and exact previous revision backup");
        Reject(()=>ProjectFile.PrepareRecoveryReplacement(path,recovered),"Newer revision blocks stale recovered overwrite");
        Reject(()=>ProjectFile.PrepareRecoveryReplacement(path,updated with{ProjectId=Guid.NewGuid()}),"Different project identity blocks recovered overwrite");
        Reject(()=>ProjectFile.PrepareRecoveryReplacement(path,updated with{ModifiedUtc=updated.ModifiedUtc.AddTicks(-1)}),"Changed saved timestamp blocks recovered overwrite");
        var stale=ProjectFile.PrepareRecoveryReplacement(path,updated);
        var latest=ProjectFile.SaveChanges(path,updated with{Title="Changed again"});
        Reject(()=>ProjectFile.ReplaceConfirmed(path,fresh,stale),"Change after recovery confirmation blocks overwrite under lock");
        check(ProjectFile.Read(path).Revision==latest.Revision && File.Exists(a.FullPath) && File.Exists(b.FullPath) &&
            File.Exists(c.FullPath) && File.Exists(wav.LastKnownPath!),"Source removal/recovery never deletes video or WAV");
    }
}
