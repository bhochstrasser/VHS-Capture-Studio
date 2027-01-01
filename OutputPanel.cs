using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Studio;

public partial class MainWindow
{
    private static string OutputFilePath=>Path.Combine(App.Home,"OutputPresets.json");
    private OutputKind CurrentKind=>ExportFormat.SelectedIndex<=0?OutputKind.Working:
        ExportFormat.SelectedIndex%2==1?OutputKind.Nvidia:OutputKind.Software;
    private VideoCodec CurrentCodec=>(VideoCodec)(Math.Max(0,ExportFormat.SelectedIndex-1)/2);
    private bool outputReady;

    private void SetupOutput()
    {
        ExportFormat.ItemsSource=new[]{"Lossless MKV · FFV1 / PCM","AV1 MP4 · NVIDIA / AAC","AV1 MP4 · CPU / AAC",
            "H.264 MP4 · NVIDIA / AAC","H.264 MP4 · CPU / AAC","H.265 HEVC MP4 · NVIDIA / AAC","H.265 HEVC MP4 · CPU / AAC"};
        ScanChoice.ItemsSource=new[]{"Auto · follow source flags","Force · field rate (59.94 / 50p)","Force · frame rate (29.97 / 25p)"};
        ExportFormat.SelectionChanged+=(_,_)=>SetFormat();
        foreach(var box in new[]{SpeedChoice,RateChoice,ScanChoice})
            box.SelectionChanged+=(_,_)=>RefreshOutput();
        foreach(var box in new[]{QualityValue,VideoRate,AudioRate})
            box.TextChanged+=(_,_)=>RefreshOutput();
        Mp4Primary.ItemsSource=new[]{"Original + saved video edits","Replacement WAV · as supplied","Restored · saved audio sections"};
        Mp4Primary.SelectedIndex=0;
        Mp4Primary.SelectionChanged+=(_,_)=>RefreshOutput();
        KeepOriginalMp4.Checked+=(_,_)=>RefreshOutput();
        KeepOriginalMp4.Unchecked+=(_,_)=>RefreshOutput();
        OutputList.SelectionChanged+=(_,_)=>OutputTitle.Text=OutputList.SelectedItem as string??"";
        try {ListOutputProfiles();}
        catch(Exception ex){App.Log(ex.ToString());OutputList.ToolTip=ex.Message;}
        ExportFormat.SelectedIndex=0;
    }

    private void SetFormat(bool reset=false)
    {
        int rate=RateChoice.SelectedIndex;
        int speed=SpeedChoice.SelectedIndex;
        bool sameEncoderFamily=SpeedChoice.Items.Count==(CurrentKind==OutputKind.Nvidia?7:CurrentCodec==VideoCodec.Av1?12:9);
        bool initialize=reset || !outputReady;
        outputReady=false;
        bool gpu=CurrentKind==OutputKind.Nvidia;
        bool av1=CurrentCodec==VideoCodec.Av1;
        bool mp4=CurrentKind!=OutputKind.Working;
        Mp4Options.Visibility=FinishBox.Visibility=PreferGpu.Visibility=mp4?Visibility.Visible:Visibility.Collapsed;
        UpdateFadeSummary();
        SpeedChoice.ItemsSource=gpu?Enumerable.Range(1,7).Select(i=>"P"+i+(i==1?" · fastest":i==7?" · highest quality":"")).ToArray():
            av1?Enumerable.Range(1,12).Select(i=>"SVT "+i+(i==1?" · slowest":i==12?" · fastest":"")).ToArray():OutputSettings.CpuSpeeds;
        RateChoice.ItemsSource=new[]{gpu?"Constant quality · CQ":"Constant quality · CRF","Target bitrate · VBR"};
        SpeedChoice.SelectedIndex=!initialize && sameEncoderFamily?speed:(!gpu && av1?6:5);
        RateChoice.SelectedIndex=initialize?0:rate;
        if(initialize)
        {
            ScanChoice.SelectedIndex=0;
            QualityValue.Text="24";
            VideoRate.Text="5000";
            AudioRate.Text="192";
        }
        OutputTitle.Text="";
        OutputList.SelectedIndex=-1;
        outputReady=true;
        RefreshOutput();
    }

    private void ResetOutput(object sender,RoutedEventArgs e)
    {
        Mp4Primary.SelectedIndex=0;
        SetFormat(true);
        PreferGpu.IsChecked=true;
    }

    private OutputSettings ReadOutput()
    {
        static int Number(string text,string label)=>int.TryParse(text,out int n) && n>0?n:
            throw new InvalidDataException("Enter a positive whole number for "+label+".");
        var options=new OutputSettings(CurrentCodec,SpeedChoice.SelectedIndex+1,
            RateChoice.SelectedIndex==0?Number(QualityValue.Text,"quality"):24,
            RateChoice.SelectedIndex==1?Number(VideoRate.Text,"video bitrate"):0,
            Number(AudioRate.Text,"AAC bitrate"),(ScanMode)ScanChoice.SelectedIndex);
        options.Validate(CurrentKind);
        return options;
    }

