using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public partial class MainWindow
{
    private readonly MediaTools tools = new(App.Log);
    private CancellationTokenSource? discovery;
    private bool captureOpened, updating;
    private string? ffmpeg;
    private bool probeReady;
    private string? problem;
    private static readonly string[] Aspects = { "4:3", "16:9" };
    private static readonly string[] Orders = { "Top field first", "Bottom field first", "Use source flag" };

    private void SetupCapture()
    {
        updating = true;
        Aspect.ItemsSource = Aspects;
        Fields.ItemsSource = Orders;
        OpenProfiles();
        RestoreOutput();
        updating = false;
        InitPreview();
        MarkTab(LibraryTab);
    }

    private void RestoreOutput()
    {
        Aspect.SelectedIndex = Math.Max(0, Array.IndexOf(Aspects, Saved?.Aspect));
        Fields.SelectedIndex = Math.Max(0, Array.IndexOf(Orders, Saved?.FieldOrder));
    }

    private void RefreshInputFooter()
    {
        // Device discovery can finish after the user returns to the player.
        if (movieClip != null) return;
        bool settings = CapturePanel.Visibility == Visibility.Visible;
        var footer = settings || LivePage.Visibility == Visibility.Visible
            ? InputFooter.Describe(Modes.SelectedItem as InputMode, Aspect.SelectedItem as string, discovery != null, settings)
            : new InputFooter("Capture · Lossless MKV / FFV1 level 3 · PCM 48 kHz", false);
        FormatFooter.Text = footer.Text;
        PreviewOnlyFooter.Visibility = footer.PreviewOnly ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MarkTab(Button page)
    {
        WorkspaceHeader.Visibility = WorkspacePanel.Visibility = page == LibraryTab ? Visibility.Visible : Visibility.Collapsed;
        CapturePanel.Visibility = page == SetupTab ? Visibility.Visible : Visibility.Collapsed;
        LivePage.Visibility = page == LiveTab ? Visibility.Visible : Visibility.Collapsed;
        RefreshInputFooter();
        foreach (var tab in new[] { SetupTab, LiveTab, LibraryTab })
        {
            tab.SetResourceReference(BackgroundProperty, tab == page ? "Selected" : "Surface");
            tab.SetResourceReference(ForegroundProperty, tab == page ? "Accent" : "Muted");
        }
    }

    private async void SwitchPage(object sender, RoutedEventArgs e)
    {
        if (RecordingBusy || writingGain || sender is not Button page) return;
        if (preview != null)
        {
            if (page == LiveTab) return;
            SetupTab.IsEnabled = LiveTab.IsEnabled = LibraryTab.IsEnabled = false;
            await StopPreview();
            if (closing) return;
            SetupTab.IsEnabled = LiveTab.IsEnabled = LibraryTab.IsEnabled = true;
        }
        if(!CanLeaveSession(endSession:true))return;
        ClosePlayer();
        MarkTab(page);
        if (page != LibraryTab && !captureOpened)
        {
            captureOpened = true;
            await CheckInputs(true);
        }
        else if (page == LiveTab) UpdateLive();
    }

    private async void PickTools(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose the trusted folder containing ffmpeg.exe and ffprobe.exe" };
        if (picker.ShowDialog(this) != true) return;
        if (!File.Exists(Path.Combine(picker.FolderName, "ffmpeg.exe")))
        {
            Notify("Select the folder that directly contains ffmpeg.exe.");
            return;
        }
        if (!ConfirmDiscard()) return;
        prefs.ToolFolder = picker.FolderName;
        Save();
        await CheckInputs(true);
    }

    private async void UseBundledTools(object sender, RoutedEventArgs e)
    {
        if (discovery != null || RecordingBusy || writingGain || preview != null || closing) return;
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string? installedApp = string.IsNullOrWhiteSpace(programFiles) ? null :
            Path.Combine(programFiles, "VHS Capture Studio");
        string? folder = MediaTools.FindBundledFolder(AppContext.BaseDirectory, installedApp);
        if (folder == null)
        {
            Notify("Bundled FFmpeg and FFprobe were not found together. Install VHS Capture Studio or use Choose bin folder to select their location. Your current tool selection has not changed.");
            return;
        }
        if (!ConfirmDiscard()) return;
        prefs.ToolFolder = folder;
        Save();
        await CheckInputs(true);
    }

    private async void ResetTools(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        prefs.ToolFolder = null;
        Save();
        await CheckInputs(true);
    }

    private async void RefreshDevices(object sender, RoutedEventArgs e) => await RefreshCapture();
    private async Task RefreshCapture()
    {
        if (discovery == null && ConfirmDiscard()) await CheckInputs(true);
    }
    private void StopCheck(object sender, RoutedEventArgs e) => discovery?.Cancel();

    private void SetBusy(bool busy)
    {
        Aspect.IsEnabled = Fields.IsEnabled = Rescan.IsEnabled = BinFolder.IsEnabled = BundledTools.IsEnabled = !busy;
        AutoTools.IsEnabled = !busy && prefs.ToolFolder != null;
        CancelProbe.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        foreach (var box in new[] { VideoInput, AudioInput, Modes }) box.IsEnabled = !busy && box.Items.Count > 0;
        UpdateActions();
    }

    private static void ToolLabel(TextBlock label, ToolInfo info)
    {
        label.Text = (info.Name == "ffmpeg" ? "FFmpeg" : "FFprobe") + "   " + info.Summary;
        label.ToolTip = info.File == null ? info.Summary : info.File + "\n" + info.Summary;
        label.SetResourceReference(TextBlock.ForegroundProperty, info.Ready ? "Accent" : "Ink");
    }

    private async Task CheckInputs(bool full)
    {
        if (RecordingBusy || writingGain || discovery != null || preview != null || closing) return;
        using var check = new CancellationTokenSource();
        discovery = check;
        var token = check.Token;
        if (full) baseline = null;
        updating = true;
        SetBusy(true);
        UpdateLive();
        problem = null;
        Modes.ItemsSource = null;
        RefreshInputFooter();
        ModeLabel.Text = "VIDEO MODE";
        DeviceNote.Text = "";
        try
        {
            if (full)
            {
                RestoreOutput();
                ffmpeg = null;
                probeReady = false;
                probePath = null;
                VideoInput.ItemsSource = AudioInput.ItemsSource = null;
                VideoLabel.Text = "VIDEO DEVICE";
                AudioLabel.Text = "AUDIO DEVICE";
                ToolSource.Text = prefs.ToolFolder ?? "AUTOMATIC TOOL SEARCH";
                ToolSource.ToolTip = prefs.ToolFolder ?? "Bundled FFmpeg first, then application folders and PATH";
                EncoderPath.Text = ProbePath.Text = "";
                Encoder.ToolTip = Probe.ToolTip = null;
                Encoder.Text = "FFmpeg   …";
                Probe.Text = "FFprobe   …";
                CaptureStatus.Text = "Checking FFmpeg and FFprobe…";
                var folder = prefs.ToolFolder;
                var encoder = await Task.Run(() => tools.Inspect("ffmpeg", folder, token), token);
                var probe = await Task.Run(() => tools.Inspect("ffprobe", folder, token), token);
                token.ThrowIfCancellationRequested();
                ToolLabel(Encoder, encoder);
                ToolLabel(Probe, probe);
                EncoderPath.Text = encoder.File ?? "ffmpeg.exe not found";
                ProbePath.Text = probe.File ?? "ffprobe.exe not found";
                probeReady = probe.Ready;
                probePath = probe.Ready ? probe.File : null;
                if (!encoder.Ready)
                {
                    problem = "Choose the bin folder containing a working Windows build of ffmpeg.exe.";
                    return;
                }
                ffmpeg = encoder.File!;
                CaptureStatus.Text = "Looking for DirectShow devices…";
                var text = await Task.Run(() => tools.Devices(encoder.File!, token), token);
                token.ThrowIfCancellationRequested();
                var devices = DirectShow.Devices(text);
                var video = devices.Where(d => d.Video).ToList();
                var audio = devices.Where(d => !d.Video).ToList();
                VideoLabel.Text = $"VIDEO DEVICE   ·   {video.Count} FOUND";
                AudioLabel.Text = $"AUDIO DEVICE   ·   {audio.Count} FOUND";
                VideoInput.ItemsSource = video;
                AudioInput.ItemsSource = audio;
                var selected = DirectShow.Choose(devices, Saved);
                VideoInput.SelectedItem = selected.Video;
                AudioInput.SelectedItem = selected.Audio;
                if (devices.Count == 0)
                {
                    problem = text.Contains("Unknown input format", StringComparison.OrdinalIgnoreCase) ||
                              text.Contains("not known", StringComparison.OrdinalIgnoreCase)
                        ? "This FFmpeg build lacks DirectShow. Choose a Windows build with dshow support."
                        : "No DirectShow devices detected. Check the USB connection and drivers, then refresh. See Open logs for details.";
                    return;
                }
            }
            if (VideoInput.SelectedItem is not InputDevice videoDevice || ffmpeg == null) return;
            CaptureStatus.Text = "Reading video modes from " + videoDevice.Name + "…";
            string path = ffmpeg;
            var options = await Task.Run(() => tools.Options(path, videoDevice, token), token);
            token.ThrowIfCancellationRequested();
            var modes = DirectShow.ReadModes(options);
            Modes.ItemsSource = modes;
            ModeLabel.Text = $"VIDEO MODE   ·   {modes.Count} FOUND";
            string? saved = videoDevice.Key == Saved?.VideoId ? Saved.ModeKey : null;
            Modes.SelectedItem = DirectShow.ChooseMode(modes, saved);
            if (modes.Count == 0)
                problem = "No readable video modes. Close other capture software and refresh, or try another input. See Open logs for details.";
        }
        catch (OperationCanceledException)
        {
            if (ffmpeg == null) { Encoder.Text = "FFmpeg"; Probe.Text = "FFprobe"; }
            problem = "Scan canceled. Refresh devices to try again.";
        }
        catch (Exception ex)
        {
            App.Log(ex.ToString());
            problem = "Device check failed. " + ex.Message + " See Open logs for details.";
        }
        finally
        {
            discovery = null;
            updating = false;
            if (!closing)
            {
                if (full) baseline = ReadInputs();
                SetBusy(false);
                UpdateProfile();
                UpdateLive();
            }
        }
    }

    private async void VideoChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !updating) await CheckInputs(false);
    }

    private void OptionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !updating) UpdateProfile();
    }

    private CaptureProfile? CurrentProfile()
    {
        if (VideoInput.SelectedItem is not InputDevice { CanRemember: true } video ||
            AudioInput.SelectedItem is not InputDevice { CanRemember: true } audio ||
            Modes.SelectedItem is not InputMode mode || Aspect.SelectedItem is not string aspect ||
            Fields.SelectedItem is not string order) return null;
        return new(video.Key, video.Name, audio.Key, audio.Name, mode.Key, aspect, order);
    }

    private void UpdateProfile()
    {
        RefreshInputFooter();
        var v = VideoInput.SelectedItem as InputDevice;
        var a = AudioInput.SelectedItem as InputDevice;
        var m = Modes.SelectedItem as InputMode;
        var saved = Saved;
        VideoInput.ToolTip = v?.Label;
        AudioInput.ToolTip = a?.Label;
        Modes.ToolTip = m?.ToString();
        var notes = new List<string>();
        if (!probeReady && ffmpeg != null) notes.Add("FFprobe unavailable. Device discovery can still run.");
        if (saved != null && problem == null)
        {
            if (v == null) notes.Add("Saved video missing: " + saved.VideoName + ".");
            if (a == null) notes.Add("Saved audio missing: " + saved.AudioName + ".");
            if (v?.Key == saved.VideoId && m == null && Modes.Items.Count > 0) notes.Add("Saved mode unavailable.");
        }
        if (v != null && a != null && v.Name.Contains("VCDE8", StringComparison.OrdinalIgnoreCase) &&
            !a.Name.Contains("VCDE8", StringComparison.OrdinalIgnoreCase)) notes.Add("Check the audio source. It is not the VCDE8.");
        if (m?.Endpoint == true) notes.Add("Range limit reported by the driver. Verify with a 30 s test.");
        if (m?.Compressed == true) notes.Add("Video arrives compressed. Choose yuyv422 when available.");
        DeviceNote.Text = string.Join(" ", notes);
        var current = CurrentProfile();
        UpdateActions();
        CaptureStatus.Text = problem ?? (profileError != null ? "Profile saving is unavailable. See Open logs." :
            v is null ? "Select a video input to see its supported modes." :
            a is null ? "Select an audio input. No substitute was chosen." :
            m is null ? "Select a video mode reported by the device." :
            current == null ? "Duplicate device names without unique IDs cannot be saved reliably." :
            current == saved ? "Saved   ·   " + m :
            saved == null ? "Use Save as to create your first profile." :
            "Unsaved changes. Save updates this profile. Save as creates a copy.");
    }
}
