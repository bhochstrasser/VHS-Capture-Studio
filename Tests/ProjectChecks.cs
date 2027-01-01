using Studio;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class ProjectChecks
{
    internal static void Run(Action<bool,string> check,string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(root,"Portable projects")).FullName;
        string legacy=Directory.CreateDirectory(Path.Combine(folder,"Edits")).FullName;
        string projectPath=Path.Combine(folder,"Family.vhs");
        Clip Source(string name,double duration)
        {
            string path=Path.Combine(folder,name);
            File.WriteAllText(path,"Test media "+name);
            var f=new FileInfo(path);
            var clip=new Clip(f.Name,f.FullName,f.Length,f.LastWriteTime);
            clip.SetDuration(duration);
            return clip;
        }
        void Reject(Action work,string name)
        {
            try {work();}
            catch(Exception ex) when(ex is IOException or InvalidDataException or JsonException or ArgumentException)
            {check(true,name);return;}
            check(false,name);
        }
        check(ProjectFile.StartupPath([])==null,"No startup argument keeps ordinary workspace launch");
        check(ProjectFile.StartupPath([projectPath])==Path.GetFullPath(projectPath),"Explorer passes a project path containing spaces");
        check(ProjectFile.StartupPath([Path.Combine(folder,"Mixed Case.VHS")])!.EndsWith("Mixed Case.VHS"),"Startup project extension is case-insensitive");
        check(ProjectFile.StartupPath(["Relative project.vhs"])==Path.GetFullPath("Relative project.vhs"),"Relative startup path is normalized");
        check(ProjectFile.StartupPath([Path.Combine(folder,"Legacy.VCS")])!.EndsWith("Legacy.VCS"),"Legacy .vcs startup is still supported");
        check(ProjectFile.NewPath(projectPath)==Path.GetFullPath(projectPath) &&
            ProjectFile.NewPath(Path.Combine(folder,"Upper.VHS")).EndsWith("Upper.VHS"),"New projects accept .vhs case-insensitively");
        Reject(()=>ProjectFile.NewPath(Path.Combine(folder,"Legacy.vcs")),"New projects require .vhs");
        Reject(()=>ProjectFile.StartupPath([Path.Combine(folder,"Tape.mkv")]),"Startup rejects non-project extensions");
        Reject(()=>ProjectFile.StartupPath([projectPath,projectPath]),"Startup rejects ambiguous multiple projects");
        Reject(()=>ProjectFile.StartupPath([" "]),"Startup rejects an empty project argument");
        var first=Source("Tape 1.mkv",100);
        var second=Source("Tape 2.vob",80);
        var wave=Source("Cleaned.wav",100);
        var original=File.ReadAllBytes(first.FullPath);
        string edit=Path.Combine(legacy,Edits.Key(first)+".json");
        string look=Path.ChangeExtension(edit,"restore.json");
        string audio=edit+".audio.json";
        var custom=new Restoration(Gain:-3,Mapping:AudioMapping.Right,Eq:EqProfile.Flat with{B1=new(true,100,-6,2)});
        var defaults=new Restoration(Brightness:7,Cleanup:new AudioCleanup(High:100,Projector:true));
        var sections=new[]{new SoundSection("Projector",10,90,"ffmpeg",true,new(High:100,Projector:true)) {Policy="Stack",Extra=["gentle"]}};
        var global=new SoundSection("Global",0,100,"balanced",true,new());
        Edits.Save(edit,[new("Beginning",0,10),new("Family",10,90){Custom=custom,Bypass=false}]);
        Restoration.Save(look,new(){{"Recording",defaults}});
        File.WriteAllText(audio,JsonSerializer.Serialize(new LegacyAudioPlan(sections,global)));
        string edit2=Path.Combine(legacy,Edits.Key(second)+".json");
        Edits.Save(edit2,[new("Second",2,78){Bypass=true}]);
        File.WriteAllText(edit2+".audio.json",JsonSerializer.Serialize(new[]{new SoundSection("Quiet",1,2,"quiet20",true,new())}));
        var snapshots=Directory.GetFiles(legacy).ToDictionary(p=>p,File.ReadAllBytes);
        var one=ProjectImport.FromLegacy("One tape",[first],legacy,projectPath,"1.6.0-dev01");
        check(one.Recordings.Length==1 && one.Media.Length==1,"Single recording project supported");
        var two=ProjectImport.FromLegacy("Family",[first,second],legacy,projectPath,"1.6.0-dev01");
        check(two.Recordings.Select(r=>r.MediaId).SequenceEqual(two.Media.Select(m=>m.Id)) &&
            two.Recordings[0].Ranges[1].Cut.Custom==custom && two.Recordings[0].Defaults==defaults &&
            two.Recordings[1].Ranges[0].Cut.Bypass,"Multi-source ordered legacy import retains range overrides");
        check(JsonSerializer.Serialize(two.Recordings[0].Global)==JsonSerializer.Serialize(global) && two.Recordings[0].Sections[0].Extra.SequenceEqual(sections[0].Extra) &&
            two.Recordings[0].Sections[0].Filter==sections[0].Filter && two.Recordings[1].Sections.Length==1,
            "Both legacy audio formats and saved global/section values imported");
        check(snapshots.All(kv=>kv.Value.SequenceEqual(File.ReadAllBytes(kv.Key))) &&
            original.SequenceEqual(File.ReadAllBytes(first.FullPath)),"Legacy import leaves originals and sidecars byte-identical");
        var wav=ProjectMedia.FromClip(wave,ProjectMediaRole.ReplacementWave,projectPath);
        var full=two with{Media=[..two.Media,wav],Recordings=[two.Recordings[0] with{
            Audio=new(wav.Id,50,true,ProjectAudioPrimary.SavedRestoration,true)},two.Recordings[1]]};
        ProjectFile.SaveNew(projectPath,full);
        var read=ProjectFile.Read(projectPath);
        string legacyProject=Path.Combine(folder,"Legacy.vcs");
        File.Copy(projectPath,legacyProject);
        check(ProjectFile.Read(legacyProject).ProjectId==read.ProjectId &&
            File.ReadAllBytes(projectPath).SequenceEqual(File.ReadAllBytes(legacyProject)),
            "Identical project schema reads using either extension");
        var legacySaved=ProjectFile.SaveChanges(legacyProject,read with{Title="Legacy saved"});
        check(legacySaved.Revision==1 && ProjectFile.ReadBackup(legacyProject).Revision==0 &&
            ProjectFile.Read(projectPath).Revision==0,"Legacy project updates and backups remain supported");
        byte[] originalLegacy=File.ReadAllBytes(legacyProject);
        string convertedPath=Path.Combine(folder,"Converted.vhs");
        var legacyCopy=legacySaved with{ProjectId=Guid.NewGuid(),Revision=0,Title="Converted"};
        ProjectFile.SaveNew(convertedPath,legacyCopy);
        check(File.ReadAllBytes(legacyProject).SequenceEqual(originalLegacy) &&
            ProjectFile.Read(convertedPath).Recordings[0].Ranges.Select(r=>r.Id).SequenceEqual(legacySaved.Recordings[0].Ranges.Select(r=>r.Id)) &&
            ProjectFile.Read(convertedPath).Recordings[0].Audio==legacySaved.Recordings[0].Audio,
            "Save As .vhs copy preserves applied recipe and legacy bytes");
        Reject(()=>ProjectFile.SaveNew(Path.Combine(folder,"NewLegacy.vcs"),full),"SaveNew cannot create a new .vcs project");
        var mixedRecents=RecentProjectHistory.Touch([new(legacyProject,legacySaved.ProjectId,legacySaved.Revision,12.5)],convertedPath,legacyCopy.ProjectId,0,4);
        check(mixedRecents.Length==2 && RecentProjectHistory.Bookmark(mixedRecents,legacyProject,legacySaved.ProjectId,legacySaved.Revision)==12.5 &&
            RecentProjectHistory.Bookmark(mixedRecents,convertedPath,legacyCopy.ProjectId,0)==4,"Both extensions retain recent history and independent bookmarks");
        check(read.ProjectId==full.ProjectId && read.Recordings[0].Ranges.Select(r=>r.Id).SequenceEqual(full.Recordings[0].Ranges.Select(r=>r.Id)) &&
            read.Recordings[0].Audio==full.Recordings[0].Audio && read.Media[2]==wav &&
            read.Recordings[0].Ranges[1].Cut.Custom==custom && read.Recordings[0].Defaults==defaults &&
            read.Recordings[0].Sections[0].Extra.SequenceEqual(sections[0].Extra),
            "Project round trip preserves IDs, ranges, restoration and WAV settings");
        check(read.Media.All(m=>m.RelativePath!=null && !Path.IsPathRooted(m.RelativePath)) &&
            read.Media.All(m=>m.Sha256==null),"Portable path hints and unknown content hashes");
        var settings=new ProjectOutput(OutputKind.Nvidia,new OutputSettings(VideoCodec.H264,7,24,0,192,ScanMode.Auto),true,
            new Finishing(Offset:15),new Finishing(FadeIn:true,FadeOut:true,Between:2,Cross:true),"Family joined",true,true);
        var view=new ProjectView(12.5,read.Recordings[0].Ranges[0].Cut.Name,[read.Recordings[0].Ranges[1].Cut.Name]);
        var recipe=read.Recordings[0] with{Output=settings,View=view};
        string recipePath=Path.Combine(folder,"Recipe.vhs");
        ProjectFile.SaveNew(recipePath,read with{Recordings=[recipe,read.Recordings[1]]});
        var reopened=ProjectFile.Read(recipePath).Recordings[0];
        check(reopened.Output==settings && reopened.View!.Position==12.5 &&
            reopened.View.SelectedName==view.SelectedName && reopened.View.ExcludedNames!.SequenceEqual(view.ExcludedNames!),
            "Export recipe, finishing, playhead and unchecked ranges round trip");
        // Multi-recording working project and assembly snapshots: test both
        // inactive records and independently selected replacement WAVs.
        var secondWave=Source("Second cleaned.wav",80);
        var secondWav=ProjectMedia.FromClip(secondWave,ProjectMediaRole.ReplacementWave,projectPath);
        var other=read.Recordings[1] with{
            Audio=new(secondWav.Id,-20,true,ProjectAudioPrimary.ReplacementWave,true),
            View=new ProjectView(22,read.Recordings[1].Ranges[0].Cut.Name,[]),
            Output=settings with{JoinName="Second output",Separate=new Finishing(Offset:-40)}};
        var multi=read with{ProjectId=Guid.NewGuid(),Title="Multiple recordings",
            Media=[..read.Media,secondWav],Recordings=[recipe,other],ActiveRecordingId=other.MediaId};
        var inMemory=new RecordingSession([first,second]);
        inMemory.Assembly.Add(0,[recipe.Ranges[0].Cut],recipe.Defaults,100);
        inMemory.Assembly.Add(1,[other.Ranges[0].Cut],other.Defaults,80);
        inMemory.Assembly.Move(1,0);
        multi=multi with{Assembly=ProjectWorkspace.CaptureAssembly(multi,inMemory.Assembly)};
        string multiPath=Path.Combine(folder,"Multi.vhs");
        ProjectFile.SaveNew(multiPath,multi);
        var multiRead=ProjectFile.Read(multiPath);
        var resolvedMedia=multiRead.Media.ToDictionary(m=>m.Id,m=>ProjectWorkspace.Resolve(m,multiPath));
        var restoredSession=ProjectWorkspace.RestoreSession(multiRead,resolvedMedia);
        check(multiRead.ActiveRecordingId==other.MediaId && restoredSession.Sources.Select(c=>c.Name).SequenceEqual(new[]{first.Name,second.Name}) &&
            restoredSession.View(0).Position==view.Position && restoredSession.View(1).Position==22 &&
            restoredSession.View(0).ExcludedIn(recipe.Ranges.Select(r=>r.Cut)).Single()==view.ExcludedNames![0],
            "Multi-source round trip retains source order, active recording, positions and checked ranges");
        check(multiRead.Recordings[0].Audio==recipe.Audio && multiRead.Recordings[1].Audio==other.Audio &&
            multiRead.Recordings[0].Output==settings && multiRead.Recordings[1].Output==other.Output,
            "Independent WAV references, offsets and output recipes round trip");
        check(restoredSession.Assembly.Rows().Select(r=>r.Entry.SourceIndex).SequenceEqual(new[]{1,0}) &&
            restoredSession.Assembly.Rows().Select(r=>r.Entry.Range).SequenceEqual(inMemory.Assembly.Rows().Select(r=>r.Entry.Range)) &&
            restoredSession.Assembly.Total==inMemory.Assembly.Total,
            "Assembly round trip preserves order and immutable range snapshots");
        string multiWork=Path.Combine(folder,"MultiWork");
        ProjectWorkspace.StageAll(multiWork,multiRead,resolvedMedia);
        var entries=restoredSession.Assembly.Rows().Select(r=>r.Entry).ToArray();
        AssemblyExportPlan.CheckSaved(entries,multiWork);
        check(Edits.Read(ProjectWorkspace.EditPath(multiWork,restoredSession.Sources[0])).Count==2 &&
            Edits.Read(ProjectWorkspace.EditPath(multiWork,restoredSession.Sources[1])).Count==1,
            "Assembly export reads isolated per-source working edits");
        string firstWork=ProjectWorkspace.EditPath(multiWork,restoredSession.Sources[0]);
        Edits.Save(firstWork,[]);
        Reject(()=>AssemblyExportPlan.CheckSaved(entries,multiWork),"Assembly remains stale if a staged source range disappears");
        check(snapshots.All(kv=>kv.Value.SequenceEqual(File.ReadAllBytes(kv.Key))),"Multi-source edits leave legacy sidecars untouched");
        var altered=ProjectWorkspace.UpdateRecording(multiRead,0,recipe with{Ranges=[],Audio=new ProjectAudio()},
            [multiRead.Media.Single(m=>m.Id==recipe.MediaId)]);
        check(altered.Recordings[1]==multiRead.Recordings[1] &&
            altered.Media.Any(m=>m.Id==secondWav.Id) && !altered.Media.Any(m=>m.Id==wav.Id),
            "Replacing one recording state preserves the inactive recipe and removes only unused WAV references");
        var staleSession=ProjectWorkspace.RestoreSession(altered,resolvedMedia);
        check(staleSession.Assembly.Rows()[1].Entry.StaleReason([],altered.Recordings[0].Defaults)!="",
            "Reopened stale assembly snapshot remains stale instead of silently updating");
        var shared=multiRead with{Recordings=[recipe,other with{Audio=other.Audio with{ReplacementMediaId=wav.Id}}]};
        var sharedUpdate=ProjectWorkspace.UpdateRecording(shared,0,recipe with{Audio=new ProjectAudio()},
            [shared.Media.Single(m=>m.Id==recipe.MediaId)]);
        check(sharedUpdate.Media.Any(m=>m.Id==wav.Id),"Shared replacement WAV remains referenced by inactive source");
        string movedMedia=Directory.CreateDirectory(Path.Combine(folder,"Relocated second")).FullName;
        string secondMoved=Path.Combine(movedMedia,"Second renamed.vob"),secondWaveMoved=Path.Combine(movedMedia,"Second cleaned renamed.wav");
        File.Copy(second.FullPath,secondMoved);File.SetLastWriteTimeUtc(secondMoved,second.Modified.ToUniversalTime());
        File.Copy(secondWave.FullPath,secondWaveMoved);File.SetLastWriteTimeUtc(secondWaveMoved,secondWave.Modified.ToUniversalTime());
        var relocatedSource=ProjectWorkspace.Match(multiRead.Media.Single(m=>m.Id==other.MediaId),secondMoved);
        var relocatedWav=ProjectWorkspace.Match(multiRead.Media.Single(m=>m.Id==secondWav.Id),secondWaveMoved);
        var relocated=multiRead with{Media=multiRead.Media.Select(m=>m.Id==other.MediaId?ProjectWorkspace.Rebind(m,relocatedSource,multiPath):
            m.Id==secondWav.Id?ProjectWorkspace.Rebind(m,relocatedWav,multiPath):m).ToArray()};
        var mediaAfter=relocated.Media.ToDictionary(m=>m.Id,m=>ProjectWorkspace.Resolve(m,multiPath));
        var relocatedSession=ProjectWorkspace.RestoreSession(relocated,mediaAfter);
        check(relocatedSession.Assembly.Rows()[0].Entry.Source.FullPath==secondMoved &&
            relocated.Recordings[1].Audio.ReplacementMediaId==secondWav.Id &&
            mediaAfter[secondWav.Id].FullPath==secondWaveMoved &&
            ProjectFile.Read(multiPath).Media.Single(m=>m.Id==other.MediaId).LastKnownPath==second.FullPath,
            "Relink per-source recording and WAV retains assembly identity without writing original project");
        string saveAsFolder=Directory.CreateDirectory(Path.Combine(folder,"Copies")).FullName;
        string multiCopy=Path.Combine(saveAsFolder,"Multi copy.vhs");
        var rebased=ProjectWorkspace.Rebase(relocated with{ProjectId=Guid.NewGuid(),Title="Multi copy"},multiCopy);
        ProjectFile.SaveNew(multiCopy,rebased);
        check(ProjectFile.Read(multiCopy).Media.All(m=>ProjectWorkspace.Resolve(m,multiCopy).FullPath==m.LastKnownPath),
            "Save As rebases relative references for every active and inactive project source");
        var duplicateMedia=new Dictionary<Guid,Clip>(resolvedMedia){[other.MediaId]=resolvedMedia[recipe.MediaId]};
        Reject(()=>ProjectWorkspace.RestoreSession(multiRead,duplicateMedia),"Duplicate relinked recording paths are rejected");
        Reject(()=> (multiRead with{ActiveRecordingId=Guid.NewGuid()}).Validate(),"Unknown active source ID rejected");
        Reject(()=> (multiRead with{Assembly=[multiRead.Assembly![0] with{MediaId=secondWav.Id}]}).Validate(),"Assembly cannot refer to a WAV");
        Reject(()=> (multiRead with{Assembly=[multiRead.Assembly![0],multiRead.Assembly[0]]}).Validate(),"Duplicate assembly snapshot rejected");
        var changes=new ProjectSessionChanges();
        changes.Reset("ordered");changes.Initialize(0,"first");changes.Initialize(1,"second");
        check(!changes.Dirty("ordered"),"Merely switching to another recording stays clean");
        changes.Observe(0,"first changed");changes.Initialize(1,"second");
        check(changes.Dirty("ordered"),"Inactive source changes survive switching");
        changes.Initialize(0,"first changed");changes.Observe(0,"first");
        check(!changes.Dirty("ordered") && changes.Dirty("reordered"),"Reverting source edits clears star; assembly reorder marks dirty");
        changes.Observe(1,"second changed");changes.Accept("reordered");
        check(!changes.Dirty("reordered"),"Save accepts all source and assembly baselines");
        changes.Observe(0,null);
        check(changes.Dirty("reordered"),"Failed state read never appears clean");
        if(OperatingSystem.IsWindows())
        {
            ProjectFile.SaveChanges(multiPath,multiRead);
            check((File.GetAttributes(multiPath+".lock")&FileAttributes.Hidden)!=0,"Persistent lock file hidden on Windows");
        }
        var working=Path.Combine(folder,"ProjectWork");
        ProjectWorkspace.Stage(working,first,reopened);
        string workingEdit=ProjectWorkspace.EditPath(working,first);
        check(Edits.Read(workingEdit).Count==recipe.Ranges.Length &&
            Restoration.Read(Path.ChangeExtension(workingEdit,"restore.json"))["Recording"]==recipe.Defaults &&
            LegacyAudioPlan.Read(workingEdit+".audio.json").Sections.Length==recipe.Sections.Length,
            "Project working sidecars rehydrate applied ranges, defaults and sections");
        Edits.Save(workingEdit,[]);
        check(snapshots.All(kv=>kv.Value.SequenceEqual(File.ReadAllBytes(kv.Key))),"Project working copies do not change legacy sidecars");
        check(ProjectWorkspace.Resolve(read.Media[0],projectPath).FullPath==first.FullPath &&
            ProjectWorkspace.Resolve(wav,projectPath).FullPath==wave.FullPath,"Existing recording and WAV resolve by path and file identity");
        var moved=Path.Combine(folder,"Moved");
        Directory.CreateDirectory(moved);
        string movedWave=Path.Combine(moved,wave.Name);
        File.Copy(wave.FullPath,movedWave);
        File.SetLastWriteTimeUtc(movedWave,wave.Modified.ToUniversalTime());
        var relativeWave=wav with{LastKnownPath=Path.Combine(folder,"missing.wav"),RelativePath="Moved/"+wave.Name};
        check(ProjectWorkspace.Resolve(relativeWave,projectPath).FullPath==movedWave,"Valid relative path takes precedence over missing last-known path");
        string isolated=Path.Combine(folder,"UntitledWork");
        var imported=ProjectWorkspace.StageLegacy(isolated,first,legacy,"1.6.0-dev03");
        string isolatedEdit=ProjectWorkspace.EditPath(isolated,first);
        check(imported.Ranges.Length==2 && Edits.Read(isolatedEdit).Count==2,"Untitled work imports legacy cuts");
        Edits.Save(isolatedEdit,[]);
        Restoration.Save(Path.ChangeExtension(isolatedEdit,"restore.json"),new(){{"Recording",custom}});
        File.WriteAllText(isolatedEdit+".audio.json",JsonSerializer.Serialize(new LegacyAudioPlan([],null)));
        Directory.Delete(isolated,true);
        check(snapshots.All(kv=>kv.Value.SequenceEqual(File.ReadAllBytes(kv.Key))),"Discarding untitled ranges, EQ and audio changes preserves legacy bytes");
        var matchedWave=ProjectWorkspace.Match(wav,movedWave);
        var rebound=ProjectWorkspace.Rebind(wav,matchedWave,projectPath);
        check(rebound.Id==wav.Id && rebound.Duration==wav.Duration && rebound.LastKnownPath==movedWave &&
            ProjectWorkspace.Resolve(rebound,projectPath).FullPath==movedWave,"Relink retains ID and duration and refreshes path hints");
        string relinkPath=Path.Combine(folder,"Relink.vhs");
        ProjectFile.SaveNew(relinkPath,read);
        byte[] beforeRelink=File.ReadAllBytes(relinkPath);
        var relinked=read with{Media=[read.Media[0],read.Media[1],ProjectWorkspace.Rebind(wav,matchedWave,relinkPath)]};
        check(beforeRelink.SequenceEqual(File.ReadAllBytes(relinkPath)),"Staged relink does not modify project before save");
        ProjectFile.SaveChanges(relinkPath,relinked);
        check(ProjectFile.Read(relinkPath).Media[2].LastKnownPath==movedWave &&
            ProjectFile.Read(relinkPath).Media[2].Id==wav.Id,"Explicit save persists relink with stable media ID");
        string wrongType=Path.Combine(moved,"Wrong.mp4");
        File.Copy(movedWave,wrongType);File.SetLastWriteTimeUtc(wrongType,wav.ModifiedUtc.UtcDateTime);
        Reject(()=>ProjectWorkspace.Match(wav,wrongType),"Relink rejects wrong file type");
        File.SetLastWriteTimeUtc(movedWave,wav.ModifiedUtc.UtcDateTime.AddSeconds(30));
        Reject(()=>ProjectWorkspace.Match(wav,movedWave),"Relink rejects unverified changed timestamp");
        var hashed=wav with{Sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(wave.FullPath)))};
        check(ProjectWorkspace.Match(hashed,movedWave).FullPath==movedWave,"Matching saved SHA-256 permits changed timestamp");
        var bytes=File.ReadAllBytes(movedWave);bytes[0]^=1;File.WriteAllBytes(movedWave,bytes);
        File.SetLastWriteTimeUtc(movedWave,wav.ModifiedUtc.UtcDateTime);
        Reject(()=>ProjectWorkspace.Match(hashed,movedWave),"Relink rejects changed content even with same size and timestamp when hash exists");
        File.Copy(wave.FullPath,movedWave,true);
        File.SetLastWriteTimeUtc(movedWave,wav.ModifiedUtc.UtcDateTime);
        var track=new TrackInfo("pcm_s16le",48000,2,0,100,"",0,100);
        check(WaveformEnvelope.Identity(wave.FullPath,track,100)==
            WaveformEnvelope.Identity(wav.LastKnownPath!,wav.Bytes,wav.ModifiedUtc.UtcDateTime.Ticks,track,100),
            "Prior media metadata reconstructs exact waveform cache identity");
        check(WaveformViewport.ZoomLabel(100,100)=="1×" && WaveformViewport.ZoomLabel(100,6.25)=="16×" &&
            WaveformViewport.ZoomLabel(90,60)=="1.5×","Waveform multiplier follows full, zoom and fit-range views");
        File.AppendAllText(movedWave,"changed");
        Reject(()=>ProjectWorkspace.Resolve(relativeWave,projectPath),"Changed media not silently accepted");
        Reject(()=>ProjectFile.SaveNew(Path.Combine(folder,"InvalidRecipe.vhs"),read with{Recordings=[
            recipe with{Output=settings with{Separate=new Finishing(Offset:6000)}},read.Recordings[1]]}),"Invalid export recipe rejected");
        string Stamp(Cut[] ranges,Restoration defaults,LegacyAudioPlan plan,string[] excluded,object audio,object output)=>
            ProjectChangeTracking.Stamp(ranges,defaults,plan,excluded,audio,output);
        var applied=recipe.Ranges.Select(r=>r.Cut).ToArray();
        var audioChoices=new {Wave=wave.FullPath,Offset="50",Primary=ProjectAudioPrimary.SavedRestoration,Original=true};
        var outputChoices=new { Quality="24", Join="Family joined"};
        var appliedPlan=new LegacyAudioPlan(recipe.Sections,recipe.Global);
        string baseline=Stamp(applied,recipe.Defaults,appliedPlan,[],audioChoices,outputChoices);
        check(baseline==Stamp(applied.ToArray(),recipe.Defaults,appliedPlan,[],audioChoices,outputChoices),
            "Equivalent applied state is clean, independent of object identity");
        check(baseline!=Stamp(applied.Reverse().ToArray(),recipe.Defaults,appliedPlan,[],audioChoices,outputChoices),
            "Range ordering changes project stamp");
        check(baseline!=Stamp(applied,recipe.Defaults,appliedPlan,[applied[0].Name],audioChoices,outputChoices),
            "Checked range change marks project dirty");
        check(baseline!=Stamp(applied,recipe.Defaults with{Gain=2},appliedPlan,[],audioChoices,outputChoices),
            "Recording restoration changes project stamp");
        check(baseline!=Stamp(applied,recipe.Defaults,new LegacyAudioPlan([],recipe.Global),[],audioChoices,outputChoices),
            "Audio section removal changes project stamp");
        check(baseline!=Stamp(applied,recipe.Defaults,appliedPlan,[],audioChoices with{Offset="55"},outputChoices) &&
            baseline!=Stamp(applied,recipe.Defaults,appliedPlan,[],audioChoices with{Original=false},outputChoices),
            "Replacement WAV offset and secondary audio choice mark project dirty");
        check(baseline!=Stamp(applied,recipe.Defaults,appliedPlan,[],audioChoices,outputChoices with{Quality="invalid"}) &&
            baseline!=Stamp(applied,recipe.Defaults,appliedPlan,[],audioChoices,outputChoices with{Join="New name"}),
            "Invalid or changed output settings mark project dirty");
        var recents=Array.Empty<RecentProjectEntry>();
        for(int i=0;i<12;i++)
            recents=RecentProjectHistory.Touch(recents,Path.Combine(folder,$"Recent-{i}.vhs"),read.ProjectId,i,i+0.5);
        check(recents.Length==10 && recents[0].Path.EndsWith("Recent-11.vhs") &&
            recents[^1].Path.EndsWith("Recent-2.vhs") && recents.All(r=>!File.Exists(r.Path)),
            "Recent projects keep ten newest including offline paths");
        string recentPath=recents[4].Path;
        recents=RecentProjectHistory.Touch(recents,recentPath,read.ProjectId,42,11.5);
        check(recents.Length==10 && recents[0].Path==recentPath && recents.Count(r=>r.Path==recentPath)==1,
            "Reopened project moves to top without duplication");
        check(RecentProjectHistory.Bookmark(recents,recentPath,read.ProjectId,42)==11.5 &&
            RecentProjectHistory.Bookmark(recents,recentPath,read.ProjectId,43)==null &&
            RecentProjectHistory.Bookmark(recents,recentPath,Guid.NewGuid(),42)==null,
            "Local bookmark only applies to its own saved project revision");
        string prefsPath=Path.Combine(folder,"recent-settings.json");
        new Preferences{RecentProjects=recents}.Save(prefsPath);
        check(Preferences.Load(prefsPath,out _).RecentProjects.SequenceEqual(recents),
            "Recent paths and independent bookmarks persist in preferences");
        check(RecentProjectHistory.Normalize([new("relative.vcs"),new(Path.Combine(folder,"wrong.wav")),
            new(recentPath,read.ProjectId,42,double.NaN),new(recentPath)]).Single().Position==null,
            "Malformed entries discarded, invalid bookmark cleared, duplicates removed");
        string scopePath=Path.Combine(folder,"Scope.vhs");
        ProjectFile.SaveNew(scopePath,read with{Recordings=[recipe with{Audio=new ProjectAudio(ReplaceCurrentRange:true,SilenceOutside:true)},read.Recordings[1]]});
        check(ProjectFile.Read(scopePath).Recordings[0].Audio is {ReplaceCurrentRange:true,SilenceOutside:true,ReplacementMediaId:null},
            "WAV scope and silence choice survive before a WAV is selected");
        // dev02 documents omit the optional scope fields.
        var oldJson=JsonNode.Parse(File.ReadAllText(scopePath))!.AsObject();
        foreach(var r in oldJson["Recordings"]!.AsArray())
        {
            r!["Audio"]!.AsObject().Remove("ReplaceCurrentRange");
            r["Audio"]!.AsObject().Remove("SilenceOutside");
        }
        File.WriteAllText(scopePath,oldJson.ToJsonString());
        check(!ProjectFile.Read(scopePath).Recordings[0].Audio.ReplaceCurrentRange,
            "Dev02 project JSON without optional scope settings still opens");
        var unknown=Source("Unknown.mp4",0);
        check(ProjectImport.FromLegacy("Unknown",[unknown],legacy,projectPath,"1.6.0-dev01").Media[0].Duration==null,
            "Unknown duration remains unknown");
        string saved=File.ReadAllText(projectPath);
        Reject(()=>ProjectFile.SaveNew(projectPath,full),"New project never overwrites existing file");
        Reject(()=>ProjectFile.SaveChanges(projectPath,read with{Title=""}),"Invalid changes rejected before writing");
        check(File.ReadAllText(projectPath)==saved,"Rejected saves preserve prior bytes");
        var renamed=read.Recordings[0].Ranges[0] with{Cut=read.Recordings[0].Ranges[0].Cut with{Name="Renamed"}};
        var next=ProjectFile.SaveChanges(projectPath,read with{Title="Family updated",Recordings=[
            read.Recordings[0] with{Ranges=[renamed,read.Recordings[0].Ranges[1]]},read.Recordings[1]]});
        check(next.Revision==1 && ProjectFile.Read(projectPath).Recordings[0].Ranges[0].Id==renamed.Id &&
            File.ReadAllText(projectPath+".bak")==saved && ProjectFile.ReadBackup(projectPath).Revision==0,
            "Atomic revision update retains stable range ID and previous good backup");
        Reject(()=>ProjectFile.SaveChanges(projectPath,read),"Stale revision rejected");
        var newer=ProjectFile.SaveChanges(projectPath,next with{Title="Family again"});
        check(newer.Revision==2 && ProjectFile.ReadBackup(projectPath).Revision==1,"Repeated save rotates backup");
        Reject(()=>ProjectFile.SaveChanges(projectPath,newer with{ProjectId=Guid.NewGuid()}),"Different project identity rejected");
        string replacePath=Path.Combine(folder,"Replace.vhs");
        var target=full with{ProjectId=Guid.NewGuid(),Title="Target"};
        ProjectFile.SaveNew(replacePath,target);
        string targetBytes=File.ReadAllText(replacePath);
        var consent=ProjectFile.PrepareReplacement(replacePath);
        check(File.ReadAllText(replacePath)==targetBytes && !File.Exists(replacePath+".bak"),"Review replacement without touching destination");
        var incoming=full with{ProjectId=Guid.NewGuid(),Title="Replacement"};
        Reject(()=>ProjectFile.ReplaceConfirmed(projectPath,incoming,consent),"Replacement consent cannot be used for a different path");
        using(var locked=new FileStream(replacePath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            Reject(()=>ProjectFile.ReplaceConfirmed(replacePath,incoming,consent),"Confirmed replacement respects exclusive writer lock");
        var replaced=ProjectFile.ReplaceConfirmed(replacePath,incoming,consent);
        check(replaced.ProjectId==target.ProjectId && replaced.Revision==1 && replaced.Title=="Replacement" &&
            File.ReadAllText(replacePath+".bak")==targetBytes && ProjectFile.Read(replacePath).Title=="Replacement",
            "Confirmed replacement advances destination ancestry and backs up exact prior bytes");
        Reject(()=>ProjectFile.SaveChanges(replacePath,target),"Replacing a project blocks stale open writers");
        Reject(()=>ProjectFile.ReplaceConfirmed(replacePath,incoming,consent),"Replacement consent rejected after destination revision changes");
        var nextConsent=ProjectFile.PrepareReplacement(replacePath);
        string earlier=File.ReadAllText(replacePath);
        File.AppendAllText(replacePath," ");
        Reject(()=>ProjectFile.ReplaceConfirmed(replacePath,incoming,nextConsent),"Exact-byte confirmation detects changes even with unchanged revision");
        check(File.ReadAllText(replacePath)==earlier+" " && File.ReadAllText(replacePath+".bak")==targetBytes,"Rejected confirmation leaves project and backup byte-identical");
        var nextReplacement=ProjectFile.ReplaceConfirmed(replacePath,incoming with{Title="Again"},ProjectFile.PrepareReplacement(replacePath));
        check(nextReplacement.Revision==2 && ProjectFile.ReadBackup(replacePath).Revision==1,"Repeated confirmed replacements rotate compatible backups");
        File.WriteAllText(replacePath+".bak",saved);
        var protectedBytes=File.ReadAllText(replacePath);
        Reject(()=>ProjectFile.ReplaceConfirmed(replacePath,incoming,ProjectFile.PrepareReplacement(replacePath)),"Confirmed replacement protects foreign backup");
        check(File.ReadAllText(replacePath)==protectedBytes && File.ReadAllText(replacePath+".bak")==saved,"Foreign backup and destination remain intact");
        string corruptTarget=Path.Combine(folder,"Not-project.vhs");
        File.WriteAllText(corruptTarget,"Not a project");
        Reject(()=>ProjectFile.PrepareReplacement(corruptTarget),"Refuse to replace corrupt or unrelated file");
        string broken=Path.Combine(folder,"Broken.vhs");
        void Bad(string name,Action<JsonObject> change)
        {
            var json=JsonNode.Parse(saved)!.AsObject();
            change(json);
            File.WriteAllText(broken,json.ToJsonString());
            Reject(()=>ProjectFile.Read(broken),name);
        }
        Bad("Unsupported future schema rejected",j=>j["SchemaVersion"]=999);
        Bad("Missing required header rejected",j=>j.Remove("ProjectId"));
        Bad("Malformed media role rejected",j=>j["Media"]![0]!["Role"]="Unexpected");
        Bad("Duplicate media identifiers rejected",j=>j["Media"]![1]!["Id"]=j["Media"]![0]!["Id"]!.DeepClone());
        Bad("Duplicate range identifiers rejected",j=>j["Recordings"]![0]!["Ranges"]![1]!["Id"]=j["Recordings"]![0]!["Ranges"]![0]!["Id"]!.DeepClone());
        Bad("Dangling WAV reference rejected",j=>j["Recordings"]![0]!["Audio"]!["ReplacementMediaId"]=Guid.NewGuid().ToString());
        Bad("Out-of-bounds video range rejected",j=>j["Recordings"]![0]!["Ranges"]![0]!["Cut"]!["End"]=101);
        Bad("Impossible WAV offset rejected",j=>j["Recordings"]![0]!["Audio"]!["WaveOffsetMs"]=60001);
        Bad("Invalid content hash rejected",j=>j["Media"]![0]!["Sha256"]="not-a-hash");
        Bad("Null range rejected",j=>j["Recordings"]![0]!["Ranges"]![0]=null);
        Bad("Absolute path disguised as relative rejected",j=>j["Media"]![0]!["RelativePath"]="C:/Other/Tape.mkv");
        File.WriteAllText(broken,"{broken");
        Reject(()=>ProjectFile.Read(broken),"Malformed JSON reported");
        check(File.ReadAllText(broken)=="{broken","Opening invalid project does not modify it");
        File.Move(first.FullPath,first.FullPath+".moved");
        File.Delete(wave.FullPath);
        check(ProjectFile.Read(projectPath).Media[0].Id==read.Media[0].Id &&
            ProjectFile.Read(projectPath).Recordings[0].Audio.ReplacementMediaId==wav.Id,
            "Project remains readable with offline or renamed media");
        Reject(()=>ProjectImport.FromLegacy("Changed",[first],legacy,projectPath,"1.6.0-dev01"),"Missing legacy source cannot be imported");
        Reject(()=>ProjectImport.FromLegacy("Duplicate",[second,second],legacy,projectPath,"1.6.0-dev01"),"Duplicate input rejected");
        File.WriteAllText(projectPath,"{damaged");
        Reject(()=>ProjectFile.Read(projectPath),"Corrupt current project reported");
        check(ProjectFile.ReadBackup(projectPath).Revision==1 &&
            File.ReadAllText(projectPath)=="{damaged","Explicit backup recovery leaves damaged project intact");
        Reject(()=>ProjectFile.SaveChanges(projectPath,newer),"Damaged current project cannot be overwritten by ordinary save");
        check(!Directory.EnumerateFiles(folder,"*.tmp").Any(),"Project saves leave no temporary files");
    }
}
