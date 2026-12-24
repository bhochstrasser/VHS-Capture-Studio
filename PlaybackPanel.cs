using Microsoft.Win32;
using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Studio;

public partial class MainWindow
{
    private MpvSession? movie;
    private Clip? movieClip;
    private bool movieReady, paused, atEnd, dragging, resumeAfterDrag, movieFull, showInfo;
    private bool? deinterlacing;
    private double length, position, target;
    private double? pendingPreview;
    private WindowState beforeScreen;
    private readonly DispatcherTimer scrubTimer = new() { Interval = TimeSpan.FromMilliseconds(55) };
    private readonly DispatcherTimer playerTimeout = new() { Interval = TimeSpan.FromSeconds(25) };
    private readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    private void SetupPlayback()
    {
        SetupEditor();
        ShowPlayerPath();
        MovieVolume.Value = prefs.PlayerVolume;
        MovieVolume.ValueChanged += (_, _) =>
        {
            int value = (int)MovieVolume.Value;
            if (prefs.PlayerVolume == value) return;
            prefs.PlayerVolume = value;
            movie?.Send("set_property","volume",value);
            MovieVolume.ToolTip = value + "%";
        };
        scrubTimer.Tick += (_, _) =>
        {
            if (dragging && pendingPreview is double t) movie?.Send(Transport.Seek(t,false));
            pendingPreview = null;
        };
        playerTimeout.Tick += (_, _) =>
        {
            if (!movieReady && movie != null) PlayerError("mpv did not open this recording in time. Check Open logs.");
        };
        hideTimer.Tick += (_, _) =>
        {
            if (dragging || TransportPanel.IsMouseOver) return;
            hideTimer.Stop();
            if (movieFull) TransportPanel.Visibility = Visibility.Collapsed;
        };
        PreviewMouseMove += (_, e) =>
        {
            if (movieFull && e.GetPosition(this).Y > ActualHeight - 90) RevealControls();
        };
        PreviewKeyDown += PlayerKey;
    }

    private void ShowPlayerPath()
    {
        MpvPathLabel.ToolTip = MpvPathLabel.Text = prefs.MpvPath;
    }

