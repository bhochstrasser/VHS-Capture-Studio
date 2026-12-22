[VHS Capture Studio v1.1.2](../README.md) · [Capture](capture.md) · **Edit** · [Export](export.md)

# Edit the recording

Open the master in **Workspace → Captures** and select **Edit**. A range identifies a section of the original recording. You can change its boundaries, give it a name, or remove it from the list while keeping the master intact.

## 7. Mark the sections to keep

1. Choose **New range** and enter an **Output name**.
2. Seek to the first moment you want to keep. Use the frame buttons beside **Play** to fine-tune the position, then choose **Mark In**.
3. Move to the end and choose **Mark Out**. Check **Length** and use **Preview** to review the cut.
4. Select **Add range**. To revise a saved range, select it, adjust the marks, and click **Update range**.

![The second of three basketball ranges selected from 17.000 to 37.220 seconds](../Screenshots/07-VCS-Range-Editing.png)

**For adjoining clips**, use **Split at playhead** to give both ranges the same boundary. No gap is necessary. For two different games separated by unrelated footage, mark each game separately and use **Export all** to get two files.

## 8. Set a baseline for the recording

Under **Restoration**, choose **Recording**. Start with a representative scene. Compare changes with **Show original**, then choose **Apply**. Ranges that use recording settings share these adjustments.

![Recording defaults with original stereo, gain set to −2.5 dB and a −1 dBFS peak limiter](../Screenshots/08-VCS-Restoration.png)

The basketball example uses **Original stereo**, **−2.5 dB** gain, and a **−1 dBFS** peak limiter. Listen to your own recording before choosing a gain. Lowering gain can tame loud sections, but it cannot recover peaks already clipped in the source.

If sound comes through only one side, listen to each channel first. If the right channel has clear speech and the left has only noise, choose **Mono · Right to both** to put the clear channel in both speakers.

## 9. Adjust one loud scene

Select the range, choose **This range**, and switch to **Custom settings**. Start with the inherited values. In this example the second range needs a little more attenuation, so its gain changes from −2.5 dB to **−4.0 dB**. The other ranges keep the recording defaults.

![Custom settings for Basketball-Timed_02 showing −4.0 dB gain with the limiter enabled](../Screenshots/09-VCS-Individual-Range-Audio-Adjustments.png)

Select **Apply** and listen across both boundaries. The range's −4.0 dB replaces the recording gain for that section. The two values do not add together.

**Choose MP4 to hear these changes in the export.** Lossless MKV trims preserve the source audio and video without restoration.

## Scan for clipping

![Cached scan with left-channel marks above the timeline and right-channel marks below it](../Screenshots/15-VCS-Clipping-Analysis.png)

*Mark 38 of 162 is on the left channel at 00:51:12.640. The player starts about two seconds earlier so you can hear the lead-in.*

Open **Restoration → Recording** or **This range**. Under **Clipping · Original audio**, check the interval and choose **Scan for clipping**. The range option uses the current In and Out points, including unsaved changes. The recording option scans the entire file.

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

Open a capture or exported video, choose **Edit → Audio Tools**, and use the same player and timeline. Switching tabs keeps your edit points. Audio Tools uses the loaded file before any editor adjustments. To replace sound on a trimmed movie, export the trim first and reopen that file.

### Audio restoration

Open **Edit → Audio Tools**. Click the arrow beside **Audio restoration**, just above **Extract WAV**, to reveal the filters. Filters start off for each recording. The settings here are independent of the Video Editing controls and MP4 finishing.

| Apply to | What changes | How to listen |
|---|---|---|
| Replacement WAV | A loaded WAV during preview, sync test, remux or **Save filtered WAV** | Choose the WAV under **Replace audio** and preview with the picture. |
| Source extraction | The original track or selected interval during **Extract filtered WAV** | Choose the interval under **Extract WAV** and use **Preview source in mpv (30 s)**. |

To restore a recording without an external audio editor, choose **Source extraction**, filter the audio and extract the WAV. Choose the matching replacement interval and load that WAV. Keep the preset **Off** or leave the target on **Source extraction** to avoid applying the filters twice. The original recording stays intact.

#### Reduce a recurring projector thump

![A noise-reduced replacement WAV with the projector preset, a 100 Hz high-pass filter and a 216.8 Hz cut enabled](../Screenshots/18-VCS-Audio-Restoration.png)

1. Under **Replace audio**, choose **Entire video** and load the full-length noise-reduced WAV. Keep the detected offset if the WAV starts with the first original audio sample.
2. Expand **Audio restoration** and set **Apply to** to **Replacement WAV**. Find a passage where you can hear both speech and the thump.
3. Set the preset to **Off** and choose **Save 30 s sync test**. This gives you a sample of the cleaned WAV alone.
4. At the same playhead position, choose **Projector thump · after Movavi** and **Preview filtered WAV in mpv (30 s)**. Compare this preview with the saved sample. Listen for a quieter thump and check that the voice still sounds natural.
5. If you prefer the filtered version, leave the preset selected and choose **Remux to new MKV**. VCS applies the filters to the loaded WAV as it writes the new movie. One remux is enough.

The preset combines a 100 Hz high-pass filter with a 12 Hz-wide cut of 10 dB centered at 216.8 Hz. It was tuned for this recording. You can try it with a PCM WAV from any editor.

**Reading the timing in this example.** The +50 ms offset restores the source audio’s start time. The −0.047 s end difference means VCS will add 47 ms of silence at the end. Use the offset measured for your own recording.

**Save filtered WAV** creates a separate copy without video offset or range padding. If you load that copy as the replacement, turn the preset off to avoid applying it twice.

#### Choose a starting point

| Control | What to listen for |
|---|---|
| High-pass / low-pass | Reduce low rumble or high hiss. Back off if voices thin out or consonants disappear. |
| Hum | Choose 50 or 60 Hz. VCS also reduces the second and third harmonics. |
| Hiss reduction | Start at 4 or 6 dB. Stronger reduction can make voices sound watery. |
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
