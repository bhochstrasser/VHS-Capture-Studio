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
| Adjust individual frequencies | [Parametric EQ](#parametric-eq) |
| Remove hum or mechanical noise in an MP4 | [Complete restoration for MP4](#complete-restoration-for-mp4) |
| Remove transfer noise from a silent scene | [Correct the channels](#correct-the-channels) |
| Use a separate audio editor | [Extract and replace a WAV](edit.md#replace-the-whole-soundtrack) |

**Setup for scanning and presets.** Open **Settings → Python setup** and click **Check**. Look for **Ready** with versions for Python, NumPy and SciPy. To switch from a previous installation, click **Use bundled Python**. The path should end in `Tools\Python\python.exe`.

![Python setup showing Ready, the three versions and the bundled interpreter path](../Screenshots/27-Python-Setup.png)

To use your own interpreter, select **Browse…** and choose Python. If the packages are missing, use **Set up NumPy and SciPy…** to prepare a local environment.

## Correct the channels

Choose **Monitor audio → Original audio** to listen to the unprocessed track and watch the L and R meters. To audition recording-wide level changes, switch to **Recording defaults**; **Current edit** (the default) follows the same effective range settings as Video Editing. External replacement auditions bypass source mapping, gain and limiter to avoid processing the replacement twice. Waveform, clipping and static analysis always use the original source independently of the monitor selector. If only the right channel has clean speech, choose **Mono · Right to both** under **Channel mapping & levels**. Start at 0 dB, click **Apply recording levels**, then preview. Both meters should now follow the same signal. Use the opposite mapping for left-only sound, or swap the two channels to correct reversed stereo.

For a truly silent scene with transfer hum, choose **Silence audio** in **Video Editing → This range → Custom settings → Audio · range overrides**, then Apply. This affects restored MP4s, not the original or archival MKV. Newly customized ranges can instead choose **Use recording channel mapping**: only channel routing follows later recording changes; the range’s other restoration values remain custom. The Audio Tools channel mapping control edits recording defaults; Current edit monitoring follows the selected range’s effective mapping.

![Right channel copied to both speakers at zero gain](../Screenshots/20-Channel-Mapping.png)

Use gain to adjust overall level. The optional limiter caps new peaks at −1 dBFS. Neither control repairs distortion already present in the recording. Use [clipping analysis](edit.md#scan-for-clipping) to find passages worth hearing. Recording levels also provide defaults for MP4 exports. Video ranges can override them.

| Inherit recording mapping | Silence this range |
| --- | --- |
| ![Custom range following the recording channel mapping](../Screenshots/43-Range-specific-Channel-Mapping-and-Inheritance.png) | ![Custom range explicitly set to Silence audio](../Screenshots/44-Silence-Audio-Override.png) |

### Parametric EQ

Open **Audio Tools → Parametric EQ**. Choose Recording defaults or Selected range (save the range first). Each of five independent bands accepts a center frequency, gain in dB and Q (higher Q is narrower). Enable a band to include it. The logarithmic plot shows the combined theoretical frequency response, not a measured spectrum. Narrow cuts may reduce stable mechanical tones; audition each adjustment rather than guessing the noise frequency. Boost carefully to avoid new clipping.

![Five-band parametric EQ showing enabled bands, response curve and preset controls](../Screenshots/40-Five-band-Parametric-EQ.png)

**Preview EQ** auditions the draft with the chosen scope's mapping and levels. Play using the normal transport; Stop EQ preview returns to saved settings. Editing a band, switching scope, collapsing the panel or switching tabs stops the draft preview. **Apply EQ** saves to the chosen scope; **Revert** reloads saved values, and **Reset flat** makes an unsaved flat draft. EQ presets contain only EQ values and load as drafts. Range EQ applies to restored MP4 range/session exports; recording EQ also applies to the recording-wide restored audio workflow. Lossless masters, raw WAV extraction, waveform and original clipping/static analysis do not use EQ.

### Analyze the original audio spectrum

Expand **Frequency spectrum · EQ comparison**, select 2, 5 or 10 seconds and **Analyze from playhead**. Choose the original channel and Full (20 Hz–20 kHz) or Low (20–500 Hz). Use the strongest peaks as candidates, not proof of noise: speech can create peaks too. Compare quieter gaps and speech passages. After drafting EQ, choose **Measure draft EQ · same interval** to overlay the original and filtered curves and show attenuation at the original peaks. This measurement excludes mapping, gain and limiter. During live EQ preview, the A/B button switches EQ bypass versus draft while keeping the same mapping and levels.

![Low-frequency spectrum with original and draft EQ measurements and peak attenuation](../Screenshots/39-Frequency-Spectrum-and-Original-EQ-Comparison.png)

## Complete restoration for MP4

1. Select a saved video range or use recording defaults. Set **Channel mapping & levels** for the recording, or choose a range-specific mapping in Video Editing → This range. Apply the settings.
2. In **Parametric EQ**, choose Recording defaults or Selected range, enable the necessary bands and audition the draft. Apply EQ to save it.
3. Expand **Audio restoration · FFmpeg**. Its video edit scope follows the EQ scope. Choose a broadband preset and start gently; more aggressive settings may suppress quiet speech or introduce artifacts. Adjust only as needed.
4. Click **Compare complete chain · A/B**. A is the original, B is the effective mapping, draft EQ, draft FFmpeg cleanup, gain and limiter. Listen to the same looping interval (up to 30 seconds), switch A/B without restarting, and close when satisfied. Silence overrides the rest of the chain. This comparison does not save any settings.
5. Click **Apply EQ** and **Apply cleanup** for any remaining unsaved drafts. Check the saved edit summary to confirm your mapping, EQ and chosen cleanup. Export a restored MP4 and audition the finished file, particularly speech and transitions.

![Broadband balanced FFmpeg preset with recording-default scope and adjustable noise reduction](../Screenshots/41-FFmpeg-Broadband-Restoration.png)

![Complete restoration A/B dialog listening to the processed chain on a shared interval](../Screenshots/42-Complete-Audio-Restoration-A-B-Dialog.png)

The **Preview draft filters · 30 s** button auditions only draft FFmpeg filters from the original source. It is not the complete-chain comparison. Ordinary video editing playback uses the saved channel mapping, EQ and levels, but does not run offline FFmpeg cleanup. The complete A/B dialog and restored MP4 exports do. Lossless MKV, original waveform/spectrum and raw WAV extraction stay unprocessed. The separate audio-section/WAV workflow below is still supported.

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

Expand **Audio restoration · FFmpeg**. For video editing, select **Recording defaults** or **Selected range** (shared with EQ), choose a preset, compare the complete chain, and click **Apply cleanup**. The saved summary shows the effective settings; Revert cleanup reloads them. Restored MP4 exports use the complete chain, but live playback and lossless MKV do not use offline cleanup. 

For the separate audio-section/restored WAV workflow, click **Save audio-section global preset** instead. Confirm that **Saved global** reads **FFmpeg · custom**. After changing the controls, save again to update that separate preset.

![Custom FFmpeg settings with a 4000 Hz low-pass filter and gentle compression](../Screenshots/23-FFmpeg-Restoration.png)

To limit those settings to a scene, select **FFmpeg · custom** in that section and save it. The **WAV-only target** dropdown controls the separate [WAV extraction and replacement workflow](edit.md#audio-restoration). Selecting a WAV preset alone does not change the saved global preset.

## Preview and save

The **Restored audio** controls remain accessible when all panels are closed. **Preview restored audio · 30 s from here** uses saved settings from the playhead. If a passage sounds overprocessed, compare one filter at a time at the same volume.

- **Save restored track as WAV** writes the processed soundtrack separately.
- **Remux restored audio to new MKV** pairs it with the full video without re-encoding the picture. To make a trimmed MP4 with the restored sound, open that MKV and export the ranges from it.
- Choose a different output path from either active input. If you confirm replacement of an earlier remux, VCS verifies the new file before replacing the old one.

![Light theme with audio levels, clipping results and restored audio controls](../Screenshots/25-Light-Mode.png)