    private void PickMpv(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title="Choose a trusted copy of mpv.exe", Filter="mpv player|mpv.exe|Executables|*.exe" };
        if (picker.ShowDialog(this)!=true) return;
        prefs.MpvPath = picker.FileName;
        ShowPlayerPath();
        Save();
    }

    private void DefaultPlayer(object sender, RoutedEventArgs e)
    {
        prefs.MpvPath = Preferences.DefaultMpv;
        ShowPlayerPath();
        Save();
    }

    private void OpenExternal(object sender, RoutedEventArgs e)
    {
        if ((sender == ExternalButton ? SelectedVideo : movieClip) is not Clip clip) return;
        if (movieReady) PauseMovie(true);
        Launch(clip.FullPath,false);
    }

    private async void StartPlayer(Clip clip)
    {
        if (closing || movieClip != null || RecordingBusy || preview != null || !WorkspacePanel.IsVisible) return;
        var session = movie = new MpvSession(App.Log);
        sourceFrame=default;
        movieClip = clip;
        PreviewOnlyFooter.Visibility = Visibility.Collapsed;
        FormatFooter.Text = "Reading source format…";
        WorkspaceHeader.Visibility = WorkspacePanel.Visibility = Visibility.Collapsed;
        PlayerPage.Visibility = Visibility.Visible;
        PlayerPage.Focus();
        ClipTitle.Text = clip.Name;
        ClipTitle.ToolTip = clip.FullPath;
        FileText.Text = $"{clip.Size}\n{clip.Date}\n\n{clip.FullPath}";
        VideoText.Text = "Reading metadata…";
        AudioText.Text = FormatText.Text = HoverTime.Text = "";
        ReceivePeaks(default);
        position = length = 0;
        movieReady = paused = atEnd = false;
        deinterlacing = null;
        UpdateInfoPanel();
        Notice("Opening recording…");
        RenderMovie();
        playerTimeout.Start();
        session.Message += msg => Dispatcher.InvokeAsync(() =>
        {
            if (movie == session) ReceiveMovie(msg);
        });
        _ = ReadMovieInfo(session,clip);
        try
        {
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            if (movie != session) return;
            long handle = MpvHost.Handle.ToInt64();
            if (handle == 0) throw new IOException("The embedded video window is unavailable.");
            string exe = prefs.MpvPath;
            int volume = prefs.PlayerVolume;
            bool mute = prefs.PlayerMuted;
            await Task.Run(() => session.Run(exe,handle,clip.FullPath,volume,mute));
        }
        catch (Exception ex)
        {
            if (movie == session) { App.Log(ex.ToString()); PlayerError(ex.Message); }
        }
    }

    private async Task ReadMovieInfo(MpvSession session, Clip clip)
    {
        string? folder = prefs.ToolFolder;
        try
        {
            var info = await Task.Run(() => PlaybackInfo.Read(tools,folder,clip.FullPath,session.Token));
            if (movie != session) return;
            FormatFooter.Text = info.Footer(clip.FullPath);
            sourceFrame=info.Frame;
            VideoText.Text = info.Video;
            FormatText.Text = info.Format;
            AudioText.Text = info.Audio;
            PreviewLook();
            RefreshOutput();
            if (length <= 0) length = info.Duration;
            if (deinterlacing == null && info.Interlaced is bool enabled)
            {
                deinterlacing = enabled;
                if (movieReady) SendDeint();
            }
            RenderMovie();
        }
        catch (Exception ex)
        {
            if (movie != session) return;
            FormatFooter.Text = "Source format unavailable";
            App.Log("Playback metadata: " + ex.Message);
            VideoText.Text = "FFprobe metadata unavailable. Check Settings and logs.";
            AudioText.Text = "—";
        }
    }

    private void Notice(string text)
    {
        PlayerNotice.Text = text;
        PlayerNotice.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PlayerError(string text)
    {
        if (movieFull) ToggleScreen();
        ReleaseMovie();
        if (VideoText.Text == "Reading metadata…")
        {
            VideoText.Text = "Metadata unavailable.";
            FormatFooter.Text = "Source format unavailable";
        }
        Notice(text);
        RenderMovie();
    }

    private void ReleaseMovie()
    {
        peakTimer.Stop();
        appliedAudio=appliedVideo=null;
        ReceivePeaks(default);
        filterTimer.Stop();
        playerTimeout.Stop();
        scrubTimer.Stop();
        hideTimer.Stop();
        dragging = movieReady = false;
        pendingPreview = null;
        SeekBar.ReleaseMouseCapture();
        wavePending=waveCanceled=wavePlaying=false;
        originalAudioId=null;
        var old = movie;
        movie = null;
        old?.Dispose();
    }

    private void ClosePlayer()
    {
        if (movieClip == null) return;
        if (movieFull) ToggleScreen();
        ResetEditor();
        ReleaseMovie();
        movieClip = null;
        PlayerPage.Visibility = Visibility.Collapsed;
        if (!closing) Save();
    }

    private void BackToFiles(object sender, RoutedEventArgs e)
    {
        if(!CanLeaveEditor())return;
        ClosePlayer();
        MarkTab(LibraryTab);
        Videos.Focus();
        if (SelectedVideo is Clip selected) Videos.ScrollIntoView(selected);
    }

    private void ReceiveMovie(JsonElement message)
    {
        string Get(string key) => message.TryGetProperty(key,out var v) ? v.ToString() : "";
        if(Get("request_id")=="703"){AudioTracksReady(message);return;}
        if(Get("request_id")=="702"){PreviewResponse(Get("error"));return;}
        if(Get("request_id")=="701")
        {
            if(peakTimer.IsEnabled)ReceivePeaks(message);
            return;
        }
        switch (Get("event"))
        {
            case "seek":
                ReceivePeaks(default);
                return;
            case "file-loaded":
                playerTimeout.Stop();
                movieReady = true;
                PreviewLook();
                if (deinterlacing != null) SendDeint();
                Notice("");
                break;
            case "end-file":
                if (Get("reason") == "error") { PlayerError("mpv could not play this file. " + Get("file_error")); return; }
                atEnd = true;
                break;
            case "property-change":
                if (!message.TryGetProperty("data",out var data) || data.ValueKind == JsonValueKind.Null) return;
                switch (Get("name"))
                {
                    case "duration" when data.ValueKind == JsonValueKind.Number:
                        if (data.GetDouble() > 0) length = data.GetDouble();
                        break;
                    case "time-pos" when data.ValueKind == JsonValueKind.Number:
                        if (!dragging) { position = Math.Max(0,data.GetDouble()); PreviewPosition(); EndReview(); DrawTimeline(); }
                        return;
                    case "pause": paused = data.ValueKind == JsonValueKind.True; break;
                    case "eof-reached": atEnd = data.ValueKind == JsonValueKind.True; break;
                    case "mute": prefs.PlayerMuted = data.ValueKind == JsonValueKind.True; break;
                    case "deinterlace":
                        if (!movieReady) break;
                        if (data.ToString() is "yes" or "True") deinterlacing = true;
                        if (data.ToString() is "no" or "False") deinterlacing = false;
                        break;
                }
                break;
            default:
                if (Get("error") is string error && error.Length > 0)
                {
                    if (!movieReady) { PlayerError("mpv startup command failed. " + error); return; }
                    Notice("mpv command failed. " + error);
                }
                return;
        }
        RenderMovie();
    }

    private void RenderMovie()
    {
        bool metering=movieReady && !paused && !atEnd && !dragging && AudioText.Text!="No audio stream";
        if(peakTimer.IsEnabled && !metering)ReceivePeaks(default);
        peakTimer.IsEnabled=metering;
        EditButton.IsEnabled=editing || movieReady && length>0;
        if(editing && atEnd && rangePreview) CancelPreviewRange();
        PlayPause.Content = atEnd ? "Replay" : paused || !movieReady ? "Play" : "Pause";
        MovieMute.Content = prefs.PlayerMuted ? "Unmute" : "Mute";
        MovieVolume.ToolTip = prefs.PlayerVolume + "%";
        PlaybackKeys.IsEnabled = MovieVolume.IsEnabled = MovieMute.IsEnabled = ScreenButton.IsEnabled = DeintButton.IsEnabled = movieReady;
        SeekBar.IsEnabled = movieReady && length > 0;
        DeintButton.Content = "Deinterlace " + (deinterlacing == true ? "on" : deinterlacing == false ? "off" : "auto");
        DeintButton.SetResourceReference(ForegroundProperty,deinterlacing == true ? "Accent" : "Ink");
        DrawTimeline();
    }

    private void DrawTimeline()
    {
        double t = dragging ? target : position;
        ElapsedLabel.Text = Transport.Clock(t);
        DurationLabel.Text = length > 0 ? Transport.Clock(length) : "--:--:--.---";
        double x = length > 0 ? Math.Clamp(t / length,0,1) * SeekBar.ActualWidth : 0;
        ProgressFill.Width = x;
        HeadOffset.X = x - 6.5;
        DrawRange();
    }

    private void TimelineSize(object sender, SizeChangedEventArgs e) => DrawTimeline();
    private void TimelineLeave(object sender, MouseEventArgs e) => HoverTime.Text = "";
    private double PointerTime(MouseEventArgs e) => Transport.Target(e.GetPosition(SeekBar).X,SeekBar.ActualWidth,length);

    private void ScrubStart(object sender, MouseButtonEventArgs e)
    {
        if (!movieReady || length <= 0 || !SeekBar.CaptureMouse()) return;
        e.Handled = true;
        CancelPreviewRange();
        ResetMarkPosition();
        dragging = true;
        resumeAfterDrag = !paused && !atEnd;
        PauseMovie(true);
        target = PointerTime(e);
        pendingPreview = target;
        scrubTimer.Start();
        DrawTimeline();
    }

    private void ScrubMove(object sender, MouseEventArgs e)
    {
        double t = PointerTime(e);
        HoverTime.Text = Transport.Clock(t);
        if (!dragging) return;
        target = t;
        pendingPreview = t;
        DrawTimeline();
    }

    private void ScrubEnd(object sender, MouseButtonEventArgs e)
    {
        if (!dragging) return;
        target = PointerTime(e);
        FinishScrub();
    }

    private void ScrubLost(object sender, MouseEventArgs e) { if (dragging) FinishScrub(); }

    private void FinishScrub()
    {
        dragging = false;
        scrubTimer.Stop();
        pendingPreview = null;
        SeekBar.ReleaseMouseCapture();
        position = target;
        movie?.Send(Transport.Seek(target,true));
        if (resumeAfterDrag) PauseMovie(false);
        DrawTimeline();
    }

    private void PauseMovie(bool value)
    {
        paused = value;
        movie?.Send("set_property","pause",value);
    }

    private void TogglePlay()
    {
        if (!movieReady || dragging) return;
        CancelPreviewRange();
        if (atEnd) { ResetMarkPosition(); movie?.Send(Transport.Seek(0,true)); atEnd = false; PauseMovie(false); }
        else PauseMovie(!paused);
    }

    private void PlayMovie(object sender, RoutedEventArgs e) => TogglePlay();
    private void MoviePictureClick(object sender, MouseButtonEventArgs e)
    {
        if (exporting==null && movieReady && e.ClickCount == 2) ToggleScreen();
    }
    private void SkipClick(object sender, RoutedEventArgs e) => Jump(int.Parse((string)((Button)sender).Tag,CultureInfo.InvariantCulture));
    private void Jump(int seconds) { ResetMarkPosition(); CancelPreviewRange(); movie?.Send("seek",seconds,"relative+exact"); }
    private void StepClick(object sender, RoutedEventArgs e) => Step((string)((Button)sender).Tag == "1");
    private void Step(bool forward)
    {
        ResetMarkPosition();
        CancelPreviewRange();
        PauseMovie(true);
        movie?.Send(forward ? "frame-step" : "frame-back-step");
    }

    private void SendDeint() => movie?.Send("set_property","deinterlace",deinterlacing == true ? "yes" : "no");
    private void ChangeDeint(object sender, RoutedEventArgs e)
    {
        deinterlacing = deinterlacing != true;
        SendDeint();
        RenderMovie();
    }

    private void MuteMovie(object sender, RoutedEventArgs e) => movie?.Send("cycle","mute");
    private void ToggleInfo(object sender, RoutedEventArgs e) { showInfo = !showInfo; UpdateInfoPanel(); }
    private void UpdateInfoPanel()
    {
        HistoryButtons();
        RestorePanel.Visibility=editing && restoring && !movieFull && !showInfo ? Visibility.Visible : Visibility.Collapsed;
        EditorPanel.Visibility=editing && !restoring && !movieFull && !showInfo ? Visibility.Visible : Visibility.Collapsed;
        DrawRange();
        InfoPanel.Visibility = showInfo && !movieFull ? Visibility.Visible : Visibility.Collapsed;
        InfoButton.Content = showInfo ? "Hide info" : "Recording info";
    }

    private void MovieScreen(object sender, RoutedEventArgs e) => ToggleScreen();
    private void RevealControls()
    {
        TransportPanel.Visibility = Visibility.Visible;
        hideTimer.Stop();
        if (movieFull) hideTimer.Start();
    }

    private void ToggleScreen()
    {
        movieFull = !movieFull;
        TopBar.Visibility = BottomBar.Visibility = PlayerHeader.Visibility = movieFull ? Visibility.Collapsed : Visibility.Visible;
        PlayerPage.Margin = movieFull ? new Thickness(0) : new Thickness(24,0,24,0);
        ScreenButton.Content = movieFull ? "\uE73F" : "\uE740";
        UpdateInfoPanel();
        if (movieFull)
        {
            beforeScreen = WindowState;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            TransportPanel.Visibility = Visibility.Collapsed;
            PlayerPage.Focus();
        }
        else
        {
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = beforeScreen;
            RevealControls();
        }
    }

    private void PlayerKey(object sender, KeyEventArgs e)
    {
        if(restoring && !movieFull && !showInfo)
        {
            if(EdgeChoice.IsDropDownOpen || RestoreMode.IsDropDownOpen || PresetList.IsDropDownOpen)return;
            if(e.Key==Key.Escape){e.Handled=true;CancelRestore(sender,e);return;}
            if(e.OriginalSource is Slider or ComboBox && e.Key is Key.Left or Key.Right or Key.Home or Key.End)return;
        }
        if(VideoEditView.IsVisible && e.OriginalSource is not TextBox && Keyboard.Modifiers==ModifierKeys.Control && e.Key is Key.Z or Key.Y)
        {
            e.Handled=true;
            if(!e.IsRepeat) RestoreEdit(e.Key==Key.Y);
            return;
        }
        if (movieClip == null || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Windows)) != 0) return;
        if(exporting!=null)return;
        if(CutName.IsKeyboardFocusWithin || e.OriginalSource is TextBox)
        {
            if(e.Key==Key.Escape || e.Key==Key.Enter){e.Handled=true;PlayerPage.Focus();}
            return;
        }
        if(Keyboard.FocusedElement is ComboBox || e.OriginalSource is ComboBoxItem)return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (!e.IsRepeat) { if (movieFull) ToggleScreen(); else BackToFiles(sender,e); }
            return;
        }
        if (!movieReady || dragging) return;
        int jump = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.I when SectionsBox.IsVisible && SectionsBox.IsExpanded && !sectionLocked:
                SectionIn.Text=Transport.Clock(position);break;
            case Key.O when SectionsBox.IsVisible && SectionsBox.IsExpanded && !sectionLocked:
                SectionOut.Text=Transport.Clock(position);break;
            case Key.I when VideoEditView.IsVisible: if(!e.IsRepeat) SetPoint(true); break;
            case Key.O when VideoEditView.IsVisible: if(!e.IsRepeat) SetPoint(false); break;
            case Key.F11: if (!e.IsRepeat) ToggleScreen(); break;
            case Key.Space: if (!e.IsRepeat) TogglePlay(); break;
            case Key.D: if (!e.IsRepeat) ChangeDeint(sender,e); break;
            case Key.M: if (!e.IsRepeat) MuteMovie(sender,e); break;
            case Key.Left: Jump(-jump); break;
            case Key.Right: Jump(jump); break;
            case Key.OemComma: Step(false); break;
            case Key.OemPeriod: Step(true); break;
            case Key.Home: ResetMarkPosition(); CancelPreviewRange(); movie?.Send(Transport.Seek(0,true)); break;
            default: return;
        }
        e.Handled = true;
    }
}
