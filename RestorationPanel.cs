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
using System.Windows.Input;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private FrameSize sourceFrame;
    private Restoration recordingLook=new();
    private Restoration? rangeLook;
    private EqProfile? restorationEq;
    private AudioCleanup? restorationCleanup;
    private int sourceAudioRate;
    private bool lookOff, restoring, wholeTape, changingLook, originalPreview;
    private string? appliedVideo, appliedAudio;
    private long audioFilterSequence=MpvSession.AudioFilterRequestBase, pendingAudioFilter;
    private bool audioFilterRejected;
    private void ResetAudioFilterCheck()
    {
        pendingAudioFilter=0;audioFilterRejected=false;EqFilterStatus.Text="";
    }
    private void AudioFilterResponse(JsonElement message)
    {
        long id=message.GetProperty("request_id").GetInt64();
        if(id!=pendingAudioFilter)return;
        pendingAudioFilter=0;
        string error=message.TryGetProperty("error",out var value)?value.ToString():"missing reply";
        audioFilterRejected=error!="success";
        EqFilterStatus.Text=audioFilterRejected?"mpv rejected audio filters · "+error:"mpv accepted audio filter chain.";
        App.Log("mpv audio filters · "+error);
        if(audioFilterRejected)Notice(EqFilterStatus.Text);
        else if(PlayerNotice.Text.StartsWith("mpv rejected audio filters",StringComparison.Ordinal))Notice("");
    }
    private readonly DispatcherTimer filterTimer=new(){Interval=TimeSpan.FromMilliseconds(110)};
    private readonly DispatcherTimer peakTimer=new(){Interval=TimeSpan.FromMilliseconds(100)};
    private readonly Dictionary<string,Slider> adjustments=new();
    private readonly Dictionary<string,TextBox> adjustmentFields=new();
    private readonly List<TextBox> adjustmentTabOrder=new();
    private string LookPath=>Path.ChangeExtension(ProjectPath,"restore.json");
    private static string PresetPath=>Path.Combine(App.Home,"RestorationPresets.json");
    private Cut DraftCut()=>new(CutName.Text,pointIn,pointOut){Custom=rangeLook,Bypass=lookOff};
    private Restoration EffectiveLook=>lookOff?new():(rangeLook??recordingLook).ResolveMapping(recordingLook);
    // Preserve the raw range inheritance flag while editing a single field.
    private Restoration RangeOverrideLook=>lookOff?new Restoration().AsRangeOverride():rangeLook??recordingLook.AsRangeOverride();
    private bool RangeMappingInherited=>!lookOff && (rangeLook==null||rangeLook.InheritMapping);
    private bool CanAdjust=>wholeTape || RestoreMode.SelectedIndex==1;

    private static readonly string[] MappingNames =
        ["Original stereo", "Mono · Left to both", "Mono · Right to both", "Mono · Mix both equally", "Swap left and right", "Silence audio"];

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
        AddControl(VideoSliders,"Temperature",-100,100,help:"Negative: cooler / bluer. Positive: warmer / yellower.");
        AddControl(VideoSliders,"Tint",-100,100,help:"Negative: more magenta. Positive: more green; corrects magenta film fade.");
        AddControl(VideoSliders,"Hue",-180,180);
        AddControl(VideoSliders,"Sharpen",0,10);
        AddControl(VideoSliders,"Denoise",0,10);
        foreach(string edge in new[]{"Left","Right","Top","Bottom"})AddControl(CropSliders,edge,0,48,2);
        AddControl(GainSliders,"Gain (dB)",-20,12,.5);
        ChannelChoice.ItemsSource=MappingNames.Append("Use recording channel mapping").ToArray();
        ChannelChoice.SelectedIndex=0;
        ChannelChoice.SelectionChanged+=(_,_)=>QueueLook();
        LimitPeaks.Click+=(_,_)=>QueueLook();
        filterTimer.Tick+=(_,_)=>PreviewLook();
        peakTimer.Tick+=(_,_)=>movie?.ReadPeaks();
        PresetList.SelectionChanged+=(_,_)=>{if(PresetList.SelectedItem is string name)PresetName.Text=name;};
    }

    private void AddControl(Panel parent,string title,double min,double max,double step=1,double neutral=0,string? help=null)
    {
        var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
        var label=new TextBlock{Text=title,Width=87,FontSize=13,VerticalAlignment=VerticalAlignment.Center,ToolTip=help};
        var reset=new Button{Content="↺",ToolTip="Reset "+title,Padding=new Thickness(4,2,4,2),Width=25,IsTabStop=false};
        var value=new TextBox{Width=44,Height=23,Padding=new Thickness(1,0,1,0),Margin=new Thickness(3,0,3,0),
            TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
            FontSize=12,MaxLength=16,
            ToolTip=$"{title}: {min} to {max}, step {step}. Enter to commit; Tab/Shift+Tab moves to the next/previous visible value; Esc to undo typing."};
        value.SetResourceReference(Control.BackgroundProperty,"CanvasBrush");
        value.SetResourceReference(Control.ForegroundProperty,"Ink");
        value.SetResourceReference(Control.BorderBrushProperty,"ButtonBrush");
        value.SetResourceReference(TextBox.CaretBrushProperty,"Accent");
        AutomationProperties.SetName(value,title+" value");
        var slider=new Slider{Minimum=min,Maximum=max,TickFrequency=step,SmallChange=step,LargeChange=step*2,
            IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,IsTabStop=false,VerticalAlignment=VerticalAlignment.Center,Value=neutral,ToolTip=help};
        AutomationProperties.SetName(slider,title);
        AutomationProperties.SetName(reset,"Reset "+title);
        RepeatButton Step(int direction)
        {
            string hint=(direction<0?"Decrease ":"Increase ")+title+" by "+step;
            var button=new RepeatButton{Content=direction<0?"−":"+",ToolTip=hint,Style=(Style)FindResource("Adjust"),IsTabStop=false};
            AutomationProperties.SetName(button,hint);
            button.Click+=(_,_)=>slider.Value=Math.Clamp(Math.Round(slider.Value+direction*step,4),min,max);
            return button;
        }
        var less=Step(-1);
        var more=Step(1);
        DockPanel.SetDock(more,Dock.Right);
        void Update()
        {
            value.Text=RestorationValue.Format(slider.Value,step);
            less.IsEnabled=slider.Value>min;
            more.IsEnabled=slider.Value<max;
        }
        slider.ValueChanged+=(_,_)=>{Update();QueueLook();};
        reset.Click+=(_,_)=>{slider.Value=neutral;Update();};
        void Commit()
        {
            if(restoring && CanAdjust && !changingLook)CommitRestorationValue(title);
            else Update();
        }
        value.GotKeyboardFocus+=(_,_)=>value.SelectAll();
        value.PreviewMouseLeftButtonDown+=(_,e)=>
        {
            if(!value.IsKeyboardFocusWithin){value.Focus();value.SelectAll();e.Handled=true;}
        };
        value.LostKeyboardFocus+=(_,_)=>Commit();
        value.PreviewKeyDown+=(_,e)=>
        {
            if(e.Key==Key.Enter){Commit();value.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Escape){Update();value.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Tab)
            {
                var modifiers=Keyboard.Modifiers;
                bool backward=modifiers.HasFlag(ModifierKeys.Shift);
                if(modifiers==ModifierKeys.None || modifiers==ModifierKeys.Shift)
                {
                    Commit();
                    int index=adjustmentTabOrder.IndexOf(value);
                    int direction=backward?-1:1;
                    for(int i=index+direction;i>=0 && i<adjustmentTabOrder.Count;i+=direction)
                    {
                        var next=adjustmentTabOrder[i];
                        if(!next.IsVisible || !next.IsEnabled || !next.Focusable)continue;
                        if(next.Focus())
                        {
                            next.SelectAll();
                            next.BringIntoView();
                            e.Handled=true;
                            break;
                        }
                    }
                    // At either end, normal WPF focus traversal leaves the numeric fields.
                }
                else if(modifiers==ModifierKeys.Control || modifiers==(ModifierKeys.Control|ModifierKeys.Shift))
                {
                    // Optional ordinary traversal to reach intervening expanders and dropdowns.
                    Commit();
                    e.Handled=value.MoveFocus(new TraversalRequest(backward?FocusNavigationDirection.Previous:FocusNavigationDirection.Next));
                }
            }
        };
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
        adjustments.Add(title,slider);
        adjustmentFields.Add(title,value);
        adjustmentTabOrder.Add(value);
    }

    private void CommitRestorationValue(string name)
    {
        var slider=adjustments[name];
        var field=adjustmentFields[name];
        string current=RestorationValue.Format(slider.Value,slider.TickFrequency);
        if(field.Text!=current && RestorationValue.TryParse(field.Text,slider.Minimum,slider.Maximum,slider.TickFrequency,out double parsed))
            slider.Value=parsed;
        // Invalid input returns to the last valid value. Numeric inputs use the existing slider grid.
        field.Text=RestorationValue.Format(slider.Value,slider.TickFrequency);
    }

    private void CommitPendingRestorationValue()
    {
        if(!restoring || !CanAdjust || changingLook)return;
        foreach(var pair in adjustmentFields)
            if(pair.Value.IsKeyboardFocusWithin){CommitRestorationValue(pair.Key);break;}
    }

    private Restoration ControlsLook()
    {
        int Int(string name)=>(int)Math.Round(adjustments[name].Value);
        return new(Brightness:Int("Brightness"),Contrast:Int("Contrast"),Saturation:Int("Saturation"),
            Gamma:Math.Round(adjustments["Gamma"].Value,2),Hue:Int("Hue"),Sharpness:Int("Sharpen"),Noise:Int("Denoise"),
            Left:Int("Left"),Right:Int("Right"),Top:Int("Top"),Bottom:Int("Bottom"),
            Gain:Math.Round(adjustments["Gain (dB)"].Value,1),Limiter:LimitPeaks.IsChecked==true,Edge:(EdgeMode)EdgeChoice.SelectedIndex,
            Mapping:!wholeTape&&ChannelChoice.SelectedIndex==MappingNames.Length?AudioMapping.Original:(AudioMapping)ChannelChoice.SelectedIndex,
            Temperature:Int("Temperature"),Tint:Int("Tint"),Eq:restorationEq,Cleanup:restorationCleanup,
            InheritMapping:!wholeTape&&ChannelChoice.SelectedIndex==MappingNames.Length);
    }
    private void FillLook(Restoration r)
    {
        if(wholeTape)r=r with{Gain=recordingLook.Gain,Limiter=recordingLook.Limiter,Mapping=recordingLook.Mapping,Eq=recordingLook.Eq,Cleanup=recordingLook.Cleanup,InheritMapping=false};
        restorationEq=r.Eq;restorationCleanup=r.Cleanup;
        changingLook=true;
        var values=new Dictionary<string,double>
        {
            ["Brightness"]=r.Brightness,["Contrast"]=r.Contrast,["Saturation"]=r.Saturation,["Gamma"]=r.Gamma,
            ["Temperature"]=r.Temperature,["Tint"]=r.Tint,["Hue"]=r.Hue,["Sharpen"]=r.Sharpness,["Denoise"]=r.Noise,
            ["Left"]=r.Left,["Right"]=r.Right,["Top"]=r.Top,["Bottom"]=r.Bottom,["Gain (dB)"]=r.Gain
        };
        foreach(var pair in values)
        {
            var slider=adjustments[pair.Key];
            slider.Value=pair.Value;
            adjustmentFields[pair.Key].Text=RestorationValue.Format(slider.Value,slider.TickFrequency);
        }
        EdgeChoice.SelectedIndex=(int)r.Edge;
        ChannelChoice.SelectedIndex=r.InheritMapping?MappingNames.Length:(int)r.Mapping;
        LimitPeaks.IsChecked=r.Limiter;
        changingLook=false;
    }

    private void DescribeLook()
    {
        string scope=lookOff?"Disabled":rangeLook!=null?"Custom":"Recording";
        var r=EffectiveLook;
        bool video=(r with{Gain=0,Limiter=false,Mapping=AudioMapping.Original,Edge=EdgeMode.Mask,Eq=null,Cleanup=null})!=new Restoration();
        string state=!video && r.Audio()=="" && r.Cleanup?.Active!=true?"Neutral":(video?"Video adjusted":"Video neutral")+
            (r.Mapping==AudioMapping.Silence?"":$"  ·  {r.Gain:+0.0;-0.0;0.0} dB"+(r.Limiter?"  ·  Limited":""));
        if(!lookOff)
        {
            state+="  ·  "+MappingNames[(int)r.Mapping]+(rangeLook!=null&&RangeMappingInherited?" (recording)":"");
            if(r.Mapping==AudioMapping.Silence)state+="  ·  audio filters bypassed";
            else
            {
                if(r.Eq?.Active==true)state+="  ·  EQ";
                if(r.Cleanup?.Active==true)state+="  ·  "+r.Cleanup.Label;
            }
        }
        LookSummary.Text=$"{scope}  ·  {state}\nMP4 applies restoration. MKV keeps the source.";
    }
    private void LoadLookDraft(Cut? cut)
    {
        rangeLook=cut?.Custom;
        lookOff=cut?.Bypass==true;
        if(audioToolsActive)LoadEqScope();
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
        FillLook(wholeTape?recordingLook:rangeLook??recordingLook.AsRangeOverride());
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
                1=>"Changes apply only to this range. Channel mapping can follow recording defaults independently.",
                _=>"Skips video and audio adjustments. MP4 still deinterlaces interlaced footage."
            };
        if(!wholeTape && (selectedRange<0 || draftChanged))
            RestoreHelp.Text+=" After Apply, save this range in the editor.";
        originalPreview=false;
        PreviewLook();
    }
    private Restoration CurrentLook()=>CanAdjust?ControlsLook().ResolveMapping(recordingLook):RestoreMode.SelectedIndex==0?recordingLook:new();
    private void QueueLook()
    {
        if(!restoring || changingLook)return;
        originalPreview=false;
        if(!filterTimer.IsEnabled)filterTimer.Start();
    }
    private void CompareRestore(object sender,RoutedEventArgs e)
    {
        CommitPendingRestorationValue();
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
        if(restoring&&!wholeTape&&CanAdjust)
        {
            bool follows=ChannelChoice.SelectedIndex==MappingNames.Length;
            RangeMappingStatus.Text=(follows?"Recording defaults · ":"Range override · ")+MappingNames[(int)intended.Mapping];
        }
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
        // Audio Tools retains its neutral picture but can monitor the effective edit.
        // An external replacement is already the audition source, so do not filter it twice.
        bool replacement=wavePending||wavePlaying;
        var sound=audioToolsActive?AudioMonitor.Select((AudioMonitorMode)MonitorAudio.SelectedIndex,EffectiveLook,recordingLook,replacement):
            replacement?new Restoration():r;
        if(audioToolsActive)DescribeMonitor();
        if(audioToolsActive && !replacement && EqAuditionForMonitor is {} audition)
            sound=sound with{Eq=audition};
        string audio="";
        if(AudioText.Text!="No audio stream" || replacement)
        {
            try{audio=sound.Audio(meter:true,sampleRate:EqRate);
                if(PlayerNotice.Text.Contains(" · EQ bypassed for monitoring."))Notice("");}
            catch(InvalidDataException ex)
            {
                // Keep playback usable but disclose a preset incompatible with this source.
                EqStatus.Text=ex.Message+" · EQ bypassed for monitoring.";
                Notice(EqStatus.Text);
                audio=(sound with{Eq=null}).Audio(meter:true);
            }
        }
        bool refresh=video!=(appliedVideo??"");
        if(refresh)movie.Send("vf","set",video.Length==0?"":"@vcs:lavfi=["+video+"]");
        if(audio!=(appliedAudio??"")||audioFilterRejected)
        {
            ReceivePeaks(default);
            audioFilterRejected=false;
            pendingAudioFilter=++audioFilterSequence;
            EqFilterStatus.Text="Waiting for mpv audio filter response…";
            movie.SetAudioFilters(audio.Length==0?"":"@vcs:lavfi=["+audio+"]",pendingAudioFilter);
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
        CommitPendingRestorationValue();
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
        CommitPendingRestorationValue();
        try
        {
            var candidate=CurrentLook();
            candidate.Eq?.Validate(EqRate);
            if(candidate.Mapping!=AudioMapping.Silence && candidate.Cleanup?.Active==true && EqRate>0)
                _=candidate.Cleanup.Chain(EqRate,preserveTimestamp:true);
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
                        history.Remember(Snapshot(),"Apply range restoration");
                        loadingRange=true;
                        cuts=list;
                        RangeList.ItemsSource=cuts;
                        LoadRange(selectedRange);
                        EditStatus.Text="Range settings saved.";
                    }
                    else
                    {
                        history.Remember(Snapshot(),"Apply range restoration");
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
        CommitPendingRestorationValue();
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
