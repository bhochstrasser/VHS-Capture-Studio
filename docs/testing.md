[VHS Capture Studio v1.6.0](../README.md) · [Release notes](../CHANGELOG.md)

# Build and test on Windows

Use the .NET 11 SDK, the Visual Studio .NET desktop development workload, and Inno Setup 7.1.1. See the [build prerequisites](../README.md#build-from-source).

1. Open `VHSStudio.sln` and rebuild **Release**. Check for **v1.6.0** in the header and **About VCS** in both themes.
2. Run a short capture test or open an existing FFV1 recording with known field order. Check the dimensions, audio and field order in **Recording info**.
3. Export a short scene with fast movement using **Auto**. For 29.97 fps interlaced NTSC, expect 59.94 fps progressive output. Listen for sync and check for uneven motion, particularly around joins.
4. Export a lossless trim to a separate folder. Confirm that the original stays intact and that existing settings and saved ranges survive reopening.
5. Close VCS and run `Build-Installer.cmd`. Install `bin\Installer\VCS-1.5.0-win-x64-Online-Setup.exe`. Check that the app launches, the [MIT license](../LICENSE) is beside the executable and the installed version can play a recording.

## v1.6.0 release gate

Run from the source directory on the Windows build machine:

```powershell
dotnet build VHSStudio.csproj -c Release
dotnet run --project Tests/Checks.csproj -c Release -- --project-only
dotnet run --project Tests/Checks.csproj -c Release -- --section-ab-only
```

The project-only suite includes media references, saving/backup/recovery, project membership, clean/restore re-add and descriptive history. Section A/B tests require FFmpeg and FFprobe on PATH. For wider regression testing, run the same Checks project without an option (requires its media tools); see the existing cases below.

Before publishing:

- Check 1.6.0 in the app header/About; test a named-project save, reopen, missing recording/WAV relink, single-to-multi-source transition, restore/fresh/cancel on re-add, and recovery from an interrupted disposable project.
- Confirm a representative saved audio section A/B and video-edit A/B; export a restored MKV or single-source MP4 with both original and restored audio and review sync.
- Run `Build-Installer.cmd` from the source folder. The installer and checksum should be named `VCS-1.6.0-win-x64-Online-Setup.exe` and `VCS-1.6.0-win-x64-Online-Setup.exe.sha256.txt`.
- Smoke-test upgrading a prior installation and optional .vhs Open with association; check Settings media-tool paths and Python readiness. Confirm an existing project opens correctly and a short export verifies.
- Inspect the generated checksum against the exact installer; do not publish an older file after a build failure.
- Capture the final UI illustrations and activate only existing image references. Tag the verified source `v1.6.0` and publish the matching installer and SHA-256 together.

The previously verified dev05a run passed 168 project/history checks and 17 section A/B checks. Five additional membership checks were added in dev05b. The final version-only change and documentation package have not been independently compiled in the preparation environment (temporary SDK unavailable); perform the release gate above.

## v1.5.0 release checks

- Run the Release checks with the full FFmpeg path and FFprobe alongside it:

  ```powershell
  $env:VCS_TEST_FFMPEG = 'C:\path\to\ffmpeg.exe'
  dotnet run --project Tests/Checks.csproj -c Release
  ```

- Reopen the Palmer Picnic project: verify channel inheritance, explicit silent overrides, saved EQ/cleanup, and complete A/B. Export the four ranges individually as MP4, then join them with direct cuts; listen around the silent-to-restored boundary and inspect sync and Decode verified. Export a lossless trim and confirm original audio is retained.
- Check a mixed-source session assembly, a chapter-based DVD/VOB edit, both themes and the installed application's existing settings and saved ranges. Use a separate output folder; do not overwrite originals.
- Build the installer with `Build-Installer.cmd`. Smoke-test installation/upgrading and bundled tools, then verify its SHA-256 against the generated checksum. Publish the installer and checksum to the GitHub v1.5.0 release only after these checks pass.

The remaining sections are historical development-build regression recipes; use the current build and controls rather than the older version labels where applicable.

## 1.4 dev08c split audio duplicate timestamp experiment

Retry the damaged second VOB with recovery enabled. Equal AC3 DTS from the null decode muxer must match the source and output exactly (track, timestamp and count). Check compressed checksums, both decoded frame counts/durations and the final result. Any unmatched/decreasing DTS or other unknown diagnostic refuses publication; the full title import remains the fallback. Test a known clean VOB and the formerly recovered first VOB for regression.

## 1.4 dev08b split VOB experiment

Try the second VOB of a DVD title, first strictly and then with recovery enabled. If the probe discovers valid dimensions after the exact 0x0 diagnostic, VCS attempts stream copy and full recovery checks. If successful, inspect the labeled MKV and leading footage; if any other diagnostic or verification mismatch occurs, no MKV should be published. Try the previously recovered first VOB under a new name to confirm no regression. Full DVD title import is the fallback.

## 1.4 dev08 polish and VOB recovery

1. Resize the assembly export window, close and reopen it; restart VCS and repeat. Ensure the main window and export folder are unchanged. On a smaller monitor, the dialog must fit the owner's work area.
2. Cancel an assembly during encoding, then during NVDEC/CPU verification. Wait for cancellation to finish; inspect the output folder for new `.vcs-*.partial` files. Existing outputs and unrelated partial files must remain untouched. A persistent cleanup failure must name the remaining file.
3. Remux a clean VOB with recovery unchecked, then with recovery checked and a different filename. Both must save normal MKVs and reverse playback should work as before.
4. Try the previously damaged standalone VOB with recovery unchecked: failure must publish no file. Retry with recovery checked. If strict stream copy and recovery checks pass, only the `-source-errors.mkv` file is published; check the log for matching compressed stream hashes. Otherwise no final MKV should exist. Existing recovery filenames must not be overwritten. Test cancellation during recovery as well.
5. Rebuild Release and run the .NET checks; the previous cancellation-button CS8602 warning should be gone. Recheck dev07 fades, audio shift and lossless safeguards.

## 1.4 dev07 assembly finishing

1. Reopen the successful three-source MKV/MP4/VOB assembly (12:00.937). Choose AV1 NVIDIA P6 CQ24, Auto cadence/canvas, and expand/scroll to Assembly finishing. All choices default to off/direct cuts/zero. Export and confirm the earlier direct-cut result and NVDEC verification still pass.
2. Enable 1-second Fade in, 2-second Fade out and a 2-second Fade to black. Export to a new name. Expected duration remains about 12:00.937 (rounded to output frames). Check both ends, both joins, restoration, sound fades and A/V sync. Both halves of each dip should fade to/from black.
3. Select Crossfade with a 2-second duration instead. Estimated duration is 11:56.937 for three sufficiently long ranges. Confirm final reported duration is close (frame-quantized), smooth overlapping picture/audio at both joins, no unintended blank frames, and NVDEC verification. Repeat at explicit 29.97p and 1280×720; include a nonzero VOB start.
4. Try shorter ranges (e.g. 1.4 s) with 3-second fades and verify shortened edges and matching output duration; an impossibly short range must reject without leaving a file. Try a silent assembly: visual crossfade succeeds, normalization/offset requests reject.
5. Test normalization and offsets independently and combined with transitions. Compare −16 LUFS target on a representative longer audible selection; positive offset delays audio, negative advances it, finished duration stays fixed. Try invalid offset and offset longer than a short assembly. Verify CPU and NVIDIA encoders.
6. Switch between lossless and MP4: lossless hides finishing and does not use MP4 choices. Compatible archival assembly still preserves frames and field flags; incompatible lossless stops as before. Cancel while encoding/verifying and check no final or partial file is left, including when sources or ranges change.
7. Hover direction on a clean standalone VOB versus its remuxed MKV. VOB tooltip recommends optional remux, buttons still work as before. Verify reverse stepping, ordinary seek, Mark Out, assembly folder memory and single-recording export/finishing. Run all .NET checks, including SessionAssemblyExportChecks.

## 1.4 dev06b default Mark Out and direct VOB assembly

1. Open HighSchoolFootball-Title01_01.mp4 (the earlier 198.068/198.065-second discrepancy) in a session. Without scrubbing or pressing Mark Out, name the default full-source range and click Add range. It must save. Repeat in single-file editing and after New range. Switch away and back; saved marks stay unchanged.
2. New range: set Mark In only, then save; the automatic end must remain valid. Set an explicit Mark Out, use Undo/Redo, verify the marked endpoint is restored rather than replaced by the duration. Invalid reversed marks still must not save.
3. Ctrl-select a standalone unencrypted VOB, MKV and MP4, including an uppercase .VOB. Open Edit 3 recordings, switch between each source, add nonzero-start ranges, reorder, export AV1 MP4 with matching audio. Verify join times, image, restored settings and audio sync (especially the VOB range). Repeat VOB-only selection if available. Unsupported extensions such as AVI still prevent a multi-source session.
4. Try a VOB/MKV pair with matching decoded scan, cadence, dimensions, aspect/pixel format and audio for lossless; existing incompatible lossless guards remain strict. A nonzero VOB range decodes from the beginning through the end mark, including for field checks. Verify the original VOB remains unchanged.
5. Repeat the existing dev06 MP4 checks; no mandatory remux or change to single-file DVD/VOB import/remux. If a VOB has timestamp discontinuities or decode errors, use Remux VOB to MKV or Import DVD for a complete title; no failed output should be published. Run .NET checks, including generated VOB/MKV/MP4 fixtures.

## 1.4 dev06 normalized MP4 assembly

1. Open the Grandma’s House MKV and previously exported progressive High School Football MP4. Add their ranges in order; export AV1 MP4 with Auto cadence/canvas to a new filename. Verify progress, confirmed output format, full decode verification and playback across 00:03:10.507. If NTSC interlaced 29.97 fps and progressive 59.94 fps, expect 59.94p. Verify audio sync where present.
2. Repeat with explicit 29.97p and 1280×720. Check output metadata and pillarbox/letterbox as needed: no stretching. Reorder the assembly and repeat; confirm correct source order and independent restoration.
3. Test PAL 25/50 and NTSC 29.97/59.94 in one assembly, with matching audio. Verify chosen frame rate, duration, cut order, and dropped/repeated motion cadence. Test two progressive sources and confirm no deinterlace filter. Test short fractional marks.
4. Export the same mismatched sources as lossless MKV; expect rejection before publication. Incompatible audio sample rates/channel counts or missing audio in only one source must still reject both formats. All-silent compatible inputs should remain silent.
5. Re-run Palmer Picnic archival and the 17:31 compatible Auto MP4/MKV tests, standalone exports, cancellation, destination protection, and source state. Confirm assembly output folder and multiplier stepping still work. Run SessionAssemblyExportChecks; Windows NVENC/NVDEC and UI tests remain required.

## 1.4 dev05b assembly destination and counted frame stepping

1. Open Assembly export, Choose a different destination, close without exporting, then reopen. Verify the folder persists, including after closing and reopening VCS. Cancel the folder picker and confirm no change. Normal export folder and workspace selection must remain independent. Temporarily make the chosen directory unavailable; the dialog should fall back to the normal output folder.
2. Use a progressive constant-rate clip, pause mid-clip and set 1×, 2×, 4×, 8×. Click next/previous frame at each speed and check the displayed frame count (e.g. 8 frames at 29.97 fps is about 267 ms). Confirm speed and pause are retained after each movement. Repeat with comma/period keys, repeated clicks and clip boundaries. Then test a DVD MKV with deinterlacing on/off; precise backward multi-step can be less accurate with filtering or variable-rate input.
3. Toggle reverse playback and pause; frame buttons still move chronologically and return direction to forward, retaining the multiplier. Check ±1/10 second jumps and normal Play at the selected rate. Saved-range preview and audio review still reset to forward 1×. Run the preference and PlaybackChecks mapping tests.
4. Confirm mixed sources still open, incompatible scans/cadences still reject lossless export cleanly, and Palmer Picnic lossless export still passes.

## 1.4 dev05 mixed MKV/MP4 sessions

1. Ctrl-select an MKV and MP4 in the same workspace folder. Verify Edit 2 recordings enables, then opens the sources in displayed order; switch back and forth with saved ranges, checks and independent playheads. Repeat with two MP4s, uppercase extensions, and three mixed sources. A selection containing AVI/MOV must not open a partial session. VOB joins are supported starting in dev06b. Single-file playback remains unchanged.
2. Use two matching progressive sources (for example MPEG-2/AC3 MKV and H.264/AAC MP4, both 720×480, 4:3, 29.97 fps and stereo 48 kHz). Add 20–30 seconds from each and export both FFV1 MKV and AV1 MP4. Check order, source-local restoration, audio sync and verified output. Lossless refers to decoded source frames, not restoration of previously compressed MP4 detail.
3. Add an interlaced MKV and a progressive MP4; both should open and edit. Incompatible lossless assembly should stop with a scan-type/cadence error and no final output. MP4 normalization is available starting in dev06; incompatible audio still rejects both formats.
4. On disposable copies, try exporting over the inactive MP4 in the same folder, with both matching name and MP4 extension, and repeat for an MKV. Verify originals unchanged and existing export names blocked. Test cancel, bookmarked switching and a single-recording export. Run WorkspaceSelectionChecks, SessionAssemblyChecks and SessionAssemblyExportChecks.

## 1.4 dev04b fractional frame boundaries

1. Repeat Palmer Picnic lossless assembly. Expect 7,336 selected frames to pass output frame-count and field verification; the final duration can differ slightly from 00:04:04.744 due to frame rounding. Review audio sync at both the join and end.
2. Run SessionAssemblyExportChecks fractional range fixture. Verify the strict frame count and nominal source cadence; confirm MP4 and single-source joins still behave as before.

## 1.4 dev04a lossless field validation

1. Repeat the Palmer Picnic lossless assembly. Expect range-level field checks followed by encoding, full output field verification and decode verification. Review the output and source/output frame totals in the log.
2. Test mixed flags in an excluded lead-in (synthetic MPEG-2 fixture A) and then include that lead-in: the first export must succeed and the second must be rejected before publishing. Confirm original sources remain unchanged.
3. Recheck AV1 MP4 and cancel a lossless export during the range field scan; no partial output should remain.

## 1.4 dev04 assembly export

1. Open the two Palmer Picnic sources, add part 1 and part 2, and verify Assembly (2) and total 00:04:04.744 (individual displayed boundaries may round by 1 ms). Open **Export assembly…**. Enter a new filename (e.g. Palmer-Picnic) and choose a test output folder. Choose Lossless MKV; verify restoration is bypassed, progress and CPU verification complete, and the output contains both parts in order with the original cadence, aspect and audio. Review the join and listen for sync.
2. Without clearing the assembly, export AV1 NVIDIA MP4 using a different name or the same base name with .mp4 extension. Confirm both scenes receive their own saved restoration (part 1 custom, part 2 recording defaults), deinterlacing and AAC. Test H.264 CPU and HEVC if available. Inspect progress, verify output format and view the join in VLC. Verify MP4 encoder settings and NVDEC option do not change the active source's settings.
3. Reverse assembly order, export to a new name, confirm output order follows the assembly. Attempt an existing destination; confirm no replacement. On disposable source copies, try an output matching an inactive source's path, including a selected source not added to the assembly; verify no files change.
4. Change and save an assembled range's marks or effective restoration; attempt export before removing/re-adding. Verify it is blocked. Remove/re-add, retry. Try a mismatched resolution, frame rate, audio layout or one silent source; verify clear compatibility message and no published file.
5. Cancel during encoding or verification. Confirm no final or .partial file; the assembly and saved ranges are retained. Restore normal export afterward. Try closing the export dialog during processing and decline the cancel prompt; then cancel if desired.
6. Repeat in light mode and at smaller window sizes. Check source switching/bookmarks, one-source export and the pre-existing same-source Join. Run `dotnet run --project Tests/Checks.csproj -c Release`, including SessionAssemblyExportChecks. Its synthetic MPEG-2/AC3 inputs verify FFV1/PCM and H.264/AAC composition when encoders are available.

## 1.4 dev03 session assembly

1. Open the two Palmer Picnic source MKVs in a multi-recording session. Select part 1 (00:03:11.758–00:05:04.488) and click **Selected range** under Add to assembly. Confirm Assembly (1). Switch to the second source, select part 2 (00:08:22.202–00:10:34.216), click Selected range, and confirm Assembly (2).
2. Open Assembly: source timings and order should match. Part 1 length is 00:01:52.730; part 2 starts at that combined time and ends at 00:04:04.744. Click the timeline segment and confirm it selects the corresponding row, without seeking the player.
3. Move part 2 above part 1; part 1 should now start at 00:02:12.014, total unchanged. Move it back. Remove and re-add one entry. Check the original source range order, marks, selection, checkboxes and restoration are unchanged. Closing the dialog leaves the active source paused and assembly retained.
4. Use Checked ranges on a source with only two checked entries; confirm addition is limited to that source and follows saved order. Re-add the same range and verify no duplicate. Try adding with an unsaved edit; save first. Edit and save an already assembled range or its effective restoration; verify its assembly entry warns and retains the old snapshot. Remove and re-add to resolve.
5. Clear assembly (cancel, then confirm). Confirm original saved ranges stay intact. Add an entry, close the editor, reopen, and verify assembly remains. Back to Workspace: reject the discard prompt then accept it. Reopen the same sources and confirm Assembly (0). Repeat with app close and switching tabs. Test dark and light themes and narrow windows.
6. Run SessionAssemblyChecks along with the existing suite. Verify the existing single-source Join checked ranges and Export selected are still source-local. No combined export or playing the combined timeline is provided yet.

## 1.4 dev02 independent session state

1. Open SwimmingPool-Christmas and Grandmas_SeattleCenter (or two test MKVs). Select an existing range on source A, then seek somewhere inside it (not Mark In). Uncheck other ranges and note the exact paused time, selected name and checked rows. Open source B: expect beginning, no selected range, all checked, normal forward 1×.
2. Select a different range on source B, move to another paused time, and uncheck a different set of ranges. Switch to A then B repeatedly. Verify each returns to its own paused time (allow normal decoder/frame rounding), selected saved range, restoration, and checkboxes. Mark In/Out are unchanged. A restored range selection must not seek to Mark In.
3. Repeat after reordering or renaming a range and saving it. Check the selected name follows the saved range, not its old row number. Remove a range and confirm it is not restored. Close and reopen the editor within the session and check saved-range selection/checks return while current playback time is not reset.
4. Test switching away while playing at 4× or reverse, and after reaching either playback boundary. A source always returns paused at forward 1×, near the last displayed frame (reverse start returns to zero). No automatic playback. Immediately switching again after the source becomes ready must not lose its bookmarked position.
5. Reject the unsaved draft/restoration/audio discard prompt. No switch should occur; accept it on retry and verify saved range content only returns. Test an unavailable source; previous saved source information must not be overwritten. Exit to Workspace and reopen the same files: first visits start at zero with all checks, saved sidecars intact.
6. Run WorkspaceSelectionChecks and PlaybackChecks (optional real Windows mpv test reopens a generated fixture at 2.4 seconds while paused). Verify single-recording playback, chapter navigation, saved range preview, both themes and export source protection still work. Cross-source joining remains deferred.

## 1.4 dev01b direction and speed

1. Open a DVD-import MPEG-2 MKV and FFV1 capture. Confirm forward 1× and both controls are adjacent to Undo/Redo. At an interior point, while paused and while playing, change each speed, then reverse direction and verify time decreases. Confirm paused changes do not start playback. Actual reverse speed may be limited by decoder throughput.
2. In reverse, verify ±1/10 second skips retain chronological direction, frame steps restore forward direction but retain the speed multiplier (dev05b) and move in the requested chronological direction, and keyboard controls still work. Verify slider keyboard focus uses arrow keys to change speed, not to seek.
3. Reverse to the beginning; check the player stops, mark/split uses time zero, and Replay starts near the far end. At forward EOF, switching to reverse should remain paused and allow reverse playback from the end. Switch from reverse beginning to forward and play.
4. With reverse or 8× active, preview a saved range and review an audio section or replacement WAV. Confirm ordinary forward 1× playback and correct review endpoints. Try changing direction or speed during a preview: it must stop the bounded preview or replacement audition.
5. Switch sources and confirm controls reset to forward 1×, saved marks and restoration stay independent, and normal 1× exports/verification remain unchanged. Test narrow and full-size windows, both themes, full-screen, and ordinary playback without the editor.
6. Run the PlaybackChecks mapping/boundary tests. Windows mpv playback, especially reverse MPEG-2/FFV1 and frame stepping immediately after direction changes, is a required manual regression.

## 1.4 dev01 multi-recording sessions

1. Place two known MKVs with distinct saved ranges, chapters and restoration settings in one Workspace folder. Ctrl-click both; confirm **Edit 2 recordings** and that Open externally is disabled. Try Shift-click with three MKVs, changing sort order while selected, and the uppercase MKV extension. Mixed format selection must not open a partial session.
2. Click Edit 2 recordings or press Enter. The first source in displayed sort order should open paused with its editor visible, title, Source 1 of 2 and the session selector. The source's saved ranges and chapters should match its single-file editor.
3. Choose source 2 and click Open source. Confirm its picture, duration, chapter count, source filename, ranges, and restoration match that recording. Switch back, including after editing and saving a range in the second source; verify each source's changes persist independently. Audio scans, temporary previews and undo history must not leak across sources.
4. Change a range without saving, select another source and choose Open source. Reject the discard prompt: the old source and draft remain. Accept the prompt: only the unsaved draft is discarded. Repeat with unapplied Restoration controls and edited audio sections. Back closes the session and returns to Workspace. Reopen the same sources and confirm saved ranges persist.
5. On disposable copies only, use an export folder containing the session inputs. Give a range the base name of the inactive MKV and select Lossless MKV. Export must refuse to overwrite that file; repeat with the current MKV, and with a replacement audio remux destination. Confirm both sources are unchanged. Export to a new name normally; output must contain only the active source's ranges.
6. Test a source which becomes unavailable after session creation. A failed switch should retain the previous source and report the error. Export disables source switching until finished. Test both themes, full-screen and narrow-window layout.
7. Select and play one recording as before; check no session selector appears. Test standalone VOB remux, chapter navigation, numeric tab order and range scrolling from 1.3. Run the .NET 11 checks for selection identity, visible sort order, supported sessions and output path protection. Cross-source assembly/export and session persistence are deliberately not implemented in this build.

## dev06b numeric navigation and saved-range scrolling

1. Type a value in Brightness and press Tab: confirm it commits, updates preview and selects all text in Contrast. Continue through Denoise, then reverse with Shift+Tab. Check invalid values still revert, and Enter/Escape still work.
2. Expand Edge treatment and Audio range overrides. Confirm forward and reverse navigation includes the four edge fields and gain, and scrolls the destination into view. Collapse either section and verify the hidden values are skipped. Recording defaults must skip hidden range audio.
3. Check that Tab at the last visible field leaves the numeric sequence, Shift+Tab at the first leaves it in reverse, and Ctrl+Tab/Ctrl+Shift+Tab allow ordinary navigation to intervening controls. Verify the slider, +/- and reset buttons still work with the mouse, and click elsewhere still commits.
4. With at least five saved ranges, scroll up/down one wheel notch over Saved ranges: expect one row at a time, including the middle row. Selection, checks and playhead stay unchanged. Scroll on the editor outside the list; confirm normal scrolling. Verify thumb drag, range reordering and scroll-to-selection still work. Try a list too short to scroll and both themes.

## dev06a editable restoration values

1. Open a saved range and choose This range → Custom settings. Enter Contrast -12, Gamma 1.50 and Temperature -20; commit via Enter, Tab and clicking elsewhere. Verify slider, number and live preview agree.
2. Try empty text, a lone minus sign, letters, and values outside bounds; invalid text reverts and valid out-of-range values clamp. Try Gamma 1.53 (1.55), Gain -2.5, and odd edge sizes (even pixel count).
3. Enter a value then press Escape; the field reverts without closing Restoration. Confirm normal text selection, paste and arrow keys do not control playback. Change values using slider, plus/minus, individual reset and Reset all. Load a preset and verify the fields synchronize.
4. Apply with a number field still being edited, save a preset, close/reopen the clip, and confirm the values persist. Cancel restores the previous saved settings. Check recording defaults and range overrides in dark/light modes. The separate Audio Tools panel remains unchanged.
5. Run the existing .NET 11 checks, including numeric parsing, bounds, decimal increments and localized decimal input.

## dev06 chapter playback state

1. Open a chaptered MKV such as SwimmingPool-Christmas. While playing, click next and previous chapter repeatedly. Verify playback and audio continue from the selected boundary, and the play button still reads Pause.
2. Pause and repeat both directions. Confirm the picture remains paused at each boundary and Play is shown.
3. While playing, open Chapters, select a chapter and use Go to chapter. Confirm playback resumes at the new location. Repeat while paused and verify it stays paused.
4. While playing, open Chapters then dismiss using Close or the window close button; playback resumes from its previous position. Repeat while paused; it stays paused.
5. At the end of the video, navigate to a previous chapter; it should remain paused until Play is pressed. In Video Editing, create chapter ranges and use Go to In/Out; both operations still pause.

## dev05 DVD recovery and batch results

1. Use the local copy of HannahBirth_JimmyTape. With recovery unchecked, select both long titles. Each should fail independently with meaningful MPEG-2 errors, no final/partial MKV, and a two-failure summary.
2. Enable Allow archival recovery and retry both titles. Check the original/output compressed SHA-256 matches in the log, completed tolerant decodes, matching frame counts/duration and indexed chapters (20 and 25). If all checks pass, expect two `-source-errors.mkv` files and a recovered summary. If any check fails, retain the failure and upload the log; do not bypass it.
3. Open both recovered MKVs in VCS and VLC; check duration, chapters and audio sync. Compare the source around known defects. Recovery preserves existing errors rather than repairing them.
4. Test a clean Costco title in strict mode and with recovery enabled: both should use the normal filename and strict verification. Test a mixed success/failure batch, existing output conflict, cancellation during hash/verification, and confirm earlier successful files remain and Workspace refreshes.
5. Run the unit checks with .NET 11. They cover known vs unrelated decoder diagnostics, incomplete and mismatched compressed hashes, strict default arguments and recovery filename. Physical DVD and ISO tests remain required. Verify the retry clears prior results and scrolls to the newest result; verify both FFmpeg checksum output formats and v2 byte count/codec initialization mismatch detection.

## dev04 DVD title import and chapters

1. Open **Import DVD**, select the Costco football DVD folder. Expect its logical titles, with the football title initially checked. Select only it and import to Exports. Confirm MPEG-2/AC3, matching frame counts, chapter markers and playback.
2. Repeat with the VIDEO_TS child, a flat backup, an unencrypted DVD ISO, and a physical unencrypted DVD drive root. Try a title that spans VOB files, a DVD with multiple audio tracks and a silent title.
3. Select more than one title and confirm distinct MKVs. Try an existing output, choose the DVD source as destination, cancel an import and test an unsupported FFmpeg build. No original files should change.
4. Inspect the resulting MKV chapters using FFprobe or VLC. Confirm indexed chapter count and timing verification succeed even if the initial scan duration differs.
5. Open the imported football MKV. Confirm 54 chapter markers, toggle markers, seek through chapter boundaries and inspect the chapter list and Recording info. Restart and verify the marker preference persists. Open a file without chapters and confirm toolbar/ticks disappear.
6. Select two consecutive chapters and create one range; select disjoint chapters and confirm only separate ranges are available. Create multiple ranges over existing manual cuts, check names and restoration settings, undo once, redo once, and reopen to verify persistence. Check both themes and a small window.
7. Open a chaptered MP4 or MKV not imported by VCS. Compare chapter navigation/timing against VLC. Try a title with no chapters and cancel during indexing; reopen without any stale chapter state.
8. On a mapped NAS drive, import a title and switch between VCS, Explorer and Visual Studio while CPU verification runs. Confirm the modal import window remains responsive and reachable via its taskbar entry, then Close and confirm that Workspace refreshes. Cancel during a separate test and check that a verified existing MKV is not removed. If a hang recurs, capture the last log lines, final file presence, and debugger call stack.
9. Verify dev02 VOB and dev01 restoration regression tests.

## dev02 standalone VOB checks

1. Put a standalone unencrypted VOB in Test Videos. Check duration, open it, scrub and frame-step, check metadata, save a range and export a restored MP4. If its timestamps are discontinuous, remux the VOB first and use the MKV.
2. Back in Workspace, select the VOB. **Remux VOB to MKV** should appear only for VOBs, including uppercase extensions.
3. Choose a new MKV filename in the same folder. Confirm remux followed by source and output decode verification, matching decoded frame counts, the saved path and Open output folder, and check the original file is unchanged. Open the MKV and compare the video/audio, duration and aspect ratio; test a VOB with multiple audio tracks and a silent VOB.
4. Try an existing output name, cancel while remuxing/verifying, and test a corrupt VOB. Existing files must remain untouched, and neither a partial nor a final MKV should be left for failed/cancelled work. Test both themes.
5. Remux the original football VOB. A stream-copy count of 18,175 and decoded source/output counts of 18,174 must pass; a real mismatch must fail.
6. Repeat dev01 independent restoration and joined-export checks below.

## dev01 color restoration checks

1. Open the Super 8 football MKV and **Restoration → Recording**. Confirm Temperature and Tint start at zero on a new project.
2. Pause on a magenta frame; move Tint toward green (positive). Try both directions; reset Tint to zero, then test Temperature in both directions. Confirm immediate refresh while paused and while playing.
3. Use **Show original**, then **Show restored**; verify the source view is unchanged. Set an adjustment, click **Apply**, reopen the editor and confirm both values persist.
4. Save and reload a preset. Load a pre-dev01 preset and confirm the new values are zero. Test Reset all and individual resets.
5. Select one range, switch to Custom settings and use different values; test inheritance and Disable restoration on other ranges. Confirm range changes persist after closing VCS.
6. Export a short MP4 using CPU and (if available) NVIDIA; compare the same frame to the preview. Join two differently corrected ranges and confirm each retains its own look. Export lossless MKV and verify the source colors are unchanged.
7. Check other controls, existing presets, edge treatments, playback, both themes and the vertical scroll bar. The new controls must not interfere with audio mapping or gain.
8. Run `dotnet run --project Tests/Checks.csproj` using the .NET 11 SDK. Set `VCS_TEST_FFMPEG` to the full FFmpeg executable for media checks.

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
- Upgrade a workstation with saved external paths. Verify those choices survive. Click **Use bundled tools** for FFmpeg and FFprobe, restart VCS and check the paths again. Repeat from a separate Visual Studio build with the default installation present, and confirm that both tools resolve to the installed pair even when an Essentials build is on PATH. On a test machine without a complete bundled pair, the button should report the missing tools and retain the previous selection.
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
$setup = 'bin\Installer\VCS-1.3.0-dev06b-win-x64-Online-Setup.exe'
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

## v1.5.0-dev01 waveform

1. Open a stereo recording, Edit → Audio Tools → Generate waveform. Check two independent lanes, progress, and the duration. Try a mono and a silent/no-track recording.
2. Click a recognizable transient; confirm the playhead seeks while paused and both timelines agree. Play, scrub, zoom in/out, page left/right, and Fit. Check marks, both themes and resizing.
3. Switch Video Editing and Audio Tools; the active source waveform is retained. Switch to another recording in a session while generating, and close/reopen the editor; cancel and regenerate without stale waveforms or lingering FFmpeg processes.
4. Try existing audio-offset material (a source whose track starts later than video); confirm the silent lead and actual audible event align. Waveform is original track only, irrespective of restoration/replacement previews.
5. Verify normal clipping scan, audio review, export and saved ranges are unchanged. Recheck assembly export size persistence and removal of canceled-export partials from 1.4.0.

6. Generate a waveform and use +/= and − on the main keyboard and +/− on the numeric keypad. Confirm they match the buttons, respect min/max zoom, and leave playhead and pause state unchanged. Test typing minus or plus in the offset and other text fields; the waveform must not zoom. With the waveform hidden or not generated, the keys must not trigger waveform zoom.

## v1.5.0-dev02 monitoring and follow

1. Use a right-only stereo source and set Mono · Right to both as a saved range override. Play in Video Editing; switch to Audio Tools with Monitor audio = Current edit. Both live meters should match, while the original waveform still shows a silent left channel. Switch back without changing marks, pause state or restoration.
2. Switch monitoring to Original audio: only the right meter should move. Switch to Recording defaults and Apply recording levels (Right to both, gain and limiter); confirm immediate response. A deliberately different custom range still wins in Current edit, and a disabled range stays neutral. Ensure monitor selection never changes saved settings or exports.
3. Audition an external replacement WAV that is already processed. Source mapping, gain and limiter must be bypassed; return to original playback, switch tabs during pending audition, and check that the correct mapping returns. Recheck restored audio preview and ordinary export; scans must still read original source channels.
4. Generate a waveform and zoom around a point. Play forward through the right edge, reverse through the left, then seek outside either edge using the full timeline. Follow should retain zoom and recenter only on crossing. Disable Follow to keep a fixed viewport, reenable to bring the playhead into view. Page while paused and ensure the viewport does not snap back until position changes.
5. Fit range with a short and a long marked range, including a range not containing the playhead. Confirm the exact bounds with unchanged marks and playback position; then use keyboard/button zoom and Fit. Test near both ends of the recording, at varying window sizes and in both themes.

## v1.5.0-dev03 parametric EQ

1. Select Palmer Picnic in Video Editing, open Audio Tools → Parametric EQ. Select Selected range. Enable a band and enter 120 Hz, −12 dB and Q 8 for a narrow illustrative cut. This is a test frequency, not a measured noise frequency. Check the response curve and Preview EQ while playing. Stop preview or choose Original audio to hear the saved/original signal.
2. Modify several bands, verify the combined curve and enable/disable behavior. Invalid frequency, gain or Q must prevent preview/apply. Reset flat is draft only; Revert restores saved values. Apply EQ, switch tabs and reopen the recording. Verify EQ is retained, other restoration settings and marks are unchanged. A recording default must not overwrite custom range settings. Test dark/light mode and smaller windows.
3. Save/load an EQ preset and verify Apply is still required. Verify undo/redo of an applied saved range from Video Editing. Confirm original waveform and clipping scans remain unchanged.
4. Export a restored MP4 range and a session assembly with differing EQ per range, and a lossless MKV which must ignore EQ. Use Recording defaults EQ for Preview restored audio, Save restored track as WAV and Remux restored audio to new MKV; confirm EQ applies once and video/checksums remain protected. Test replacement WAV audition retains its original levels.
5. Verify old presets/ranges without EQ remain flat; any active band must be below half the sample rate. Run the Checks project for EQ response math and persistence.

### dev03b EQ input polish

1. Tab and Shift+Tab through Hz, gain and Q; the entire value should select. First mouse click into a different field should also select all. Type to replace without manually deleting.
2. Open both EQ scopes: Apply EQ starts disabled. Change a valid band value or toggle enable; Apply activates. Return the value to the saved value, Revert, or load a matching preset; Apply disables. Preview remains available. Enter an invalid value; Apply and Preview disable.
3. Apply a changed EQ and confirm Apply immediately disables. Reopen the range and confirm saved values and disabled Apply. Reset flat enables Apply only if different. Check preset name contrast in both themes.


## v1.5.0-dev04 frequency spectrum

1. Open Palmer Picnic, pause in a recorder-noise passage, expand Frequency spectrum, select 5 seconds and Analyze from playhead. Verify interval, measured graph and ranked peaks. Right should initially be selected if it has the largest peak. Switch Left/Right without another decode. Select Low (20–500 Hz) to inspect hum and harmonics. Hover the graph to read bin frequency and dBFS.
2. Compare a quiet passage to speech; note recurring narrow peaks (not necessarily 60/120 Hz). Set EQ manually from the measured frequencies; applying EQ must not alter the measured original spectrum or waveform. The peak list is not an automatic noise classifier.
3. Scan 2 and 10-second intervals, a silent passage, and a short tail. Verify cancellation and source/tab change discard in-flight work. No temporary files or source modifications.
4. Check the monitor description for recording defaults, original audio and current range override with Right to both, then original stereo; check replacement audition bypasses mapping. Test dark/light themes.
5. Run Checks for FFT accuracy, stereo separation, calibration, silence, cancellation and timestamp-aligned decoding (set VCS_TEST_FFMPEG to the local executable for media tests).


## v1.5.0-dev05 EQ comparison

1. Select Palmer Picnic, analyze 10 seconds of original right-channel audio. Enter a draft EQ (e.g. 57 Hz −15 dB Q 8, 120 Hz −12 dB Q 10, 180 Hz −12 dB Q 10). Click Measure draft EQ · same interval. Observe dashed amber original, solid teal filtered, and before/after nearest-bin dBFS and delta dB at original peaks. The interval stays unchanged even if the playhead moved. Switch channels and full/low view.
2. Change a draft band or scope; overlay must clear, original analysis remains. Measure again. Flat draft should show overlapping curves and near-zero delta. Cancel comparison, switch sources and test no stale results or temporary files.
3. Start Preview EQ. Verify B draft, click A/B for A bypass then B. Channel mapping, gain, limiter and scope must stay the same. Check mpv accepted audio filter chain after each changed filter; stop restores saved settings. Use aggressive 1000 Hz −24 dB Q 0.2 as an audible test only. Original waveform and scans remain original.
4. Expand/collapse several Audio Tools sections in both themes. Only header labels/backgrounds should dim; contents and keyboard navigation remain unchanged.
5. Run Checks with VCS_TEST_FFMPEG set for measured tone attenuation and exact interval checks. Export tests remain unchanged.

## v1.5.0-dev06 silence, disclosure and broadband

1. Select Grandmas-House or Seattle-Center, open This range > Custom settings > Audio range overrides, choose Silence audio and Apply. Play using Current edit; both meters should be silent. Original audio should still reveal the transfer hum. Select Palmer Picnic and verify the original range settings remain intact. Restore Original stereo to undo silence; close and reopen to confirm persistence.
2. Test recording-wide Silence audio in Audio Tools > Channel mapping & levels, Apply recording levels; ranges that use recording settings should be silent, explicit overrides retain their own mapping. Test MP4, lossless MKV and restored WAV/MKV: MP4 and restored audio honor the applicable silence setting; ordinary archive MKV keeps source audio. Check that mono silence does not expand mono to stereo in video export, and silent ranges remain present and correctly timed when joined.
3. In both themes, expand Audio Tools, Restoration and Advanced output sections. The filled circle, title and header background change, while children remain normal. Tab to a header and press Space to toggle it.
4. In Palmer Picnic, pause where noise and speech coexist. Audio Tools > Audio restoration · FFmpeg > Broadband · gentle. Click Preview draft filters · 30 s to open a temporary filtered WAV in mpv. Compare with preset Off at the same playhead; test balanced, then strong only if useful. Reduce strength if voices sound metallic or disappear. Preview uses the extract scope and the draft FFmpeg filters alone; it does not include live EQ/mapping.
5. Test changing noise floor, smoothing, and adaptive tracking, and verify controls are disabled when noise reduction is Off. Save a custom FFmpeg audio section (Copy video In/Out) or Apply as global preset for restored WAV/MKV. Reopen a saved section to verify settings retained. For the final restored audio workflow, recording defaults EQ applies; selected video-range EQ does not. Check restored duration and video packet hash; source waveform should not change.
6. Run Checks with the local FFmpeg path for legacy settings, mono/stereo mapping, exact silent samples, broadband filter settings and sample count.

## v1.5.0-dev06b disclosure emphasis

In both themes check that collapsed titles and glyph circles are muted and expanded ones are full contrast, with the expanded header background unchanged. Test Audio Tools, Restoration and Advanced output, including keyboard Space and focus outline. No audio behavior changes.

## v1.5.0-dev07 complete audio A/B preview

1. Select Palmer Picnic, choose Selected range in Parametric EQ, enter the measured 57/120/180 Hz draft, and choose Broadband · strong in Audio restoration. Pause near 08:51; click Compare complete chain · A/B. Check the dialog shows the correct interval, scope, and B chain. B plays first. Toggle A Original and B Complete repeatedly while listening to the same looping interval; track label should change without restarting. Replay resets to zero; Pause/Play works. Close leaves original video paused, no edits saved, and scroll position unchanged.
2. Compare with broadband alone (disable draft EQ bands), then EQ alone (cleanup Off). Try mapping Right to both and gain/limiter in saved settings; A should still be unprocessed and B should honor the selected scope. Select a silent range: B should be silent, A should contain original hum. Test recording defaults instead of selected range. At the end of a range the preview clips to Out. If playhead is outside a selected range, preview starts at In.
3. Cancel during render, close preview repeatedly, verify no stale temporary files or player processes and no source edits. Test both themes and short intervals, original mono and stereo. Check that existing draft-only 30 s preview retains scroll position.
4. The new comparison is audio-only and uses draft EQ/FFmpeg settings; no existing audio sections, replacement WAV or export-only finishing are included. Direct MP4 broadband integration remains a separate task.


## v1.5.0-dev08 saved cleanup and export

1. Select Palmer Picnic, open Audio Tools and confirm both EQ and FFmpeg scope selectors say Selected range. Apply the desired EQ first, choose Broadband · strong, compare complete chain A/B, then Apply cleanup. Check the button disables and the saved summary identifies Broadband · strong. Close and reopen the recording and confirm both EQ and cleanup reload. Select a different range/recording scope and verify it has its own effective settings.
2. Change a cleanup setting without applying, then Revert cleanup and check the saved settings return. Apply Off to the selected range while recording defaults have cleanup active; the range should keep its custom Off. Select Use recording settings or Disable restoration in Video Editing → This range, apply, and check inheritance or bypass.
3. Export Palmer Picnic as restored MP4, compare speech and projector noise in an external player against the original and check audio sync near the start/end. Export a joined restored MP4 including a silenced range and the cleaned range; check the transition, no background hum in the silenced range, and verify playback timing. Repeat with a session assembly if used. Export lossless MKV: original audio remains intact.
4. Confirm Source audio waveform/spectrum/clipping remain original, and live playback labels saved cleanup as offline; complete A/B and restored MP4 use it. Check prior WAV/section workflow independently.


## v1.5.0-dev09 independent mapping inheritance

1. Select the existing Palmer Picnic custom range. Open This range → Audio · range overrides. Its explicit Mono · Right to both remains selected. Choose Use recording channel mapping and Apply. Confirm the effective mapping underneath the dropdown, and the main edit summary marks Mono · Right to both (recording). In Audio Tools, choose Current edit; both channels play, and the range's EQ/cleanup remain saved. Close/reopen the recording and confirm the inherited choice persists.
2. With that range selected, change recording mapping to Original stereo from Audio Tools and apply. Current edit and Video Editing should now monitor right-only audio, without changing the range's EQ or Broadband · strong. Change recording mapping back to Mono · Right to both; both channels return. Compare complete A/B; B should display the effective mapping and saved/draft processing. Test that applying EQ or cleanup does not pin the inherited mapping.
3. Confirm Grandmas-House, Seattle-Center and any other intentionally silent range retain explicit Silence audio throughout the recording-default changes. Original audio monitoring still hears the unprocessed hum; disabled restoration still bypasses the recording mappings.
4. Join checked silent ranges with Palmer Picnic and export restored MP4, initially using no crossfade or normalization. Listen around the boundary; the silent section should stay silent, and the voices should be restored in both channels. Verify duration and picture/audio sync. Repeat with an optional transition, if wanted. Lossless MKV should preserve original audio, including transfer hum. In session assembly, changing a linked recording mapping after adding the range marks that snapshot stale; remove/re-add to use the new mapping.
5. Test a fresh range, initially Use recording settings. Apply only EQ or cleanup: custom range settings should be created with Use recording channel mapping selected. Existing explicit custom mappings, video, gain, limiter, EQ and cleanup must stay intact. Reset all or explicitly choose Original stereo to override recording mapping.

## v1.5.1-dev01 — local development checks

1. Rebuild Debug or Release and confirm the version header. At 4×, check the transport row shows −40 s, −4 s, 4-frame back/forward, +4 s and +40 s; test buttons and keyboard shortcuts. Check 1× and 8× and both themes.
2. Choose a replacement PCM WAV, confirm its offset and preview. Enable **Keep original audio as secondary track** beside Remux to new MKV. Open the output in VLC/mpv; restored audio should play by default and original audio should be selectable. Original source must remain unchanged. Disable the checkbox and verify single-track output still works. Repeat with the saved audio-section remux.
3. Open the dual-track MKV in VCS, add a short range, choose MP4, and enable the same option in encoder settings. Export a short test range and verify both audio tracks are present and correctly synchronized. The original should not carry the replacement filters. Test a joined range with and without a crossfade.
4. The MP4 export option applies to single-source range exports; cross-recording assemblies and lossless working-MKV range exports are unchanged in dev01. Track selection can be tested in an external player.
