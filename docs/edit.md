[VHS Capture Studio v1.5.0](../README.md) · [Capture](capture.md) · **Edit** · [Export](export.md)

# Edit the recording

Open the master in **Workspace → Captures** and select **Edit**. A range identifies a section of the original recording. A new range defaults to the full source: its unmarked end follows the shorter valid playback and probe durations as they arrive. You can add it without moving the scrubber. Once explicitly marked or saved, the end is fixed. You can change its boundaries, give it a name, or remove it from the list while keeping the master intact.

## Multi-recording sessions

In Workspace, put the MKV, MP4 and/or standalone unencrypted VOB recordings in one workspace folder, sort the list as desired, then use Ctrl-click or Shift-click to select two or more. Choose **Edit N recordings** (or Enter). The selected files are referenced in the displayed sort order; none is copied, merged or changed. The first source opens paused in the editor.

![Multiple recordings selected together in Workspace](../Screenshots/33-Multi-recording-Workspace-selection.png)

Choose another recording from the source selector above the preview, then click **Open source**. The active source name and source number identify the current recording. Switching discards only explicitly confirmed unsaved edits, reloads that recording's saved ranges and restoration settings, and restores the source's last playhead and selected saved range, without seeking to that range's Mark In. Each source also remembers its own checked/unchecked ranges for joining. A source not visited yet opens at the beginning, with no selected range and all ranges checked. Returning sources open paused at forward 1×. Saved ranges and source-local restoration/audio settings stay on disk. Undo history, unsaved drafts, temporary audio previews, review markers, and finishing controls are not restored when switching. Source file identity is checked when opening or switching.

![Multi-recording editor with the source selector above the video preview](../Screenshots/34-Multi-recording-Editor-and-Source-Selector.png)

**Range editing and existing exports apply to the active recording only**, including Export all and Join checked ranges. All selected source paths are protected from replacement in range or audio exports. Back or leaving the player ends this temporary session and discards its remembered UI positions and checkboxes. Saved ranges and restoration stay on disk. Existing single-file playback, editor and VOB remux continue as before. MKV, MP4 and standalone VOB can be selected together or separately; other container types remain single-recording only. Opening a session does not guarantee export compatibility. Session export decodes standalone VOB sequentially up to its selected end, so ranges late in a large VOB may take longer to process. Remux to MKV when a VOB has discontinuous timestamps or unreliable seeking; use DVD Import to reconstruct a complete DVD title spanning multiple files.

### Session assembly

1. Save any range edits and restoration changes before adding a range. Under **Add to assembly** choose **Selected range** to add the selected saved range (regardless of its checkbox), or **Checked ranges** to add the current recording's checked saved ranges in their listed order.
2. Switch to another recording and repeat. The **Assembly (N)** button counts the entries across the entire session. The same range name may occur in different recordings; adding the same saved range twice from one source does not duplicate or replace it.
3. Open **Assembly (N)** to inspect source times, cumulative assembly times, individual durations, restoration scope and total duration. The proportional timeline selects an entry when clicked; it is not a playback scrubber. Use Move up/down, Remove or Clear assembly to change only the assembled order.
4. Assembly entries snapshot the saved range and effective restoration when added. If a source or saved edit becomes unavailable or changes, the dialog warns you; remove the affected entry and re-add it from the current saved range. Closing the dialog leaves the assembly and active source intact, paused.
5. Leaving the session prompts before discarding a nonempty assembly. The assembly is not persisted across sessions.

![Session assembly showing the ordered entries and proportional timeline](../Screenshots/35-Session-Assembly_Timeline.png)

### Export a session assembly

Open **Assembly (N)**, verify the order and saved settings, and choose **Export assembly…**. Enter an output name without an extension and select the destination folder. Choose lossless MKV or one of the CPU/NVIDIA MP4 formats; for MP4, select encoder preset, quality or target bitrate, AAC bitrate, progressive output cadence, output canvas and optional NVDEC verification. Encoder settings initialize from the active editor when valid; assembly cadence and canvas default to Auto and remain local to the dialog. The assembly remembers the last confirmed destination independently of regular exports, even across restarts. If that directory is unavailable, the normal export folder is used.

![Assembly export configuration with format and output options](../Screenshots/36-Assembly_Export-Configuration.png)

