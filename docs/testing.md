[VHS Capture Studio v1.2.1](../README.md) · [Release notes](../CHANGELOG.md)

# Build and test on Windows

Use the .NET 11 SDK, the Visual Studio .NET desktop development workload, and Inno Setup 7.1.1. See the [build prerequisites](../README.md#build-from-source).

1. Open `VHSStudio.sln` and rebuild **Release**. Check for **v1.2.1** in the header and **About VCS** in both themes.
2. Run a short capture test or open an existing FFV1 recording with known field order. Check the dimensions, audio and field order in **Recording info**.
3. Export a short scene with fast movement using **Auto**. For 29.97 fps interlaced NTSC, expect 59.94 fps progressive output. Listen for sync and check for uneven motion, particularly around joins.
4. Export a lossless trim to a separate folder. Confirm that the original stays intact and that existing settings and saved ranges survive reopening.
5. Close VCS and run `Build-Installer.cmd`. Install `bin\Installer\VCS-1.2.1-win-x64-Online-Setup.exe`. Check that the app launches, the [MIT license](../LICENSE) is beside the executable and the installed version can play a recording.

## Verify the online installer

- Start with a clean Windows x64 account or VM. Disconnect before clicking Install. Confirm the download fails clearly, reconnect and retry. Also test cancelling the download on a machine with an existing installation and verify it still launches.
- For a private negative test, change one hex digit in a hash in a disposable copy of VCS.iss. Confirm Setup rejects the download before installing files. Discard the test installer and restore the original checksum.
- Check the installed THIRD-PARTY-NOTICES.md, the runtime licenses and Tools/FFmpeg/LICENSE. Confirm the media tools under Program Files work after disconnecting from the internet.
- In a fresh PowerShell session, verify the installed copies directly. Expect FFmpeg Full 9.1, libsvtav1, FFprobe 9.1 and mpv revision afd386480c (possibly abbreviated).

```powershell
$tools = Join-Path $env:ProgramFiles 'VHS Capture Studio\Tools'
& "$tools\FFmpeg\ffmpeg.exe" -version
& "$tools\FFmpeg\ffmpeg.exe" -hide_banner -encoders | Select-String libsvtav1
& "$tools\FFmpeg\ffprobe.exe" -version
& "$tools\mpv\mpv.exe" --no-config --version | Out-String
```

## Verify the installed tools

- Install on a PC without developer tools. Before installing capture drivers, open Settings and verify all executable paths point inside the installed Tools folder. Confirm Python reports Ready.
- Open a short local clip, play it, force an uncached static scan and preview a Python restoration preset. Export a short AV1 clip using software encoding to exercise `libsvtav1`.
- Upgrade a workstation with saved external paths. Verify those choices survive. Switch to the bundled tools, restart VCS and check the paths again.
- Install the capture driver and run a 30-second recording test. Check picture, sound and sync.

## Workspace selection after Back

1. In Custom Exports, double-click a video. Return with Back and switch to Captures. Play selected and Open externally should be disabled until you select a row.
2. Single-click a different capture and press Play selected. Check the player title and full path. Repeat with Enter, double-click and Open externally.
3. Repeat after visiting Edit on the first video, then again without opening Edit. Try a mapped output drive and two local folders. Include two files with the same name in different folders.
4. Select a row while lengths are loading and sort by Length. Check that the same video stays selected. Refresh and confirm that neither button reopens a previous selection.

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

## Clipping scan walkthrough

1. Open a stereo FFV1 capture. Scan the recording under Audio Tools → Audio analysis · clipping. Check playback, scrubbing and resizing during the scan. Check both themes.
2. Compare the full-scale totals to the same untrimmed capture's statistics. Confirm that playback gain, channel mapping and peak limiting leave scan results unchanged.
3. Mark a smaller interval around one event. Open This range with inherited settings and scan. Confirm marks stay aligned to the recording timeline. Check the selected interval in the summary.
4. Clear the marks, cancel a long scan and close the editor during another scan. Reopen a different recording and check that no old marks return.

## Mark navigation

1. Scan an entire recording and compare the elapsed time with a stopwatch. Check a short range as well.
2. While paused, choose Next mark. Verify the channel and timestamp. The playhead should land two seconds earlier, bounded by the start of the scan. Press Play and listen.
3. Step through close marks in both directions. Check the count wraps. Scrub elsewhere and confirm the next search begins at the new position.
4. Verify that clearing, rescanning, canceling or closing the editor removes stale navigation. A scan with no red marks should show no navigation controls.

## Audio Tools and MP4 transitions

- Scan a short noisy range. Toggle each color separately and together. Red should win at overlaps. Reopen the same range and scan again for **(cached)**. Force a fresh scan and compare the totals.
- Open Audio restoration in both themes. Confirm filters start Off and reset when another recording opens. Load a whole WAV, preview the projector preset and compare with Off at the same point. Save a filtered WAV, measure loudness and check sync at both ends of a remux.
- Apply filters to a source range. Check its WAV duration and preview. Switch to Replacement WAV and check that the original extraction is unfiltered. Confirm that a range remux keeps surrounding audio. Cancel a loudness measurement and verify the editor unlocks.
- Switch tabs with an unsaved range. Confirm the name and In/Out points survive. Try an entire WAV and an excerpt. Preview the full WAV, change delay, return to original sound, and check that video editing restores the existing preview settings.
- Mark the middle of three scenes. Extract the middle WAV and switch replacement between Entire video and Current range. Confirm that the measured offset resets to zero for the range and returns for the whole video. Try a short and a long WAV. Check that only the selected interval is padded or trimmed.
- Preview both boundaries in mpv, then remux. Confirm that both outside scenes keep their audio. Repeat with Silence audio outside range and confirm both are quiet. Compare video duration and listen to stereo channels separately.
- Save a 30-second test near speech, then near the end. Try canceling during output and verification. Confirm that neither input can be overwritten. Remux a short capture and a trimmed MP4. Compare sync at both ends.
- Join three 10-second ranges with two-second transitions. Expect 30 seconds for fade to black and 26 seconds for crossfade. Check the start, two joins and end with sound, using both CPU and NVIDIA. Confirm separate-file settings remain independent.

## Release checklist

- Check the installer on a Windows x64 PC upgrading from the previous release. Confirm the workspace, profiles, edits and tool paths survive. Inspect the header and About dialog in both themes.
- Verify the digest of the installer from the repository root before attaching it. The command below should return `True`.

```powershell
$setup = 'bin\Installer\VCS-1.2.1-win-x64-Online-Setup.exe'
$expected = (Get-Content -LiteralPath "$setup.sha256.txt" -Raw).Trim()
$actual = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
$expected -eq "$actual  $(Split-Path -Leaf $setup)"
```

- Attach the setup program and its matching `.exe.sha256.txt` file to the same release. Keep private captures, logs and local settings out of the source tree.


## Audio Tools regression checks

1. Open a one-sided recording. Copy the clear channel to both, apply and preview with the panels collapsed. Compare meters and reopen to check persistence.
2. Scan a recording with known gaps. Toggle the saved range filter, check the count and markers, then accept multiple hits. Undo and redo once each. Rescan and verify covered silence is excluded.
3. Apply a custom FFmpeg global preset. Add a bypass interval and a two-filter override. Check duplicate prevention, reorder, save, then listen across each boundary in a remux.
4. Use a disposable output. Decline replacement, then approve it and check the verified output. Reopen it as input and confirm that targeting itself produces an OK-only warning.
