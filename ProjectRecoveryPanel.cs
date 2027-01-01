using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private readonly DispatcherTimer recoveryTimer=new(){Interval=TimeSpan.FromSeconds(10)};
    private ProjectRecovery? activeRecovery;
    private string? recoveryOriginalPath;
    private bool recoveryWarning;
    private string RecoveryRoot=>Path.Combine(App.Home,"ProjectRecovery");

    private void SetupProjectRecovery()
    {
        recoveryTimer.Tick+=(_,_)=>CheckpointRecovery();
        recoveryTimer.Start();
    }
    private void CheckpointRecovery()
    {
        if(!CanSaveProject || projectRestoreFailed || changingSession || switchingSessionSource)return;
        try
        {
            if(!RefreshProjectDirty()){ClearRecovery();return;}
            var snapshot=CaptureWorkingProject();
            activeRecovery??=ProjectRecovery.Create(RecoveryRoot);
            activeRecovery.Write(new(1,DateTimeOffset.UtcNow,WorkingProjectPath,
                portablePath??recoveryOriginalPath,snapshot));
            recoveryWarning=false;
            ProjectTitleItem.ToolTip=(portablePath??"Unsaved project")+"\nRecovery checkpoint: "+DateTime.Now.ToString("T");
        }
        catch(Exception ex)
        {
            // Keep the last good snapshot. Never fall back to writing the
            // named project or accept a partially valid draft.
            if(!recoveryWarning)
            {
                App.Log("Recovery checkpoint failed: "+ex.Message);
                EditStatus.Text="Recovery snapshot not updated · save project when ready.";
                recoveryWarning=true;
            }
        }
    }
    private void ClearRecovery()
    {
        if(activeRecovery!=null)
        {
            try{activeRecovery.Discard();}
            catch(Exception ex){App.Log("Could not clear recovery snapshot: "+ex.Message);activeRecovery.Dispose();}
            activeRecovery=null;
        }
        recoveryOriginalPath=null;recoveryWarning=false;
        ProjectTitleItem.ToolTip=portablePath;
    }
    private (string Folder,ProjectRecoverySnapshot Snapshot)[] Recoveries()
    {
        try{return ProjectRecovery.Find(RecoveryRoot,App.Log);}
        catch(Exception ex){App.Log("Could not list recovery snapshots: "+ex.Message);return [];}
    }
    private void PopulateRecoveries()
    {
        RecoverProjectsItem.Items.Clear();
        var entries=Recoveries();
        if(entries.Length==0)RecoverProjectsItem.Items.Add(new MenuItem{Header="No interrupted projects",IsEnabled=false});
        foreach(var entry in entries)
        {
            string title=entry.Snapshot.Project.Title+" · "+entry.Snapshot.SavedUtc.ToLocalTime().ToString("g");
            var item=new MenuItem{Header=title.Replace("_","__"),ToolTip=entry.Snapshot.OriginalPath??"Unsaved project",IsEnabled=!ProjectBusy};
            var open=new MenuItem{Header="Open recovered copy…"};
            open.Click+=(_,_)=>OpenRecovery(entry.Folder);
            var discard=new MenuItem{Header="Discard recovery…"};
            discard.Click+=(_,_)=>DiscardRecovery(entry.Folder);
            item.Items.Add(open);item.Items.Add(discard);RecoverProjectsItem.Items.Add(item);
        }
    }
    private void OfferStartupRecovery()
    {
        var entries=Recoveries();
        if(entries.Length==0)return;
        string details=entries.Length==1?entries[0].Snapshot.Project.Title+"\n"+entries[0].Snapshot.SavedUtc.ToLocalTime().ToString("g"):
            entries.Length+" interrupted projects. Open the most recent one?";
        if(MessageBox.Show(this,"Unsaved applied project changes are available for recovery.\n\n"+details+
            "\n\nOpen a recovered copy now? No keeps the recovery available in File > Recover projects.",
            "Recover interrupted project?",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.Yes)==MessageBoxResult.Yes)
            OpenRecovery(entries[0].Folder);
    }
    private async void OpenRecovery(string folder)
    {
        if(ProjectBusy)return;
        ProjectRecovery? entry=null;
        try
        {
            entry=ProjectRecovery.Open(folder);
            var snapshot=entry.Read();
            await OpenProjectModel(snapshot.ResolutionPath,snapshot,entry);
            entry=null; // OpenProjectModel owns or releases this lease.
        }
        catch(Exception ex){Notify("Could not open recovery. "+ex.Message);}
        finally{entry?.Dispose();}
    }
    private void DiscardRecovery(string folder)
    {
        if(ProjectBusy)return;
        try
        {
            using var entry=ProjectRecovery.Open(folder);
            var snapshot=entry.Read();
            if(MessageBox.Show(this,"Discard the recovery snapshot for ‘"+snapshot.Project.Title+"’?\n\nSaved projects, backups and media will not be changed.",
                "Discard recovery?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
                entry.Discard();
        }
        catch(Exception ex){Notify("Could not discard recovery. "+ex.Message);}
        finally{PopulateRecoveries();}
    }
}