- **Lossless MKV:** FFV1 video and PCM signed 16-bit audio, source cadence, no restoration or finishing. Does not stream-copy the original MPEG-2 or other codec. The join aligns audio timestamps and can pad/trim audio at joins as in existing exports. Individual range trims determine the selected frames; output timestamps use the nominal source frame clock. The final media duration can differ slightly from the sum of the marks due to frame rounding.
- **MP4:** Apply each assembly entry's saved effective restoration, including range overrides and audio channel mapping. Choose a common progressive cadence (Auto, 59.94, 29.97, 50, 25, 23.976, 24, 30 or 60 fps) and canvas (Auto, 640×480 4:3, 720×480 4:3, 1280×720 or 1920×1080 16:9). Auto for mixed source video chooses the highest natural motion cadence (e.g. 29.97i and 59.94p become 59.94p) and the first restored range’s canvas. Compatible Auto exports without finishing keep the earlier path. For mixed or explicit output, or any active finishing, each interlaced segment is deinterlaced and restored individually, then fitted with black padding rather than stretching. Progressive segments are not deinterlaced. Frames are repeated/dropped to match the chosen cadence; no motion interpolation. Cumulative cut boundaries are rounded to the output frame clock. Direct cuts are the default. Optional assembly finishing is available for MP4 only (see below).
- **Compatibility:** MP4 allows differing known source dimensions, display aspect ratios, frame rates and scan types. Lossless still requires matching source width, height, display aspect ratio, frame rate, scan type, pixel format and consistent matching decoded field order across the actual selected ranges. A mixed lead-in outside the selection does not block lossless export; mixed or unknown flags within a selection do. For both formats, audio must be absent from every source, or present with the same known sample rate and mono/stereo channel count. Unknown source format and incompatible audio are rejected.
- **Audio tracks:** As with the existing range export, the first audio track is used.

**Assembly finishing (MP4 only):** Scroll down to Assembly finishing in the export dialog. Choose opening/closing fades independently (1, 2 or 3 seconds), and between-range Direct cuts, Fade to black (half the chosen duration on either side of the cut), or Crossfade (overlapping picture and audio). A fade to black preserves duration; crossfades shorten it by the overlaps. Video fades and transitions follow the common progressive frame clock, with audio transitions timed to that clock. Short ranges share and shorten their fades; an impossible transition reports an error. The dialog shows an estimated duration and the successful export reports the resolved duration. Source times, saved marks, assembly ordering and restoration are unchanged. Finishing choices are local to the dialog.

![Assembly transition and finishing controls](../Screenshots/37-Assembly_Transitions-and-Finishing.png)

Normalize targets −16 LUFS for the assembled audio as a whole, before outer fades. Audio offset shifts the whole assembled audio (positive delays, negative advances; ±5000 ms), trims/pads to retain the finished picture duration, and must be shorter than that duration. Audio-free assemblies support picture fades only; turn off normalization and leave offset at zero. Lossless MKV bypasses all finishing.

**VOB playback:** Direct editing and assembly remain supported, including backward frame stepping on readable VOBs. Continuous native mpv reverse can stall or report Replay before reaching zero, even with deinterlacing disabled. If this happens, return to forward mode and seek to the desired frame before marking; optionally remux to MKV without re-encoding for reliable reverse navigation. The reverse button tooltip explains this limitation.
- **Verification:** Every input is checked before and after processing, including the saved marks and restoration snapshot. The output is encoded once to a temporary file, checked for timing, decoded fully and compared with the encoded frame count. Lossless output format, complete decoded field flags and total selected frame count are also checked. Normalized MP4 verifies the planned output canvas, cadence, progressive scan, compatible audio and exact planned frame count. A canceled or failed export removes the temporary file. Existing destination files are never replaced for assembly exports; select another name or folder. All selected recording paths are protected, including sources not added to the assembly.

When export completes, review the verification result and any timing warning, open the destination folder, and play the joined file to confirm both the cut and audio sync. The assembly stays open for another format if desired.

## Playback shuttle

The direction button beside Undo/Redo switches between forward and reverse. The speed slider has four positions: 1×, 2×, 4× and 8×. Change either while paused or playing, then use Play/Pause as usual. Reverse playback is native to mpv and may be uneven, especially for long-GOP DVD video or high speeds; it may not deliver usable reverse audio. The time shown is always the current source position. Neither control affects stored ranges or exports.

