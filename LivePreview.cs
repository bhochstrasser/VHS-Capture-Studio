using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private PreviewSession? preview;
    private string previewDetails = "";
    private CancellationTokenSource? previewStop;
    private Task previewJob = Task.CompletedTask;
    private readonly DispatcherTimer meterTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    private WriteableBitmap? bitmap;
    private Window? cinema;
    private bool listening;
    private readonly PeakMeter leftMeter = new(), rightMeter = new();
    private long lastTick, rateAt, lastCount;

    private void InitPreview()
    {
        InitAudioPanel();
        LivePage.IsVisibleChanged += (_, _) =>
        {
            if (LivePage.IsVisible && CaptureName.Text == suggestedCapture) SuggestCapture();
        };
        CaptureName.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (CaptureName.IsKeyboardFocusWithin) return;
            e.Handled = CaptureName.Focus();
        };
        CaptureName.TextChanged += (_, _) => CaptureExtension.Visibility =
            CaptureName.Text.TrimEnd().EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Hidden : Visibility.Visible;
        CaptureName.GotKeyboardFocus += (_, _) => CaptureName.SelectAll();
        meterTimer.Tick += TickPreview;
        Volume.ValueChanged += (_, _) => ApplyVolume();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11 && LivePage.IsVisible && FullButton.IsEnabled && !e.IsRepeat)
            {
                e.Handled = true;
                FullScreen();
            }
        };
    }

    private void State(string label, bool live = false)
    {
        LiveState.Text = label;
        SignalLamp.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, live ? "Accent" : "Muted");
    }

    private void UpdateLive(string? error = null)
    {
        if (preview != null || closing) return;
        SyncAudioPanel();
        bool busy = discovery != null;
        DiagnosticsButton.Content = "View error details";
        DiagnosticsButton.Visibility = error != null && previewDetails.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool canStart = !busy && ffmpeg != null && problem == null && CurrentProfile() != null;
        Deinterlace.IsEnabled = !busy;
        LivePicker.IsEnabled = !busy && Active != null;
        LiveVideo.Text = busy ? "Checking devices…" : (VideoInput.SelectedItem as InputDevice)?.Label ?? "No video input";
        LiveAudio.Text = busy ? "Checking devices…" : (AudioInput.SelectedItem as InputDevice)?.Label ?? "No audio input";
        LiveAudio.ToolTip = LiveAudio.Text;
        LiveVideo.ToolTip = LiveVideo.Text;
        LiveFormat.Text = !busy && Modes.SelectedItem is InputMode m
            ? $"{m.Width} × {m.Height}  ·  {m.Fps:0.###} fps\n{m.Format}  ·  {Aspect.SelectedItem}" : "—";
        LiveRate.Text = "— fps";
        PreviewAction.Content = "Start preview";
        PreviewAction.IsEnabled = canStart;
        ReadyToRecord();
        FullButton.IsEnabled = Listen.IsEnabled = false;
        State(busy ? "Scanning" : error != null ? "Stopped" : canStart ? "Ready" : "Idle");
        Standby.Visibility = Visibility.Visible;
        PictureTitle.Text = busy ? "Checking inputs" : error != null ? "Preview stopped" : canStart ? "Ready to preview" : "Check settings";
        PictureHint.Text = busy ? "Reading the selected device and its video modes…" :
            error ?? problem ?? (canStart ? "Start preview to see the live picture and audio levels." :
            "Open Settings to select video, audio and a supported mode. Press F5 to refresh devices.");
        PreviewInfo.Text = error != null ? "See Open logs for FFmpeg diagnostics." :
            busy ? "Device discovery in progress" :
            Edited ? "Preview uses your unsaved settings." :
            Active == null ? "Configure and save profiles in Settings." :
            "Double-click the live picture for full screen. Leaving Capture stops preview.";
        AudioNote.Text = "Waiting for audio";
        ClearMeters();
    }

    private async void TogglePreview(object sender, RoutedEventArgs e)
    {
        if (RecordingBusy || closePending) return;
        if (preview != null) { await StopPreview(); return; }
        StartSession(null);
    }

    private void StartSession(RecordingJob? job, CaptureProfile? monitorProfile = null)
    {
        if (writingGain || gainDialog || discovery != null || closing || ffmpeg == null || CurrentProfile() == null ||
            VideoInput.SelectedItem is not InputDevice video || AudioInput.SelectedItem is not InputDevice audio ||
            Modes.SelectedItem is not InputMode mode) return;
        try
        {
            string? order = Deinterlace.IsChecked == true ? Fields.SelectedItem as string : null;
            var plan = PreviewPlan.Device(video, audio, mode, order);
            var session = new PreviewSession(ffmpeg, plan, App.Log) { Recording = job };
            if (!gain.TryBeginPreview()) return;
            preview = session;
            session.Diagnostics.Configure((double)mode.Fps, Encoder.Text, order != null);
            session.Diagnostics.Set(DiagnosticLogging.IsChecked == true, session, App.Log);
            SetGainLock(true);
            bitmap = new WriteableBitmap(plan.Width, plan.Height, 96, 96, PixelFormats.Bgra32, null);
            Picture.Width = Aspect.SelectedIndex == 1 ? 16 : 4;
            Picture.Height = Aspect.SelectedIndex == 1 ? 9 : 3;
            Picture.Source = bitmap;
            previewDetails = "";
            DiagnosticsButton.Visibility = Visibility.Collapsed;
            previewStop = new CancellationTokenSource();
            listening = PreviewSession.KeepMonitor(monitorProfile, CurrentProfile(), job != null);
            ApplyVolume();
            Deinterlace.IsEnabled = LivePicker.IsEnabled = false;
            PreviewAction.Content = "Stop preview";
            State("Starting");
            PictureTitle.Text = "Opening inputs…";
            PictureHint.Text = LiveVideo.Text;
            PreviewInfo.Text = "Double-click the picture for full screen. Leaving Capture stops preview.";
            ClearMeters();
            lastCount = rateAt = lastTick = lastStatsTick = 0;
            RenderStatistics(default);
            App.Log("Last gain reading before preview · " + audio.Name + " · " + DescribeGain(lastGain));
            if (job == null) ReadyToRecord(); else BeginRecording(job);
            meterTimer.Start();
            previewJob = RunPreview(session, previewStop.Token);
        }
        catch (Exception ex)
        {
            App.Log(ex.ToString());
            ClearPreview(ex.Message);
        }
    }

    private async Task RunPreview(PreviewSession session, CancellationToken token)
    {
        string? error = null;
        try
        {
            var result = await session.RunAsync(token);
            if (session.Recording != null || !token.IsCancellationRequested)
            {
                error = result.Message;
                previewDetails = result.Details;
            }
        }
        catch (Exception ex) { App.Log(ex.ToString()); error = ex.Message; previewDetails = ex.ToString(); }
        finally { ClearPreview(error); }
    }

    private void ShowPreviewDetails(object sender, RoutedEventArgs e)
    {
        var dialog = new Window
        {
            Owner = this, Title = "Capture diagnostics", WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = Math.Min(800, ActualWidth - 40), Height = Math.Min(480, ActualHeight - 40),
            Background = Background, ShowInTaskbar = false
        };
        var text = new TextBox
        {
            Text = previewDetails, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"), FontSize = 14, Background = (Brush)Resources["Surface"],
            Foreground = Foreground, Padding = new Thickness(16), BorderThickness = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        dialog.Content = text;
        dialog.Loaded += (_, _) => { text.Focus(); text.SelectAll(); };
        dialog.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        dialog.ShowDialog();
    }

    private void HaltPreview()
    {
        cinema?.Close();
        meterTimer.Stop();
        Unity.IsEnabled = false;
        previewStop?.Cancel();
    }

    private async Task StopPreview()
    {
        if (preview == null || Recording != null) return;
        TestButton.IsEnabled = RecordButton.IsEnabled = false;
        State("Stopping");
        PreviewAction.IsEnabled = Listen.IsEnabled = FullButton.IsEnabled = false;
        HaltPreview();
        await previewJob;
    }

    private void ClearPreview(string? error)
    {
        var job = Recording;
        bool gainChanged = gainWatch.Changed;
        HaltPreview();
        if (preview is { } ended) ended.Diagnostics.Finish(ended, App.Log);
        if (preview != null) RenderStatistics(preview.Media.Statistics());
        previewStop?.Dispose();
        previewStop = null;
        preview = null;
        gain.EndPreview();
        SetGainLock(false);
        bitmap = null;
        Picture.Source = null;
        listening = false;
        ApplyVolume();
        UpdateLive(error);
        if (job != null && !closing) RecordingEnded(job, error, gainChanged);
    }

    private void ToggleAudio(object sender, RoutedEventArgs e)
    {
        listening = !listening;
        ApplyVolume();
    }

    private void ApplyVolume()
    {
        int value = (int)Volume.Value;
        VolumeLabel.Text = value + "%";
        Listen.Content = listening ? "Mute monitor" : "Unmute monitor";
        if (preview != null)
        {
            preview.Volume = listening ? value : 0;
            if (preview.AudioError == null && Listen.IsEnabled)
                AudioNote.Text = listening && value > 0 ? "Monitor on  ·  48 kHz stereo" : "Monitor muted  ·  48 kHz stereo";
        }
    }

    private void ClearMeters()
    {
        leftMeter.Clear();
        rightMeter.Clear();
        DrawMeter(LeftBar, LeftReading, leftMeter);
        DrawMeter(RightBar, RightReading, rightMeter);
    }

    private static void DrawMeter(LevelBar bar, TextBlock number, PeakMeter meter)
    {
        bar.Set(meter);
        double db = meter.LevelDb;
        number.Text = db <= -60 ? "— dBFS" : $"{db:0.0} dBFS";
    }

    private void DiagnosticClick(object sender, RoutedEventArgs e)
    {
        if (preview is { } session)
            session.Diagnostics.Set(DiagnosticLogging.IsChecked == true, session, App.Log);
    }

    private void TickPreview(object? sender, EventArgs args)
    {
        if (preview == null || bitmap == null) return;
        if (preview.DriverTiming)
        {
            if (rateAt == 0) PictureHint.Text = "Retrying with VIDBOX device timing…";
            PreviewInfo.Text = "Using VIDBOX device timing. The saved profile is unchanged.";
        }
        var media = preview.Media;
        long now = Environment.TickCount64;
        if (preview.Diagnostics.Enabled) preview.Diagnostics.Tick(preview, App.Log, now);
        if (media.TakeFrame() is byte[] pixels)
        {
            bitmap.WritePixels(new Int32Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight), pixels, bitmap.PixelWidth * 4, 0);
            if (rateAt == 0)
            {
                rateAt = now;
                lastCount = media.Frames;
                Standby.Visibility = Visibility.Collapsed;
                FullButton.IsEnabled = true;
                if (Recording == null) State("Live", true);
            }
        }
        if (rateAt != 0 && now - rateAt >= 1000)
        {
            long total = media.Frames;
            LiveRate.Text = $"{(total - lastCount) * 1000.0 / (now - rateAt):0.0} fps live";
            if (Recording == null) State(now - media.LastVideo > 1500 ? "Waiting" : "Live", now - media.LastVideo <= 1500);
            lastCount = total;
            rateAt = now;
        }
        if (now - lastTick < 45) return;
        lastTick = now;
        var peaks = media.TakePeaks();
        leftMeter.Update(peaks.Left, now);
        rightMeter.Update(peaks.Right, now);
        DrawMeter(LeftBar, LeftReading, leftMeter);
        DrawMeter(RightBar, RightReading, rightMeter);
        if (now - lastStatsTick >= 200)
        {
            lastStatsTick = now;
            RenderStatistics(media.Statistics());
            if (Recording is RecordingJob job) RenderRecording(job);
        }
        bool received = media.Samples > 0;
        bool audio = AudioLive;
        if (audio && !loggedLiveGain && !checkingGain && !gainDialog) _ = ReadGain();
        Listen.IsEnabled = audio && preview.AudioError == null;
        // Opening the device takes a few seconds. Keep the requested state until
        // the first audio packet, but still mute on a stall or output error.
        if (listening && PreviewSession.MuteForFailure(received, audio, preview.AudioError)) { listening = false; ApplyVolume(); }
        AudioNote.Text = preview.AudioError ?? (!audio ? "Waiting for audio" :
            listening && Volume.Value > 0 ? "Monitor on  ·  48 kHz stereo" : "Monitor muted  ·  48 kHz stereo");
    }

    private void PictureClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && FullButton.IsEnabled) FullScreen();
    }
    private void FullClick(object sender, RoutedEventArgs e) => FullScreen();

    private void FullScreen()
    {
        if (cinema != null) { cinema.Close(); return; }
        if (bitmap == null || !FullButton.IsEnabled) return;
        var view = new Image { Source = bitmap, Width = Picture.Width, Height = Picture.Height, Stretch = Stretch.Fill };
        var window = new Window
        {
            Owner = this, Title = "VHS Capture Studio — Preview", Background = Brushes.Black,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Width = 640, Height = 360,
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = view }
        };
        cinema = window;
        window.Loaded += (_, _) => window.WindowState = WindowState.Maximized;
        window.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) window.Close(); };
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.F11 && !e.IsRepeat) { e.Handled = true; window.Close(); }
        };
        window.Closed += (_, _) => { cinema = null; view.Source = null; };
        window.Show();
    }
}
