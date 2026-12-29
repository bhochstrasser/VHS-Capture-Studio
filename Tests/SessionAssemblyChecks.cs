namespace Studio;

internal static class SessionAssemblyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var a=new Clip("SwimmingPool.mkv",Path.GetFullPath("SwimmingPool.mkv"),1,DateTime.Today);
        var b=new Clip("Grandmas.mp4",Path.GetFullPath("Grandmas.mp4"),2,DateTime.Today);
        var session=new RecordingSession(new[]{a,b});
        var assembly=session.Assembly;
        var warm=new Restoration(Temperature:8,Tint:20);
        var custom=new Restoration(Tint:12);
        var first=new Cut("Palmer Picnic",191.758,304.488){Custom=custom};
        var second=new Cut("Palmer Picnic",502.202,634.216);
        check(assembly.Count==0 && assembly.Total==0,"Empty session assembly");
        check(assembly.Add(0,new[]{first},warm,681.48)==1 &&
              assembly.Add(1,new[]{second},warm,634.239)==1,"Same range name can be added from distinct sources");
        check(assembly.Add(0,new[]{first with{Name="PALMER PICNIC"}},warm,681.48)==0,"Same source and range name not duplicated");
        var rows=assembly.Rows();
        check(rows[0].Entry.Source==a && rows[1].Entry.Source==b &&
              rows[0].Entry.Look==custom && rows[1].Entry.Look==warm,"Assembly snapshots correct source and effective restoration");
        check(Transport.Clock(rows[0].End)=="00:01:52.730" && Transport.Clock(rows[1].Start)=="00:01:52.730" &&
              Transport.Clock(rows[1].End)=="00:04:04.744" && Transport.Clock(assembly.Total)=="00:04:04.744","Exact cumulative Palmer Picnic timing");
        check(assembly.Move(1,0) && assembly.Rows()[0].Entry.Source==b &&
              Transport.Clock(assembly.Rows()[1].Start)=="00:02:12.014" && !assembly.Move(-1,0),"Reordering recalculates combined timing");
        check(rows[0].Entry.Source==a && session.Sources[0]==a,"Independent assembly order leaves source list and prior snapshots intact");
        check(rows[0].Entry.StaleReason(new[]{first},warm)=="" &&
              rows[0].Entry.StaleReason(new[]{first},new Restoration())=="" &&
              rows[1].Entry.StaleReason(new[]{second},new Restoration())!="","Only effective restoration changes invalidate a snapshot");
        check(rows[0].Entry.StaleReason(Array.Empty<Cut>(),warm)!="" &&
              rows[0].Entry.StaleReason(new[]{first with{End=300}},warm)!="","Missing and edited ranges flagged");
        var linked=first with{Custom=custom.AsRangeOverride()};
        var linkedAssembly=new SessionAssembly(new[]{a,b});
        var defaults=warm with{Mapping=AudioMapping.Right};
        linkedAssembly.Add(0,new[]{linked},defaults,681.48);
        var snapshot=linkedAssembly.Rows()[0].Entry;
        check(snapshot.Look.Mapping==AudioMapping.Right&&!snapshot.Look.InheritMapping&&
            snapshot.StaleReason(new[]{linked},defaults)==""&&
            snapshot.StaleReason(new[]{linked},defaults with{Mapping=AudioMapping.Left})!="",
            "Session snapshots resolve mapping and become stale when inherited mapping changes");
        try
        {
            assembly.Add(0,new[]{new Cut("Valid",1,2),new Cut("Invalid",3,2)},warm,681.48);
            throw new Exception("Invalid assembly batch accepted");
        }
        catch(InvalidDataException){check(assembly.Count==2,"Invalid batch adds nothing");}
        try{assembly.Add(2,new[]{first},warm,681.48);throw new Exception("Invalid source accepted");}
        catch(ArgumentOutOfRangeException){check(assembly.Count==2,"Invalid source index adds nothing");}
        check(assembly.RemoveAt(0) && !assembly.RemoveAt(1) &&
              Transport.Clock(assembly.Total)=="00:01:52.730" && assembly.Rows()[0].Start==0,"Removing an entry closes timeline gap");
        var bypass=new Cut("Bypassed",1,2){Bypass=true};
        check(assembly.Add(1,new[]{bypass},warm,634.239)==1 && assembly.Rows()[1].Entry.Look==new Restoration(),"Bypass captures neutral restoration");
        check(new RecordingSession(session.Sources).Assembly.Count==0,"Assembly lives only in the current session");
        assembly.Clear();
        check(assembly.Count==0 && assembly.Total==0 && session.Sources.Count==2 && first.End==304.488,"Clear never modifies original range or source membership");
    }
}