Previous/next frame (comma/period) steps chronologically by the selected multiplier (1, 2, 4 or 8 displayed frames) and retains that speed. Frame stepping returns playback direction to forward as before. Counted stepping requires a modern mpv; backwards multi-step uses precise seeking and may be less exact with variable frame rates or deinterlacing. The ±1/10 second buttons retain chronological meaning. Preview range and audio review return to forward 1×. Manual shuttle changes stop bounded previews and replacement audio auditions. On opening another recording, the shuttle resets to forward 1×. At either playback boundary, Replay starts again in the selected direction.

## Open or remux a VOB

Copy a standalone, unencrypted VOB to a workspace folder. Select it and choose **Play selected**, then **Edit** to use the normal range, restoration and export workflow. As with other source formats, restored MP4 exports use the first audio track.

Alternatively select **Remux VOB to MKV**, choose a new filename, leave recovery unchecked for normal verification, click **Remux**, and wait for stream copy and CPU decode verification of both the source and new file to finish. This preserves the source video codec, first video stream, and all detected audio tracks without re-encoding. It does not apply range edits or restoration, copy DVD subtitles/navigation, reconstruct titles across VOB files, or decrypt discs. If a detected audio codec cannot be stream-copied into Matroska, the operation fails without creating a final file. Source VOB duration may be approximate; review any timing warning. Reopen the resulting MKV to edit it.

For a VOB that fails strict decode verification due to recognizable MPEG-2/AC-3 source damage, retry with **Allow recovery of recognized source errors** checked. VCS still requires an error-free stream copy, matching compressed stream hashes, matching decoded frame counts and duration, and no new output decoder damage. A recovered file is explicitly named `-source-errors.mkv`. The damaged bytes are retained, not repaired; review playback and keep the original. Corrupt packets that prevent copying, other errors or mismatched verification still stop the operation. If the decoder initially reports zero dimensions (0x0), recovery attempts an expanded probe for a later valid MPEG-2 sequence header. Leading pictures may be undecodable even when compressed checksums and decoded verification match. If the VOB is part of a multi-file title, try **Import DVD** and its separate source-error override instead.

## Import DVD titles

In Workspace, choose **Import DVD**, then **DVD folder** (DVD drive root, parent, VIDEO_TS or flat backup) or **ISO image**. The installed FFmpeg and FFprobe must support dvdvideo. Only unencrypted DVDs are supported. The scan lists logical titles and estimated durations, audio counts and chapter markers. The longest title is initially selected; select other titles as desired. Menu assets are not titles.

![DVD Import dialog with logical titles available for selection](../Screenshots/30-DVD-Import-Title-Selection.png)

Choose an output folder outside the DVD structure and select **Import selected**. Each output is named `DiscName-Title01.mkv` (using its actual title number). The importer preindexes chapter timestamps, copies the first video and detected audio tracks without re-encoding, retains chapter metadata and verifies decoded source/output frame counts. It uses angle 1 and the demuxer's default initial padding-cell handling; DVD menus and subtitles are not imported. Existing outputs are never overwritten. A failed or cancelled title leaves no partial MKV; previous completed titles remain saved. An individual title failure does not stop the remaining selected titles. Use **Open output folder** to locate them.

The chapter count and duration shown during the fast scan can differ from the indexed output. Import reads the indexed DVD chapter table independently, verifies every start and end against the MKV (within 0.25 seconds), and checks the decoded source duration against output duration (within 0.5 seconds). The extra index pass may take longer on an optical drive.

### Archival recovery (optional)

Strict verification is the default each time the dialog opens. If the original DVD contains recognized MPEG-2 decoder damage, select **Allow archival recovery** and retry. The original stream-copy and chapter validation requirements remain unchanged. VCS independently reads and hashes each compressed video/audio stream from the original logical title and the remux, then requires both full tolerant decodes to complete with matching video frame counts and duration (within 0.5 seconds of the MKV). Unexpected errors, differing hashes or timing, and output-only decode errors on an otherwise clean source fail verification. This does not repair the original encoding; players may conceal damaged frames differently. Hashes cover encoded payload bytes, not DVD menu/subtitle data, timestamps or packet boundaries. FFmpeg 9.1 checksum v2 also compares compressed byte counts and codec initialization data; container-specific packet side data is not compared. Raw checksum reports are logged. Some valid mux changes may also cause a hash mismatch; VCS refuses recovery rather than assume equivalence.

