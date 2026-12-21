[VHS Capture Studio v1.0.0](../README.md) · [Release notes](../CHANGELOG.md)

# Build and test on Windows

Use the .NET 11 SDK, the Visual Studio .NET desktop development workload, and Inno Setup 6.3 or later. Keep FFmpeg, FFprobe and mpv installed separately.

1. Open `VHSStudio.sln` and rebuild **Release**. Check for **v1.0.0** in the header and **About VCS** in both themes.
2. Run a short capture test or open an existing FFV1 recording with known field order. Check the dimensions, audio and field order in **Recording info**.
3. Export a short scene with fast movement using **Auto**. For 29.97 fps interlaced NTSC, expect 59.94 fps progressive output. Listen for sync and check for uneven motion, particularly around joins.
4. Export a lossless trim to a separate folder. Confirm that the original stays intact and that existing settings and saved ranges survive reopening.
5. Close VCS and run `Build-Installer.cmd`. Install `bin\Installer\VCS-1.0.0-win-x64-SelfContained-Setup.exe`. Check that the app launches, the [MIT license](../LICENSE) is beside the executable and the installed version can play a recording.

## Field order

On some FFV1 recordings, FFprobe's stream tag (`tb` or `bt`) and the decoded frames disagree. When opening such a recording, VCS asks FFprobe to check up to 12 video packets at the start. Consistent interlaced flags give **Top field first** or **Bottom field first**. Conflicts show **Mixed field order**. Missing flags or a timeout leave the order uncertain. The sample describes the flags near the start of the file. It cannot determine whether a capture device tagged the original signal correctly.

Workspace duration scans and export preparation skip the extra probe. MP4 Auto continues to use FFmpeg's automatic parity on decoded frames. No saved source or field setting is modified.

## If field order looks wrong

In PowerShell, replace the path if necessary. These commands read only the source. Compare the first command's stream tag with the second command's frame flags. For interlaced frames, `top_field_first=1` means top first and `0` means bottom first.

```powershell
$clip = 'E:\VHS Capture Studio\Captures\Basketball-Timed.mkv'
ffprobe -v error -select_streams V:0 -show_entries stream=codec_name,field_order -of default $clip
ffprobe -v error -select_streams V:0 -read_intervals '%+#12' -show_entries frame=interlaced_frame,top_field_first -of compact $clip
```

When reporting a problem, include the Recording info screenshot, FFprobe version, both outputs and the timestamp of any visible stutter. Review logs for private paths before sharing them.

## Optional automated checks

Set `VCS_TEST_FFMPEG` to the full path to ffmpeg.exe with ffprobe.exe beside it, then run `dotnet run --project Tests/Checks.csproj -c Release`. The field-order checks generate temporary moving footage for both field orders and compare the Auto output with explicit correct and reversed parity. The single and joined MP4 checks use libx264 when available.
