using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private readonly GainControl gain = new(new WindowsGain());
    private readonly DispatcherTimer gainTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private GainCheck? lastGain;
    private InputDevice? gainInput;
    private bool checkingGain, gainDialog, writingGain;
    private long lastStatsTick;
    private bool loggedLiveGain;
    private readonly LiveGainWatch gainWatch = new();

    private void SetGainLock(bool locked)
    {
        gainWatch.Reset();
        loggedLiveGain = false;
        gainTimer.Interval = TimeSpan.FromSeconds(locked ? 1 : 2);
        WindowsSound.IsEnabled = !locked;
        WindowsSound.ToolTip = locked ? "Stop preview before adjusting gain" : "Open recording devices in Windows";
        Unity.IsEnabled = false;
        if (locked) Unity.ToolTip = "Stop preview before adjusting gain";
        if (lastGain != null) ShowGain(lastGain, null);
    }

    private bool AudioLive => preview != null && meterTimer.IsEnabled && preview.Media.Samples > 0 &&
        Environment.TickCount64 - preview.Media.LastAudio < 1500;
    private AudioSnapshot displayed;

    private void InitAudioPanel()
    {
        RenderStatistics(default);
        gainTimer.Tick += async (_, _) => await ReadGain();
        LivePage.IsVisibleChanged += (_, _) =>
        {
            if (LivePage.IsVisible && !closing) gainTimer.Start();
            else gainTimer.Stop();
        };
    }

    private void SyncAudioPanel()
    {
        if (closing) return;
        var input = discovery == null ? AudioInput.SelectedItem as InputDevice : null;
        if (input != gainInput)
        {
            lastGain = null;
            gainInput = input;
            RenderStatistics(default);
            GainValue.Text = "—";
            GainValue.ToolTip = GainNote.ToolTip = null;
            GainNote.Text = input != null ? "Reading Windows level…" : "Waiting for recording input";
            GainNote.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            GainValue.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            Unity.IsEnabled = false;
        }
        RefreshGainButton();
        if (LivePage.IsVisible && input != null) _ = ReadGain();
    }

    private async Task ReadGain(GainCheck? confirmed = null)
    {
        if (closing || checkingGain || gainDialog || !LivePage.IsVisible || discovery != null ||
            gainInput is not InputDevice input || input != AudioInput.SelectedItem as InputDevice) return;
        if (confirmed != null && (preview != null || changingSession)) return;
        checkingGain = true;
        GainRefresh.IsEnabled = Unity.IsEnabled = false;
        bool writing = confirmed != null;
        var liveSession = AudioLive ? preview : null;
        bool canStart = PreviewAction.IsEnabled;
        if (writing)
        {
            writingGain = true;
            TestButton.IsEnabled = RecordButton.IsEnabled = false;
            PreviewAction.IsEnabled = WindowsSound.IsEnabled = false;
            LivePicker.IsEnabled = LibraryTab.IsEnabled = SetupTab.IsEnabled = false;
        }
        GainCheck result;
        string? diagnostic = null;
        try
        {
            result = await Task.Run(() => confirmed == null ? gain.Check(input) : gain.SetUnity(input, confirmed));
        }
        catch (Exception ex)
        {
            diagnostic = ex.Message;
            result = GainCheck.Failed(writing ? "Verify gain in Windows Sound." : "Gain unavailable. Check Windows Sound.");
            if (lastGain != result || writing) App.Log("Recording level: " + ex);
        }
        finally
        {
            checkingGain = writingGain = false;
            if (writing && !closing)
            {
                WindowsSound.IsEnabled = true;
                PreviewAction.IsEnabled = canStart;
                ReadyToRecord();
                SetupTab.IsEnabled = LibraryTab.IsEnabled = true;
                LivePicker.IsEnabled = preview == null && Active != null;
            }
        }
        if (closing) return;
        RefreshGainButton();
        if (input != gainInput || discovery != null)
        {
            if (gainInput != null) await ReadGain();
            return;
        }
        bool liveRead = liveSession != null && liveSession == preview && AudioLive;
        bool firstLive = liveRead && !loggedLiveGain;
        if (firstLive) loggedLiveGain = true;
        if (liveRead && gainWatch.Observe(result))
            App.Log("Gain changed during preview. Restart recommended. " + liveSession!.Media.Statistics().Summary);
        if (lastGain != result || writing || firstLive)
        {
            var action = writing ? "Unity request" : firstLive ? "Live input gain" : "Input gain";
            App.Log($"{action} · {input.Name} · {DescribeGain(result)}");
        }
        lastGain = result;
        ShowGain(result, diagnostic);
        if (writing && (!result.Verified || result.Warning != null || result.Reading?.IsUnity != true))
            Notify("Could not confirm unity gain. " + (diagnostic ?? GainNote.Text));
    }

    private void ShowGain(GainCheck result, string? diagnostic)
    {
        GainReading? level = result.Reading;
        GainValue.Text = level?.Display ?? "—";
        bool boosted = level?.Boosted == true;
        bool muted = level?.Muted == true;
        string color = muted || boosted ? "Caution" : level?.IsUnity == true ? "Accent" : "Ink";
        GainValue.SetResourceReference(TextBlock.ForegroundProperty, color);
        GainNote.SetResourceReference(TextBlock.ForegroundProperty, muted || boosted || gainWatch.Changed ? "Caution" : "Muted");
        string status = level == null ? "" : boosted ? "Positive gain • less headroom" :
            level.IsUnity ? "Windows reports unity" : "Attenuated";
        if (result.Warning != null) status = (status.Length > 0 ? status + " • " : "") + result.Warning;
        else if (level?.SupportsUnity == false) status += " • 0 dB unavailable";
        if (gainWatch.Changed) status = Recording != null
            ? "Gain changed during recording. Check audio. Use Stop & save before adjusting."
            : "Input gain changed. Stop and restart preview, then check audio.";
        else if (preview != null && result.Warning == null) status += Recording != null ? " • Gain locked" : " • Stop preview to adjust";
        GainNote.Text = muted ? "Windows input muted  •  " + status : status;
        GainValue.ToolTip = GainNote.ToolTip = diagnostic ?? DescribeGain(result);
        Unity.IsEnabled = preview == null && !checkingGain && result.CanSet;
        Unity.ToolTip = preview != null ? "Stop preview before adjusting gain" :
            result.CanSet ? "Set the selected Windows recording input to unity gain" :
            level?.IsUnity == true ? "Already at 0 dB" : "Requires a verified device and 0 dB support";
    }

    private static string DescribeGain(GainCheck? check)
    {
        if (check?.Reading is not GainReading level) return check?.Warning ?? "No reading yet";
        return $"{level.Endpoint.Name} · {level.Display} · range {level.Minimum:0.###} to {level.Maximum:0.###} dB" +
            $" · step {level.Step:0.###} dB · {(check.Verified ? "ID verified" : "name only")}" +
            (level.Muted ? " · input muted" : "") + (check.Warning == null ? "" : " · " + check.Warning);
    }

    private void RefreshGainButton() =>
        GainRefresh.IsEnabled = !RecordingBusy && !checkingGain && gainInput != null && discovery == null;

    private async void GainRefreshClick(object sender, RoutedEventArgs e)
    {
        if (!RecordingBusy) await ReadGain();
    }

    private async void UnityClick(object sender, RoutedEventArgs e)
    {
        if (preview != null || checkingGain || gainDialog || lastGain is not { CanSet: true, Reading: GainReading current } shown ||
            gainInput is not InputDevice input || input != AudioInput.SelectedItem as InputDevice) return;
        string question = $"Set “{current.Endpoint.Name}” from {current.Display} to 0.0 dB?";
        gainDialog = true;
        MessageBoxResult answer;
        try
        {
            answer = MessageBox.Show(this,
                question + "\n\nThis setting applies to all apps using the input. The monitor volume slider stays unchanged.",
                "Set input gain", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        }
        finally { gainDialog = false; }
        if (answer == MessageBoxResult.Yes && input == gainInput && preview == null)
            await ReadGain(shown);
    }

    private void WindowsLevelsClick(object sender, RoutedEventArgs e)
    {
        if (preview != null || writingGain) return;
        try
        {
            Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "control.exe"),
                "mmsys.cpl,,1") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex) { Notify(ex.Message); }
    }

    private void ResetLevelsClick(object sender, RoutedEventArgs e)
    {
        var previous = preview?.Media.Statistics(reset:true) ?? displayed;
        App.Log("Reset preview statistics. " + previous.Summary + " · Last gain reading " + DescribeGain(lastGain));
        ClearMeters();
        RenderStatistics(default);
    }

    private void RenderStatistics(AudioSnapshot stats)
    {
        displayed = stats;
        LRms.Text = stats.LeftRms;
        RRms.Text = stats.RightRms;
        MeasurementTime.Text = stats.Frames > 0 ? $"{stats.Frames / 48000d:0.0} s" : "";
        LMax.Text = stats.Left.PeakText;
        RMax.Text = stats.Right.PeakText;
        void Count(TextBlock target, long count)
        {
            target.Text = stats.Frames == 0 ? "—" : count > 999999 ? $"{count/1000000d:0.#}M" : count.ToString("N0");
            target.ToolTip = count.ToString("N0");
        }
        Count(LFull, stats.Left.FullScale);
        Count(RFull, stats.Right.FullScale);
        Count(LLongest, stats.Left.LongestRun);
        Count(RLongest, stats.Right.LongestRun);
        Count(LRuns, stats.Left.Runs);
        Count(RRuns, stats.Right.Runs);
        ResetLevels.IsEnabled = stats.Frames > 0;
        long longest = Math.Max(stats.Left.LongestRun, stats.Right.LongestRun);
        LevelSummary.Text = stats.Frames == 0 ? "Waiting for samples" :
            longest >= 3 ? "Repeated full scale • check for clipping" :
            longest == 2 ? "Two consecutive full-scale samples" :
            longest == 1 ? "Isolated full-scale samples" : "No full-scale samples";
        LevelSummary.SetResourceReference(TextBlock.ForegroundProperty,
            longest >= 3 ? "Caution" : longest == 0 && stats.Frames > 0 ? "Accent" : "Muted");
    }
}