Recovered outputs are labeled `DiscName-Title01-source-errors.mkv` and the result list and full log distinguish them from strict verified titles. Existing normal or recovered outputs are never overwritten. Keep the original DVD backup.

### Navigate chapters and create ranges

Open a recording with chapter metadata. The chapter toolbar appears above the transport controls; it is hidden on recordings without playable chapters. Use **Show markers** to toggle the small timeline ticks (the choice is remembered), and **‹ Chapter** or **Chapter ›** to seek to the previous or next chapter boundary. Recording info displays the chapter count. Previous/next chapter keeps the current play/pause state; navigating from the end of the recording stays paused.

**No chapter markers?** Opening a standalone VOB, or remuxing that VOB to MKV, does not reconstruct the DVD chapter table. Use **Import DVD** on the complete unencrypted DVD folder or ISO (including its navigation information), then open the imported MKV. A recording without chapter metadata cannot display chapter markers.

Select **Chapters (…)** for the chapter list. Each row shows the chapter number/title, start time and duration. Use Ctrl/Shift-click or Select all/none; **Go to chapter** seeks to one selected chapter. The list temporarily pauses playback; jumping or closing the list resumes playback only if it was previously playing. Creating ranges still pauses for editing. Choose **Create separate ranges** to append one saved range per selected chapter, or **Create one range** to span consecutive selected chapters (including any gaps between their timestamps). The editor opens if necessary. Existing saved ranges remain unchanged, generated names are unique, and Undo removes the entire new batch. Chapter timing for the editor is clamped to playable duration without modifying original metadata. Manual range editing is unchanged, and range exports do not automatically copy source chapter metadata.

![Chapter list and navigation controls in a DVD-imported recording](../Screenshots/31-Chapter-Navigation-and-Chapter-List.png)

## 7. Mark the sections to keep

1. Choose **New range** and enter an **Output name**.
2. Seek to the first moment you want to keep. Use the frame buttons beside **Play** to fine-tune the position, then choose **Mark In**.
3. Move to the end and choose **Mark Out**. Check **Length** and use **Preview** to review the cut.
4. Select **Add range**. To revise a saved range, select it, adjust the marks, and click **Update range**.

![The second of three basketball ranges selected from 17.000 to 37.220 seconds](../Screenshots/07-VCS-Range-Editing.png)

**For adjoining clips**, use **Split at playhead** to give both ranges the same boundary. No gap is necessary. For two different games separated by unrelated footage, mark each game separately and use **Export all** to get two files.

## 8. Set a baseline for the recording

For recording-wide sound adjustments, open **Audio Tools → Channel mapping & levels** and click **Apply recording levels**. For picture adjustments, open **Video Editing → Restoration → Recording**. Start with a representative scene. Compare changes with **Show original**, then choose **Apply**. Ranges that use recording settings share these adjustments.

![Earlier recording defaults before audio controls moved to Audio Tools](../Screenshots/08-VCS-Restoration.png)

The basketball example uses **Original stereo**, **−2.5 dB** gain, and a **−1 dBFS** peak limiter. Listen to your own recording before choosing a gain. Lowering gain can tame loud sections, but it cannot recover peaks already clipped in the source.

If sound comes through only one side, listen to each channel first. If the right channel has clear speech and the left has only noise, choose **Mono · Right to both** to put the clear channel in both speakers.

### Correct a color cast

In **Video Editing → Restoration**, use **Temperature** to shift the balance from cooler blue (negative) to warmer yellow (positive), and **Tint** to shift from magenta (negative) toward green (positive). Both use a VCS-specific scale from −100 to +100, with 0 unchanged. Try positive Tint on magenta-faded film, beginning with a modest value and comparing using **Show original**. Values do not directly correspond to other editors. The adjustment works by changing relative RGB gains, not recovering color information that the film has lost.

![Restored picture on the left and original magenta cast on the right, with the restoration settings visible](../Screenshots/32-Temperature-and-Tint-Restoration-Split.png)

