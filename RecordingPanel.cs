using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private string? probePath, lastOutput;
    private bool changingSession, stoppingRecording, closePending;
    private RecordingJob? Recording => preview?.Recording;
    private bool RecordingBusy => changingSession || Recording != null;

    private string? pendingCaptureName;
    private string suggestedCapture = "";

    private void SuggestCapture()
    {
        suggestedCapture = ArchiveTarget.Suggest();
        CaptureName.Text = suggestedCapture;
    }

    private void CaptureBarSize(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 1030;
        Grid.SetColumnSpan(CaptureResult, compact ? 2 : 1);
        Grid.SetRow(CaptureActions, compact ? 1 : 0);
        Grid.SetColumn(CaptureActions, compact ? 0 : 1);
        Grid.SetColumnSpan(CaptureActions, compact ? 2 : 1);
        CaptureActions.Margin = new Thickness(0, compact ? 6 : 0, 0, 0);
    }

    private string? ArchiveIssue()
    {
        if (discovery != null) return "Checking devices…";
        if (prefs.Root == null) return "Choose a video workspace first.";
        if (ffmpeg == null || probePath == null || !probeReady) return "Choose FFmpeg and FFprobe in Settings.";
        if (problem != null || CurrentProfile() == null || Modes.SelectedItem is not InputMode m)
            return "Check video and audio inputs in Settings.";
        if (!ArchivePlan.Supports(m)) return "Select uncompressed 4:2:2 (yuyv422) in Settings to record.";
        return null;
    }

    private void ReadyToRecord()
    {
        if (RecordingBusy) return;
        string? issue = ArchiveIssue();
        TestButton.IsEnabled = RecordButton.IsEnabled = issue == null && !writingGain;
        TestButton.Visibility = RecordButton.Visibility = Visibility.Visible;
        SaveButton.Visibility = Visibility.Collapsed;
        RecordingTitle.Text = "Lossless capture   ·   FFV1   /   PCM";
        RecordingTitle.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
        string where = issue ?? "30 s test → Test Videos      •      Record → Captures";
        RecordingDetail.Text = where;
        RecordingDetail.ToolTip = issue ?? prefs.Root;
        RecordingDetail.SetResourceReference(TextBlock.ForegroundProperty,issue == null ? "Muted" : "Caution");
        TestButton.ToolTip = issue ?? "Save a 30-second MKV in Test Videos. A live preview will reopen.";
        RecordButton.ToolTip = issue ?? "Save an MKV in Captures. Stop after applies only to Record.";
        OutputButton.Visibility = Visibility.Collapsed;
    }

    private async void RecordClick(object sender, RoutedEventArgs e)
    {
        if (RecordingBusy || closing || closePending || gainDialog || writingGain || ArchiveIssue()!=null ||
            prefs.Root is not string root || probePath is not string tool ||
            CurrentProfile() is not CaptureProfile profile || Modes.SelectedItem is not InputMode mode) return;
        bool test = sender == TestButton;
        int? seconds = null;
        if (!test && TimedCapture.IsChecked == true)
        {
            seconds = ArchivePlan.ParseTime(DurationBox.Text);
            if (seconds == null)
            {
                Notify("Enter a duration from 00:00:01 to 99:59:59 in HH:MM:SS, or uncheck Stop after.");
                DurationBox.Focus();
                DurationBox.SelectAll();
                return;
            }
        }
        var spec = new ArchivePlan(mode,profile.Aspect,profile.FieldOrder,test,Warmup.IsChecked == true) { CaptureSeconds = seconds };
        if (!test)
        {
            try
            {
                spec = spec with { CaptureName = string.IsNullOrWhiteSpace(CaptureName.Text) ? ArchiveTarget.Suggest() : CaptureName.Text };
                // Check before releasing a working preview. The job checks again on start.
                string path = ArchiveTarget.ProposedPath(root,spec);
                if(File.Exists(path))
                {
                    var consent=ReplaceConsent.Read(path);
                    if(MessageBox.Show(this,$"Replace {Path.GetFileName(path)} ({Workspace.FormatSize(consent.Bytes)})?\n\nThe original stays in place until the new capture passes verification. The new recording will have its own edit list.",
                        "Replace recording?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
                    {
                        CaptureName.Focus();
                        CaptureName.SelectAll();
                        return;
                    }
                    spec=spec with { Replace=consent };
                }
                ArchiveTarget.Destination(root,spec);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException)
            {
                Notify(ex.Message);
                CaptureName.Focus();
                CaptureName.SelectAll();
                return;
            }
        }
        if (lastGain?.Reading?.Muted == true &&
            MessageBox.Show(this,"Windows reports that this recording input is muted. Continue anyway?",
                "Check audio",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        Warmup.IsEnabled = false;
        changingSession = true;
        GainRefresh.IsEnabled = false;
        LibraryTab.IsEnabled = SetupTab.IsEnabled = PreviewAction.IsEnabled = false;
        RecordButton.IsEnabled = TestButton.IsEnabled = false;
        RecordingTitle.Text = "Preparing capture…";
        try
        {
            // A preview process has no file output. Release its single-use
            // DirectShow graph before opening the dual-output graph.
            // Carry consent across this one graph restart only.
            var monitorProfile = listening && AudioLive && preview?.AudioError == null ? profile : null;
            if (preview != null) await StopPreview();
            if (closing) return;
            var job = new RecordingJob(root,tool,spec,App.Log);
            App.Log($"Capture requested · {Active?.Name ?? "Current inputs"} · {profile.VideoName} · {profile.AudioName} · {mode} · {profile.Aspect} · {profile.FieldOrder} · duration {spec.LimitSeconds?.ToString() ?? "unlimited"} s");
            StartSession(job, monitorProfile);
        }
        catch (Exception ex) { App.Log(ex.ToString()); Notify(ex.Message); }
        finally
        {
            changingSession = false;
            RefreshGainButton();
            if (Recording == null && !closing)
            {
                Warmup.IsEnabled = LibraryTab.IsEnabled = SetupTab.IsEnabled = true;
                UpdateLive();
            }
        }
    }

    private void BeginRecording(RecordingJob job)
    {
        stoppingRecording = false;
        lastOutput = null;
        OutputButton.Visibility = TestButton.Visibility = RecordButton.Visibility = Visibility.Collapsed;
        SaveButton.Visibility = Visibility.Visible;
        SaveButton.IsEnabled = true;
        PreviewAction.Content = "Preview active";
        PreviewAction.IsEnabled = false;
        PreviewInfo.Text = "Use Stop & save to close the file. Monitor controls only affect playback.";
        RecordingTitle.SetResourceReference(TextBlock.ForegroundProperty,"RecordInk");
        RecordingDetail.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        RenderRecording(job);
    }

    private void RenderRecording(RecordingJob job)
    {
        // Display the actual target once it is assigned, including automatic test names.
        if (pendingCaptureName == null && job.Target is { } target)
        {
            pendingCaptureName = CaptureName.Text;
            CaptureName.Text = Path.GetFileNameWithoutExtension(target.Final);
            CaptureName.ScrollToHome();
        }
        string phase = stoppingRecording && job.Phase != "Checking" ? "Finalizing" : job.Phase;
        string title = job.Spec.Test ? "30 s test" : "Capture";
        // FFmpeg out_time can reflect the longer monitor output.
        long displayed = job.Spec.Warmup && phase != "Checking"
            ? Math.Max(0,job.Frames - (long)Math.Ceiling(job.Spec.LeadSeconds * job.Spec.Mode.Fps)) : job.Frames;
        var t = job.Spec.Warmup ? TimeSpan.FromSeconds(displayed / (double)job.Spec.Mode.Fps) : job.Elapsed;
        bool waiting = phase is "Preparing" or "Opening" or "Warming up";
        if(phase=="Checking" && job.Spec.Replace!=null) PreviewInfo.Text="Verifying replacement. The original is still in place.";
        string color = waiting ? "Caution" : phase == "Recording" ? "RecordInk" : "Muted";
        RecordingTitle.SetResourceReference(TextBlock.ForegroundProperty,color);
        RecordingTitle.Text = $"{title}   ·   {phase}   {(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}   ·   {Workspace.FormatSize(job.Bytes)}";
        if (phase == "Recording" && job.Spec.CaptureSeconds is int duration)
        {
            double elapsed = Math.Max(0, job.Elapsed.TotalSeconds - job.Spec.LeadSeconds);
            RecordingTitle.Text = $"Recording   ·   {ElapsedClock(Math.Ceiling(Math.Max(0,duration-elapsed)))} left   ·   {Workspace.FormatSize(job.Bytes)}";
        }
        if (waiting)
        {
            int remaining = Math.Max(0,job.Spec.LeadSeconds -
                (int)((preview?.Media.Frames ?? 0) / (double)job.Spec.Mode.Fps));
            RecordingTitle.Text = phase == "Warming up" && remaining > 0
                ? $"{title}   ·   Warming up   ·   {remaining} s" : $"{title}   ·   Starting…";
            PreviewInfo.Text = "Wait for the red Recording indicator before starting the tape.";
        }
        else if (phase == "Recording" && job.Spec.CaptureSeconds is int limit)
            PreviewInfo.Text = $"Auto-save after {ElapsedClock(limit)}. Use Stop & save to finish early.";
        else if (phase == "Recording") PreviewInfo.Text = "Recording. Start the tape if paused. Use Stop & save to finish.";
        else if(phase!="Checking" || job.Spec.Replace==null) PreviewInfo.Text = "Finishing the recording…";
        string details = $"{displayed:N0} frames   ·   {Workspace.FormatSize(job.Available)} free   ·   {job.Spec.Folder}";
        if (job.Warnings > 0) details += "   ·   Check timing log";
        RecordingDetail.Text = details;
        RecordingDetail.ToolTip = job.Target?.Final;
        if (phase is "Checking" or "Finalizing" or "Finished") SaveButton.IsEnabled = false;
        State(phase);
        SignalLamp.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,color);
    }

    private async void SaveClick(object sender, RoutedEventArgs e) => await FinishRecording();

    private async Task FinishRecording()
    {
        if (Recording == null) return;
        if (!stoppingRecording)
        {
            stoppingRecording = true;
            cinema?.Close();
            SaveButton.IsEnabled = false;
            State("Finalizing");
            previewStop?.Cancel();
        }
        await previewJob;
    }

    private void RecordingEnded(RecordingJob job, string? error, bool gainChanged)
    {
        stoppingRecording = false;
        LibraryTab.IsEnabled = SetupTab.IsEnabled = true;
        Warmup.IsEnabled = true;
        lastOutput = job.Saved ?? (File.Exists(job.Target?.Partial) ? job.Target?.Partial : null);
        bool saved = job.Saved != null;
        if (saved && !job.Spec.Test) SuggestCapture();
        else if (pendingCaptureName != null) CaptureName.Text = pendingCaptureName;
        pendingCaptureName = null;
        string? notice = error ?? job.Notice;
        if (gainChanged) notice = (notice + " Input gain changed. Check audio.").Trim();
        string status = saved ? $"Saved   ·   {job.Duration:0.0} s   ·   {Workspace.FormatSize(job.Bytes)}" :
            lastOutput != null ? "Incomplete   ·   Partial file retained" : "No recording saved";
        RecordingTitle.Text = status;
        RecordingTitle.SetResourceReference(TextBlock.ForegroundProperty,saved && notice == null ? "Accent" : "Caution");
        RecordingDetail.Text = lastOutput == null ? error ?? "Recording stopped before data arrived." :
            Path.Combine(job.Spec.Folder,Path.GetFileName(lastOutput));
        RecordingDetail.ToolTip = lastOutput ?? error;
        OutputButton.Visibility = lastOutput != null ? Visibility.Visible : Visibility.Collapsed;
        if (saved)
        {
            PictureTitle.Text = "Recording saved";
            PictureHint.Text = Path.GetFileName(job.Saved);
            if (job.Report is TestReport report)
            {
                previewDetails = $"Saved MKV   ·   Warmup {job.Spec.LeadSeconds} s\n" + report.Details + "\n\n" + previewDetails;
                DiagnosticsButton.Content = "Test details";
                DiagnosticsButton.Visibility = Visibility.Visible;
                PreviewInfo.Text = notice ?? report.Summary;
            }
            else PreviewInfo.Text = notice ?? "FFprobe checked both streams. Review playback and sync in Workspace.";
            App.Log(status + " " + notice);
        }
        else if (error == null && job.Notice != null)
        {
            PictureTitle.Text = "Recording cancelled";
            PictureHint.Text = RecordingDetail.Text = PreviewInfo.Text = job.Notice;
        }
        else if (error != null) PreviewInfo.Text = "See View error details or Open logs.";
        _ = Scan();
    }

    private void ViewRecording(object sender, RoutedEventArgs e)
    {
        if (lastOutput != null) Launch(Path.GetDirectoryName(lastOutput)!,true);
    }

    private async Task FinishAndClose(RecordingJob job)
    {
        if (closePending) return;
        closePending = true;
        try
        {
            var answer = MessageBox.Show(this,"Stop recording, finish the file and close VHS Capture Studio?",
                "Recording in progress",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
            if (Recording == job) await FinishRecording();
            // Leave the recovery path and diagnostics visible on failure.
            if (job.Saved != null) await Dispatcher.InvokeAsync(Close);
        }
        finally { closePending = false; }
    }
}
