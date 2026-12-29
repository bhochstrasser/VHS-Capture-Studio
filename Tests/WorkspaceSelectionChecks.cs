using Studio;

internal static class WorkspaceSelectionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var export=new Clip("Previous.mkv",@"K:\Exports\Previous.mkv",1,DateTime.Today);
        var capture=new Clip("Selected.mkv",@"E:\Captures\Selected.mkv",2,DateTime.Today);
        var selected=new HashSet<Clip>{export};
        export.SetDuration(1365);
        check(selected.Contains(export),"Selected row survives a background duration update");
        System.ComponentModel.PropertyChangedEventHandler binding=(_,_)=>{};
        export.PropertyChanged+=binding;
        check(selected.Remove(export),"Folder switch can remove the previously bound row");
        Clip[] rows=[capture];
        check(Workspace.SelectedRow(rows,0,export)==null,"Previous folder cannot play at a reused index");
        check(Workspace.SelectedRow(rows,-1,null)==null && Workspace.SelectedRow(rows,1,capture)==null,"No playback without a valid selection");
        check(Workspace.SelectedRow(rows,0,capture with {})==null,"Refresh rejects a stale row with the same path");
        check(ReferenceEquals(Workspace.SelectedRow(rows,0,capture),capture),"Play selected resolves the new capture");
        selected.Add(capture);
        capture.PropertyChanged+=binding;
        capture.SetDuration(1353);
        capture.PropertyChanged-=binding;
        check(selected.Count==1 && selected.Contains(capture),"Only the new capture remains selected after rebinding");

        Clip picnic=new("Picnic.mkv",Path.GetFullPath("Picnic.mkv"),3,DateTime.Today);
        Clip reunion=new("Reunion.MKV",Path.GetFullPath("Reunion.MKV"),4,DateTime.Today);
        Clip mp4=new("Copy.mp4",Path.GetFullPath("Copy.mp4"),5,DateTime.Today);
        Clip[] view=[picnic,mp4,reunion];
        var multi=Workspace.SelectedRows(view,new Clip[]{reunion,picnic});
        check(multi.SequenceEqual(new[]{picnic,reunion}),"Multi-selection follows visible sort order, not click order");
        check(Workspace.SelectedRows(view,new Clip[]{picnic,export}).Length==0,"Stale multi-selection fails closed");
        check(Workspace.SelectedRows(view,new Clip[]{picnic,picnic}).Length==0,"Duplicate rows are rejected");
        check(RecordingSession.Supports(multi),"Distinct MKV sources support a session");
        Clip mp4Upper=new("Picnic.MP4",Path.GetFullPath("Picnic.MP4"),3,DateTime.Today);
        Clip vob=new("VTS_01_1.VOB",Path.GetFullPath("VTS_01_1.VOB"),7,DateTime.Today);
        Clip vob2=new("VTS_01_2.vob",Path.GetFullPath("VTS_01_2.vob"),8,DateTime.Today);
        check(RecordingSession.Supports(new[]{picnic,mp4,vob}) &&
            RecordingSession.Supports(new[]{vob,vob2}) && !RecordingSession.Supports(new[]{vob,vob with{FullPath=vob.FullPath.ToUpperInvariant()}}),
            "Standalone VOB supports mixed and VOB-only sessions; case-insensitive duplicate paths rejected");
        var vobSession=new RecordingSession(new[]{picnic,mp4,vob});
        check(ReferenceEquals(vobSession.ProtectedSource(vob.FullPath),vob) && vobSession.Sources[2]==vob &&
            Edits.Key(vob)!=Edits.Key(vob with{FullPath=Path.ChangeExtension(vob.FullPath,"mkv")}),
            "VOB selection order, source protection and distinct sidecar identity");
        Clip avi=new("Old.avi",Path.GetFullPath("Old.avi"),6,DateTime.Today);
        check(RecordingSession.Supports(new[]{picnic,mp4}) &&
            RecordingSession.Supports(new[]{mp4,mp4Upper}) &&
            RecordingSession.Supports(new[]{picnic,mp4Upper,reunion}),
            "Mixed MKV/MP4, MP4-only and case-insensitive extensions support sessions");
        check(!RecordingSession.Supports(new[]{picnic,mp4,avi}) && !RecordingSession.Supports(new[]{picnic})
            && !RecordingSession.Supports(new[]{picnic,picnic with {}}) &&
            !RecordingSession.Supports(new[]{mp4,mp4 with{FullPath=mp4.FullPath.ToUpperInvariant()}}),
            "Unsupported formats, single files and duplicate paths rejected");
        check(Edits.Key(picnic)!=Edits.Key(mp4Upper),"Same basename with distinct extensions retains separate sidecar identity");
        var mixed=new RecordingSession(Workspace.SelectedRows(view,new[]{reunion,mp4,picnic}));
        check(mixed.Sources.SequenceEqual(view) && ReferenceEquals(mixed.ProtectedSource(mp4.FullPath),mp4),
            "Mixed session follows visible order and protects the MP4 source");
        mixed.Remember(1,new RecordingViewState(4,"Only MP4",new[]{"Excluded"}));
        check(mixed.View(0).Position==0 && mixed.View(1).Position==4 && mixed.View(1).SelectedName=="Only MP4",
            "Mixed session keeps independent playback state");
        var session=new RecordingSession(multi);
        multi[0]=mp4;
        check(ReferenceEquals(session.Sources[0],picnic),"Session keeps independent selection snapshot");
        check(session.View(0).Position==0 && session.View(1).SelectedName==null,"New sources begin with independent empty view state");
        Cut[] picnicCuts=[new("Picnic",3,12),new("Christmas",12,30)];
        Cut[] reunionCuts=[new("Picnic",18,25),new("Other",25,29)];
        var uncheckedNames=new HashSet<string>{"Christmas","Missing"};
        session.Remember(0,new RecordingViewState(7.25,"Picnic",uncheckedNames));
        uncheckedNames.Clear();
        session.Remember(1,new RecordingViewState(20.5,"Other",new[]{"Picnic"}));
        check(session.View(0).Position==7.25 && session.View(1).Position==20.5,"Each source restores its own playhead");
        check(session.View(0).SelectedIndex(picnicCuts)==0 && session.View(1).SelectedIndex(reunionCuts)==1,"Saved range selections remain separate");
        check(session.View(0).SelectedIndex(picnicCuts.Reverse().ToArray())==1,"Selection follows the saved name if ranges reorder");
        check(session.View(0).SelectedIndex(new[]{picnicCuts[1]})==-1,"A missing selection safely opens with no selected range");
        check(session.View(0).ExcludedIn(picnicCuts).SequenceEqual(new[]{"Christmas"}) &&
              session.View(1).ExcludedIn(reunionCuts).SequenceEqual(new[]{"Picnic"}),"Excluded names copied independently and stale names ignored");
        session.Remember(0,session.View(0).WithPosition(8));
        check(session.View(0).Position==8 && session.View(0).SelectedName=="Picnic" &&
              session.View(0).ExcludedIn(picnicCuts).SequenceEqual(new[]{"Christmas"}),"Closing editor can preserve selection and update only position");
        check(new RecordingSession(session.Sources).View(0).Position==0,"View state does not persist beyond a session");
        check(RecordingViewState.Bookmark(29.97,30,true,false)==29.97 &&
              RecordingViewState.Bookmark(30,30,true,false)<30 &&
              RecordingViewState.Bookmark(0.5,30,true,true)==0 &&
              RecordingViewState.Bookmark(double.NaN,30,false,false)==0 &&
              RecordingViewState.Bookmark(7,0,false,false)==0,"Safe source bookmarks at media boundaries");
        check(ReferenceEquals(session.ProtectedSource(reunion.FullPath),reunion) &&
            ReferenceEquals(session.ProtectedSource(picnic.FullPath.ToUpperInvariant()),picnic) &&
            session.ProtectedSource(mp4.FullPath)==null,"Every source path is protected case-insensitively");
    }
}
