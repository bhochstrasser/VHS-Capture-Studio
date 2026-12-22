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
    }
}
