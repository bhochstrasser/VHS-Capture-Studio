using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private bool loadingCleanup;
    private bool OnReplacement=>CleanTarget.SelectedIndex==0;
    private AudioCleanup CleanupSettings=>new(
        CleanHigh.SelectedItem is int high?high:0,CleanLow.SelectedItem is int low?low:0,
        CleanHum.SelectedItem is int hum?hum:0,CleanNoise.SelectedItem is int noise?noise:0,
        CleanThump.IsChecked==true,CleanSpeech.IsChecked==true,CleanCompress.IsChecked==true,CleanClicks.IsChecked==true);
    private bool FilterReplacement=>OnReplacement && CleanupSettings.Active;

    private void SetupCleanup()
    {
        CleanTarget.ItemsSource=new[]{"Replacement WAV","Source extraction"};
        CleanTarget.SelectedIndex=0;
        CleanPreset.ItemsSource=AudioCleanup.Presets.Select(p=>p.Name).Append("Custom").ToArray();
        void Changed()
        {
            if(loadingCleanup)return;
            CleanPreset.SelectedIndex=AudioCleanup.Presets.Length;
            Refresh();
        }
        void Refresh()
        {
            StopWave();
            CleanReading.Text="";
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
        Choices(CleanNoise,4,6,8,10,12,16,20);
        foreach(var item in new[]{CleanThump,CleanSpeech,CleanCompress,CleanClicks})
        {
            item.Checked+=(_,_)=>Changed();
            item.Unchecked+=(_,_)=>Changed();
        }
        CleanTarget.SelectionChanged+=(_,_)=>Refresh();
        CleanPreset.SelectionChanged+=(_,_)=>{
            int i=CleanPreset.SelectedIndex;
            if(i<0 || i>=AudioCleanup.Presets.Length)return;
            loadingCleanup=true;
            var settings=AudioCleanup.Presets[i].Settings;
            void Set(ComboBox box,int value)=>box.SelectedIndex=value==0?0:box.Items.IndexOf(value);
            Set(CleanHigh,settings.High);
            Set(CleanLow,settings.Low);
            Set(CleanHum,settings.Hum);
            Set(CleanNoise,settings.Noise);
            CleanThump.IsChecked=settings.Projector;
            CleanSpeech.IsChecked=settings.Speech;
            CleanCompress.IsChecked=settings.Compress;
            CleanClicks.IsChecked=settings.Clicks;
            loadingCleanup=false;
            Refresh();
        };
        CleanPreset.SelectedIndex=0;
    }

    private void CleanupState(bool ready)
    {
        bool active=CleanupSettings.Active;
        CleanupBox.IsEnabled=!wavePending;
        CleanSummary.Text=active?(OnReplacement?"Replacement only · ":"Extract WAV only · ")+CleanPreset.SelectedItem:"";
        CleanSummary.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        ListenSource.Visibility=OnReplacement?Visibility.Collapsed:Visibility.Visible;
        SaveClean.Visibility=OnReplacement?Visibility.Visible:Visibility.Collapsed;
        ListenSource.IsEnabled=ExtractWave.IsEnabled;
        SaveClean.IsEnabled=ready && waveFile!=null && active;
        MeasureClean.IsEnabled=OnReplacement?ready && waveFile!=null:ExtractWave.IsEnabled;
        MeasureClean.Content=OnReplacement?"Measure WAV loudness":"Measure source loudness";
        ExtractWave.Content=active && !OnReplacement?"Extract filtered WAV…":"Extract WAV…";
    }
}