*Restored (left) · Original (right). This static illustration combines two captures of the same preview; the editor itself uses Show original to compare. The example includes Temperature, Tint, Saturation, Sharpen and Denoise adjustments.*

Type directly into any numeric Restoration field. Press Enter or click elsewhere to commit and update the preview. Tab/Shift+Tab commits and selects the next/previous visible numeric value; collapsed sections are skipped. Ctrl+Tab/Ctrl+Shift+Tab uses ordinary focus traversal to reach intervening controls. Escape restores the current value without closing the panel. Valid numbers are bounded and rounded to the slider increment; invalid text reverts. Use **Reset all** or the individual reset buttons to restore neutral values. Save a named preset or choose **This range → Custom settings** for a reel that needs different treatment. Changes apply to restored MP4 outputs, including joined ranges; lossless MKV trims remain unchanged.

## 9. Adjust one loud scene

Select the range, choose **This range**, and switch to **Custom settings**. Start with the inherited values. In this example the second range needs a little more attenuation, so its gain changes from −2.5 dB to **−4.0 dB**. The other ranges keep the recording defaults.

Under **Audio · range overrides**, choose **Use recording channel mapping** to keep the recording's channel routing linked as you customize the range's gain, EQ, cleanup or picture. This is the default for newly customized ranges; older custom mappings remain explicit until you change them. Selecting **Silence audio** or another channel mapping overrides the recording for that range. The effective mapping is shown underneath the dropdown and in the edit summary. Apply to save the change. 

![Custom settings for Basketball-Timed_02 showing −4.0 dB gain with the limiter enabled](../Screenshots/09-VCS-Individual-Range-Audio-Adjustments.png)

Select **Apply** and listen across both boundaries. The range's −4.0 dB replaces the recording gain for that section. The two values do not add together.

**Choose MP4 to hear these changes in the export.** Lossless MKV trims preserve the source audio and video without restoration.

## Scan for clipping

![Clipping analysis with channel counts and timeline marks](../Screenshots/24-Clipping-Analysis.png)

Open **Audio Tools → Audio analysis · clipping**. Under **Clipping · Original audio**, check the interval and choose **Scan for clipping**. The range option uses the current In and Out points, including unsaved changes. The recording option scans the entire file.

- Left-channel ticks appear above the scrubber and right-channel ticks below. Mono uses only the upper lane. Nearby marks merge at the current timeline width. Both lanes at the same spot can mean two events close together.
- A red mark means at least three consecutive samples at the same positive or negative full-scale limit. Full scale counts every sample at either limit. Isolated counts single hits. Longest is measured in samples.
- The scan reads the first mono or stereo track as signed 16-bit PCM before channel mapping, gain or limiting. VCS masters give the most reliable results. Decoding compressed audio or converting bit depth can introduce or hide full-scale peaks.
- Listen around each mark. Lowering gain can soften a loud passage but cannot reconstruct lost peaks. Distortion below full scale may leave no marks.

Scanning never applies changes. Marks describe the last scanned interval even if you move In or Out. A new scan, Clear marks or closing the editor removes the previous results. Cancel scan discards partial results.

### Review clipping marks

The report shows elapsed time, for example **Entire recording (scan time 04:12)**. Scans lasting an hour or more include the hours. A range scan shows its In and Out times followed by scan time.

Use **Previous mark** or **Next mark** under the results. The first click searches from the playhead. Each subsequent click steps one mark, wrapping at either end. Scrubbing, skipping, stepping a frame or jumping to an edit point starts a fresh search from the new position.

Playback seeks two seconds before the mark or to the beginning of the scanned interval, whichever is later. If paused, press Play to listen. If already playing, playback continues. The displayed timestamp identifies the mark itself.

Marks use 10 ms resolution. Multiple runs can occupy one mark. Left and right marks starting in the same interval share a stop labeled **L + R**. Separate marks that appear to overlap on a long timeline remain individually navigable. Clearing the marks removes the controls.

### Yellow marks and saved scans

Turn on **Yellow · 1–2 samples** to see very brief full-scale peaks. **Red · 3+** is on by default and appears over yellow wherever they overlap. Turn off either color to isolate the other. Previous and Next follow red marks only. Yellow can fill much of the timeline on a loud recording.

