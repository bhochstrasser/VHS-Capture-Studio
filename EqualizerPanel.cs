using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private readonly List<(CheckBox On,TextBox Hz,TextBox Gain,TextBox Q)> eqRows=[];
    private bool fillingEq,eqAuditionBypass;
    private EqProfile? eqAudition;
    private int eqAuditionScope;
    private static string EqPresetPath=>Path.Combine(App.Home,"EqualizerPresets.json");
    private bool EqRange=>EqScope.SelectedIndex==1;
    private bool EqRangeReady=>selectedRange>=0&&!draftChanged;
    private int EqRate=>sourceSound is {Rate:>0} track?track.Rate:sourceAudioRate;
    private EqProfile SavedEq=>
        (EqRange?EffectiveLook:recordingLook).Eq??EqProfile.Flat;
    private EqProfile? EqAuditionForMonitor=>eqAudition!=null&&
        MonitorAudio.SelectedIndex==(eqAuditionScope==1?0:1)?AudioMonitor.AuditionEq(eqAudition,eqAuditionBypass):null;

    private void SetupEq()
    {
        EqScope.ItemsSource=new[]{"Recording defaults","Selected range"};
        EqScope.SelectedIndex=0;
        for(int i=0;i<5;i++)
        {
            var grid=new Grid{Margin=new Thickness(0,1,0,2)};
            foreach(GridLength width in new[]{new GridLength(36),new GridLength(1,GridUnitType.Star),new GridLength(68),new GridLength(63)})
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
            var on=new CheckBox{VerticalAlignment=VerticalAlignment.Center,Content=(i+1).ToString(CultureInfo.InvariantCulture)};
            System.Windows.Automation.AutomationProperties.SetName(on,$"Enable EQ band {i+1}");
            on.SetResourceReference(ForegroundProperty,"Ink");
            TextBox Field(string name)
            {
                var box=new TextBox{Margin=new Thickness(2,0,3,0),Padding=new Thickness(4,2,4,2),MaxLength=12};
                System.Windows.Automation.AutomationProperties.SetName(box,$"EQ band {i+1} {name}");
                box.SetResourceReference(Control.BackgroundProperty,"CanvasBrush");
                box.SetResourceReference(Control.ForegroundProperty,"Ink");
                box.SetResourceReference(Control.BorderBrushProperty,"ButtonBrush");
                box.SetResourceReference(TextBox.CaretBrushProperty,"Accent");
                SelectEqFieldOnFocus(box);
                return box;
            }
            var hz=Field("frequency Hz");var gain=Field("gain dB");var q=Field("Q");
            int col=0;
            foreach(var element in new FrameworkElement[]{on,hz,gain,q})
            {Grid.SetColumn(element,col++);grid.Children.Add(element);}
            EqRows.Children.Add(grid);eqRows.Add((on,hz,gain,q));
            on.Checked+=(_,_)=>EqChanged();on.Unchecked+=(_,_)=>EqChanged();
            foreach(var box in new[]{hz,gain,q})box.TextChanged+=(_,_)=>EqChanged();
        }
        SelectEqFieldOnFocus(EqPresetName);
        EqScope.SelectionChanged+=(_,_)=>{if(!fillingEq){LoadEqScope();SoundState();}};
        EqPresetList.SelectionChanged+=(_,_)=>{if(EqPresetList.SelectedItem is string name)EqPresetName.Text=name;};
        EqBox.Collapsed+=(_,_)=>CancelEqAudition();
        FillEq(EqProfile.Flat);
    }

    private static void SelectEqFieldOnFocus(TextBox box)
    {
        box.GotKeyboardFocus+=(_,_)=>box.SelectAll();
        box.PreviewMouseLeftButtonDown+=(_,e)=>
        {
            if(!box.IsKeyboardFocusWithin){box.Focus();box.SelectAll();e.Handled=true;}
        };
    }

    private void CancelEqAudition()
    {
        if(eqAudition==null)return;
        eqAudition=null;eqAuditionBypass=false;EqPreview.Content="Preview EQ";
        UpdateEqAB();
        EqStatus.Text="EQ preview stopped. Saved settings in use.";
        PreviewLook();
    }
    private void MonitorSelectionChanged()
    {
        if(eqAudition!=null)
        {
            eqAudition=null;eqAuditionBypass=false;EqPreview.Content="Preview EQ";
            UpdateEqAB();
            EqStatus.Text="EQ preview stopped. Saved settings in use.";
        }
        PreviewLook();
    }
    private void ResetEq()
    {
        eqAudition=null;eqAuditionBypass=false;
        EqPreview.Content="Preview EQ";
        UpdateEqAB();
        EqBox.IsExpanded=false;
    }
    private void OpenEqTools()
    {
        if(cleanupScopeKey==null)
        {
            fillingEq=true;EqScope.SelectedIndex=EqRangeReady?1:0;fillingEq=false;
        }
        LoadEqScope();
        try{RefreshEqPresets();}catch(Exception ex){EqStatus.Text=ex.Message;}
    }
    private void LoadEqScope()
    {
        CancelEqAudition();
        FillEq(SavedEq);
        SyncCleanupScope();
        EqStatus.Text=EqRange&&!EqRangeReady?"Save/select a range in Video Editing first.":
            EqRange&&lookOff?"Range restoration disabled; applying EQ creates a range override.":
            "Saved EQ loaded. Preview or edit values.";
    }
    private void FillEq(EqProfile eq)
    {
        fillingEq=true;
        for(int i=0;i<eqRows.Count;i++)
        {
            var row=eqRows[i];var b=eq.Bands[i];
            row.On.IsChecked=b.Enabled;
            row.Hz.Text=b.Frequency.ToString(CultureInfo.InvariantCulture);
            row.Gain.Text=b.Gain.ToString("G",CultureInfo.InvariantCulture);
            row.Q.Text=b.Q.ToString("G",CultureInfo.InvariantCulture);
        }
        fillingEq=false;EqCurve.Show(eq,EqRate);
        InvalidateEqMeasurement();
        RefreshEqButtons();
    }

    private EqProfile ReadEq(bool enforceRate=true)
    {
        int Integer(string text)=>int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0;
        double Number(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)?n:double.NaN;
        var bands=eqRows.Select(x=>new EqBand(x.On.IsChecked==true,Integer(x.Hz.Text),Number(x.Gain.Text),Number(x.Q.Text))).ToArray();
        var value=new EqProfile(bands[0],bands[1],bands[2],bands[3],bands[4]);value.Validate(enforceRate?EqRate:0);
        return value;
    }
    private void RefreshEqButtons()
    {
        bool ready=audioToolsActive&&movieReady&&sourceSound is {Rate:>0}&&!editReadFailed&&exporting==null&&!wavePending&&!wavePlaying&&
            (!EqRange||EqRangeReady);
        EqPreview.IsEnabled=ready;
        EqApply.IsEnabled=false;
        UpdateEqAB();
        if(ready)
        {
            try
            {
                var draft=ReadEq();
                EqCurve.Show(draft,EqRate);
                EqApply.IsEnabled=draft!=SavedEq;
            }
            catch(InvalidDataException){EqPreview.IsEnabled=false;}
        }
    }
    private void EqChanged()
    {
        if(fillingEq||eqRows.Count!=5)return;
        CancelEqAudition();
        InvalidateEqMeasurement();
        try
        {
            var draft=ReadEq();
            EqCurve.Show(draft,EqRate);
            EqStatus.Text=draft==SavedEq?"Saved EQ settings.":"Draft · Preview or Apply EQ.";
        }
        catch(InvalidDataException ex){EqStatus.Text=ex.Message;}
        RefreshEqButtons();
    }
    private void PreviewEq(object sender,RoutedEventArgs e)
    {
        if(eqAudition!=null){CancelEqAudition();EqStatus.Text="EQ preview stopped. Saved settings in use.";return;}
        if(!EqPreview.IsEnabled)return;
        try
        {
            var draft=ReadEq();
            // Reuse the appropriate monitoring scope, with an unsaved EQ-only override.
            MonitorAudio.SelectedIndex=EqRange?0:1;
            eqAuditionScope=EqRange?1:0;eqAudition=draft;eqAuditionBypass=false;
            UpdateEqAB();
            EqPreview.Content="Stop EQ preview";
            EqStatus.Text="B · Draft EQ preview · not saved.";
            PreviewLook();
        }
        catch(Exception ex){EqStatus.Text=ex.Message;}
    }
    private void UpdateEqAB()
    {
        EqAB.IsEnabled=eqAudition!=null&&audioToolsActive&&movieReady&&exporting==null&&!wavePending&&!wavePlaying;
        EqAB.Content=eqAudition==null?"A/B · preview EQ first":eqAuditionBypass?"A · EQ bypassed → hear B":"B · Draft EQ → hear A";
    }
    private void ToggleEqAB(object sender,RoutedEventArgs e)
    {
        if(!EqAB.IsEnabled||eqAudition==null)return;
        eqAuditionBypass=!eqAuditionBypass;
        UpdateEqAB();
        EqStatus.Text=eqAuditionBypass?"A · EQ bypassed · mapping and levels unchanged.":"B · Draft EQ preview · not saved.";
        PreviewLook();
    }
    private void ApplyEq(object sender,RoutedEventArgs e)
    {
        if(!EqApply.IsEnabled||movieClip==null)return;
        try
        {
            Edits.CheckSource(movieClip);
            var normalized=EqProfile.Normalize(ReadEq());
            CancelEqAudition();
            if(EqRange)
            {
                if(!EqRangeReady)return;
                var list=new List<Cut>(cuts);
                var candidate=RangeOverrideLook with{Eq=normalized};
                if(lookOff&&normalized==null){EqStatus.Text="Range restoration remains disabled.";return;}
                var updated=DraftCut() with{Custom=candidate,Bypass=false};
                if(candidate.Eq!=EffectiveLook.Eq||lookOff)
                {
                    list[selectedRange]=updated;
                    if(!CommitRanges(list,selectedRange,"Apply range EQ"))return;
                }
            }
            else
            {
                var candidate=recordingLook with{Eq=normalized};
                Restoration.Save(LookPath,new(){{"Recording",candidate}});recordingLook=candidate;
            }
            MonitorAudio.SelectedIndex=EqRange?0:1;
            DescribeLook();PreviewLook();EqStatus.Text=EqRange?"Range EQ saved.":"Recording EQ saved.";
            SoundState();
        }
        catch(Exception ex){EqStatus.Text=ex.Message;}
    }
    private void FlatEq(object sender,RoutedEventArgs e)
    {CancelEqAudition();FillEq(EqProfile.Flat);EqStatus.Text=EqProfile.Flat==SavedEq?"EQ is already flat.":"Flat draft · Apply to save.";}
    private void RevertEq(object sender,RoutedEventArgs e)=>LoadEqScope();
    private void RefreshEqPresets(string? selected=null)
    {
        EqPresetList.ItemsSource=Restoration.Read(EqPresetPath).Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
        EqPresetList.SelectedItem=selected;EqPresetName.Text=selected??"";
    }
    private void SaveEqPreset(object sender,RoutedEventArgs e)
    {
        try
        {
            string name=EqPresetName.Text.Trim();if(name.Length==0){EqStatus.Text="Enter a preset name.";return;}
            var data=Restoration.Read(EqPresetPath);
            if(data.ContainsKey(name)&&MessageBox.Show(this,"Replace EQ preset "+name+"?","EQ preset",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            data[name]=new Restoration(Eq:EqProfile.Normalize(ReadEq(false)));Restoration.Save(EqPresetPath,data);RefreshEqPresets(name);
            EqStatus.Text=ReadEq(false)==SavedEq?"EQ preset saved.":"EQ preset saved. Apply to use it in exports.";
        }
        catch(Exception ex){EqStatus.Text=ex.Message;}
    }
    private void LoadEqPreset(object sender,RoutedEventArgs e)
    {
        if(EqPresetList.SelectedItem is not string name)return;
        try
        {
            var value=Restoration.Read(EqPresetPath)[name].Eq??EqProfile.Flat;value.Validate(EqRate);
            CancelEqAudition();FillEq(value);EqStatus.Text=value==SavedEq?"Preset matches saved EQ.":"Preset loaded as draft. Preview or Apply.";
        }
        catch(Exception ex){EqStatus.Text=ex.Message;}
    }
}
