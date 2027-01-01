using System.Reflection;
using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Studio;

public partial class MainWindow : Window
{
    private readonly Preferences prefs;
    private CancellationTokenSource? scanning;
    private bool ready, closing, saveDisabled;
    private bool CustomExports => prefs.Folder == Workspace.Folders.Length && prefs.OutputFolder != null;
    private string Folder => CustomExports ? "Custom Exports" : Workspace.Folders[prefs.Folder];
    private string CurrentPath => CustomExports ? prefs.OutputFolder! : Path.Combine(prefs.Root!, Folder);

    public MainWindow()
    {
        InitializeComponent();
        AppVersion.Text = "v" + typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        App.Log("Start " + AppVersion.Text.Substring(1));
        string? warning;
        try { prefs = Preferences.Load(App.SettingsFile, out warning); }
        catch (Exception ex)
        {
            App.Log(ex.ToString());
            prefs = new();
            saveDisabled = true;
            warning = "Settings could not be read. Saving is disabled for this session. " + ex.Message;
        }
        ApplyTheme();
        SetupCapture();
        SetupPlayback();
        SetupProjectMenu();
        ApplyOrder();
        SetExportFolders();
        Width = prefs.Width;
        Height = prefs.Height;
        if (prefs.X is double x && prefs.Y is double y) { Left = x; Top = y; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => RestoreWindow();
        Loaded += async (_, _) =>
        {
            if (ready) return;
            ready = true;
            if (warning != null) Notify(warning);
            // Initialize the workspace but don't delay a requested project by
            // probing every recording's duration in the background.
            var workspaceScan=Scan();
            try
            {
                var project=ProjectFile.StartupPath(Environment.GetCommandLineArgs().Skip(1).ToArray());
                if(project!=null)OpenProjectPath(project);
                else OfferStartupRecovery();
            }
            catch(Exception ex){Notify("Could not open startup project. "+ex.Message);}
            await workspaceScan;
        };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5 && ready && !PlayerPage.IsVisible)
            {
                e.Handled = true;
                if (CapturePanel.IsVisible || LivePage.IsVisible) { if (preview == null) await RefreshCapture(); }
                else await Scan();
            }
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Bounds rect);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Bounds rect, uint flags);

    private void RestoreWindow()
    {
        // Check a draggable section of the title bar in physical screen coordinates.
        var handle = new WindowInteropHelper(this).Handle;
        if (GetWindowRect(handle, out var rect))
        {
            rect.Left += 64;
            rect.Right = rect.Left + 160;
            rect.Bottom = rect.Top + 28;
            if (MonitorFromRect(ref rect, 0) == IntPtr.Zero)
            {
                Rect a = SystemParameters.WorkArea;
                Width = Math.Min(Width, a.Width);
                Height = Math.Min(Height, a.Height);
                Left = a.Left + (a.Width - Width) / 2;
                Top = a.Top + (a.Height - Height) / 2;
            }
        }
        if (prefs.Maximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (changingSession || writingGain) { e.Cancel = true; return; }
        if (Recording is RecordingJob job)
        {
            e.Cancel = true;
            _ = FinishAndClose(job);
            return;
        }
        if (!ConfirmDiscard()) { e.Cancel = true; return; }
        if(!CanLeaveSession(endSession:true)) { e.Cancel=true; return; }
        closing = true;
        ClosePlayer();
        gainTimer.Stop();
        HaltPreview();
        discovery?.Cancel();
        scanning?.Cancel();
        var r = RestoreBounds;
        if (!r.IsEmpty)
        {
            prefs.X = r.X; prefs.Y = r.Y;
            prefs.Width = r.Width; prefs.Height = r.Height;
        }
        if (WindowState != WindowState.Minimized) prefs.Maximized = WindowState == WindowState.Maximized;
        Save();
        App.Log("Exit");
    }

    private void Save()
    {
        if (saveDisabled) return;
        try { prefs.Save(App.SettingsFile); }
        catch (Exception ex)
        {
            saveDisabled = true;
            Notify("Could not save settings. Changes will last for this session only. " + ex.Message);
        }
    }

    private void Notify(string message)
    {
        App.Log(message);
        MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ApplyTheme()
    {
        void Set(string key, string dark, string light)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(prefs.Light ? light : dark));
            brush.Freeze();
            Resources[key] = brush;
            // Owned dialogs and dropdown popups have their own resource lookup.
            if (key is "Muted" or "ButtonBrush" or "Accent" or "Surface" or "Ink" or "Selected")
                Application.Current.Resources[key] = brush;
        }
        Set("RecordInk", "#FF8093", "#B42640");
        Set("Caution", "#FFC46D", "#964800");
        Set("CanvasBrush", "#0D141C", "#EDF1F5");
        Set("Surface", "#17212C", "#FFFFFF");
        Set("Ink", "#F0F6FA", "#132433");
        Set("Muted", "#A5B7C7", "#526576");
        Set("ButtonBrush", "#283746", "#E7EEF4");
        Set("Selected", "#173F42", "#DDF5EF");
        Set("Accent", "#42DDC4", "#00695E");
        Set("OnAccent", "#092924", "#FFFFFF");
        Theme.Content = prefs.Light ? "Dark mode" : "Light mode";
    }

    private void ToggleTheme(object sender, RoutedEventArgs e)
    {
        prefs.Light = !prefs.Light;
        ApplyTheme();
        ChapterTicks.InvalidateVisual();
        WaveformGraph.InvalidateVisual();
        EqCurve.InvalidateVisual();
        SpectrumGraph.InvalidateVisual();
        Save();
    }

    private bool changingFolders;
    private void SetExportFolders()
    {
        changingFolders = true;
        try
        {
            Folders.ItemsSource = prefs.OutputFolder == null ? Workspace.Folders : Workspace.Folders.Append("Custom Exports").ToArray();
            Folders.SelectedIndex = prefs.Folder;
            bool custom = prefs.OutputFolder != null;
            WorkspaceResetOutputFolder.IsEnabled = EditorResetOutputFolder.IsEnabled = custom;
            string title = custom ? "Output Folder" : "Output Folder (default)";
            string path = custom || prefs.Root != null ? prefs.ExportFolder() : "Choose a workspace";
            EditorOutputLabel.Text = WorkspaceOutputLabel.Text = title;
            WorkspaceOutputPath.Text = EditorOutputPath.Text = path;
            EditorOutputPath.ToolTip = WorkspaceOutputPath.ToolTip = path;
        }
        finally { changingFolders = false; }
    }

    private async void PickOutputFolder(object sender, RoutedEventArgs e)
    {
        if (exporting != null) return;
        var picker = new OpenFolderDialog { Title = "Choose where to save MKV and MP4 exports" };
        if (prefs.Root != null || prefs.OutputFolder != null)
        {
            string current = prefs.ExportFolder();
            picker.InitialDirectory = Directory.Exists(current) ? current : prefs.Root ?? "";
        }
        if (picker.ShowDialog(this) != true) return;
        prefs.SetOutputFolder(picker.FolderName);
        SetExportFolders();
        Save();
        await Scan();
    }

    private async void ResetOutputFolder(object sender, RoutedEventArgs e)
    {
        if (exporting != null) return;
        prefs.SetOutputFolder(null);
        SetExportFolders();
        Save();
        await Scan();
    }

    private async void PickWorkspace(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose the parent folder containing Test Videos, Captures and Exports" };
        if (prefs.Root != null && Directory.Exists(prefs.Root)) picker.InitialDirectory = prefs.Root;
        if (picker.ShowDialog(this) != true) return;
        var chosen = new DirectoryInfo(picker.FolderName);
        int index = Array.FindIndex(Workspace.Folders, f => f.Equals(chosen.Name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && chosen.Parent != null)
        {
            chosen = chosen.Parent;
            prefs.Folder = index;
        }
        prefs.Root = chosen.FullName;
        prefs.SetOutputFolder(prefs.OutputFolder);
        SetExportFolders();
        Save();
        await Scan();
    }

    private async void SelectFolder(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || changingFolders || Folders.SelectedIndex < 0) return;
        prefs.Folder = Folders.SelectedIndex;
        Save();
        await Scan();
    }

    private async void Refresh(object sender, RoutedEventArgs e) => await Scan();

    private async Task Scan()
    {
        scanning?.Cancel();
        using var request = new CancellationTokenSource();
        scanning = request;
        try
        {
            RootLabel.Text = prefs.Root ?? "Choose the parent folder that contains your test videos.";
            RootLabel.ToolTip = prefs.Root;
            Heading.Text = Folder;
            Videos.UnselectAll();
            Videos.ItemsSource = null;
            Play.IsEnabled = ExternalButton.IsEnabled = Browse.IsEnabled = false;
            RemuxVobButton.Visibility = Visibility.Collapsed;
            Summary.Text = "";
            Summary.ToolTip = null;
            FreeSpace.Text = "—";
            Empty.Visibility = Visibility.Visible;
            Create.Visibility = Visibility.Collapsed;
            if (prefs.Root is not string root)
            {
                Hint.Text = "Select a workspace to browse your videos. Existing files stay in place.";
                return;
            }
            string path = CurrentPath;
            bool custom = CustomExports;
            Hint.Text = "Checking folder…";
            var result = await Task.Run(() =>
            {
                if (custom && !Directory.Exists(path)) throw new IOException("Output folder unavailable. Reconnect the drive or choose another folder.");
                if (!custom && !Directory.Exists(root)) throw new IOException("Workspace unavailable. Reconnect the drive or choose another folder.");
                string free = "—";
                try { free = Workspace.FormatSize(Workspace.AvailableBytes(Directory.Exists(path) ? path : root)); }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                { App.Log("Free space unavailable: " + ex.Message); }
                return (free, clips: Directory.Exists(path) ? Workspace.Read(path, request.Token) : null);
            });
            if (request.IsCancellationRequested) return;
            FreeSpace.Text = result.free;
            if (result.clips == null)
            {
                Hint.Text = $"Could not find the {Folder} folder in this workspace.";
                Create.Content = "Create " + Folder;
                Create.Visibility = Visibility.Visible;
                return;
            }
            Browse.IsEnabled = true;
            Videos.ItemsSource = result.clips;
            ApplyOrder();
            int count = result.clips.Count;
            Summary.Text = $"{count} {(count == 1 ? "video" : "videos")}   ·   {Workspace.FormatSize(result.clips.Sum(c => c.Bytes))}";
            Hint.Text = "No supported videos in this folder.";
            Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
            App.Log($"Indexed {count} videos in {Folder}");
            await LoadLengths(result.clips,request.Token);
            if(!request.IsCancellationRequested && order.Column=="Length")ApplyOrder();
        }
        catch (Exception ex)
        {
            if (request.IsCancellationRequested) return;
            App.Log(ex.ToString());
            Hint.Text = ex.Message;
        }
        finally { if (scanning == request) scanning = null; }
    }

    private async void CreateFolder(object sender, RoutedEventArgs e)
    {
        if (prefs.Root is not string root) return;
        var path = CurrentPath;
        Create.Visibility = Visibility.Collapsed;
        try
        {
            await Task.Run(() =>
            {
                if (!Directory.Exists(root)) throw new IOException("The workspace is unavailable.");
                Directory.CreateDirectory(path);
            });
            App.Log("Created folder: " + path);
        }
        catch (Exception ex) { if (!closing) Notify(ex.Message); }
        if (!closing) await Scan();
    }

    private void Launch(string path, bool folder)
    {
        try
        {
            if (folder ? !Directory.Exists(path) : !File.Exists(path))
                throw new IOException("Item unavailable. Press F5 to refresh.");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) { Notify("Windows could not open this item. " + ex.Message); }
    }

    private void ShowAbout(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow { Owner = this, Icon = Icon };
        foreach (var key in new[] { "Surface", "CanvasBrush", "Ink", "OnAccent", "Muted", "Accent", "ButtonBrush" })
            about.Resources[key] = Resources[key];
        about.CloseButton.Style = (Style)Resources["Primary"];
        about.VersionLabel.Text = AppVersion.Text + "   ·   " + RuntimeInformation.ProcessArchitecture;
        about.RuntimeLabel.Text = RuntimeInformation.FrameworkDescription;
        about.CloseButton.Click += (_, _) => about.Close();
        about.ShowDialog();
    }

    private void ShowLogs(object sender, RoutedEventArgs e) => Launch(App.Logs, true);
    private void OpenFolder(object sender, RoutedEventArgs e) => Launch(CurrentPath, true);
    private Clip[] SelectedVideos => Workspace.SelectedRows(Videos.Items,Videos.SelectedItems);
    private Clip? SelectedVideo => Videos.SelectedItems.Count==1
        ? Workspace.SelectedRow(Videos.Items,Videos.SelectedIndex,Videos.SelectedItem):null;

    private void SelectClip(object sender, SelectionChangedEventArgs e)
    {
        var selected=SelectedVideos;
        bool multi=selected.Length>1;
        bool supported=multi && RecordingSession.Supports(selected);
        Play.IsEnabled=selected.Length==1 || supported;
        ExternalButton.IsEnabled=selected.Length==1;
        Play.Content=multi?$"Edit {selected.Length} recordings":"Play selected";
        Play.ToolTip=multi && !supported?"Multi-recording editing supports MKV, MP4 and standalone VOB files.":
            "Play one recording or edit selected MKV/MP4/VOB files (Enter).";
        if(RemuxVobButton!=null)RemuxVobButton.Visibility=selected.Length==1 && RangeExport.IsVob(selected[0].FullPath)
            ?Visibility.Visible:Visibility.Collapsed;
    }

    private void OpenClip(object sender, RoutedEventArgs e)
    {
        var selected=SelectedVideos;
        if(selected.Length==1)StartPlayer(selected[0]);
        else if(selected.Length>1 && RecordingSession.Supports(selected))OpenRecordingSession(selected);
    }
    private void DoubleClickClip(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Videos, source) is ListBoxItem row &&
            Videos.ItemContainerGenerator.ItemFromContainer(row) is Clip clip)
        {
            if(Videos.SelectedItems.Count>1 && Videos.SelectedItems.Contains(clip))
            {
                OpenClip(sender,e);
                return;
            }
            Videos.UnselectAll();
            Videos.SelectedItem = clip;
            if (ReferenceEquals(SelectedVideo,clip)) StartPlayer(clip);
        }
    }
    private void ClipKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; OpenClip(sender, e); }
    }
}