**Scan for clipping** reuses the last successful result for the same file path, size, modification time and exact scan interval. A cache hit displays **(cached)**. Choose **Ignore cache and rescan** for a fresh measurement. A complete recording and its shorter ranges have separate entries. **Clear marks** clears the display. To free space, close VCS and delete the disposable files in `%LOCALAPPDATA%\VHS Capture Studio\ScanCache`. They contain counts and positions, with no audio samples.

## Audio Tools

### Original audio waveform

Under Audio Tools, choose **Generate waveform** to scan the first original mono or stereo audio track. The panel above the transport shows signed peak envelopes on the video timeline, independent of audio restoration and replacement previews. Stereo shows left above right. Click the waveform to pause and seek, or use −/+ to zoom around the playhead (including the main keyboard − and +/= or numeric keypad −/+), ‹/› to page, and Fit to show the complete recording. The readout gives the visible time interval. Use **Fit range** to display the exact current In/Out interval. **Follow playhead** is enabled by default and recenters only when playback or a seek leaves the visible interval; while paused you can page freely. Turn it off for a fixed view. The envelope is an overview, not sample-level editing or clipping detection. Generation is cancellable; the active recording retains the waveform until closed or switched. No audio files or settings are changed.

![Interactive original stereo waveform beneath the video preview](../Screenshots/38-Interactive-Stereo-Waveform.png)

Open a capture or exported video, choose **Edit → Audio Tools**, and use the same player and timeline. Switching tabs keeps your edit points. Scans analyze the loaded file before editor adjustments. [Restore a soundtrack](audio.md) covers presets, saved sections and recording gaps. To replace sound on a trimmed movie, export the trim first and reopen that file.

### Audio restoration

