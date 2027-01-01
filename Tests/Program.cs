using Studio;
using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var temp = Directory.CreateTempSubdirectory("VCS-check-");
var root = Path.Combine(temp.FullName, "VHS Capture Studio");
var file = Path.Combine(temp.FullName, "Profile", "settings.json");
int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException("Failed: " + name);
    Console.WriteLine("PASS " + name);
    passed++;
}
try
{
    if(args.Contains("--section-ab-only")){await SectionComparisonChecks.Run(Check,temp.FullName);Console.WriteLine($"{passed} checks passed.");return;}
    if(args.Contains("--audio-only")){await AudioToolsChecks.Run(Check,temp.FullName);Console.WriteLine($"{passed} checks passed.");return;}
    if(args.Contains("--editor-only")){await EditorChecks.Run(Check);Console.WriteLine($"{passed} checks passed.");return;}
    if(args.Contains("--history-only")){HistoryLabelChecks.Run(Check);Console.WriteLine($"{passed} checks passed.");return;}
    ProjectChecks.Run(Check,temp.FullName);
    ProjectRecoveryChecks.Run(Check,temp.FullName);
    ProjectMembershipChecks.Run(Check,temp.FullName);
    HistoryLabelChecks.Run(Check);
    if(args.Contains("--project-only")){Console.WriteLine($"{passed} checks passed.");return;}
    WorkspaceSelectionChecks.Run(Check);
    SessionAssemblyChecks.Run(Check);
    await SessionAssemblyExportChecks.Run(Check,temp.FullName);
    VobChecks.Run(Check);
    await VobChecks.RunMedia(Check,temp.FullName);
    DvdChecks.Run(Check,temp.FullName);
    ChapterChecks.Run(Check);
    await AudioToolsChecks.Run(Check,temp.FullName);
    await SectionComparisonChecks.Run(Check,temp.FullName);
    await WaveformChecks.Run(Check,temp.FullName);
    MonitorViewportChecks.Run(Check);
    EqualizerChecks.Run(Check,temp.FullName);
    await SpectrumChecks.Run(Check,temp.FullName);
    var p = Preferences.Load(file, out string? warning);
    Check(!p.Light && p.Root == null && warning == null && p.Folder == 0, "First launch defaults");
    var routes=new Preferences{Root=root};
    Check(routes.ExportFolder()==Path.Combine(root,"Exports"),"All formats default to workspace Exports");
    routes.SetOutputFolder(Path.Combine(temp.FullName,"Other drive"));
    routes.Folder=3;
    routes.Save(file);
    var loaded=Preferences.Load(file,out _);
    Check(loaded.Folder==3 && loaded.ExportFolder()==routes.OutputFolder,
        "Shared output folder persists for MKV and MP4");
    Check(loaded.AssemblyOutputFolder==null && loaded.AssemblyExportFolder()==loaded.ExportFolder(),"Old settings default assembly destination to normal exports");
    string assemblyFolder=Directory.CreateDirectory(Path.Combine(temp.FullName,"Assembly folder")).FullName;
    loaded.SetAssemblyOutputFolder(assemblyFolder+Path.DirectorySeparatorChar);
    loaded.Save(file);
    loaded=Preferences.Load(file,out _);
    Check(loaded.AssemblyOutputFolder==assemblyFolder && loaded.AssemblyExportFolder()==assemblyFolder &&
          loaded.ExportFolder()==routes.OutputFolder && loaded.Folder==3,"Assembly destination persists independently of workspace and normal export folder");
    loaded.SetAssemblyExportSize(840,1100);
    loaded.Save(file);loaded=Preferences.Load(file,out _);
    Check(loaded.AssemblyExportSize(1920,1440)==(840d,1100d)&&loaded.Width==1100&&loaded.Height==700,
        "Assembly export dimensions persist independently of main window");
    Check(loaded.AssemblyExportSize(800,600)==(800d,600d)&&loaded.AssemblyExportHeight==1100,
        "Assembly size clamps to smaller work area without discarding stored size");
    loaded.SetAssemblyExportSize(double.NaN,-1);
    Check(loaded.AssemblyExportSize(1920,1080)==(620d,720d),"Invalid dimensions restore defaults");
    Directory.Delete(assemblyFolder);
    Check(loaded.AssemblyExportFolder()==loaded.ExportFolder() && loaded.AssemblyOutputFolder==assemblyFolder,
          "Unavailable assembly destination falls back without forgetting the remembered path");
    Directory.CreateDirectory(assemblyFolder);
    Check(loaded.AssemblyExportFolder()==assemblyFolder,"Reconnected assembly folder resumes");
    loaded.SetAssemblyOutputFolder("relative");
    Check(loaded.AssemblyOutputFolder==null && loaded.AssemblyExportFolder()==loaded.ExportFolder(),"Reject relative assembly destination");
    var lowWriter=new RangeExport("","",_=>{}){Space=path=>path==routes.OutputFolder ? 0 : long.MaxValue};
    try { lowWriter.CheckSpace(loaded.ExportFolder()); throw new Exception("Expected low space guard"); }
    catch(IOException){Check(true,"Check custom destination free space");}
    Check(File.ReadAllText(file).Contains("\"Mp4Folder\""),"Existing 0.9.8 folder preference stays compatible");
    loaded.SetOutputFolder(Path.Combine(root,"Exports")+Path.DirectorySeparatorChar);
    Check(loaded.OutputFolder==null && loaded.Folder==2,"Choosing the default restores the workspace entry");
    loaded.Root=Path.Combine(temp.FullName,"Other workspace");
    Check(loaded.ExportFolder()==Path.Combine(loaded.Root,"Exports"),"Default follows workspace changes");
    loaded.SetOutputFolder(routes.OutputFolder);
    loaded.SetOutputFolder(null);
    Check(loaded.ExportFolder()==Path.Combine(loaded.Root,"Exports"),"Reset restores current workspace Exports");
    p.Light = true;
    p.Root = root;
    p.Folder = 2;
    p.X = -860;
    p.Y = 10;
    p.Width = 930;
    p.Height = 640;
    p.Maximized = true;
    p.Save(file);
    var again = Preferences.Load(file, out warning);
    Check(again.Root == root && again.Light && again.Folder == 2 && warning == null, "Workspace, folder and theme");
    Check(again is { X: -860, Y: 10, Width: 930, Height: 640, Maximized: true }, "Window state and secondary monitor coordinates");
    Check(!Directory.Exists(root), "Saving preferences never creates media folders");
    p.Folder = 77;
    p.Width = -1;
    p.Save(file);
    again = Preferences.Load(file, out warning);
    Check(again.Folder == 0 && again.Width == 1100 && again.Light, "Invalid selection and size recovery");
    Check(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.tmp").Length == 0, "No temp files left after replacement");
    File.WriteAllText(file, "{broken");
    again = Preferences.Load(file, out warning);
    Check(warning != null && !again.Light && !File.Exists(file), "Corrupt JSON recovery");
    Check(File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.invalid").Single()) == "{broken", "Preserve original settings");
    File.WriteAllText(file, """{"Root":"relative"}""");
    Check(Preferences.Load(file, out warning).Root == null && warning != null, "Reject relative workspace");
    string videos = Path.Combine(root, "Test Videos");
    try { Workspace.Read(videos, default); throw new Exception("Missing folder should fail"); }
    catch (DirectoryNotFoundException) { Check(!Directory.Exists(videos), "Missing folder stays missing"); }
    Directory.CreateDirectory(videos);
    Check(Workspace.Read(videos, default).Count == 0, "Empty folder");
    string[] names = { "VHS_Capture_001.mkv", "VHS_FrameHashes.txt", "VHS_Integrity.log", "VHS_Test.mkv", "VHS_Test2.MKV", "ignore.mkv.exe" };
    foreach (var name in names) File.WriteAllText(Path.Combine(videos, name), "sample");
    Directory.CreateDirectory(Path.Combine(videos, "Nested"));
    File.WriteAllText(Path.Combine(videos, "Nested", "extra.mp4"), "inner");
    File.SetLastWriteTime(Path.Combine(videos, names[0]), DateTime.Today.AddDays(-1));
    var list = Workspace.Read(videos, default);
    Check(list.Count == 3 && list.All(c => c.Name.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase)), "Top-level videos only, case insensitive");
    Check(list.Last().Name == names[0], "Newest files first");
    Check(list.Sum(c => c.Bytes) == 18 && names.All(n => File.ReadAllText(Path.Combine(videos, n)) == "sample"), "Accurate sizes and unchanged files");
    try { Workspace.Read(videos, new CancellationToken(true)); throw new Exception("Expected cancellation"); }
    catch (OperationCanceledException) { Check(true, "Cancel a scan"); }
    Check(Workspace.FormatSize(3L << 40) == "3 TiB" && Workspace.FormatSize(1536) == "1.5 KiB", "Large drive and file units");
    File.WriteAllText(file, """{"Light":true,"Folder":1,"Width":930,"Height":660}""");
    var migrated = Preferences.Load(file, out warning);
    Check(warning == null && migrated.Light && migrated.Width == 930 && migrated.Profile == null, "0.1.0 settings migration");
    const string listing = """
        [dshow @ 000001] "HD Web Camera" (video)
        [dshow @ 000001]   Alternative name "@device_pnp_camera"
        [dshow @ 000001] "VIDBOX VCDE8 Video" (video)
        [dshow @ 000001]   Alternative name "@device_pnp_\\?\usb#VID"
        [dshow @ 000001] "Headset Microphone (HyperX)" (audio)
        [dshow @ 000001]   Alternative name "@device_cm_headset"
        [dshow @ 000001] "Line (VIDBOX VCDE8 Audio)" (audio)
        [dshow @ 000001]   Alternative name "@device_cm_audio"
        [in#0 @ 000001] Error opening input: Immediate exit requested
        """;
    var devices = DirectShow.Devices(listing);
    Check(devices.Count == 4 && devices.Count(d => d.Video) == 2, "Current DirectShow format with exit diagnostics");
    var (video, audio) = DirectShow.Choose(devices, null);
    Check(video?.Name == "VIDBOX VCDE8 Video" && audio?.Name == "Line (VIDBOX VCDE8 Audio)", "Pair VIDBOX only");
    Check(video?.Key == @"@device_pnp_\\?\usb#VID" && audio?.Key == "@device_cm_audio", "Device aliases");
    Check(DirectShow.Choose(devices.Take(3).ToList(), null) == (null, null), "No fallback to headset");
    Check(DirectShow.Choose(devices.Append(devices[1] with {Alias="another"}).ToList(), null) == (null, null), "Ambiguous VCDE8 inputs");
    var old = DirectShow.Devices("""
        [dshow @ 0] DirectShow video devices (some may be both video and audio devices)
        [dshow @ 0] "USB A"
        [dshow @ 0] "USB A"
        [dshow @ 0] DirectShow audio devices
        [dshow @ 0] "Microphone"
        """);
    Check(old.Count == 3 && old[1].Index == 1 && !old[1].CanRemember && !old[2].Video, "Legacy lists and duplicate names");
    var dual = DirectShow.Devices("\"Recorder\" (video, audio)\nAlternative name \"@device_one\"\n\"Unrelated\" (none)");
    Check(dual.Count == 2 && dual.All(d => d.Alias == "@device_one"), "Combined device and unknown types");
    const string options = """
        [dshow @ 0] DirectShow video device options (from video devices)
        [dshow @ 0]   pixel_format=yuyv422  min s=720x576 fps=25 max s=720x576 fps=25
        [dshow @ 0]   pixel_format=yuyv422  min s=720x480 fps=29.97 max s=720x480 fps=29.97 (tv, bt470bg)
        [dshow @ 0]   pixel_format=yuyv422  min s=720x480 fps=29.970 max s=720x480 fps=29.970
        [dshow @ 0]   pixel_format=yuyv422  min s=352x240 fps=29.97 max s=352x240 fps=29.97
        [dshow @ 0]   vcodec=mjpeg  min s=640x480 fps=5 max s=1920x1080 fps=30
        [dshow @ 0]   pixel_format=yuyv422  min s=0x0 fps=0 max s=0x0 fps=0
        """;
    var modes = DirectShow.ReadModes(options);
    Check(modes.Count == 5 && modes.Count(m => m.Endpoint && m.Compressed) == 2, "Mode deduplication, bounds and codec support");
    var ntsc = DirectShow.ChooseMode(modes, null)!;
    Check(ntsc.IsNtsc && ntsc.Width == 720 && ntsc.Format == "yuyv422", "Default NTSC mode");
    Check(DirectShow.ChooseMode(modes, modes[0].Key)!.IsPal, "Saved PAL selection beats default");
    Check(DirectShow.ChooseMode(modes, "invalid") == null, "No mode substitution");
    Check(DirectShow.ReadModes("Could not find video device").Count == 0, "Missing device output");
    migrated.Profile = new(video!.Key, video.Name, audio!.Key, audio.Name, ntsc.Key, "4:3", "Top field first");
    migrated.ToolFolder = temp.FullName;
    migrated.Save(file);
    var restored = Preferences.Load(file, out warning);
    Check(restored.Profile == migrated.Profile && restored.ToolFolder == temp.FullName && restored.Light, "Profile and tool folder round trip");
    Check(DirectShow.Choose(devices.AsEnumerable().Reverse().ToList(), restored.Profile) == (video, audio), "Stable IDs after reorder");
    Check(DirectShow.Choose(devices, migrated.Profile with { AudioId = "" }) == (null, null), "Incomplete profile cannot substitute an input");
    var changed = devices.Select(d => d == video ? d with {Alias="other"} : d).ToList();
    Check(DirectShow.Choose(changed, restored.Profile) == (null, audio), "Replaced hardware with same display name");
    string bin = Directory.CreateDirectory(Path.Combine(temp.FullName, "my bin")).FullName;
    string fake = Path.Combine(bin, "ffmpeg.exe");
    File.WriteAllText(fake, "");
    Check(MediaTools.Locate("ffmpeg", null, temp.FullName, bin) == fake, "Tool search with spaces");
    Check(MediaTools.Locate("ffmpeg", root, temp.FullName, bin) == null, "Explicit folder takes precedence");
    Check(MediaTools.Locate("ffmpeg", null, temp.FullName, ".") == null, "Skip implicit working directory");
    string localApp = Path.Combine(temp.FullName, "Local build");
    string installedApp = Path.Combine(temp.FullName, "Installed app");
    string localBundle = Directory.CreateDirectory(Path.Combine(localApp, "Tools", "FFmpeg")).FullName;
    string installedBundle = Directory.CreateDirectory(Path.Combine(installedApp, "Tools", "FFmpeg")).FullName;
    Check(MediaTools.FindBundledFolder(localApp, installedApp) == null, "Missing bundled tools do not select PATH");
    File.WriteAllText(Path.Combine(localBundle, "ffmpeg.exe"), "");
    File.WriteAllText(Path.Combine(installedBundle, "ffmpeg.exe"), "");
    File.WriteAllText(Path.Combine(installedBundle, "ffprobe.exe"), "");
    Check(MediaTools.FindBundledFolder(localApp, installedApp) == installedBundle, "Incomplete local bundle falls back to installed pair");
    Check(MediaTools.Locate("ffmpeg", installedBundle, localApp, bin) == Path.Combine(installedBundle, "ffmpeg.exe") &&
          MediaTools.Locate("ffprobe", installedBundle, localApp, bin) == Path.Combine(installedBundle, "ffprobe.exe"),
        "Explicit bundled selection overrides external PATH for both tools");
    File.WriteAllText(Path.Combine(localBundle, "ffprobe.exe"), "");
    Check(MediaTools.FindBundledFolder(localApp, installedApp) == localBundle, "Complete app-local bundle takes precedence");
    var tool = new MediaTools(_ => {});
    if (OperatingSystem.IsLinux() && File.Exists("/usr/bin/ffmpeg") && File.Exists("/usr/bin/ffprobe"))
    {
        File.Delete(fake);
        File.CreateSymbolicLink(fake, "/usr/bin/ffmpeg");
        File.CreateSymbolicLink(Path.Combine(bin, "ffprobe.exe"), "/usr/bin/ffprobe");
        var enc = await tool.Inspect("ffmpeg", bin, default);
        var probe = await tool.Inspect("ffprobe", bin, default);
        Check(enc.Ready && probe.Ready, "Real FFmpeg and FFprobe version queries");
        Check(DirectShow.Devices(await tool.Devices(fake, default)).Count == 0, "Unsupported dshow build produces no false positives");
        File.Delete(fake);
        string script = """
            #!/bin/sh
            case "$*" in
                *list_devices*) echo '"VIDBOX VCDE8 Video" (video)' >&2; exit 1;;
                *list_options*) test "${10}" = 'video=VIDBOX VCDE8 Video' || exit 2
                    echo 'pixel_format=yuyv422 min s=720x480 fps=29.97 max s=720x480 fps=29.97' >&2; exit 1;;
                *) sleep 5;;
            esac
            """;
        File.WriteAllText(fake, script);
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var stub = DirectShow.Devices(await tool.Devices(fake, default)).Single();
        Check(stub.Name == video.Name, "Nonzero exit with valid stderr listing");
        Check(DirectShow.ReadModes(await tool.Options(fake, stub, default)).Single().IsNtsc, "Quoted video argument with spaces");
        try { await tool.Run(fake, [], default, 100); throw new Exception("Missing timeout"); }
        catch (TimeoutException) { Check(true, "Terminate stalled process"); }
        using var stop = new CancellationTokenSource(100);
        try { await tool.Run(fake, [], stop.Token); throw new Exception("Missing cancellation"); }
        catch (OperationCanceledException) { Check(true, "Cancel active process"); }
    }

    // Exercise the two devices shown in the workstation screenshots.
    string catalog = Path.Combine(temp.FullName, "Profile", "profiles.json");
    var fresh = ProfileBook.Open(catalog, null);
    Check(fresh.Items.Length == 0 && !File.Exists(catalog), "Empty installation");
    var legacy = restored.Profile!;
    string originalSettings = File.ReadAllText(file);
    var imported = ProfileBook.Open(catalog, legacy);
    Guid tapeId = imported.DefaultId;
    Check(imported.Items.Length == 1 && imported.Find(tapeId)?.Settings == legacy, "Import 0.2.0 exactly");
    Check(imported.Find(tapeId)?.Name == "VIDBOX VCDE8 – 720×480", "Imported VIDBOX label");
    Check(File.ReadAllText(file) == originalSettings, "Import leaves settings intact");
    Check(ProfileBook.Open(catalog, legacy).DefaultId == tapeId, "Repeated launch does not re-import");
    var renamed = imported.Rename(tapeId, "  VIDBOX – VHS NTSC   ");
    Check(renamed.Find(tapeId)?.Name == "VIDBOX – VHS NTSC" && renamed.DefaultId == tapeId, "Rename and trim while retaining default");
    var webcamMode = new InputMode("mjpeg", 1920, 1080, 30, true, false);
    var mic = new InputDevice("Microphone (Mic-HD Web Camera)", "@device_cm_mic", false, 0, 1);
    var webcam = devices.First(d => d.Name == "HD Web Camera");
    var camSettings = new CaptureProfile(webcam.Key, webcam.Name, mic.Key, mic.Name,
        webcamMode.Key, "16:9", "Use source flag");
    var pair = renamed.Add("HD Webcam", camSettings);
    Guid camId = pair.Items.Last().Id;
    Check(pair.DefaultId == tapeId && camId != tapeId && pair.Items.Length == 2, "Save as keeps original default");
    Check(pair.Find(tapeId)?.Settings == legacy && renamed.Items.Length == 1, "Save as preserves original settings");
    var inputs = devices.Append(mic).ToList();
    pair.Write(catalog);
    pair = ProfileBook.Open(catalog, legacy);
    Check(pair.Find(camId)?.Settings == camSettings && pair.Items.Length == 2, "Webcam and aspect/field settings after restart");
    Check(DirectShow.Choose(inputs, pair.Find(camId)!.Settings) == (webcam, mic), "Load webcam and paired mic");
    Check(DirectShow.ChooseMode([ntsc, webcamMode], pair.Find(camId)!.Settings.ModeKey) == webcamMode, "Restore MJPEG mode");
    Check(DirectShow.Choose(inputs, pair.Find(tapeId)!.Settings) == (video, audio), "Switch back to tape inputs");
    Check(DirectShow.Choose(inputs.Where(d => d != video && d != audio).ToList(), pair.Find(tapeId)!.Settings)
        == (null, null), "Missing VIDBOX never falls back to webcam");
    var defaults = pair.MakeDefault(camId);
    defaults.Write(catalog);
    Check(ProfileBook.Open(catalog, legacy).DefaultId == camId, "User-selected default survives startup");
    var edit = defaults.Update(camId, camSettings with { FieldOrder = "Bottom field first" });
    Check(edit.Find(camId)?.Settings.FieldOrder == "Bottom field first" && edit.Find(tapeId)?.Settings == legacy,
        "Save affects only the selected profile");
    Check(edit.Rename(camId, "HD WEBCAM").Find(camId)?.Name == "HD WEBCAM", "Case-only rename");
    void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException)
        { Check(true, message); return; }
        throw new Exception("Unexpected success: " + message);
    }
    Reject(() => pair.Add(" hd webcam ", legacy), "Reject duplicate name ignoring case and spaces");
    Reject(() => pair.Rename(camId, "vidbox – VHS ntsc"), "Reject duplicate rename");
    Reject(() => pair.Add("  ", legacy), "Reject blank name");
    Reject(() => pair.Add("a\nb", legacy), "Reject multiline name");
    Reject(() => pair.Add(new string('x',61), legacy), "Reject overlong name");
    Reject(() => pair.MakeDefault(Guid.NewGuid()), "Reject invalid default ID");
    Reject(() => pair.Remove(Guid.NewGuid()), "Reject unknown deletion");
    var remaining = edit.Remove(tapeId);
    Check(remaining.DefaultId == camId && remaining.Items.Length == 1, "Delete non-default");
    var tapeOnly = defaults.Remove(camId);
    Check(tapeOnly.DefaultId == tapeId && tapeOnly.Items.Length == 1, "Delete default and choose fallback");
    var empty = tapeOnly.Remove(tapeId);
    empty.Write(catalog);
    Check(ProfileBook.Open(catalog, legacy).Items.Length == 0 && empty.DefaultId == Guid.Empty,
        "Deleting last entry never resurrects legacy profile");
    var restarted = empty.Add("Family tape", legacy);
    Check(restarted.Items[0].Id == restarted.DefaultId, "First new profile becomes default");
    restarted.Write(catalog);
    string safe = File.ReadAllText(catalog);
    Reject(() => new ProfileBook(Guid.NewGuid(), restarted.Items).Write(catalog), "Validate before replacing file");
    Check(File.ReadAllText(catalog) == safe, "Failed validation leaves prior book untouched");
    File.WriteAllText(catalog, "{broken");
    Reject(() => ProfileBook.Open(catalog, legacy), "Corrupt profiles reported");
    Check(File.ReadAllText(catalog) == "{broken", "Corrupt file never overwritten by migration");
    Check(File.ReadAllText(file) == originalSettings, "Profile operations leave workspace preferences untouched");
    await ClippingChecks.Run(Check,temp.FullName);
    await PlaybackChecks.Run(Check);
    await EditorChecks.Run(Check);
    GainChecks.Run(Check);
    MeterChecks.Run(Check);
    await PreviewChecks.Run(Check);
    await RecordingChecks.Run(Check);
    Console.WriteLine($"{passed} checks passed.");
}
finally { temp.Delete(true); }
