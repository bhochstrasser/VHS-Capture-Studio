[VHS Capture Studio](../README.md) · [Capture](capture.md) · [Video editing](edit.md) · [Export and verification](export.md) · [Projects](projects.md)

# Audio Tools — restore, compare and export a soundtrack

**Applies to VHS Capture Studio 1.6.0.** This guide assumes the desktop application and its media tools are installed. It covers original recordings, imported video, saved video ranges, full-length soundtrack restoration and external WAV workflows.

VHS audio can have one quiet or damaged channel, hum, projector noise, hiss, abrupt recording gaps and several unrelated sound environments in one recording. There is no single filter that fixes all of them. VCS lets you listen, inspect, compare and save only the treatment appropriate to each passage. Your original recording is never edited in place.

![Audio Tools overview with project title, picture, waveform and transport](../Screenshots/AudioTools/AT-01-overview.png)

## Choose a workflow

Start here rather than enabling every audio control.

| What you want to accomplish | Use this workflow | Result |
| --- | --- | --- |
| Hear what is actually on the tape | [Monitor audio](#monitor-audio) and [Original waveform](#original-audio-waveform) | Audition and navigation only |
| Correct sound that is only on the right or left | [Channel mapping & levels](#correct-the-channels) | Recording defaults, or a saved video range override |
| Find tones, hum or motor whine | [Frequency spectrum](#analyze-the-original-audio-spectrum) and [Parametric EQ](#parametric-eq) | Measured evidence and targeted EQ |
| Check an overdriven or distorted passage | [Clipping analysis](#clipping-analysis) | Locate possible clipped samples; no repair is applied |
| Silence static between recordings without cutting the picture | [Review recording gaps](#review-recording-gaps) | Saved audio sections |
| Give different scenes different noise treatments | [Restore one scene](#restore-one-scene) | A global audio preset and separate timed audio sections |
| Restore a scene and export it directly as MP4 | [Complete restoration for MP4](#complete-restoration-for-mp4) | Saved recording/range mapping, EQ and FFmpeg cleanup |
| Produce a restored soundtrack for the entire video | [Preview and save](#preview-and-save) | Restored WAV, restored-audio MKV or MP4 with saved audio sections |
| Clean sound in a separate program | [External WAV workflow](#external-wav-workflow) | Raw/filtered PCM WAV; replacement WAV can be aligned and remuxed |
| Keep both original and restored audio in one file | [Keep original audio as a secondary track](#keep-original-audio-as-a-secondary-track) | A new MKV or MP4 with selectable audio tracks |

## Before you begin

1. Keep the original recording in a safe location. Make viewing copies and experimental outputs under different filenames.
2. Go to **Workspace**, open a recording and click **Edit** if the editor is not already open. Select **Audio Tools** next to **Video Editing**.
3. If you plan to use a selected video range, first create or select a saved range in Video Editing. The two editor tabs share the video, transport and video In/Out points.
4. Choose a representative sample containing quiet background, speech and any noise you want to reduce. Avoid choosing settings using only a silent gap.
5. Save a named `.vhs` project with **File → Save project** (Ctrl+S). For a multi-source project, choose the recording you want from the source dropdown. Audio settings and waveform analysis belong to that recording, not automatically to every source. See [manage project sources](projects.md#manage-project-sources) to add, remove or re-add a recording without recreating the project.

### Required tools and Python setup

VCS uses FFmpeg and FFprobe to decode, analyze, filter and verify files; mpv provides playback and listening previews. Static detection and the specialized audio-section presets also use Python, NumPy and SciPy. The normal FFmpeg cleanup and EQ workflows do not require those Python presets.

Open **Settings → Python setup**, click **Check** and confirm **Ready** with the Python, NumPy and SciPy versions. On a standard installation, **Use bundled Python** selects the supplied interpreter; its path normally ends in `Tools\Python\python.exe`. Alternatively, **Browse…** selects your own compatible interpreter. Use **Set up NumPy and SciPy…** if your chosen interpreter lacks the packages. Check the configured FFmpeg, FFprobe and mpv paths in Settings if a media operation fails.

![Python setup showing a ready interpreter and NumPy and SciPy](../Screenshots/AudioTools/AT-02-python-ready.png)

### Understand the seven collapsible sections

The Audio Tools sidebar is deliberately scrollable. Expand only the section you are using and collapse it when done. The seven expandable headers appear in this order:

1. **Audio sections · saved presets** — timed audio treatments and global preset.
2. **Channel mapping & levels** — recording-wide channel routing, gain and peak limiter.
3. **Frequency spectrum · EQ comparison** — measurements of a short original interval.
4. **Parametric EQ** — five adjustable live equalizer bands.
5. **Audio analysis · clipping** — locate full-scale samples.
6. **Scan for static & recording gaps** — detect and review possible recording transitions.
7. **Audio restoration · FFmpeg** — offline cleanup and draft filter previews.

Below them are **Restored audio · recording defaults**, **Extract WAV** and **Replace audio**. These are output workflows, not additional filters. The original waveform is across the bottom of the editor. Collapse the upper sections to reach the output buttons without scrolling through every open panel.

## The three restoration workflows

Several controls share the same FFmpeg draft; the destination depends on which button you choose. A video range and an audio section are not interchangeable.

| | Video edit restoration | Saved audio sections | Standalone WAV workflow |
| --- | --- | --- | --- |
| Timing | Recording defaults or saved **video range** | Independent, non-overlapping timed **audio sections** on the full video timeline | Entire audio track, entire video or current video In/Out |
| Save treatment | **Apply recording levels**, **Apply EQ**, **Apply cleanup**; range overrides in Video Editing | **Apply** global preset, **Save audio-section global preset**, **Save new** or **Update** section | No Apply required for standalone draft filters; choose correct WAV-only target and write a new file |
| Compare | Live EQ A/B or **A/B · video edit draft chain** | **A/B · draft audio section** | **Original + draft filters · 30 s**, **WAV + draft filters · 30 s** or unfiltered WAV audition |
| Output | MP4 with **Original + saved video edits** | Restored WAV/MKV, or MP4 with **Restored · saved audio sections** | Extract WAV, Save filtered WAV, sync test or replacement MKV; full WAV can also be MP4 primary audio |

> **Important:** clicking Apply cleanup does not update an audio section. Clicking Update on an audio section does not apply cleanup to a video range. Choosing a preset or listening to a preview does not commit it to either workflow. The separate **WAV-only target** does not change the selected video edit scope.

### Saving and recovering work

- **Apply**, **Save new** and **Update** save the indicated treatment into the current project's working edits. An asterisk in the project title means applied project changes still need a deliberate project save.
- **Ctrl+S** writes the project file; **Save project as…** creates a separate project or prompts before replacing a valid existing one. Source media remain separate.
- Saving a project does not render a new WAV or video. Exporting a file does not automatically apply uncommitted section, EQ or cleanup drafts.
- Use **File → Recover projects** for interrupted editing sessions offered by VCS. Automatic recovery checkpoints are local and include applied valid changes when the editor is ready, not every uncommitted draft. A recovered copy can replace its original only with confirmation and when the original remains valid and unchanged since the checkpoint. Otherwise choose a new filename. See [recovery and backups](projects.md#recover-interrupted-work). Save regularly.
- A project stores media references, applied treatments and supported export choices. It is not a self-contained archive of the original MKV, WAV or other source files. Keep the linked media and project together where practical.

## Monitor audio

At the top of Audio Tools, **Source audio** lists the first audio track's codec, sample rate, number of channels, audio duration and offset from video; it also lists video duration. For example, `48,000 Hz · 2 ch` describes stereo audio. Offset is the timing difference between the first audio and video samples, not a fault by itself. Here “original” means the first audio track of the currently loaded source; if you reopen a previously restored MKV, its restored first track is now the input for these tools. Keep the untouched capture separately.

Choose **Monitor audio** to control what the embedded player auditions:

| Monitor choice | What you hear |
| --- | --- |
| Current edit | Effective live channel mapping, EQ, gain and limiter of the selected video edit; recording defaults if inherited |
| Recording defaults | Recording-wide live settings, ignoring a video range override |
| Original audio | First original audio track without VCS restoration |

![Monitor audio choices and effective monitoring summary](../Screenshots/AudioTools/AT-05-monitor-mode.png)

The status under the dropdown describes the effective mapping and treatment. For example, **Mono · Right to both (recording)** means the selected range inherits the recording's channel routing. **A/B & MP4 only** indicates saved offline FFmpeg cleanup, which normal embedded playback does not execute.

Saved audio sections and global audio-section filters are also offline processing. Use the section A/B or saved restoration preview to hear their treatment. A full replacement WAV live audition temporarily bypasses the source's restoration filters. The original waveform, clipping, static and original spectrum measurements do not change when you change Monitor audio.

## Original audio waveform

Click **Generate waveform**. VCS scans the first original mono/stereo track and shows its signed peak envelope on the video timeline. Stereo is left above right; mono has one trace. The peak bins are an overview rather than individual audio samples. Large recordings may take longer on a network drive.

![Stereo original waveform showing full recording at 1× zoom, time interval and cached or generated status](../Screenshots/AudioTools/AT-03-waveform-fit.png)

| Control | Use |
| --- | --- |
| Click waveform | Pause and seek to the location |
| **− / +** | Zoom around the playhead; keyboard −, +/= and numeric keypad −/+ are also supported |
| **Zoom multiplier** | Shows magnification relative to the whole recording, between + and Fit |
| **‹ / ›** | Page through the waveform |
| **Fit** | Display the whole recording (1×) |
| **Fit range** | Display exactly the current video In/Out interval |
| **Follow playhead** | Recenter when play/seek leaves the visible interval; disable for a fixed view |
| **Regenerate** | Rebuild waveform instead of reusing compatible cached data |

![Zoomed waveform with a fractional or enlarged zoom readout, range highlight, time bounds and playhead](../Screenshots/AudioTools/AT-04-waveform-zoom.png)

The displayed time interval is the waveform viewport, whereas the transport shows the playhead and total duration. Use Fit if you lose your place. A noisy passage may look dense, but the waveform alone cannot establish clipping or identify a frequency. It is always the **original** audio, even if your current edit is mono or silent.

Waveform data are cached locally when supported and validated on reuse. If a cache is unavailable or invalid, generate it again. Neither waveform regeneration nor zoom changes the recording.

## Correct the channels

### Recording-wide channel mapping and levels

1. Select **Monitor audio → Original audio**. Play a passage and watch the L/R meters.
2. Expand **Channel mapping & levels**. Select the mapping based on the source and what you hear.
3. Begin at 0 dB gain. Make small adjustments and consider the peak limiter if appropriate.
4. Click **Apply recording levels**.
5. Select **Monitor audio → Recording defaults** and listen again. If both meters now track the same signal, that is expected for copying one mono channel to both outputs.
6. Save the project after confirming the result.

![Channel mapping set to Mono Right to both with gain, limiter, Apply recording levels and audio level meters](../Screenshots/AudioTools/AT-06-recording-levels.png)

| Mapping | When to choose it |
| --- | --- |
| Original stereo | Preserve the original channel routing (mono remains mono when appropriate) |
| Mono · Left to both | Left contains the useful audio; right is weak, noisy or missing |
| Mono · Right to both | Right contains the useful audio; left is weak, noisy or missing |
| Mono · Mix both equally | Both have useful compatible audio; listen for cancellation or increased noise |
| Swap left and right | Recorded stereo channels are reversed |
| Silence audio | Intentionally mute the chosen scope in supported restored outputs |

Gain ranges from −20 to +12 dB in 0.5 dB steps. Gain adjusts the entire applicable signal, not individual words. **Peak limiter · −1 dBFS** limits newly generated peaks but cannot repair distortion already captured. Use it with modest adjustments; do not boost a noisy dead channel in an attempt to restore missing information.

### Override one video range

If one recording contains different sound environments, set a recording default then override only the relevant saved video range.

1. In **Video Editing**, select a saved range.
2. Under **Restoration**, click **This range** and choose **Custom settings** in the dropdown. Collapse Video and Edge treatment if needed, then expand **Audio · range overrides**.
3. Choose the channel mapping, gain and limiter appropriate to that range and click **Apply**. Or choose **Use recording channel mapping** to inherit only channel routing.
4. Return to Audio Tools and choose **Current edit**. Check the effective monitoring summary.
5. Changing the recording mapping later updates ranges that inherit it, but does not change the other custom range settings. **Use recording settings** inherits the whole recording restoration; **Disable restoration** bypasses video-range restoration.

![Video Editing This range custom audio override showing Use recording channel mapping and effective mapping](../Screenshots/AudioTools/AT-07-range-mapping.png)

If you want a specific passage silent in a full restored soundtrack (rather than only in a restored MP4 range), create a silence **audio section** instead. Audio Tools' recording levels feed both workflows; range video-edit overrides are distinct.

## Analyze the original audio spectrum

A waveform shows when sound occurs. The spectrum shows which frequencies contribute to this sound.

1. Pause in a passage where unwanted hum or rumble is audible. Include a quiet gap if possible.
2. Expand **Frequency spectrum · EQ comparison**.
3. Select **2 seconds**, **5 seconds** or **10 seconds**, then **Analyze from playhead**.
4. Select Left, Right or Mono original as appropriate. Switch between **Full · 20 Hz–20 kHz** and **Low · 20–500 Hz**. The low view is especially helpful for mains hum and motor noise.
5. Read the strongest peaks in Hz and dBFS. Hover over the graph to inspect individual frequency bins.
6. Repeat on a passage with speech. A strong peak could be a voice, music or wanted environmental sound; do not remove it solely because it appears on the list.

![Measured original low-frequency spectrum with interval, channel and strongest peak list](../Screenshots/AudioTools/AT-08-spectrum-original.png)

The analysis measures the original decoded samples from the chosen interval. A 10-second window can give finer frequency resolution than a 2-second window, but may include changing sound. Sample rate and analysis duration limit what frequencies can be resolved. The graph is not an EQ response plot.

## Parametric EQ

Use EQ for identifiable frequency problems, not as a substitute for all noise reduction. For example, a stable 120 Hz tone may benefit from a narrow cut if it is genuinely unwanted. Listen carefully before choosing a frequency.

1. Expand **Parametric EQ**.
2. Select **Recording defaults** for all applicable video ranges, or **Selected range** after saving/selecting a video range. This scope is shared with the FFmpeg video edit scope.
3. Enable a band in the **On** column and enter its frequency, gain and Q. Five independent bands are available.

| Field | Meaning | Supported values |
| --- | --- | --- |
| Hz | Center frequency | 20–20,000 Hz; an active band must be below half the audio sample rate |
| Gain dB | Boost or cut at the center | −24 to +12 dB; 0 has no audible effect |
| Q | Width around the center | 0.2–30; higher is narrower |

The response graph shows the **combined theoretical filter response**. It is not a measurement of the source. Start with a small cut, compare and adjust; use a higher Q for a narrow unwanted tone and lower Q for a broad adjustment.

![Recording-default parametric EQ with two enabled cuts and response curve](../Screenshots/AudioTools/AT-09-eq-draft.png)

### Compare the sound and measurement

- Click **Preview EQ**, then start ordinary playback if needed. The current scope's mapping and levels stay the same.
- After preview is active, click the EQ A/B button. **A · EQ bypassed → hear B** and **B · Draft EQ → hear A** indicate the currently heard state and what clicking switches to.
- Click **Stop EQ preview** to return to saved monitoring settings. Changing a band or scope, collapsing the panel or changing tabs can stop the draft preview.
- With a previously measured original interval retained, click **Measure draft EQ · same interval** in the spectrum panel. The overlay compares original and draft EQ on those same decoded samples. It does not measure offline cleanup, mapping, gain or limiter.

![Original and draft EQ measured overlay with strongest original peaks and attenuation](../Screenshots/AudioTools/AT-10-spectrum-comparison.png)

![Active live EQ preview with two enabled EQ cuts, A/B bypass state and mpv filter acknowledgement](../Screenshots/AudioTools/AT-11-eq-live-ab.png)


### Commit and reuse EQ

**Apply EQ** commits the valid, changed draft to the selected scope. **Revert** reloads the saved EQ; **Reset flat** drafts an unfiltered EQ without applying it. Enter a name under **EQ presets** and click **Save** to store just the EQ values as a reusable preset. Select a saved preset and click **Load** to load it as a draft; use Apply EQ if you want it in the project. EQ presets are not whole audio restoration chains.

For example, in a transfer with known motor harmonics, you might identify peaks near 57, 120 and 180 Hz and try measured cuts on those bands. Those frequencies are examples from a particular transfer, not default VHS settings. Do not copy someone else's deep cuts without checking your own source.

## Clipping analysis

Expand **Audio analysis · clipping**. This scan checks the original decoded 16-bit audio, not the signal after EQ, gain or normalization.

1. Choose **Entire recording** or **Current range (In to Out)**. The latter uses the current video marks, even if they are not saved as a range.
2. Click **Scan for clipping** and wait for the result. Repeat with **Ignore cache and rescan** only if you need a new scan of the same interval.
3. Read the number of runs, full-scale samples, isolated samples and longest run per channel.
4. **Red · 3+** marks runs of three or more consecutive samples at a clipping limit. **Yellow · 1–2 samples** marks shorter events, which may be normal peaks. Select red and/or yellow to show markers. Left is above, right below.
5. Use **Previous mark** and **Next mark** to seek approximately two seconds before a red mark; listen to the passage. Navigation wraps. **Clear marks** clears the display, not any audio samples.

![Clipping report with red and yellow markers, L/R statistics and next/previous navigation](../Screenshots/AudioTools/AT-12-clipping.png)

A run of full-scale samples suggests possible clipping but does not prove objectionable distortion; a clipped analog recording may have been digitized below full scale and evade this scan. Reducing gain or normalizing after capture does not reconstruct the missing peaks. If the tape can be independently recaptured at appropriate levels, that may yield a better master.

## Review recording gaps

This is for unwanted noise or static between recordings when you want to keep the video duration unchanged.

1. Expand **Scan for static & recording gaps**. Start with **Medium sensitivity** and **Minimum 1 s**.
2. Click **Scan for static**. The scan measures the full original recording; it may take time on large captures. Adjust sensitivity and minimum duration to suit your material. The result can reuse cached analysis.
3. Select a candidate from the list. Orange timeline markers indicate visible candidates. Use **Previous**, **Next** and **Play ±2 s** to hear both boundaries.
4. Adjust the proposed start/end time fields if necessary. Choose a treatment: **Silence · instant**, **Silence · faded**, or attenuation by −20, −30 or −40 dB.
5. **Accept** creates a saved audio section for the edited interval; **Ignore** leaves the sound unchanged. Confirm overlapping treatments: accepting a candidate can split or replace existing overlapping sections.
6. Review candidates individually before using **Accept all**. It applies the detected times of all visible hits, not a custom edited time for one hit. The batch can be undone in one audio history action.

![Static detection candidates with settings, orange markers, selected times and treatment](../Screenshots/AudioTools/AT-13-static-review.png)

**Show only transitions in saved video ranges** limits visible candidates to saved video ranges and clips candidates at range boundaries. Already fully silenced hits are excluded from the visible results; the total detected count can be larger than the number remaining. **Reset review** brings ignored candidates back; **Clear markers** removes the review markers. Neither reverses an applied section. If the scan reports all hits already silenced, there is no need to scan again: in Audio sections, select the saved Silence treatment(s), uncheck **Enabled** and click **Update** for each one you want to review again (or remove the treatment). Return to the static review and choose **Reset review** to bring ignored candidates back. Use audio Undo if the silence treatment was just applied.

![Accepted static detection represented by a saved Silence audio section](../Screenshots/AudioTools/AT-14-static-accepted.png)

For removing the picture and sound of a gap entirely, use video ranges and export only the footage you want instead. See [Video editing](edit.md). An automatic detection may mistake crowd noise, music or speech for static, so listen before accepting.

## Restore one scene

Audio sections are independent intervals on the video timeline. They are useful for a whole tape with a variety of noise conditions — a wedding toast, a noisy road scene, a silent film splice or a projector transfer. They can be different from the ranges you export as video clips.

### Choose the base and global preset

Expand **Audio sections · saved presets**. Under **Full track to restore**, select:

- **Original recording** to work from the first original audio track.
- **Chosen WAV · entire video** to run the saved audio plan on a cleaned full-length PCM WAV. Select that WAV under Replace audio, choose Entire video and set its timing first. It must match video duration within 250 ms including the offset.

For a consistent background issue, choose a **Global preset** and click **Apply**. Global Off means no global section preset. Passages without specifically enabled sections use the saved global treatment if any, plus the recording's mapping/EQ/levels. Start with no global treatment if the soundtrack contains many different conditions.

### Add a timed section

Example: you have a speech with PA ringing surrounded by otherwise acceptable sound.

1. Locate the passage. If you already have useful video In/Out marks, keep them and use **Copy video In/Out**.
2. In the section editor click **New section**. Enter a descriptive name such as `Wedding toast`.
3. Seek to the start and click the section's **Mark In**; seek just past the sound and click its **Mark Out**. Use its own time fields (`hh:mm:ss.fff`) for exact values, or **Whole track** for an entire recording. Time fields are on the video timeline, including when the base is a WAV.
4. Select **Override · use input** and **PA speech · reduce ringing** as a starting treatment. If there is a global preset you want this section to use first, choose Stack instead.
5. Check **Enabled**, then use the section's A/B comparison before saving if available. Click **Save new** once satisfied. Confirm the name, timestamps and treatment in **Saved sections**.
6. Save your project when the applied edit is ready.

![Audio section draft with descriptive name, In/Out, global saved preset, policy and first treatment](../Screenshots/AudioTools/AT-15-section-draft.png)

| Section policy | Effect |
| --- | --- |
| Override · use input | The section starts from the input rather than the global preset, then applies the selected section chain |
| Stack · after global | The globally restored signal is processed again by the section chain |
| Bypass · keep input | Skips global/section preset processing for the interval; recording mapping, EQ and levels still apply |

Sections must be separate (no overlap), within the video and at least 0.1 seconds long. The **Projector · 5 s** specialized preset requires at least 15 seconds to estimate repeating noise. Disabled sections remain saved but are not applied during playback/export of restored audio.

### Choose a section treatment

| Preset family | Suggested use |
| --- | --- |
| VHS hiss · gentle / balanced / strong | General tape hiss; begin gentle and listen for damaged consonants or watery voices as strength increases |
| Road · protect speech / voice lift | Traffic or road noise when voices matter; compare preservation of the rest of the sound |
| Projector · 5 s | Reduction of repeating noise with a roughly five-second pattern; distinct from the fixed 216.8 Hz FFmpeg projector cut |
| PA speech · reduce ringing | Speech through an amplified PA system; compare for natural voice quality |
| FFmpeg · custom | The shared FFmpeg draft controls described below; save into this section with Save new or Update |
| Silence · instant / faded | Fully silence unwanted interval; use the fade duration selector for faded treatment |
| Attenuate · −20 / −30 / −40 dB | Quiet an interval without eliminating all sound |

The first seven specialized restoration presets use the Python audio environment. FFmpeg custom uses the selected FFmpeg filters rather than those Python algorithms. Silence and attenuation must be standalone section treatments.

### Combine filters in the right order

1. Select the first preset in **Audio sections**.
2. Expand **Filter order · first preset above**.
3. Choose an additional preset from the selector and click **Append filter**. Selecting the dropdown alone does not add it.
4. Read the numbered chain in order; choose a step and use **Up**, **Down**, or **Delete** to refine it.
5. Each allowed filter can appear once. FFmpeg uses one shared custom setting per section. Do not combine silence or attenuation with a chain.
6. Compare the full draft and save only if it sounds better. Stacking aggressive cleanup can remove desirable detail.

![Expanded filter order showing PA speech followed by gentle VHS hiss reduction and the Append/Up/Down/Delete controls](../Screenshots/AudioTools/AT-16-section-chain.png)

To use FFmpeg custom on one section, select **FFmpeg · custom** as the first preset or append it, expand **Audio restoration · FFmpeg**, configure the filters, then return to Audio sections. Click **Save new** or **Update** there. Do not click Apply cleanup unless you independently want the same filters saved as a video edit.

### Compare a draft audio section

Click **A/B · draft audio section** after setting valid times and treatment. The sample starts at the playhead if it lies within the section, otherwise at its In point, and ends at Out or after 30 seconds.

- With **Match mapping and levels in A** checked (default), **A · Without section** uses the saved global preset, recording mapping, EQ and levels, without this section. **B · Draft section** adds the draft according to its policy. This isolates the section's change from mono mapping or overall level differences.
- Uncheck that option to compare **A · Original input**, unprocessed, with B's applicable complete section path.
- Apply changed recording-level and global preset settings first. An invalid, overlapping or disabled draft cannot be compared until corrected.

In the A/B dialog, both audio tracks share a looping sample interval. Switch between A and B without restarting. Use **Pause/Play**, **Replay** and **Close**. Close returns to the editor; it does not save the draft. If VCS is muted, close the dialog, unmute the main player and try again.

![Section A/B dialog showing matched baseline versus draft section and synchronized time](../Screenshots/AudioTools/AT-17-section-ab.png)

### Update, split, remove and undo

Select an existing section. Change its name, times, policy, filters, fade or Enabled state. **Update** is enabled only for a valid changed draft and disables again when the change has been applied or restored to the saved values. Use **Save new** for a new section instead.

![Saved audio section with no pending changes, disabled Update and available Undo](../Screenshots/AudioTools/AT-18-section-saved.png)

**Previous / Next** selects another saved section and seeks to its beginning; **Go to In** seeks to the selected one; double-click a saved section to play from its start. Move the playhead inside a saved section and choose **Split at playhead** to give the two portions separate treatment. **Remove** deletes the treatment, not the footage.

Undo/Redo in Audio Tools and **Edit → Undo/Redo** (Ctrl+Z / Ctrl+Y) work on saved audio-section/global changes. The Edit menu describes the next action. Video Editing has its own range history. For **Apply EQ** or **Apply cleanup** on a selected video range, switch back to **Video Editing** before using Edit → Undo or Redo: those applied changes are video-range actions even though the controls are in Audio Tools. Histories follow each source within the open project and are not persisted across closing/reopening. Text boxes keep normal text editing undo. To remove an unapplied section draft, reload the saved section or choose another, confirming any discard prompt.

> Ordinary embedded video playback does not process the saved section chain. Double-click or Go to In locates the passage; use the dedicated section A/B or saved restoration preview to hear the processed result.

## Use custom FFmpeg settings

Expand **Audio restoration · FFmpeg**. The shared draft controls can serve three destinations:

1. **Video edit scope · EQ and cleanup** selects Recording defaults or Selected range and follows Parametric EQ scope. **Apply cleanup** saves the draft as video-edit restoration used by the applicable MP4 workflow. **Revert cleanup** reloads that scope's saved settings.
2. **Save audio-section global preset** commits the draft as the independent global FFmpeg custom preset. For one section, choose FFmpeg custom in Audio sections and click Save new or Update there instead.
3. **WAV-only target** selects Replacement WAV or Source extraction for standalone WAV operations. The actual filter choices are shared; a target selection alone does not commit a setting.

Always recheck the shared draft after switching scope, source, saved section or preset. Look at the saved summary and the actual filter values, not just the name of a preset.

### Choose a restoration preset or adjust individual controls

| Restoration preset | Initial filter settings |
| --- | --- |
| Off | No FFmpeg cleanup |
| Projector thump · after Movavi | 100 Hz high-pass and a fixed 216.8 Hz notch |
| VHS hiss reduction | 12 kHz low-pass and 8 dB broadband reduction |
| Speech enhancement | 80 Hz high-pass, speech presence and compression |
| Electrical hum · 50 Hz / 60 Hz | Rejection at selected mains frequency and second/third harmonics |
| Music preservation · gentle rumble cut | 35 Hz high-pass |
| Broadband · gentle / balanced / strong | 6 / 12 / 18 dB reduction with corresponding noise floor and smoothing |
| Custom | Individual control values |

![FFmpeg upper controls showing video edit scope, saved summary, WAV-only target and custom filter values](../Screenshots/AudioTools/AT-19-ffmpeg-settings.png)

| Control | What it does / when to use it |
| --- | --- |
| High-pass (Hz) | Attenuates low-frequency rumble below the cutoff (Off or 35–200 Hz in discrete steps); too high can thin speech and music |
| Low-pass (Hz) | Reduces high-frequency hiss above the cutoff (Off or 4–16 kHz in discrete steps); too low removes detail |
| Hum (Hz) | Fixed 50 or 60 Hz treatment plus harmonics. Measure/listen first because motors may hum at other frequencies |
| Noise reduction (dB) | Broadband FFT noise reduction, Off or 4–24 dB available in discrete choices. Increase cautiously |
| Noise floor (dBFS) | Estimated noise level (−80 to −20). More negative values are generally more conservative about quiet detail |
| Gain smoothing | Smooths reduction across neighboring frequency bins (0–50); can reduce metallic artifacts |
| Track changing noise floor | Adaptive noise tracking; compare off first as it may also suppress quiet speech |
| Projector cut · 216.8 Hz, −10 dB | Narrow fixed notch (12 Hz width) for one observed projector artifact; not universal |
| Speech presence · +3 dB | Boost near 2.6 kHz to aid presence; may emphasize harshness |
| Gentle compression · 2 to 1 | Narrows level differences; may make noise more noticeable |
| De-click · slower | Attempts to reduce brief clicks/pops; processing can be slower and may soften desired transients |

Speech presence and compression include peak limiting in the FFmpeg chain. Frequencies must suit the sample rate: cutoff below half the rate, cleanup requires at least 8 kHz audio. Selecting an individual adjustment changes the preset to Custom. Off resets the complete cleanup draft, not the saved project treatment until you Apply or Update in the intended workflow.

![FFmpeg lower controls showing custom filter checkboxes, Apply/Revert, global preset and video A/B buttons](../Screenshots/AudioTools/AT-20-ffmpeg-actions.png)

### Preview the right processing path

| Button | What is heard |
| --- | --- |
| Original + draft filters · 30 s | Original source with only these draft FFmpeg filters, using Extract WAV scope; not the complete video edit chain |
| A/B · video edit draft chain | Original versus draft mapping, EQ, FFmpeg cleanup, gain and limiter for the selected video scope |
| A/B · draft audio section | The section policy and filters using the chosen section base and recording settings |
| Preview saved restoration · 30 s | Saved audio-section plan, global preset and recording levels/EQ |
| WAV + draft filters · 30 s | Loaded replacement WAV with standalone replacement filters enabled, synchronized with picture |

Do not judge offline noise reduction using only the embedded player's current edit monitor. Use a dedicated preview.

### Measure loudness

Below the FFmpeg controls, choose **Measure source loudness** (Source extraction target, using Extract WAV scope) or **Measure WAV loudness** (Replacement WAV target, using the entire loaded WAV).

The report shows integrated loudness in LUFS, loudness range in LU and true peak in dBTP. It describes the chosen interval with the current draft FFmpeg filters, before remux timing adjustments; it does not include all video or audio-section restoration. Choose Off for an unfiltered baseline. Measurement does not normalize or change audio. Very short or silent intervals may not produce a meaningful finite loudness reading.

![Loudness measurement result showing source interval, integrated LUFS, range LU and true peak dBTP](../Screenshots/AudioTools/AT-22-loudness.png)

## Complete restoration for MP4

Choose this path when you want each **video range** to have picture and audio restoration integrated directly into a viewing copy, without producing an intermediate WAV or MKV.

### Worked example — reduce mechanical noise in one recorded scene

1. In Video Editing, save/select the scene's video range. Set recording channel mapping and levels, or apply a custom mapping for this range if needed.
2. In Audio Tools, measure the original spectrum near the noise. In **Parametric EQ**, choose **Selected range**, draft any useful cuts and compare live EQ. Click **Apply EQ**.
3. Expand **Audio restoration · FFmpeg**, confirm **Video edit scope · EQ and cleanup → Selected range**. Choose a gentle draft preset, or enable the fixed projector cut only if you have identified noise around that frequency.
4. Pause within the selected range. Click **A/B · video edit draft chain**. If the playhead is outside the range, VCS samples from In. The sample ends at Out or after 30 seconds. For Recording defaults, the sample begins at the playhead and ends at the video boundary or after 30 seconds.
5. In the comparison dialog, **A · Original** is unprocessed; **B · Complete restoration** has the effective channel routing, draft EQ, draft cleanup, gain and limiter. The B chain is shown in the dialog. If the range is intentionally silent, silence takes priority over the other processing.
6. Close the dialog and adjust if needed. Apply any remaining EQ draft first, then click **Apply cleanup**. Check the saved range summary and save the project.
7. Return to Video Editing and choose a restored MP4 format (H.264, H.265 or AV1). Expand **Advanced output**, set **Primary audio · MP4 → Original + saved video edits**. Export the required ranges individually or joined and review the verification status.
8. Watch/listen to the finished file, particularly speech, transitions and passages where noise reduction was applied.

![Video edit A/B dialog showing selected range and B's complete restoration chain](../Screenshots/AudioTools/AT-21-video-chain-ab.png)
![Advanced output showing the MP4 primary audio selector and original secondary track option](../Screenshots/AudioTools/AT-28-mp4-primary.png)

A/B auditions use matching time intervals, not matched perceived loudness; louder does not necessarily mean better. Use moderate gain and compare detail and noise. Normal playback auditions mapping/EQ/levels, not offline cleanup, so the complete chain and final render are the important listening tests.

If **Selected range** is unavailable or Apply/A/B is disabled, first save and select a valid video range. An unapplied EQ/range draft may also need to be applied or reverted before saving range cleanup. Alternatively choose **Recording defaults** deliberately if you want a recording-wide treatment.

## Preview and save

This section describes full-track restoration using saved audio sections, their global preset and recording-wide audio settings, rather than the video-range cleanup you apply for direct MP4 export.

1. Confirm **Full track to restore** is Original recording or a valid full-length chosen WAV.
2. Apply recording levels and global preset. Save/update all desired audio sections. Recording-wide EQ also contributes; video range overrides and video edit FFmpeg cleanup do not automatically become section filters.
3. Move the playhead to a representative passage and choose **Preview saved restoration · 30 s**. It uses saved treatments, not uncommitted section drafts. If no enabled treatment applies, move inside an enabled section or configure a suitable global/recording treatment. Close the separate mpv preview when done.
4. Compare samples around section boundaries and at the beginning and end of the video. Save the project.
5. Choose an output from **Restored audio · recording defaults**.

![Restored audio buttons, saved section count, preview, WAV save, keep-original checkbox and remux](../Screenshots/AudioTools/AT-23-restored-output.png)

| Output | What it creates |
| --- | --- |
| Save restored track as WAV… | A processed full-track PCM WAV (the saved section renderer uses 48 kHz stereo, 16-bit PCM) |
| Remux saved restoration to MKV… | A new MKV copying the full first video stream, with the aligned restored PCM soundtrack |
| Keep original audio as secondary track | For this remux, include the original audio stream as a separate track; restored audio remains the first/default track |
| Open restored MKV in VCS | Appears after successful saved-restoration remux; open the result as a new input |
| Open output folder | Find the verified saved file |

The full-track section renderer requires an input matching the video within 250 ms with offset and supports up to approximately 5 hours 50 minutes. For the specialized Python presets, prefer a source with useful speech and natural quiet background; neither preset names nor a verified decode guarantee the subjective quality of restoration. It decodes and processes private working audio; allow adequate disk space for intermediate audio and the new MKV. It may take longer than normal video playback, especially with Python presets or multi-step filters. Cancellation or failure should not publish an incomplete file. Choose a distinct filename, and check the **Verified and saved** result before using an output.

The restored MKV is a new deliverable, not a replacement for your master. Remuxing copies picture rather than re-encoding it; it does not preserve every arbitrary original stream, subtitle or attachment. Retain the original independently.

### Use saved audio sections directly in MP4

For a restored MP4 with the same saved audio plan, set **Video Editing → Advanced output → Primary audio · MP4 → Restored · saved audio sections**. VCS renders the full saved soundtrack then uses video-range timing and MP4 finishing. If a full WAV is the section base, select it and check its offset before export. Saved video-range audio restoration is not a second processing pass on this primary soundtrack; picture restoration is still available.

If you have also created a restored MKV, you can open it separately and export from it. Avoid applying the same filters again. For cross-recording assembly when saved sections, replacement WAV or secondary tracks are required, first produce/verify a suitable restored source for each recording or export the individual recordings; the 1.6.0 assembly exporter does not support all of those saved full-track audio modes directly.

## External WAV workflow

Use this path to work with a dedicated audio application, preserve a standalone PCM soundtrack, or try FFmpeg cleanup without changing saved video/section edits.

### Extract a WAV

1. Decide whether you need the first original audio track in full or the current video interval. To extract a specific passage, set In and Out in Video Editing first.
2. If you need raw source audio, set **Audio restoration · FFmpeg → WAV-only target → Source extraction** and **Restoration preset → Off**. No saved video EQ, section/global preset or recording levels are used by ordinary extraction.
3. Under **Extract WAV**, choose **Entire audio track** or **Current range (In to Out)**. Check the interval label. Click **Extract WAV…** and choose a new filename.
4. Full-track extraction begins at the first audio sample rather than adding video lead-in silence. Range extraction returns that interval of audio without adding silence. Preserve duration/sample rate and channel configuration in any external editor where feasible.
5. To extract filtered audio instead, choose Source extraction target and configure the FFmpeg draft. The button becomes **Extract filtered WAV…**. Use Original + draft filters · 30 s before writing.

A raw WAV might be preferable for a third-party noise-removal pass. Export it as uncompressed PCM WAV (not MP3 or another lossy format disguised as WAV). Keep the original file.

### Replace the whole soundtrack

1. In **Replace audio**, select **Entire video** and click **Choose cleaned WAV…**. Select your full-length PCM WAV.
2. Check the replacement description: codec, sample rate, channels and duration. Check source offset and replacement offset.
3. Set **Audio offset (ms)**. Positive delays the replacement relative to picture; negative advances it. **Reset** restores the source offset for this entire-video scope. If your cleaned WAV retains the original first-sample timing, keep that offset; if it already includes the needed lead-in silence, use zero instead.
4. Inspect **End difference**. This is WAV duration plus the timing offset minus the desired video duration. Positive difference means excess audio is trimmed; negative difference means the shortfall is filled with silence. Large differences require investigation. A constant offset cannot correct gradually increasing drift.
5. Set standalone replacement filters Off to listen as supplied. Click **Listen to WAV · live, unfiltered**; embedded playback should start if paused. Click **Return to original audio** to switch back and play. The live replacement audition bypasses original mapping/EQ/levels, saved sections and draft FFmpeg cleanup.
6. If desired, set **WAV-only target → Replacement WAV** and configure standalone FFmpeg filters. **WAV + draft filters · 30 s** auditions the filtered replacement in a separate synchronized mpv preview; the unfiltered live button remains available. **Save filtered WAV…** writes the processed WAV alone, without applying its video offset. If you subsequently load that copy, turn those extra filters off unless a second pass is intentional.
7. Choose a passage with visible speech or an identifiable sound and click **Save 30 s sync test…**. VCS creates a new short FFV1/PCM MKV from the playhead. Check it and repeat near the end of the recording.
8. Once audio is aligned, click **Remux replacement WAV to MKV…**. The complete video is copied to a new MKV; timing is applied and the replacement audio is trimmed/padded to the video. Keep the original.

![Entire-video replacement WAV controls with offset, end difference, original secondary track and sync test](../Screenshots/AudioTools/AT-25-extract-wav.png)

[Close-up of the replacement timing and audition controls](../Screenshots/AudioTools/AT-26-replace-entire.png) · [Verified and saved replacement MKV example](../Screenshots/AudioTools/AT-24-restored-verified.png)

**Example:** audio originally starts 31 ms after video. A cleaned full-track WAV begins at the same first sample. Keep +31 ms. If the external audio editor prepended 31 ms of silence to align the WAV to picture, use 0 ms instead. Treat the end-difference value as a diagnostic; listen and verify actual sync.

Full replacement remux can warn when length differs by more than 250 ms; continue only after reviewing whether trim/padding is appropriate. Direct MP4 full-WAV primary and saved audio-section restoration require closer agreement (within 250 ms including offset).

### Replace audio in one range

Choose this when one scene has been cleaned externally but the rest of the full recording should stay as originally heard.

1. Set the exact video In and Out (preferably in a saved video range). Under Extract WAV, choose **Current range (In to Out)**. Extract the original interval and clean it externally without changing its duration.
2. Under **Replace audio**, independently choose **Current range (In to Out)** and confirm the same interval.
3. Choose the corresponding cleaned range WAV. Start with **Audio offset (ms) = 0**, because the WAV starts at In rather than the video start. Reset restores zero for this scope.
4. Leave **Silence audio outside range** unchecked to keep the original sound before In and after Out. Check it only to deliberately mute those portions.
5. Check the end difference. A positive offset inserts silence at the start of the range; a negative offset skips the first part of the WAV. VCS trims/pads within the replacement interval.
6. Click **Preview range in mpv (30 s)** or **Save 30 s sync test…**. If the playhead is outside the interval, the preview begins two seconds before In (or the beginning of the video). Seek near Out to hear the return to the original soundtrack.
7. Click **Remux replacement WAV to MKV…**. This copies the complete video, not only the selected range, and replaces just the indicated audio interval.

![Range replacement with In/Out, zero-based offset, Silence audio outside range and range preview](../Screenshots/AudioTools/AT-27-replace-range.png)

**Example — preserve the Super 8 sound:** mark the sound-bearing part of a mixed silent 8 mm/Super 8 transfer, extract that interval and load its WAV as a range replacement. Choose Silence audio outside range only if you want the earlier films to play silently.

### Replacement WAV as MP4 primary audio

For an already-cleaned, aligned full-length PCM WAV, select **Video Editing → Advanced output → Primary audio · MP4 → Replacement WAV · as supplied**. It uses the full chosen WAV and offset, without applying the draft FFmpeg replacement cleanup or saved sections. To bake further filters into that primary, save the filtered WAV and select it instead, or use the saved audio-section path intentionally. Partial replacement WAVs must first be remuxed into a complete soundtrack for this workflow.

## Keep original audio as a secondary track

When making a restored video for family or archival access, it can be useful to keep the original soundtrack available for comparison. The three identically named checkboxes are independent: each controls only its own output operation. You do not need to check all three.

- **Restored audio remux:** check Keep original audio as secondary track immediately above Remux saved restoration to MKV.
- **Replacement WAV remux:** check the corresponding checkbox immediately above Remux replacement WAV to MKV.
- **Restored MP4:** check the separate option in Video Editing → Advanced output. The secondary track is unprocessed AAC, not a bit-for-bit PCM archival copy. For a VCS-remuxed source with its labeled original audio track, VCS can select that track for the MP4 secondary.

The output's first/default audio track is the restored/replacement primary; the second contains original audio without the restoration chain. MP4 still uses its normal output timing and AAC encoding. Use a player such as mpv or VLC to select each track and listen. Keep the original master independently; these options are not substitutes for it.

![Verified dual-track output in a player or media-information view showing restored and original audio tracks](../Screenshots/AudioTools/AT-29-dual-track.png)

### Which settings are used in the final output?

| Output path | Recording/range video edit audio | Saved sections/global | Standalone WAV draft filters |
| --- | --- | --- | --- |
| Ordinary lossless MKV trim | Bypassed | No | No |
| MP4: Original + saved video edits | Yes, effective saved range/recording mapping, EQ, gain, limiter and cleanup | No | No |
| MP4: Restored · saved audio sections | Recording mapping/EQ/levels (not range overrides or video cleanup) | Yes | No |
| MP4: Replacement WAV · as supplied | No source audio restoration on primary | No | No, uses supplied WAV |
| Saved restored WAV/MKV | Recording mapping/EQ/levels | Yes | Only if saved as part of the section/global plan |
| Extract WAV | No | No | Only when Source extraction target and active draft |
| Save filtered WAV | No | No | Yes, on chosen WAV without video offset |
| Replacement WAV remux / sync test | No video edit restoration on replacement | No | If Replacement WAV target and active draft |

MP4 export also has its own independent finishing options, including **Normalize audio to −16 LUFS**, fades and the finishing audio offset. Those are not the Audio Tools replacement timing offset or the loudness measurement. Avoid applying the same timing correction twice. Ordinary lossless MKV trims bypass restoration and generally retain the first source audio track; keep the original full capture for all original tracks.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Sound is only on one speaker | Compare Original audio, choose the usable channel, Apply recording levels, monitor Recording defaults, then check any range's overrides |
| Mapping sounds correct but waveform shows a quiet channel | Expected: the waveform represents original audio |
| Applied EQ sounds different from the original but cleanup is not audible | Normal embedded playback omits offline FFmpeg cleanup; use the video chain A/B |
| Section looks saved but ordinary playback still sounds unchanged | Use section A/B or Preview saved restoration; normal transport only locates the part |
| A/B sounds louder or has a different channel layout | Section A/B: check Match mapping and levels in A. Video chain A/B intentionally compares all processing against original |
| Static scan finds hits, but none are visible | Check for enabled Silence audio sections covering those hits; disable/update or remove the relevant section to review again. Reset review restores ignored candidates, not applied edits. |
| Edit menu is empty after applying range EQ or cleanup | Switch to Video Editing for the video-range undo history; Audio Tools has a separate audio-section history. |
| Selected range A/B or Apply is disabled | Save/select a video range and validate its times; apply or revert any required draft. Alternatively use Recording defaults if that is the desired scope |
| Section Update is disabled | There may be no change, no saved section selected, invalid/overlapping times, a disabled editor or a busy operation. Inspect the status, not just the button |
| FFmpeg custom section still has old settings | Set the filters, return to the selected audio section, click Update (or Save new), then preview section restoration |
| Saved restoration refuses to render | Apply recording levels/global changes, save enabled section(s), check Python if needed, and verify a full chosen WAV matches video duration including offset |
| WAV selection or export unavailable | Wait for audio metadata, choose uncompressed PCM WAV, verify duration, scope, offset and required source audio |
| Audio sync is good at start but not the end | Likely drift/duration mismatch, not a fixed timing offset; compare source duration, WAV duration and sample rate; correct drift externally before remuxing |
| Audio sounded good in preview but wrong in exported MP4 | Inspect Primary audio · MP4 selection and the saved settings; the three workflows are distinct. Listen to actual export and verify secondary track selection |
| Processing returns an error or takes a long time | Check Settings, available disk space and logs. Large or network-based sources take longer. Cancel if needed; don't overwrite the master to retry |
| Source or WAV has moved | Reopen .vhs and follow the missing-media prompts; use a matching original/copy and save updated links. Do not substitute unrelated media |
| An unapplied draft was lost after close/crash | Recovery and project saves preserve applied valid settings, not every draft; use Apply/Update and save deliberately |

Light and dark themes expose the same controls and audio behavior. If the sidebar feels crowded, collapse all seven main sections and reopen only the one you need.

![Audio Tools in light theme with readable panel, audio controls and waveform](../Screenshots/AudioTools/AT-30-light-mode.png)

## Final listening checklist

- [ ] Original master remains unchanged and readable.
- [ ] Correct recording selected; channel mapping and scopes checked.
- [ ] Comparisons include speech, quiet passages and intended sounds.
- [ ] All required EQ, cleanup and section/global edits applied; project saved.
- [ ] Correct output mode, audio source, timing and secondary-track option selected.
- [ ] VCS output verification completed; actual exported audio listened to near start/end and across boundaries.
- [ ] Keep original and restored files separately, with clear names and a saved project referencing the source.

[← Video editing](edit.md) · [Next — Export and verification →](export.md) · [Return to README](../README.md)
