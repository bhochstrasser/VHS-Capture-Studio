[VHS Capture Studio](../README.md) · [Video editing](edit.md) · [Export](export.md)

# Restore a soundtrack

Open a recording and choose **Edit → Audio Tools**. For a first pass, pick one passage where you can hear the problem clearly. Include a few seconds of speech and a pause so you can judge both voice quality and background noise.

![Audio Tools with the restored track, extraction and replacement controls visible](../Screenshots/19-Audio-Tools-Overview.png)

## Choose a workflow

| Goal | Start here |
|---|---|
| Fix sound coming from one speaker | [Channel mapping & levels](#correct-the-channels) |
| Keep the video and quiet a burst of static | [Scan for static & recording gaps](#review-recording-gaps) |
| Clean up just one speech | [Audio sections](#restore-one-scene) |
| Adjust individual frequencies | [FFmpeg controls](#use-custom-ffmpeg-settings) |
| Use a separate audio editor | [Extract and replace a WAV](edit.md#replace-the-whole-soundtrack) |

**Setup for scanning and presets.** Open **Settings → Python setup** and click **Check**. Look for **Ready** with versions for Python, NumPy and SciPy. To switch from a previous installation, click **Use bundled Python**. The path should end in `Tools\Python\python.exe`.

![Python setup showing Ready, the three versions and the bundled interpreter path](../Screenshots/27-Python-Setup.png)

To use your own interpreter, select **Browse…** and choose Python. If the packages are missing, use **Set up NumPy and SciPy…** to prepare a local environment.

## Correct the channels

Play the original and watch the L and R meters. If only the right channel has clean speech, choose **Mono · Right to both** under **Channel mapping & levels**. Start at 0 dB, click **Apply recording levels**, then preview. Both meters should now follow the same signal. Use the opposite mapping for left-only sound, or swap the two channels to correct reversed stereo.

![Right channel copied to both speakers at zero gain](../Screenshots/20-Channel-Mapping.png)

Use gain to adjust overall level. The optional limiter caps new peaks at −1 dBFS. Neither control repairs distortion already present in the recording. Use [clipping analysis](edit.md#scan-for-clipping) to find passages worth hearing. Recording levels also provide defaults for MP4 exports. Video ranges can override them.

## Review recording gaps

1. Start with **Medium sensitivity** and **Minimum 1 s**. Choose **Scan for static**. The first pass analyzes the full original audio track, even when you have saved video ranges. Large files on network drives can take several minutes.
2. Choose an orange marker from the results list and use **Play ±2 s** to hear both boundaries. Adjust the times if the burst extends beyond the suggested interval. A steady background sound can trigger a hit during real speech.
3. Choose instant silence, faded silence or attenuation. **Accept** applies the edited times to one hit. **Ignore** leaves the audio alone. To remove the picture as well, exclude that footage from your [video ranges](edit.md#7-mark-the-sections-to-keep).
4. Use **Accept all** only after reviewing the visible hits. It uses their detected times and can split or replace overlapping sections. **Undo** reverses the batch in one step.

![Fifteen cached candidates with their time ranges and orange timeline markers](../Screenshots/21-Static-Detection.png)

**Show only transitions in saved video ranges** limits the review list and markers to those ranges. A hit crossing a boundary is clipped to the part inside. Changing sensitivity or minimum duration can reuse the cached analysis. **Ignore cache and rescan** forces a new pass.

The total counts detections in the source. An enabled silence section that fully covers a hit keeps it out of the visible list. For example, after silencing 14 of 15 hits, a rescan can show 15 possible, 1 visible and 14 already silenced. **Reset review** brings ignored hits back. Use **Undo** to reverse actual edits.

## Restore one scene

For a wedding toast recorded through a PA, start with **PA speech · reduce ringing**. Listen to the consonants and the pauses before adding hiss reduction.

1. Open **Audio sections · saved presets**. Leave **Original recording** selected. For a recording-wide treatment, select a global preset and click **Apply**. Gaps between sections inherit that preset.
2. Choose **New section**, name it and mark its In and Out points. **Copy video In/Out** reuses the current video selection.
3. Select a policy from the table below. For the toast, choose **Override · use input** and the PA preset.
4. Expand **Filter order**, select **VHS hiss · gentle**, then click **Append filter**. Check the numbered list. Selecting a filter alone does not append it. Use **Up**, **Down** or **Delete** to refine the order.
5. Click **Save new** or **Update**. Start playback a few seconds before the section and preview across the change.

| Policy | What you hear |
|---|---|
| Override | The section filters process the input directly. |
| Stack | The global preset runs first, then the section filters. |
| Bypass | The input skips both preset chains. Recording-level adjustments still apply. |

![A named toast section with PA speech followed by strong VHS hiss reduction](../Screenshots/22-Audio-Sections.png)

The screenshot shows a stronger second pass. If speech sounds muffled, try gentle reduction or remove the second filter. Each filter can appear once per section. Silence and attenuation work alone. Sections must be separate and at least 0.1 seconds long. The projector preset needs at least 15 seconds.

Double-click a saved section to play from its start. **Split at playhead** divides it for separate treatment. To compare with the global preset, clear **Enabled** and click **Update**. Re-enable and update to restore the section.

## Use custom FFmpeg settings

Expand **Audio restoration · FFmpeg**. Pick a preset or adjust the controls, then click **Apply as global preset**. Confirm that **Saved global** reads **FFmpeg · custom**. After changing the controls, apply again to save the revised settings.

![Custom FFmpeg settings with a 4000 Hz low-pass filter and gentle compression](../Screenshots/23-FFmpeg-Restoration.png)

To limit those settings to a scene, select **FFmpeg · custom** in that section and save it. The **Apply to** dropdown controls the separate [WAV extraction and replacement workflow](edit.md#audio-restoration). Selecting a WAV preset alone does not change the saved global preset.

## Preview and save

The **Restored audio** controls remain accessible when all panels are closed. **Preview restored audio · 30 s from here** uses saved settings from the playhead. If a passage sounds overprocessed, compare one filter at a time at the same volume.

- **Save restored track as WAV** writes the processed soundtrack separately.
- **Remux restored audio to new MKV** pairs it with the full video without re-encoding the picture. To make a trimmed MP4 with the restored sound, open that MKV and export the ranges from it.
- Choose a different output path from either active input. If you confirm replacement of an earlier remux, VCS verifies the new file before replacing the old one.

![Light theme with audio levels, clipping results and restored audio controls](../Screenshots/25-Light-Mode.png)
