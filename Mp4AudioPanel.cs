using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Studio;

public partial class MainWindow
{
    private async Task PrepareMp4Audio(RangeExport writer,Clip video,string dest,CancellationTokenSource stop)
    {
        if(sourceSound==null && trackRead==null && Mp4Primary.SelectedIndex==2)
        {
            LoadLevels();
            using var cancel=stop.Token.Register(()=>trackRead?.Cancel());
            await InspectSound(video,false);
            stop.Token.ThrowIfCancellationRequested();
        }
        if(trackRead!=null || wavePending || sourceSound is not {Rate:>0})
            throw new IOException("Open Audio Tools and let the recording audio finish loading.");
        bool restored=Mp4Primary.SelectedIndex==2;
        double duration=VideoDuration;
        int offset=sourceSound.Offset;
        Clip input=video;
        if(!restored || SectionBase.SelectedIndex==1)
        {
            if(ReplaceRange || waveFile==null || replacementSound==null)
                throw new IOException("In Audio Tools choose Entire video and select a full-length PCM WAV.");
            if(!int.TryParse(WaveOffset.Text,out offset) || Math.Abs((long)offset)>60000)
                throw new IOException("Enter a whole WAV offset within ±60,000 ms.");
            if(Math.Abs(replacementSound.Duration+offset/1000d-duration)>.25)
                throw new IOException("The WAV must match the video within 250 ms including the offset.");
            input=waveFile;
            Edits.CheckSource(input);
        }
        if(!double.IsFinite(duration) || duration<=0 || Math.Abs((long)offset)>60000 ||
            offset/1000d>=duration || (input!=video && replacementSound!.Duration+offset/1000d<=0))
            throw new IOException("Check the primary audio duration and offset.");
        var plan=sectionPlan;
        var global=globalSound;
        var levels=recordingLook;
        string python=audioPython;
        if(restored)
        {
            if(sectionLocked)throw new IOException("Check saved sections in Audio Tools before exporting.");
            if(MasterGain.Value!=levels.Gain || MasterMap.SelectedIndex!=(int)levels.Mapping ||
                (MasterLimit.IsChecked==true)!=levels.Limiter ||
                GlobalPreset.SelectedIndex!=(global==null?0:Array.IndexOf(SoundSection.Keys,global.Mode)+1))
                throw new IOException("Apply recording levels and the global preset in Audio Tools first.");
            if(global==null && input==video && !Array.Exists(plan,a=>a.Enabled) &&
                levels.Audio()=="")
                throw new IOException("Save an enabled audio section or apply recording levels or a global preset first.");
            if(DirtyAudio() && MessageBox.Show(this,"Unsaved section changes will be excluded. Continue with saved settings?",
                "MP4 audio",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                throw new OperationCanceledException();
            if(levels.Mapping!=AudioMapping.Silence && (global?.Python==true || Array.Exists(plan,a=>a.Enabled && a.Python)) && !File.Exists(python))
                throw new IOException("Choose an interpreter in Settings → Python setup.");
        }
        var token=stop.Token;
        IProgress<ExportProgress> progress=new Progress<ExportProgress>(s=>{
            if(exporting==stop && writer.PrimaryWave==null && !token.IsCancellationRequested)ShowStage(s);
        });
        ExportFile.Text=restored?"Saved audio restoration":"Replacement WAV";
        await Task.Run(()=>restored
            ?writer.Sections(video,input,plan,python,AudioAction.Extract,dest,0,duration,offset,progress.Report,token,global,levels,forMp4:true)
            :writer.AlignPrimary(input,dest,offset,duration,progress.Report,token),token);
        token.ThrowIfCancellationRequested();
        writer.PrimaryWave=dest;
    }
}
