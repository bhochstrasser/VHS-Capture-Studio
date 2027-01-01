using Studio;

internal static class HistoryLabelChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var history=new NamedHistory<int>(2);
        check(!history.CanUndo && !history.CanRedo,"Empty history has no action labels");
        history.Remember(0,"Add range");
        history.Remember(1,"Update range");
        check(history.UndoLabel=="Update range" && history.RedoLabel==null,"Latest action names Undo");
        try{history.Move(false,2,_=>throw new IOException("Failed write"));}catch(IOException){}
        check(history.UndoLabel=="Update range" && history.RedoLabel==null,"Failed write preserves labels and stack");
        check(history.Move(false,2,_=>{})==1 && history.RedoLabel=="Update range" && history.UndoLabel=="Add range","Undo transfers the same label to Redo");
        check(history.Move(true,1,_=>{})==2 && history.UndoLabel=="Update range" && history.RedoLabel==null,"Redo transfers label back to Undo");
        history.Move(false,2,_=>{});
        history.Remember(1,"Split range");
        check(history.UndoLabel=="Split range" && !history.CanRedo,"New action invalidates redo label");
        history.Remember(2,"Mark Out");
        history.Move(false,3,_=>{});history.Move(false,2,_=>{});
        check(!history.CanUndo,"History capacity remains bounded");
        var separate=new NamedHistory<int>();
        separate.Remember(8,"Apply global preset");
        check(separate.UndoLabel=="Apply global preset" && !history.CanUndo,"Audio and video histories are independent");
        var a=new SoundSection("Section 1",0,2,"ffmpeg",true,new AudioCleanup(Projector:true)){Extra=["gentle","balanced"]};
        var same=a with{Extra=["gentle","balanced"]};
        check(SoundSection.Same(a,same),"Identical filter chains compare by value, not array identity");
        check(!SoundSection.Same(a,a with{Extra=["balanced","gentle"]}),"Changed filter order enables update");
        check(!SoundSection.Same(a,a with{Filter=a.Filter with{NoiseSmooth=3}}),"Changed FFmpeg filter enables update");
        check(!SoundSection.Same(a,a with{Enabled=false}) && !SoundSection.Same(a,a with{Out=2.1}),"Enabled and timing changes are meaningful");
        check(SoundSection.SameGlobal(a,a with{Out=3,Extra=["gentle","balanced"]}),"Equivalent global preset ignores refined recording length");
        check(!SoundSection.SameGlobal(a,a with{Filter=a.Filter with{Projector=false}}) && SoundSection.SameGlobal(null,null),"Global preset change detection includes custom settings and Off");
    }
}
