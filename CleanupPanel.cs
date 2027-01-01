using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private bool loadingCleanup;
    private (int Scope,int Range,string Name,double In,double Out)? cleanupScopeKey;
    private AudioCleanup? lastSavedCleanup;
    private AudioCleanup SavedCleanup=>(EqRange?EffectiveLook:recordingLook).Cleanup??new AudioCleanup();
    private bool CleanupReady=>audioToolsActive&&movieReady&&!editReadFailed&&sourceSound is {Rate:>0}&&
        exporting==null&&!wavePending&&!wavePlaying&&(!EqRange||EqRangeReady);
    private bool OnReplacement=>CleanTarget.SelectedIndex==0;
    private AudioCleanup CleanupSettings=>new(
        CleanHigh.SelectedItem is int high?high:0,CleanLow.SelectedItem is int low?low:0,
        CleanHum.SelectedItem is int hum?hum:0,CleanNoise.SelectedItem is int noise?noise:0,
        CleanThump.IsChecked==true,CleanSpeech.IsChecked==true,CleanCompress.IsChecked==true,CleanClicks.IsChecked==true,
        CleanFloor.SelectedItem is int floor?floor:-45,CleanSmooth.SelectedItem is int smooth?smooth:0,CleanTrack.IsChecked==true);
    private bool FilterReplacement=>OnReplacement && CleanupSettings.Active;

    private void SetupCleanup()
    {
        CleanTarget.ItemsSource=new[]{"Replacement WAV","Source extraction"};
        CleanTarget.SelectedIndex=0;
        CleanEditScope.ItemsSource=new[]{"Recording defaults","Selected range"};
        CleanEditScope.SelectedIndex=0;
        CleanEditScope.SelectionChanged+=(_,_)=>{
            if(!loadingCleanup&&EqScope.Items.Count>0&&CleanEditScope.SelectedIndex>=0)
                EqScope.SelectedIndex=CleanEditScope.SelectedIndex;
        };
        CleanPreset.ItemsSource=AudioCleanup.Presets.Select(p=>p.Name).Append("Custom").ToArray();
        void Changed()
        {
            if(loadingCleanup)return;
            CleanPreset.SelectedIndex=AudioCleanup.Presets.Length;
            NoiseControlState();
            Refresh();
        }
        void Refresh()
        {
            StopWave();
            CleanReading.Text=DraftPreviewStatus.Text="";
            SoundState();
        }
        void Choices(ComboBox box,params int[] values)
        {
            box.ItemsSource=new object[]{"Off"}.Concat(values.Cast<object>()).ToArray();
            box.SelectedIndex=0;
            box.SelectionChanged+=(_,_)=>Changed();
        }
        Choices(CleanHigh,35,50,60,70,80,90,100,120,150,180,200);
        Choices(CleanLow,4000,6000,8000,10000,12000,14000,16000);
        Choices(CleanHum,50,60);
        Choices(CleanNoise,4,6,8,10,12,16,18,20,24);
        CleanFloor.ItemsSource=Enumerable.Range(-80,61).ToArray();
        CleanFloor.SelectedItem=-45;
        CleanSmooth.ItemsSource=Enumerable.Range(0,51).ToArray();
        CleanSmooth.SelectedItem=0;
        CleanFloor.SelectionChanged+=(_,_)=>Changed();
        CleanSmooth.SelectionChanged+=(_,_)=>Changed();
        foreach(var item in new[]{CleanThump,CleanSpeech,CleanCompress,CleanClicks,CleanTrack})
        {
            item.Checked+=(_,_)=>Changed();
            item.Unchecked+=(_,_)=>Changed();
        }
        CleanTarget.SelectionChanged+=(_,_)=>Refresh();
        CleanPreset.SelectionChanged+=(_,_)=>{
            int i=CleanPreset.SelectedIndex;
            if(i<0 || i>=AudioCleanup.Presets.Length)return;
            if(loadingCleanup)return;
            FillCleanup(AudioCleanup.Presets[i].Settings);
            Refresh();
        };
        CleanPreset.SelectedIndex=0;
    }

    private void FillCleanup(AudioCleanup settings)
    {
        loadingCleanup=true;
        void Set(ComboBox box,int value)=>box.SelectedIndex=value==0?0:Math.Max(0,box.Items.IndexOf(value));
        Set(CleanHigh,settings.High);Set(CleanLow,settings.Low);Set(CleanHum,settings.Hum);Set(CleanNoise,settings.Noise);
        CleanFloor.SelectedItem=settings.NoiseFloor;CleanSmooth.SelectedItem=settings.NoiseSmooth;CleanTrack.IsChecked=settings.TrackNoise;
        CleanThump.IsChecked=settings.Projector;CleanSpeech.IsChecked=settings.Speech;
        CleanCompress.IsChecked=settings.Compress;CleanClicks.IsChecked=settings.Clicks;
        int preset=Array.FindIndex(AudioCleanup.Presets,p=>p.Settings==settings);
        CleanPreset.SelectedIndex=preset<0?AudioCleanup.Presets.Length:preset;
        loadingCleanup=false;
        NoiseControlState();
    }

    private void SyncCleanupScope(bool force=false)
    {
        var key=EqRange?(1,selectedRange,CutName.Text,pointIn,pointOut):(0,-1,"",0d,0d);
        bool reload=force||cleanupScopeKey!=key||lastSavedCleanup!=SavedCleanup;
        loadingCleanup=true;CleanEditScope.SelectedIndex=EqRange?1:0;loadingCleanup=false;
        if(reload)
        {
            cleanupScopeKey=key;lastSavedCleanup=SavedCleanup;
            // Section filters share these controls. Automatic scope changes must preserve the draft.
            if(!force && (SectionMode.SelectedIndex==7 || extraModes.Contains("ffmpeg")))
            {
                RefreshEditCleanup();
                return;
            }
            FillCleanup(SavedCleanup);
            CleanEditStatus.Text="Saved cleanup loaded.";
            DraftPreviewStatus.Text="";
        }
        RefreshEditCleanup();
    }

    private void RefreshEditCleanup()
    {
        var saved=SavedCleanup;var draft=CleanupSettings;
        string scope=EqRange?(lookOff?"Disabled":rangeLook==null?"Inherited":"Range override"):"Recording defaults";
        CleanSavedSummary.Text=(EqRange&&!EqRangeReady?"Save/select a video range first.":scope+" · Saved: "+saved.Label)+
            "\n"+MappingNames[(int)(EqRange?EffectiveLook:recordingLook).Mapping]+
            (EqRange&&RangeMappingInherited?" (recording)":"")+
            ((EqRange?EffectiveLook:recordingLook).Mapping==AudioMapping.Silence?" · cleanup bypassed":"");
        ApplyCleanup.IsEnabled=false;
        RevertCleanup.IsEnabled=CleanupReady&&draft!=saved;
        CleanEditScope.IsEnabled=exporting==null&&!wavePending&&!wavePlaying;
        if(!CleanupReady)return;
        try
        {
            _=draft.Chain(EqRate,preserveTimestamp:true);
            ApplyCleanup.IsEnabled=draft!=saved;
            CleanEditStatus.Text=draft!=saved?"Draft · Apply cleanup to save for MP4.":"Saved · A/B and MP4 exports.";
        }
        catch(Exception ex){CleanEditStatus.Text=ex.Message;}
    }

    private void RevertEditCleanup(object sender,RoutedEventArgs e)
    {
        StopWave();SyncCleanupScope(true);SoundState();
    }

    private void SaveEditCleanup(object sender,RoutedEventArgs e)
    {
        if(!ApplyCleanup.IsEnabled||movieClip==null)return;
        try
        {
            Edits.CheckSource(movieClip);
            var draft=CleanupSettings;
            _=draft.Chain(EqRate,preserveTimestamp:true);
            if(EqRange&&ReadEq()!=SavedEq)
            {CleanEditStatus.Text="Apply or revert draft EQ first, then save cleanup.";return;}
            AudioCleanup? normalized=draft==new AudioCleanup()?null:draft;
            if(EqRange)
            {
                if(!EqRangeReady)return;
                var list=new List<Cut>(cuts);
                list[selectedRange]=DraftCut() with{Custom=RangeOverrideLook with{Cleanup=normalized},Bypass=false};
                if(!CommitRanges(list,selectedRange,"Apply range cleanup"))return;
            }
            else
            {
                var candidate=recordingLook with{Cleanup=normalized};
                Restoration.Save(LookPath,new(){{"Recording",candidate}});recordingLook=candidate;
            }
            SyncCleanupScope(true);
            DescribeLook();PreviewLook();SoundState();
            CleanEditStatus.Text=EqRange?"Range cleanup saved.":"Recording cleanup saved.";
        }
        catch(Exception ex){CleanEditStatus.Text=ex.Message;}
    }

    private void NoiseControlState()
    {
        bool on=CleanupSettings.Noise>0;
        CleanFloor.IsEnabled=CleanSmooth.IsEnabled=CleanTrack.IsEnabled=on;
    }

    private void CleanupState(bool ready)
    {
        RefreshEditCleanup();
        bool active=CleanupSettings.Active;
        CleanupBox.IsEnabled=!wavePending;
        CleanSummary.Text=active?(OnReplacement?"Replacement WAV draft · ":"Extraction WAV draft · ")+CleanPreset.SelectedItem:"";
        CleanSummary.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        ListenSource.Visibility=Visibility.Visible;
        SaveClean.Visibility=OnReplacement?Visibility.Visible:Visibility.Collapsed;
        ListenSource.IsEnabled=ExtractWave.IsEnabled;
        CompareComplete.IsEnabled=ready && sourceSound is {Rate:>0,Channels:1 or 2} && movieReady && exporting==null && (!EqRange||EqRangeReady);
        SaveClean.IsEnabled=ready && waveFile!=null && active;
        MeasureClean.IsEnabled=OnReplacement?ready && waveFile!=null:ExtractWave.IsEnabled;
        MeasureClean.Content=OnReplacement?"Measure WAV loudness":"Measure source loudness";
        ExtractWave.Content=active && !OnReplacement?"Extract filtered WAV…":"Extract WAV…";
    }
}
