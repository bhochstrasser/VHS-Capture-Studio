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
    private bool reversePlayback, updatingShuttle;
    private int speedIndex;
    private double CurrentEditTime => Transport.EditPosition(position,length,atEnd,reversePlayback);
    private double length, probedLength, position, target;
    private bool waitingForSessionFrame, sessionFileLoaded, sessionPositionRequested;
    private double? pendingPreview;
    private WindowState beforeScreen;
    private readonly DispatcherTimer scrubTimer = new() { Interval = TimeSpan.FromMilliseconds(55) };
    private readonly DispatcherTimer playerTimeout = new() { Interval = TimeSpan.FromSeconds(25) };
    private readonly DispatcherTimer hideTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    private void SetupPlayback()
    {
        SetupEditor();
        ChapterMarkersToggle.IsChecked=prefs.ShowChapterMarkers;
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
        PlaybackSpeed.ValueChanged += (_, _) =>
        {
            if(updatingShuttle)return;
            if(!movieReady || dragging || exporting!=null) { RenderShuttle();return; }
            CancelShuttleReview();
            speedIndex=(int)Math.Round(PlaybackSpeed.Value);
            movie?.SetShuttle("speed",Transport.SpeedAt(speedIndex));
            RenderShuttle();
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
        if (closing || projectResolving || projectLoading || movieClip != null || RecordingBusy || preview != null || !WorkspacePanel.IsVisible) return;
        var session = movie = new MpvSession(App.Log);
        sourceFrame=default;sourceAudioRate=0;
        movieClip = clip;
        openingSessionEditor=recordingSession!=null || portableProject!=null || newProjectPending;
        bool startPaused=openingSessionEditor;
        double startAt=ActiveSessionView?.Position??0;
        waitingForSessionFrame=startAt>0;
        sessionFileLoaded=sessionPositionRequested=false;
        if(startPaused)showInfo=false;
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
        length=probedLength=0;
        position=startAt;
        ResetChapters();
        movieReady = atEnd = false;
        reversePlayback=false;
        speedIndex=0;
        RenderShuttle();
        paused=openingSessionEditor;
        deinterlacing = null;
        ShowSessionHeader();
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
            await Task.Run(() => session.Run(exe,handle,clip.FullPath,volume,mute,startPaused,startAt));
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
            sourceFrame=info.Frame;sourceAudioRate=info.AudioRate;
            VideoText.Text = info.Video;
            FormatText.Text = info.Format;
            AudioText.Text = info.Audio;
            PreviewLook();
            RefreshOutput();
            probedLength=info.Duration;
            if (length <= 0) length = probedLength;
            RefreshDefaultMarkOut();
            sourceChapters=info.ChapterList;
            chapterMetadataReady=true;
            RefreshChapters();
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
            ChapterInfoText.Text="Metadata unavailable";
        }
    }

    private void Notice(string text)
    {
        PlayerNotice.Text = text;
        PlayerNotice.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PlayerError(string text)
    {
        newProjectPending=false;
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
        ResetWaveform();
        ResetSpectrum();
        peakTimer.Stop();
        appliedAudio=appliedVideo=null;sourceAudioRate=0;
        ResetAudioFilterCheck();
        ReceivePeaks(default);
        filterTimer.Stop();
        playerTimeout.Stop();
        scrubTimer.Stop();
        hideTimer.Stop();
        dragging = movieReady = false;
        waitingForSessionFrame=sessionFileLoaded=sessionPositionRequested=openingSessionEditor=false;
        reversePlayback=false;
        speedIndex=0;
        RenderShuttle();
        ResetChapters();
        pendingPreview = null;
        SeekBar.ReleaseMouseCapture();
        wavePending=waveCanceled=wavePlaying=false;
        originalAudioId=null;
        var old = movie;
        movie = null;
        old?.Dispose();
    }

    private void ClosePlayer(bool keepSession=false)
    {
        if(!keepSession){ClearPortableProject();ClearRecordingSession();}
        openingSessionEditor=false;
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
        if(!CanLeaveSession(endSession:true))return;
        ClosePlayer();
        MarkTab(LibraryTab);
        Videos.Focus();
        if (SelectedVideos.Length>0) Videos.ScrollIntoView(SelectedVideos[0]);
    }

    private void ReceiveMovie(JsonElement message)
    {
        string Get(string key) => message.TryGetProperty(key,out var v) ? v.ToString() : "";
        if(MpvSession.IsAudioFilterRequest(message)){AudioFilterResponse(message);return;}
        if(Get("request_id")=="705")
        {
            if(!waitingForSessionFrame)return;
            waitingForSessionFrame=false;
            bool success=Get("error")=="success" && message.TryGetProperty("data",out var value) &&
                value.ValueKind==JsonValueKind.Number && value.TryGetDouble(out _);
            if(success)position=Math.Max(0,message.GetProperty("data").GetDouble());
            MovieLoaded();
            RenderMovie();
            if(!success)Notice("Could not confirm the restored playhead. Check the current source time.");
            else if(Math.Abs(position-(ActiveSessionView?.Position??position))>.25)
                Notice("The source opened near the saved playhead. Check the current source time.");
            return;
        }
        if(Get("request_id")=="704")
        {
            if(Get("error")!="success")
            {
                App.Log("mpv shuttle: "+message);
                PauseMovie(true);
                reversePlayback=false;
                speedIndex=0;
                atEnd=false;
                movie?.Send("set_property","play-direction","forward");
                movie?.Send("set_property","speed",1);
                RenderMovie();
                Notice("Playback direction or speed was rejected by mpv. Returned to normal playback; check Open logs.");
            }
            return;
        }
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
                sessionFileLoaded=true;
                if(waitingForSessionFrame) { Notice("Restoring source playhead…"); break; }
                MovieLoaded();
                break;
            case "playback-restart":
                if(!waitingForSessionFrame || !sessionFileLoaded || sessionPositionRequested)return;
                // Query the actual clock after mpv finishes the startup seek.
                // Do not overwrite a real displayed timestamp with a saved value.
                sessionPositionRequested=true;
                movie?.ReadSessionPosition();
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
                        if (data.GetDouble() > 0 && double.IsFinite(data.GetDouble()))
                        {
                            length=data.GetDouble();
                            RefreshDefaultMarkOut();
                        }
                        RefreshChapters();
                        break;
                    case "time-pos" when data.ValueKind == JsonValueKind.Number:
                        if (!dragging)
                        {
                            position = Math.Max(0,data.GetDouble());
                            if(waitingForSessionFrame && sessionFileLoaded && !sessionPositionRequested &&
                               ActiveSessionView is RecordingViewState saved && Math.Abs(position-saved.Position)<.10)
                            {
                                sessionPositionRequested=true;
                                movie?.ReadSessionPosition();
                            }
                            PreviewPosition(); EndReview(); DrawTimeline();
                        }
                        return;
                    case "pause": paused = data.ValueKind == JsonValueKind.True; break;
                    case "eof-reached":
                        atEnd = data.ValueKind == JsonValueKind.True;
                        if(atEnd && reversePlayback && !paused)PauseMovie(true);
                        break;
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

    private void MovieLoaded()
    {
        playerTimeout.Stop();
        movieReady=true;
        PreviewLook();
        if(deinterlacing!=null)SendDeint();
        Notice("");
    }

    private void RenderMovie()
    {
        if(openingSessionEditor && movieReady && length>0)
        {
            openingSessionEditor=false;
            if(!editing)ToggleEditor(this,new RoutedEventArgs());
        }
        UpdateSessionSourceButton();
        bool metering=movieReady && !paused && !atEnd && !dragging && AudioText.Text!="No audio stream";
        if(peakTimer.IsEnabled && !metering)ReceivePeaks(default);
        peakTimer.IsEnabled=metering;
        EditButton.IsEnabled=!projectLoading && (editing || movieReady && length>0);
        if(editing && atEnd && rangePreview) CancelPreviewRange();
        PlayPause.Content = atEnd ? "Replay" : paused || !movieReady ? "Play" : "Pause";
        RenderShuttle();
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
        UpdateChapterPosition(t);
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

    private void RenderShuttle()
    {
        updatingShuttle=true;
        try
        {
            ShuttleControls.IsEnabled=movieReady;
            DirectionButton.Content=reversePlayback?"◀ Rev":"▶ Fwd";
            DirectionButton.ToolTip=movieClip!=null && RangeExport.IsVob(movieClip.FullPath)
                ?"Continuous reverse playback may be unreliable with VOB files. Remux to MKV for improved reverse navigation without re-encoding."
                :"Toggle forward / reverse playback";
            DirectionButton.SetResourceReference(ForegroundProperty,reversePlayback?"Accent":"Ink");
            PlaybackSpeed.Value=speedIndex;
            int multiplier=Transport.SpeedAt(speedIndex);
            SpeedLabel.Text=multiplier+"×";
            BackTen.Content=$"−{10*multiplier} s"; ForwardTen.Content=$"+{10*multiplier} s";
            BackOne.Content=$"−{multiplier} s"; ForwardOne.Content=$"+{multiplier} s";
            BackFrame.Content=multiplier==1?"|◀":$"◀ {multiplier}f";
            ForwardFrame.Content=multiplier==1?"▶|":$"{multiplier}f ▶";
            BackTen.ToolTip=$"Back {10*multiplier} seconds (Shift + Left)";
            ForwardTen.ToolTip=$"Forward {10*multiplier} seconds (Shift + Right)";
            BackOne.ToolTip=$"Back {multiplier} second(s) (Left)";
            ForwardOne.ToolTip=$"Forward {multiplier} second(s) (Right)";
            BackFrame.ToolTip=$"Step backward {multiplier} frame(s) (comma)";
            ForwardFrame.ToolTip=$"Step forward {multiplier} frame(s) (period)";
        }
        finally { updatingShuttle=false; }
    }

    // User-initiated shuttle changes end bounded previews and replacement auditions.
    private void CancelShuttleReview()
    {
        if(rangePreview || reviewUntil.HasValue || wavePending || wavePlaying)PauseMovie(true);
        CancelPreviewRange();
        reviewUntil=null;
        StopWave();
    }

    private void SetShuttleDirection(bool reverse)
    {
        if(reversePlayback==reverse)return;
        bool boundary=atEnd;
        double restart=reversePlayback?0:position>0 && position<length?position:Transport.ReplayStart(length,true);
        reversePlayback=reverse;
        atEnd=false;
        if(boundary)PauseMovie(true);
        movie?.SetShuttle("play-direction",reverse?"backward":"forward");
        if(boundary)movie?.Send(Transport.Seek(restart,true));
    }

    private void ToggleDirection(object sender,RoutedEventArgs e)
    {
        if(!movieReady || dragging || exporting!=null)return;
        CancelShuttleReview();
        ResetMarkPosition();
        SetShuttleDirection(!reversePlayback);
        RenderMovie();
    }

    // Bounded previews and audio reviews always use chronological 1× playback.
    private void NormalShuttle()
    {
        SetShuttleDirection(false);
        if(speedIndex!=0)
        {
            speedIndex=0;
            movie?.SetShuttle("speed",1);
        }
        RenderShuttle();
    }

    private void TogglePlay()
    {
        if (!movieReady || dragging) return;
        CancelPreviewRange();
        if (atEnd) { ResetMarkPosition(); movie?.Send(Transport.Seek(Transport.ReplayStart(length,reversePlayback),true)); atEnd = false; PauseMovie(false); }
        else PauseMovie(!paused);
    }

    private void PlayMovie(object sender, RoutedEventArgs e) => TogglePlay();
    private void MoviePictureClick(object sender, MouseButtonEventArgs e)
    {
        if (exporting==null && movieReady && e.ClickCount == 2) ToggleScreen();
    }
    private void SkipClick(object sender, RoutedEventArgs e) => Jump(int.Parse((string)((Button)sender).Tag,CultureInfo.InvariantCulture));
    private void Jump(int seconds)
    {
        seconds=Transport.JumpSeconds(seconds,speedIndex);
        ResetMarkPosition();
        CancelPreviewRange();
        if(reversePlayback)movie?.Send(Transport.Seek(Math.Clamp(CurrentEditTime+seconds,0,length),true));
        else movie?.Send("seek",seconds,"relative+exact");
    }
    private void StepClick(object sender, RoutedEventArgs e) => Step((string)((Button)sender).Tag == "1");
    private void Step(bool forward)
    {
        if(!movieReady || dragging || exporting!=null)return;
        ResetMarkPosition();
        CancelShuttleReview();
        PauseMovie(true);
        // The previous/next buttons are chronological, even after reverse play.
        // Keep the selected multiplier and issue a single counted mpv command.
        SetShuttleDirection(false);
        movie?.Send(Transport.FrameStep(forward,speedIndex));
        RenderMovie();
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
        ProjectMenu.Visibility = TopBar.Visibility = BottomBar.Visibility = PlayerHeader.Visibility = movieFull ? Visibility.Collapsed : Visibility.Visible;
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
        if(projectLoading)return;
        // Numeric fields own Enter/Escape and normal text editing keys.
        if(PlaybackSpeed.IsKeyboardFocusWithin && (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown))return;
        if(SessionSources.IsKeyboardFocusWithin || SessionSources.IsDropDownOpen)return;
        if(restoring && Keyboard.FocusedElement is TextBox field && adjustmentFields.ContainsValue(field))return;
        if(restoring && !movieFull && !showInfo)
        {
            if(EdgeChoice.IsDropDownOpen || RestoreMode.IsDropDownOpen || PresetList.IsDropDownOpen)return;
            if(e.Key==Key.Escape){e.Handled=true;CancelRestore(sender,e);return;}
            if(e.OriginalSource is Slider or ComboBox && e.Key is Key.Left or Key.Right or Key.Home or Key.End)return;
        }
        if (movieClip == null || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Windows)) != 0) return;
        if(exporting!=null)return;
        if(CutName.IsKeyboardFocusWithin || e.OriginalSource is TextBox || Keyboard.FocusedElement is TextBox)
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
            case Key.OemPlus or Key.Add when audioToolsActive && waveform!=null && WaveformGraph.IsVisible:
                if(WaveformZoomIn.IsEnabled)WaveformNavigate(WaveformZoomIn,e);
                break;
            case Key.OemMinus or Key.Subtract when audioToolsActive && waveform!=null && WaveformGraph.IsVisible:
                if(WaveformZoomOut.IsEnabled)WaveformNavigate(WaveformZoomOut,e);
                break;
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