Open **Edit → Audio Tools → Audio restoration · FFmpeg**. For direct restored MP4s, use the shared video edit scope and **Apply cleanup**. See [complete audio restoration](audio.md#complete-restoration-for-mp4) for the workflow. The WAV-only target below is for separate extraction/replacement operations; MP4 finishing is separate.

| WAV-only target | What changes | How to listen |
|---|---|---|
| Replacement WAV | A loaded WAV during preview, sync test, remux or **Save filtered WAV** | Choose the WAV under **Replace audio** and preview with the picture. |
| Source extraction | The original track or selected interval during **Extract filtered WAV** | Choose the interval under **Extract WAV** and use **Preview draft filters · 30 s**. |

For restored WAV/MKV audio sections, use [Save audio-section global preset](audio.md#use-custom-ffmpeg-settings) and preview the saved audio. When reusing an already filtered WAV, leave additional filters off unless you intend a second pass.

#### Reduce a recurring projector thump

1. Choose **Entire video** under **Replace audio** and load the full-length WAV from the external noise removal pass. Keep the detected offset if the WAV starts at the first source audio sample.
2. Expand **Audio restoration**. Set **WAV-only target** to **Replacement WAV** and choose **Projector thump · after Movavi**. This combines a 100 Hz high-pass with a 12 Hz-wide cut of 10 dB at 216.8 Hz. The preset works with any compatible PCM WAV. It targets a particular recording, so audition it on other projectors.
3. Move to a passage with both narration and the thump. Choose **Preview filtered WAV in mpv (30 s)**. Compare the same passage with **Off**. Re-select the desired preset before saving.
4. Choose **Remux to new MKV** to filter during replacement. **Save filtered WAV** is optional and saves the entire processed WAV without any video offset or range padding. If you load that processed copy, turn filtering off first.

#### Choose a starting point

| Control | What to listen for |
|---|---|
| High-pass / low-pass | Reduce low rumble or high hiss. Back off if voices thin out or consonants disappear. |
| Hum | Choose 50 or 60 Hz. VCS also reduces the second and third harmonics. |
| Noise reduction | Start with gentle settings. Stronger broadband reduction can make voices sound watery; adjust noise floor and smoothing and compare speech before saving. |
| Speech presence / compression | Lift detail around 2.6 kHz or reduce the difference between quiet and loud passages. Either enables a peak limiter. |
| De-click | Try on short pops. This can take longer and soften sharp musical sounds. |
| Music preservation | Start with only a 35 Hz rumble cut. |

Changing a control switches the preset to **Custom**. **Off** clears all filters. The active target and preset remain visible when the section is collapsed.

**Measure loudness** reports integrated loudness in LUFS, loudness range in LU and true peak in dBTP. It measures the selected source interval or the entire loaded WAV, including enabled filters, before remux timing adjustments. Compare with **Off** for a baseline. Measurement leaves the audio unchanged. Very short clips or silence may give no finite loudness value.

### Replace the whole soundtrack

1. Check **Source audio** for the first audio track, sample rate, channels, duration and measured offset from the video.
2. Choose **Entire audio track** and **Extract WAV**. Keep the sample rate and duration when cleaning the WAV in another program. The whole-track WAV begins with the first audio sample, so it excludes any initial timing offset.
3. Under **Replace audio**, select **Entire video**. Select **Choose cleaned WAV** and load a full-length PCM WAV. The panel shows its duration and how its end lines up with the video. A positive offset delays the replacement. A negative offset skips audio at the start. **Reset** restores the source offset. If the WAV already includes leading silence to align it to video, set the offset to zero.
   For example, if the original audio starts 34 ms after the picture, keep **+34 ms** for a cleaned whole-track WAV that retains its original start. Use **0 ms** if the editor already inserted 34 ms of leading silence.

4. With filters off, choose **Preview replacement audio**. With replacement filters active, use the 30-second mpv preview instead. Listen at the beginning and near the end, and adjust the offset if needed. For embedded playback, choose **Return to original audio** or switch to Video Editing. Close the separate mpv window to stop a filtered preview. A fixed offset cannot correct speed drift.
5. For a portable check, move to a scene with visible speech and choose **Save 30 s sync test**. VCS writes up to 30 seconds from the playhead to a new FFV1 and PCM MKV. Check the file in the workspace or an external player.
6. Choose **Remux to new MKV**. VCS copies the first video stream and writes the adjusted replacement audio. It pads the end with silence or trims excess audio to the video duration. The new file excludes other audio tracks, subtitles and attachments. Keep the original. A stream copy of FFV1 can require almost as much free space as the original.

The save dialog starts in the configured output folder when available. Use an unused filename. VCS checks both inputs, verifies the temporary output and requests confirmation before replacing an existing destination. A cancellation leaves the previous file in place.

### Replace audio in one range

The two selectors work independently. **Extract WAV** chooses the sound to save. **Replace audio** chooses where the cleaned WAV will play.

1. Set In and Out in **Video Editing**. Open **Audio Tools** and choose **Current range (In to Out)** under **Extract WAV**. Check the times and extract the WAV.
2. Clean the sound in another editor. Keep the duration and any quiet lead-in. Save as PCM WAV.
3. Under **Replace audio**, choose **Current range (In to Out)** and check the boundaries again. Select **Choose cleaned WAV**. The WAV starts at In, so leave **Audio offset (ms)** at **0** even if the source shows +34 ms. **Reset** restores the default for the selected scope.
4. Leave **Silence audio outside range** unchecked to keep the rest of the soundtrack. Check it only if you want silence everywhere before In and after Out.
5. Check the end difference. A positive offset adds silence at the start of the range. A negative offset skips the beginning of the WAV. VCS trims excess audio at Out and pads any shortfall with silence inside the range.
6. Choose **Preview range in mpv (30 s)** to open a temporary sample in a separate player window. **Save 30 s sync test** keeps a copy. Both start at the playhead inside the range or two seconds before In when the playhead is outside. To hear the return to original sound, position the playhead a few seconds before Out.
7. Choose **Remux to new MKV**. VCS copies the complete video and writes PCM audio at the original track’s sample rate and channel count. Keep the original for additional tracks, subtitles and attachments.

![Audio Tools showing the extraction interval, replacement WAV and audio offset](../Screenshots/17-VCS-Audio-Tools.png)

**Example — Keep only the Super 8 sound.** A transfer starts with silent 8 mm films set to music and ends with Super 8 footage recorded with sound. Mark the Super 8 section through the end of the tape. Extract that range and choose the same WAV for range replacement, with no cleanup needed. Check **Silence audio outside range**. The new MKV plays the earlier films silently and keeps the Super 8 sound in place.

[← Capture](capture.md) · [Next — Export and verify →](export.md)
