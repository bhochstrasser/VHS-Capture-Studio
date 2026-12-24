using System.Windows.Controls.Primitives;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private FrameSize sourceFrame;
    private Restoration recordingLook=new();
    private Restoration? rangeLook;
    private bool lookOff, restoring, wholeTape, changingLook, originalPreview;
    private string? appliedVideo, appliedAudio;
    private readonly DispatcherTimer filterTimer=new(){Interval=TimeSpan.FromMilliseconds(110)};
    private readonly DispatcherTimer peakTimer=new(){Interval=TimeSpan.FromMilliseconds(100)};
    private readonly List<Slider> adjustments=new();
    private string LookPath=>Path.ChangeExtension(ProjectPath,"restore.json");
    private static string PresetPath=>Path.Combine(App.Home,"RestorationPresets.json");
    private Cut DraftCut()=>new(CutName.Text,pointIn,pointOut){Custom=rangeLook,Bypass=lookOff};
    private Restoration EffectiveLook=>lookOff?new():rangeLook??recordingLook;
    private bool CanAdjust=>wholeTape || RestoreMode.SelectedIndex==1;

    private static readonly string[] MappingNames =
        ["Original stereo", "Mono · Left to both", "Mono · Right to both", "Mono · Mix both equally", "Swap left and right"];

    private void SetupRestoration()
    {
        EdgeChoice.ItemsSource=new[]{"Crop only","Crop and maintain aspect ratio","Mask edges"};
        EdgeChoice.SelectedIndex=(int)EdgeMode.Mask;
        EdgeChoice.SelectionChanged+=(_,_)=>QueueLook();
        RestoreMode.ItemsSource=new[]{"Use recording settings","Custom settings","Disable restoration"};
        RestoreMode.SelectionChanged+=(_,_)=>{if(restoring && !changingLook) ModeChanged();};
        AddControl(VideoSliders,"Brightness",-50,50);
        AddControl(VideoSliders,"Contrast",-100,100);
        AddControl(VideoSliders,"Saturation",-100,100);
        AddControl(VideoSliders,"Gamma",.5,2,.05,1);
        AddControl(VideoSliders,"Hue",-180,180);
        AddControl(VideoSliders,"Sharpen",0,10);
        AddControl(VideoSliders,"Denoise",0,10);
        foreach(string edge in new[]{"Left","Right","Top","Bottom"})AddControl(CropSliders,edge,0,48,2);
        AddControl(GainSliders,"Gain (dB)",-20,12,.5);
        ChannelChoice.ItemsSource=MappingNames;
        ChannelChoice.SelectedIndex=0;
        ChannelChoice.SelectionChanged+=(_,_)=>QueueLook();
        LimitPeaks.Click+=(_,_)=>QueueLook();
        filterTimer.Tick+=(_,_)=>PreviewLook();
        peakTimer.Tick+=(_,_)=>movie?.ReadPeaks();
        PresetList.SelectionChanged+=(_,_)=>{if(PresetList.SelectedItem is string name)PresetName.Text=name;};
    }

    private void AddControl(Panel parent,string title,double min,double max,double step=1,double neutral=0)
    {
        var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
        var label=new TextBlock{Text=title,Width=78,FontSize=13,VerticalAlignment=VerticalAlignment.Center};
        var reset=new Button{Content="↺",ToolTip="Reset "+title,Padding=new Thickness(4,2,4,2),Width=25};
        var value=new TextBlock{Width=44,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
        var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=step,SmallChange=step,LargeChange=step*2,
            IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,Value=neutral};
        AutomationProperties.SetName(slider,title);
        AutomationProperties.SetName(reset,"Reset "+title);
        RepeatButton Step(int direction)
        {
            string hint=(direction<0?"Decrease ":"Increase ")+title+" by "+step;
            var button=new RepeatButton{Content=direction<0?"−":"+",ToolTip=hint,Style=(Style)FindResource("Adjust")};
            AutomationProperties.SetName(button,hint);
            button.Click+=(_,_)=>slider.Value=Math.Clamp(Math.Round(slider.Value+direction*step,4),min,max);
            return button;
        }
        var less=Step(-1);
        var more=Step(1);
        DockPanel.SetDock(more,Dock.Right);
        void Update()
        {
            value.Text=slider.Value.ToString(step==.05?"0.00":step==.5?"0.0":"0");
            less.IsEnabled=slider.Value>min;
            more.IsEnabled=slider.Value<max;
        }
        slider.ValueChanged+=(_,_)=>{Update();QueueLook();};
        reset.Click+=(_,_)=>slider.Value=neutral;
        Update();
        DockPanel.SetDock(reset,Dock.Right);
        DockPanel.SetDock(value,Dock.Right);
        row.Children.Add(label);
        row.Children.Add(reset);
        row.Children.Add(value);
        row.Children.Add(less);
        row.Children.Add(more);
        row.Children.Add(slider);
        parent.Children.Add(row);
        adjustments.Add(slider);
    }

    private Restoration ControlsLook()
    {
        int Int(int i)=>(int)Math.Round(adjustments[i].Value);
        return new(Int(0),Int(1),Int(2),Math.Round(adjustments[3].Value,2),Int(4),Int(5),Int(6),
            Int(7),Int(8),Int(9),Int(10),Math.Round(adjustments[11].Value,1),LimitPeaks.IsChecked==true,(EdgeMode)EdgeChoice.SelectedIndex,
            (AudioMapping)ChannelChoice.SelectedIndex);
    }
    private void FillLook(Restoration r)
    {
        if(wholeTape)r=r with{Gain=recordingLook.Gain,Limiter=recordingLook.Limiter,Mapping=recordingLook.Mapping};
        changingLook=true;
        double[] values=[r.Brightness,r.Contrast,r.Saturation,r.Gamma,r.Hue,r.Sharpness,r.Noise,
            r.Left,r.Right,r.Top,r.Bottom,r.Gain];
        for(int i=0;i<values.Length;i++)adjustments[i].Value=values[i];
        EdgeChoice.SelectedIndex=(int)r.Edge;
        ChannelChoice.SelectedIndex=(int)r.Mapping;
        LimitPeaks.IsChecked=r.Limiter;
        changingLook=false;
    }

    private void DescribeLook()
    {
        string scope=lookOff?"Disabled":rangeLook!=null?"Custom":"Recording";
        var r=EffectiveLook;
        bool video=(r with{Gain=0,Limiter=false,Mapping=AudioMapping.Original,Edge=EdgeMode.Mask})!=new Restoration();
        string state=!video && r.Audio()==""?"Neutral":(video?"Video adjusted":"Video neutral")+
            $"  ·  {r.Gain:+0.0;-0.0;0.0} dB"+(r.Limiter?"  ·  Limited":"");
        if(r.Mapping!=AudioMapping.Original)state+="  ·  "+MappingNames[(int)r.Mapping];
        LookSummary.Text=$"{scope}  ·  {state}\nMP4 applies restoration. MKV keeps the source.";
    }
    private void LoadLookDraft(Cut? cut)
    {
        rangeLook=cut?.Custom;
        lookOff=cut?.Bypass==true;
        PreviewLook();
    }
    private void OpenRestore(object sender,RoutedEventArgs e)
    {
        if(!movieReady || editReadFailed || exporting!=null)return;
        wholeTape=sender==RecordingLook;
        RangeLevels.Visibility=wholeTape?Visibility.Collapsed:Visibility.Visible;
        restoring=true;
        changingLook=true;
        RestoreTitle.Text=wholeTape?"Recording defaults":"Range  ·  "+CutName.Text;
        RestoreTitle.ToolTip=RestoreTitle.Text;
        RestoreMode.Visibility=wholeTape?Visibility.Collapsed:Visibility.Visible;
        RestoreMode.SelectedIndex=lookOff?2:rangeLook!=null?1:0;
        FillLook(wholeTape?recordingLook:rangeLook??recordingLook);
        ModeChanged();
        try { RefreshPresets(); }
        catch(Exception ex){PresetList.ItemsSource=null;Notify(ex.Message);}
        UpdateInfoPanel();
        ScanScope.SelectedIndex=wholeTape?0:1;
        RestoreScroll.ScrollToTop();

        PlayerPage.Focus();
    }

    private void ModeChanged()
    {
        RestoreControls.Visibility=PresetBox.Visibility=CanAdjust?Visibility.Visible:Visibility.Collapsed;
        RestoreHelp.Text=wholeTape?"Applies to all ranges that use recording settings.":
            RestoreMode.SelectedIndex switch
            {
                0=>"Uses the current recording defaults and follows future changes.",
                1=>"Changes apply only to this range.",
                _=>"Skips video and audio adjustments. MP4 still deinterlaces interlaced footage."
            };
        if(!wholeTape && (selectedRange<0 || draftChanged))
            RestoreHelp.Text+=" After Apply, save this range in the editor.";
        originalPreview=false;
        PreviewLook();
    }
    private Restoration CurrentLook()=>CanAdjust?ControlsLook():RestoreMode.SelectedIndex==0?recordingLook:new();
    private void QueueLook()
    {
        if(!restoring || changingLook)return;
        originalPreview=false;
        if(!filterTimer.IsEnabled)filterTimer.Start();
    }
    private void CompareRestore(object sender,RoutedEventArgs e)
    {
        originalPreview=!originalPreview;
        PreviewLook();
    }
    private void NeutralRestore(object sender,RoutedEventArgs e)
    {
        if(!CanAdjust)RestoreMode.SelectedIndex=1;
        FillLook(new());
        originalPreview=false;
        PreviewLook();
    }
    private void PreviewLook()
    {
        filterTimer.Stop();
        if(movie==null || !movieReady)return;
        var r=audioToolsActive?new Restoration():restoring?(originalPreview?new Restoration():CurrentLook()):editing?EffectiveLook:new();
        CompareLook.Content=originalPreview?"Show restored":"Show original";
        var intended=restoring?CurrentLook():r;
        bool trimmed=intended.Left+intended.Right+intended.Top+intended.Bottom>0;
        bool valid=true;
        string video;
        try
        {
            EdgeHelp.Text=intended.Edge switch
            {
                EdgeMode.Mask=>"Black out the selected edges. Keep the full frame size.",
                EdgeMode.Maintain=>"Trim extra pixels evenly where possible to retain the original display shape.",
                _=>"Remove just the specified pixels. The display shape may change."
            };
            if(sourceFrame.Known)
            {
                var edges=Edges.Resolve(intended,sourceFrame);
                OutputGeometry.Text="MP4 output   "+edges.Output.Label;
                if(trimmed && intended.Edge==EdgeMode.Maintain)
                    EdgeHelp.Text+=$" Total trim L {edges.X}, R {sourceFrame.Width-edges.X-edges.W}, T {edges.Y}, B {sourceFrame.Height-edges.Y-edges.H}.";
            }
            else OutputGeometry.Text="MP4 dimensions unavailable until FFprobe reads the source.";
            video=r.Video(sourceFrame);
        }
        catch(InvalidDataException ex)
        {
            valid=false;
            OutputGeometry.Text=sourceFrame.Known?ex.Message:"Aspect-preserving crop requires FFprobe dimensions.";
            video="";
        }
        ApplyLook.IsEnabled=valid && (!trimmed || sourceFrame.Known || intended.Edge!=EdgeMode.Maintain);
        string audio=AudioText.Text=="No audio stream" ? "" : r.Audio(meter:true);
        bool refresh=video!=(appliedVideo??"");
        if(refresh)movie.Send("vf","set",video.Length==0?"":"@vcs:lavfi=["+video+"]");
        if(audio!=(appliedAudio??""))
        {
            ReceivePeaks(default);
            movie.Send("af","set",audio.Length==0?"":"@vcs:lavfi=["+audio+"]");
        }
        appliedVideo=video;
        appliedAudio=audio;
        if(refresh && paused && !atEnd && !dragging)movie.Send(Transport.Seek(position,true));
    }

    private readonly PeakMeter playbackLeft = new(), playbackRight = new();

    private void ReceivePeaks(JsonElement message)
    {
        long now = Environment.TickCount64;
        bool reset = message.ValueKind == JsonValueKind.Undefined;
        void Channel(int channel, PeakMeter meter, LevelBar panel, LevelBar transport, TextBlock text, string label)
        {
            double db=0;
            bool ok=message.ValueKind==JsonValueKind.Object && message.TryGetProperty("data",out var data) &&
                data.ValueKind==JsonValueKind.Object && data.TryGetProperty($"lavfi.astats.{channel}.Peak_level",out var v) &&
                double.TryParse(v.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out db) && double.IsFinite(db);
            if (reset) meter.Clear();
            else meter.UpdateDb(ok ? db : -60, now);
            panel.Set(meter);
            transport.Set(meter);
            text.Text=label+"  "+(ok?db.ToString("0.0"):"—");
        }
        Channel(1, playbackLeft, PeakL, TransportPeakL, PeakLeft, "L");
        Channel(2, playbackRight, PeakR, TransportPeakR, PeakRight, "R");
    }

    private bool ConfirmRestoreDiscard()
    {
        bool dirty=wholeTape?ControlsLook()!=recordingLook:
            (RestoreMode.SelectedIndex==2)!=lookOff || (RestoreMode.SelectedIndex==1?ControlsLook():null)!=rangeLook;
        return !dirty || MessageBox.Show(this,"Discard unapplied restoration changes?","Restoration",
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    private void ResetRestoration()
    {
        restoring=originalPreview=lookOff=false;
        recordingLook=new();
        rangeLook=null;
        RestorePanel.Visibility=Visibility.Collapsed;
        PreviewLook();
    }
    private void ReturnToRanges()
    {
        restoring=originalPreview=false;
        PreviewLook();
        UpdateInfoPanel();
        RenderRange();
        PlayerPage.Focus();
    }
    private void CancelRestore(object sender,RoutedEventArgs e)=>ReturnToRanges();
    private void ApplyRestore(object sender,RoutedEventArgs e)
    {
        try
        {
            var candidate=CurrentLook();
            if(sourceFrame.Known)Edges.Resolve(candidate,sourceFrame);
            candidate.Video(sourceFrame);
            Edits.CheckSource(movieClip!);
            if(wholeTape)
            {
                var r=ControlsLook();
                Restoration.Save(LookPath,new(){{"Recording",r}});
                recordingLook=r;
                EditStatus.Text="Recording settings saved.";
            }
            else
            {
                var updated=DraftCut() with {Custom=CanAdjust?ControlsLook():null,Bypass=RestoreMode.SelectedIndex==2};
                if(updated!=DraftCut())
                {
                    if(selectedRange>=0 && !draftChanged)
                    {
                        var list=new List<Cut>(cuts);
                        list[selectedRange]=updated;
                        Edits.Validate(list,length);
                        Edits.Save(ProjectPath,list);
                        history.Remember(Snapshot());
                        loadingRange=true;
                        cuts=list;
                        RangeList.ItemsSource=cuts;
                        LoadRange(selectedRange);
                        EditStatus.Text="Range settings saved.";
                    }
                    else
                    {
                        history.Remember(Snapshot());
                        rangeLook=updated.Custom;
                        lookOff=updated.Bypass;
                        draftChanged=true;
                        EditStatus.Text="Save the range to keep its restoration settings.";
                    }
                }
            }
            ReturnToRanges();
        }
        catch(Exception ex){Notify(ex.Message);}
    }

    private void RefreshPresets(string? name=null)
    {
        PresetList.ItemsSource=Restoration.Read(PresetPath).Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        PresetList.SelectedItem=name;
        PresetName.Text=name??"";
    }
    private void SaveLook(object sender,RoutedEventArgs e)
    {
        string name=PresetName.Text.Trim();
        if(name==""){Notify("Enter a preset name.");return;}
        try
        {
            var data=Restoration.Read(PresetPath);
            if(data.ContainsKey(name) && MessageBox.Show(this,"Replace preset "+name+"?","Save preset",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            data.Remove(name);
            data[name]=ControlsLook();
            Restoration.Save(PresetPath,data);
            RefreshPresets(name);
        }
        catch(Exception ex){Notify(ex.Message);}
    }
    private void LoadLook(object sender,RoutedEventArgs e)
    {
        if(PresetList.SelectedItem is not string name){Notify("Choose a preset first.");return;}
        try
        {
            FillLook(Restoration.Read(PresetPath)[name]);
            originalPreview=false;
            PreviewLook();
        }
        catch(Exception ex){Notify(ex.Message);}
    }
}