    private void RefreshOutput()
    {
        if(!outputReady)return;
        if(CurrentKind==OutputKind.Working)
        {
            EncodeSummary.Text="Source cadence · no restoration or finishing";
            return;
        }
        bool quality=RateChoice.SelectedIndex==0;
        QualityRow.Visibility=quality?Visibility.Visible:Visibility.Collapsed;
        BitrateRow.Visibility=quality?Visibility.Collapsed:Visibility.Visible;
        OutputHint.Text="";
        try
        {
            var s=ReadOutput();
            bool gpu=CurrentKind==OutputKind.Nvidia;
            string speed=SpeedChoice.SelectedItem?.ToString()?.Split(" · ")[0]??"";
            string rate=quality?(gpu?"CQ ":"CRF ")+s.Quality:s.TargetKbps+" kbps";
            string scan=s.Scan switch {ScanMode.Auto=>"Auto",ScanMode.Field=>"Field rate",_=>"Frame rate"};
            bool audio=AudioText.Text!="No audio stream";
            EncodeSummary.Text=$"{speed}  ·  {rate}  ·  {scan}"+(audio?$"  ·  AAC {s.AudioKbps}k"+(KeepOriginalMp4.IsChecked==true?" × 2":""):"  ·  Silent");
            if(audio)
            {
                string wav=waveFile==null?"choose WAV in Audio Tools":waveFile.Name+" · "+WaveOffset.Text+" ms";
                EncodeSummary.Text+="\nPrimary · "+(Mp4Primary.SelectedIndex switch {
                    1=>"WAV · "+wav,
                    2=>"Saved restoration · "+(SectionBase.SelectedIndex==1?wav:"original recording"),
                    _=>"Original + saved video edits"});
            }
            OutputHint.Text=s.Scan switch{
                ScanMode.Auto=>"Interlaced NTSC → 59.94p. Progressive stays progressive.",
                ScanMode.Field=>"Force full motion on interlaced video (NTSC 59.94p, PAL 50p).",
                _=>"Force single rate on interlaced video (NTSC 29.97p, PAL 25p)."};
            if(quality)OutputHint.Text+="\nLower quality numbers retain more detail. Size varies with footage.";
            else
            {
                string Size(double seconds)
                {
                    double mib=s.EstimatedMiB(seconds,audio)+(audio && KeepOriginalMp4.IsChecked==true?s.AudioKbps*1000d*seconds/(8*1024*1024):0);
                    return mib>=1024?$"{mib/1024:F2} GiB":$"{mib:F1} MiB";
                }
                double Duration(Cut c)=>c.End-c.Start;
                var checkedCuts=Included();
                OutputHint.Text+="\nApproximate sizes at target bitrate";
                if(selectedRange>=0 && selectedRange<cuts.Count)OutputHint.Text+="\nSelected  "+Size(Duration(cuts[selectedRange]));
                if(cuts.Count>0)OutputHint.Text+="\nAll  "+Size(cuts.Sum(Duration));
                if(checkedCuts.Length>1)OutputHint.Text+="\nJoined  "+Size(checkedCuts.Sum(Duration));
                if(cuts.Count==0)OutputHint.Text+="\nAdd a range for an estimate.";
            }
        }
        catch(InvalidDataException ex){EncodeSummary.Text=ex.Message;}
    }

    private void ListOutputProfiles(string? name=null)
    {
        OutputList.ItemsSource=OutputProfile.Read(OutputFilePath).Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        OutputList.SelectedItem=name;
    }

    private void SaveOutput(object sender,RoutedEventArgs e)
    {
        try
        {
            string name=OutputTitle.Text.Trim();
            if(name=="")throw new InvalidDataException("Enter an MP4 preset name.");
            var profile=new OutputProfile(CurrentKind,ReadOutput(),PreferGpu.IsChecked==true);
            var all=OutputProfile.Read(OutputFilePath);
            if(all.ContainsKey(name) && MessageBox.Show(this,"Replace "+name+"?","Save MP4 preset",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            all.Remove(name);
            all.Add(name,profile);
            OutputProfile.Write(OutputFilePath,all);
            ListOutputProfiles(name);
        }
        catch(Exception ex){Notify(ex.Message);}
    }

    private void LoadOutput(object sender,RoutedEventArgs e)
    {
        try
        {
            if(OutputList.SelectedItem is not string name)throw new InvalidDataException("Choose an MP4 preset first.");
            var p=OutputProfile.Read(OutputFilePath)[name];
            var s=p.Settings;
            ExportFormat.SelectedIndex=2*(int)s.Codec+(int)p.Kind;
            SpeedChoice.SelectedIndex=s.Speed-1;
            QualityValue.Text=s.Quality.ToString();
            VideoRate.Text=(s.TargetKbps==0?5000:s.TargetKbps).ToString();
            AudioRate.Text=s.AudioKbps.ToString();
            RateChoice.SelectedIndex=s.TargetKbps==0?0:1;
            ScanChoice.SelectedIndex=(int)s.Scan;
            PreferGpu.IsChecked=p.Nvdec;
            OutputList.SelectedItem=name;
            OutputTitle.Text=name;
        }
        catch(Exception ex){Notify(ex.Message);}
    }
}
