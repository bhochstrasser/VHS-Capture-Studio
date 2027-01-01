# VHS Capture Studio release notes

## v1.6.0 — Portable projects, recovery and audio workflow improvements

This release includes the 1.5.1 transport/dual-track enhancements and the 1.6.0 project-management milestones.

### Portable projects
- Open or create a named `.vhs` project containing references to recordings and replacement WAVs, saved video ranges, source-local restoration and audio sections, supported output choices, selected source and assembly order. Source media are never embedded or modified.
- Work in an isolated untitled project when entering the editor; import existing legacy edits without overwriting them. Save applied changes deliberately with Ctrl+S, branch with Save project as, and reopen from a ten-entry recent-project list.
- Locate missing or renamed media using verified file identity. Move projects and media together where possible; save relinked paths explicitly. Existing VCS `.vcs` projects are still readable; Save As creates `.vhs`.
- Add and remove MKV, MP4 and standalone VOB recordings directly in the editor. Switch sources from the dropdown immediately. Re-add a removed source with its previous edits or clean defaults, or restore the last removed source from Edit. No media is deleted. Ordered assemblies are saved with the project.
- Project title asterisk, close confirmation, guarded Save As overwrite with a previous-revision `.bak`, hidden persistent Windows lock files when possible, and optional `.vhs` Open with registration in Setup.

### Recovery and editing
- Local recovery checkpoints roughly every ten seconds when valid applied unsaved changes can be captured. Recover an interrupted project at startup or from File > Recover projects; open a valid backup as a recovered copy when the original is unreadable.
- Confirm replacing the original after crash recovery if its identity, revision and timestamp still match; otherwise choose a new filename. Earlier valid project is preserved as a backup. Recovery is not a replacement for explicit saves or media backups.
- Edit > Undo/Redo (Ctrl+Z/Ctrl+Y) describes the next supported action; range and audio-section histories remain separate and source-local during the current open project. Audio section Update and global Apply are change-aware.
- Transport buttons and shortcuts respect the selected 1×/2×/4×/8× step/jump scale.

### Audio tools
- Audio sections now appear first in the expandable tools; waveform zoom multiplier and compatible cache reuse for relinked sources.
- Separate draft audio-section A/B compares the chosen section against the same recording/global baseline, optionally matching mapping and levels in A, or against unprocessed input. Video-edit A/B remains separate. Listen before committing changes.
- Clicking Listen to WAV or Return to original automatically starts paused playback at the current position, unless at the end of the source.
- Single-recording MP4 export supports original plus saved video edits, replacement WAV as supplied, or saved audio-section restoration. Optionally keep original audio as a second track in supported MP4 exports and restored/replacement MKV remux. Both tracks are verified; restored audio is the default.
- Cross-recording assembly exports still use the saved effective video-edit restoration; full-track audio-section rendering, replacement WAV and secondary-track modes are not directly supported by assembly export.

### Installation and documentation
- Windows x64 online installer; optional .vhs file association. No project schema change from the 1.6 development builds.
- New [project management guide](docs/projects.md) and expanded [Audio Tools manual](docs/audio.md). [Video editing](docs/edit.md) and [export](docs/export.md) instructions have been updated.

**Upgrade:** close VCS before installing. Keep original recordings, WAVs, project files and backups. The new project files are distinct from earlier legacy path-keyed edit files.

## v1.6.0-dev05b — Source re-add usability correction

- Add source now recognizes a previously removed recording and offers Yes (restore earlier edits), No (add with clean defaults), or Cancel (leave the complete selection unchanged). Multiple selected recordings can mix new imports, restored sources and clean re-adds. Edit > Restore removed source remains an optional shortcut; consumed recovery records disappear from the menu. Restore retains current assembly entries and omits entries for absent sources or duplicates, with a notice.
- No project schema change; feature freeze remains in effect.

## v1.6.0-dev05a — Final feature development build

- Source controls are visible for single- and multi-source projects. Add compatible MKV, MP4 and standalone VOB recordings from outside Workspace without recreating a project; retain the active recording and applied edits. Remove the active source after confirmation; never delete media. Return to a single source when appropriate. Removing the final additional source clears the assembly with an explicit warning. Edit > Restore removed source restores the last removed recording, its saved settings and associated assembly entries during the open project; separate from range/audio undo.
- A recovered project may save over its original valid .vhs through explicit confirmation only when original identity, revision and timestamp still match the checkpoint. Check again under the existing save lock; retain the previous revision as .bak. If changed, missing or damaged, save under a different name.
- No project schema change. Feature freeze for 1.6.0 after acceptance; release docs and screenshots next.

## v1.6.0-dev05 — Development build

- Every 10 seconds while a project has applied unsaved changes and is ready to save, write a validated atomic local recovery checkpoint. Named projects, backups, media and legacy edits are untouched; unapplied drafts are not committed. Invalid or busy states retain the last good checkpoint.
- On ordinary startup offer the latest interrupted project; File > Recover projects lists available checkpoints with open and discard choices. Exclusive per-session leases hide live instances. Canceling recovery retains the checkpoint. Recovered projects open dirty as independent copies; saving requires a different filename from the original. Successful deliberate save, reverting to clean, or intentional close/discard clears the checkpoint.
- If the requested project is unreadable and its .bak is valid, offer to open the backup as a recovered copy without changing either disk file. Recent projects and startup project arguments retain their standard behavior.
- Project JSON schema unchanged. Recovery data is local to the Windows user under LocalAppData/VHS Capture Studio/ProjectRecovery; this is not a replacement for explicit Save or independent backups. Windows acceptance pending.

## v1.6.0-dev04b — Development build

- Save/Save As may replace an existing valid .vhs project after explicit Yes/No/Cancel confirmation. No returns to the filename dialog; Cancel leaves everything untouched. The destination identity is retained and its revision advanced, with the exact prior project kept as .bak. A changed destination, corrupt project, exclusive lock or unrelated backup prevents replacement.
- Audio section Update is enabled only for valid, changed drafts. Global Apply and Save audio-section global preset are enabled only for changed valid settings. No-op commands no longer add undo entries.
- Edit menu adds context-sensitive Undo/Redo (Ctrl+Z/Ctrl+Y), including action descriptions and matching existing button tooltips. Text fields retain native text undo. Video range and saved audio-section/global histories are separate, and retained per recording during an open multi-source project; discarded video drafts clear that recording's video history. History is not written to the .vhs file.
- Existing restoration preview and project schema unchanged. Windows GUI testing pending.

## v1.6.0-dev04a — Development build

- Multi-recording source selection opens the chosen recording directly when the dropdown selection is committed. The redundant Open source button is removed. Existing draft warnings, source-local state and safety checks remain; a canceled selection restores the active source in the dropdown.
- Separate draft audio-section A/B uses the chosen original recording or full replacement WAV, its offset, section In/Out, policy, filter order, saved global preset and recording mapping/EQ/levels. The sample starts at the playhead when within the draft section and otherwise at In; it ends at Out or after 30 seconds.
- Match mapping and levels in A (default) compares the same saved global/recording baseline without the section against the draft section. Uncheck to hear unprocessed input in A. Both 48 kHz stereo PCM tracks share the same sample interval; nothing is saved by auditioning.
- Clarify video-edit cleanup vs. section Update/Save new, and retain the separate video-edit A/B. Existing project schema and media relinking are unchanged.
- User confirmed direct switching and the new audio-section A/B workflow, including independence from video edit scope.

## v1.6.0-dev04 — Development build

- Save multi-recording sessions as one .vhs project with isolated source-local ranges, picture and audio restoration, replacement WAV references and offsets, export choices, source views and ordered assembly snapshots. Reopen with the saved active source and assembly order; existing stale-range safeguards remain in place.
- Project open resolves all referenced recordings and WAVs before switching sessions. Save As rebases all media references; cancellation leaves the previous project and source media intact.
- Applied edits in inactive sources and assembly changes participate in the project dirty indicator and save prompts. Navigation alone does not require a save.
- Explicit live WAV audition and return-to-original commands resume paused playback at the current position (without restarting at EOF).
- Mark persistent project save lock files hidden on Windows when possible; keep the existing lock safety mechanism.
- Cross-recording export rendering is unchanged; this milestone persists the assembly and individual source recipes rather than adding new assembly audio modes. Autosave/recovery remains planned for dev05.
- Release compilation and targeted model tests passed; user confirmed multi-source persistence and missing-media recovery in Windows. Other Windows checks remain pending.

## v1.6.0-dev03b — Development build

- New projects use .vhs rather than the existing calendar-associated .vcs extension. File > Open, recent projects, startup arguments, and ordinary saves of existing legacy .vcs projects remain compatible; Save As creates a .vhs copy without altering the original. The JSON schema remains unchanged.
- Installer optionally registers .vhs only. On upgrade it removes only the two old VCS-specific .vcs registration values from dev03a; other handlers and Windows default choices are untouched.
- Windows installer association, missing recording/WAV relink and project-opening tests confirmed by user; dev03b signed off.

## v1.6.0-dev03a — Development build

- Optional installer association for .vcs project files, including the VCS icon and Open with registration. Existing Windows defaults (including calendar associations) are left intact.
- VCS accepts one .vcs path at startup, including paths with spaces, and uses the normal project opening and missing-media flow. Opening from Explorer starts a separate instance if VCS is already running.
- Windows installer and shell integration testing pending.

## v1.6.0-dev03 — Development build

- Single-recording editor automatically opens an untitled project. Applied changes require saving; viewing, seeking and waveform navigation do not. Legacy edits are imported into an isolated working copy and are not overwritten.
- Missing or changed source recordings and replacement WAVs can be located interactively. Size, type and timestamp (or saved SHA-256 where available) must match. Relinked paths become permanent only on Save; compatible waveform caches can be reused during relinking.
- Waveform zoom multiplier between + and Fit, including fractional Fit range values.
- Multi-recording project persistence remains deferred. Windows GUI testing pending.

## v1.6.0-dev02a — Development build

- Theme-aware File and Help menus and a ten-entry recent project list with full paths.
- Applied project changes mark the title with an asterisk; saving or reverting clears it. Close prompts only for changed project settings; independent playhead bookmarks are stored locally. Unapplied editor drafts retain their existing warnings.
- Audio Sections is the first expandable Audio Tools section.
- Single-recording project format remains schema 1; optional replacement-scope flags now retain the scope even before a WAV is selected.
- Windows GUI testing pending.

## v1.5.1-dev01 — Development build

- Transport buttons display the current scaled jump and frame count; both button and keyboard jumps respect 1×/2×/4×/8×.
- Optional secondary original audio for restored MKV remux (external WAV or saved sections), and single-source MP4 range exports including joined ranges. Restored track is the default; MKV copies original audio packets, MP4 encodes it separately as AAC. Reusing a VCS-labeled dual-track recording selects its original track.
- Both output audio tracks are decode-verified. Existing single-track behavior remains the default. Cross-recording assembly and lossless working-MKV range export are unchanged.

## v1.5.0 — 2026-12-29

Consolidated public release after v1.2.1, incorporating the 1.3, 1.4 and 1.5 development milestones.

### Advanced audio restoration (1.5)

- Original-audio waveform with independent mono/stereo lanes, click-to-seek, zoom, paging, Fit range and Follow playhead.
- Original-channel frequency analysis with full and low-frequency views, ranked peaks, and measured before/after draft EQ comparison on the same source interval.
- Five independently enabled parametric EQ bands, response curve, reusable presets, live draft A/B and saved recording/range EQ.
- FFmpeg broadband reduction presets (gentle, balanced, strong), adjustable reduction, noise floor, smoothing and optional tracking. Preview the draft filters alone or compare the complete draft chain with the original over one looping interval of up to 30 seconds.
- Save FFmpeg cleanup separately for recording defaults or a selected video range. Restored MP4 single, joined and session outputs apply mapping → EQ → cleanup → gain → limiter, before optional export finishing. Regular video playback uses live mapping/EQ/levels; full A/B and restored MP4 include offline cleanup.
- Select Silence audio for recording defaults or explicit range overrides. Custom ranges can independently follow recording channel mapping; legacy explicit mappings remain explicit. Joined MP4 uses consistent stereo layout where mapping expands mono. Original analysis, raw extraction and lossless MKV exports are unchanged.
- Consistent theme-aware expanded/collapsed headers, preview scroll retention, keyboard-friendly EQ entry and clearer monitoring/saved-setting summaries.

### Multi-recording editing and assembly (1.4)

- Mixed MKV, MP4 and standalone unencrypted VOB sessions, source-local edits and remembered positions/selections, and a temporary ordered cross-recording assembly.
- Verified compatible lossless FFV1/PCM joins and restored H.264/H.265/AV1 assemblies with source-specific restoration. Mixed video cadence, resolution and aspect ratio can be normalized to a common progressive cadence and canvas; compatible audio is still required.
- Optional assembly fades, fade-to-black, crossfades, finished loudness normalization and audio shift. Independent remembered output folder and dialog size; improved cancellation and temporary-file cleanup.
- Forward/reverse shuttle with 1×/2×/4×/8× speeds and corresponding frame-step counts. VOBs with unreliable reverse playback can be remuxed without re-encoding.
- Optional verified VOB archival recovery for recognized original stream errors, including supported split-header and matching duplicate AC3 timestamp diagnostics. Strict verification remains the default; recovery is not repair.

### DVD import and picture restoration (1.3)

- Temperature and Tint in live preview, presets and restored MP4; exact numeric entry and faster keyboard/range navigation.
- Native standalone unencrypted VOB editing/remux and unencrypted DVD folder/ISO title import, with original compressed streams, chapter metadata and decode/timing verification.
- Chapter markers, navigation, chapter list and undoable chapter-to-range conversion.
- Optional verified DVD archival recovery for recognized source errors, per-title results, progress, cancellation and no-overwrite protection.

### Upgrade notes

- Existing recordings, saved ranges and sidecars remain unchanged until edited. Custom range mapping continues to work as previously saved; select Use recording channel mapping to opt into independent inheritance.
- The older audio-section/restored WAV workflow remains separate from direct MP4 cleanup. For lossless archival trims, restoration is bypassed.
- The online installer retains the existing verified media-tool downloads and embedded Python environment. Internet access is required for setup; normal local use works offline.
- Session assemblies are temporary. Mixed/unknown incompatible lossless frame flags and incompatible audio layouts are still rejected. Keep original media backed up and audition restored exports.

## Development history

The entries below document internal development builds, including intermediate behavior superseded by later builds.

## v1.5.0-dev09 (development preview)

- Add independent recording-channel-mapping inheritance to custom video ranges. New custom ranges follow recording mapping by default, including when created by applying EQ or FFmpeg cleanup; existing explicit mappings and Silence audio are unchanged. EQ/cleanup updates preserve the raw inheritance setting. Resolve the mapping consistently for live monitoring, full A/B and single, joined and session MP4 export. Recording gain, limiter, EQ and cleanup are still independently fixed in custom ranges; inheriting mapping does not change them.
- Show the effective recording or range mapping in Restoration, the edit summary, Audio Tools monitoring, cleanup scope and complete A/B. Label live EQ, gain/limiter and saved offline cleanup; silence bypasses other audio filters. Changing recording defaults immediately refreshes linked range summaries and monitoring. Session assembly snapshots are stale when inherited effective mapping changes.
- Explicitly use one stereo layout across joined restored MP4 ranges whenever a mapping expands mono to stereo, including silent legs. Add regression checks for persistence, legacy explicit mapping, bypass, mapping changes, assembly snapshots and mixed silent/restored mono and stereo joins. Lossless MKV behavior is unchanged.

## v1.5.0-dev08 (development preview)

- Persist optional FFmpeg cleanup in recording restoration defaults and custom video range settings. Shared EQ/cleanup scope, saved preset summary, Apply cleanup only for changed valid settings, and Revert cleanup. Applying range cleanup creates a custom override. Video restoration preserves saved cleanup unless explicitly reset or replaced by a preset.
- Use the same complete chain for A/B and restored MP4 (individual, joined and normalized session assembly): channel mapping, EQ, FFmpeg cleanup, gain and limiter, before export finishing. Silence bypasses the chain; lossless MKV remains unprocessed. FFT delay compensation retains the audio timestamp origin and sample count.
- Keep live playback limited to live mapping/EQ/levels, with saved offline cleanup indicated in the monitor and edit summaries. Original waveform and analysis are unchanged. Existing WAV extraction/replacement and restored audio-section workflow remain separate; the FFmpeg controls are a shared draft and their legacy save action is explicitly labeled.

## v1.5.0-dev07 (development preview)

- Complete chain A/B: render two PCM float tracks from one source interval, with original A and processed B (mapping, draft EQ, draft FFmpeg restoration, gain and limiter; silence overrides all). Honor the chosen EQ scope: recording defaults or the saved selected range, bounded to Out. Start at playhead or range In if outside. Up to 30 seconds. A dedicated modal audio-only mpv comparison loops the interval and offers A/B, pause, replay and close; track selection is observed via mpv IPC. Original video stays paused, drafts are not saved, and temporary audio is deleted when closed. No section/Python processing, replacement WAV, export-only finishing or new MP4 cleanup integration in this preview build.
- Keep Audio Tools scroll position when audio previews complete; show preview status by the initiating controls.

## v1.5.0-dev06b (development preview)

- Reverse disclosure emphasis throughout the main window: muted collapsed headers, full-contrast expanded titles and glyphs, retaining the expanded background and keyboard focus outlines. Applies to both themes.

## v1.5.0-dev06 (development preview)

- Add Silence audio to recording defaults and range channel mapping. Keep the audio channel layout, suppress gain/EQ/limiter while silent, and preserve original-audio monitoring, waveform/scans and lossless master exports. Recording silence takes precedence over saved audio section processors for restored WAV/MKV.
- Share a theme-aware disclosure header across the main window: expanded circle/arrow and title dim, with a subtle filled header, hover and keyboard focus outlines. Applies to Restoration, Audio Tools and output sections without dimming expanded contents.
- Extend the existing offline FFmpeg audio restoration workflow with adjustable broadband reduction, noise floor, gain smoothing and optional tracking; gentle/balanced/strong presets and direct draft source preview regardless of extraction/replacement target. Existing preset defaults and FFT delay compensation are retained. Saved FFmpeg section/global presets persist the new options. This is not a live range EQ or MP4 noise reduction filter.

## v1.5.0-dev05 (development preview)

- A/B control during draft EQ preview: A bypasses EQ only, B uses draft EQ. The preview chooses the existing EQ scope; toggling retains its channel mapping, gain and limiter. Stop restores saved settings. Show current A/B state in monitoring description. Correlate mpv audio filter command replies and report accepted/rejected/pending; stale replies cannot overwrite newer state. Command acknowledgment is not a live output spectrum.
- Measure draft EQ on the exact previously analyzed original-audio interval, independently per channel, using FFmpeg's existing precision-f64 equalizer chain after trim. Require matching sample count, channel count, rate and FFT size. Overlay dashed amber original and teal filtered curves, show measured nearest-bin original/filtered levels and attenuation at original peaks, and hover readout. No channel mapping, gain, limiter or other restoration in this offline measurement. Editing EQ or changing scope clears stale measurements; cancellation retains original analysis.
- Dim the header label and show a subtle background for expanded Audio Tools sections in both themes; controls inside remain normal.

## v1.5.0-dev04 (development preview)

- Analyze a 2/5/10-second interval from the video playhead using the first original mono/stereo audio track, with independent channel FFTs (Hann window, up to 65,536 samples, overlapping power average). Show measured dBFS tone amplitude, bin spacing, analyzed interval, strongest peaks, full 20 Hz–20 kHz or low 20–500 Hz view, and hover frequency readout. Source-rate PCM only, no padding, no mix, no restoration; cancel on leaving Audio Tools or closing the source. The strongest channel is selected initially; choose the other channel without decoding again. No files or settings changed.
- Monitor description includes effective channel mapping and playback scope; replacement audition continues to bypass source restoration.

## v1.5.0-dev03b (development preview)

- Select all text when entering EQ fields by Tab or first click. Enable Apply EQ only when valid draft values differ from the saved EQ in the chosen scope, including disabled band settings. Preview remains available for valid settings. Theme the EQ preset name field.

## v1.5.0-dev03 (development preview)

- Five-band parametric EQ in Audio Tools with independent enable, frequency (20–20,000 Hz), gain (−24 to +12 dB), Q (0.2–30), logarithmic theoretical combined response curve, draft audition, reset/revert and reusable EQ-only presets. Choose recording defaults or a saved selected range; Apply stores EQ in the existing restoration data without altering other settings. A range application creates a custom restoration if needed. Drafts are not used in exports; live preview uses the chosen monitoring scope. Changing tabs/scope or collapsing EQ stops draft preview.
- Use FFmpeg peaking biquads (double precision) after channel mapping, before gain and limiter in MP4 and session assembly, and before final gain/limiter in the 48 kHz restored recording-wide audio workflow. Range EQ is for video edits; recording defaults apply to full restored WAV/MKV. Lossless video exports, original waveform, clipping analysis, and ordinary extraction/replacement remain unchanged. Reject active bands at/above source Nyquist for video exports; monitoring warns and bypasses incompatible EQ. No spectrum analyzer or de-clipping yet.

## v1.5.0-dev02 (development preview)

- Audio Tools playback now monitors the current edit's effective channel mapping, gain and limiter by default, honoring custom or bypassed range restoration. The Monitor audio selector can instead audition recording defaults or original audio. Applying recording levels immediately refreshes monitoring where applicable; range overrides stay intact. External replacement WAV auditions bypass source filters and restore normal monitoring on return. Original waveform and clipping/static scans still analyze source audio; export behavior and video preview are unchanged.
- Follow playhead (on by default) recenters a zoomed waveform when moving playback or seeking crosses either visible edge, keeping the current zoom and clamping to recording boundaries. Manual paging while paused remains available. Fit range displays the current In/Out interval exactly, including short ranges; Fit displays the full recording. Neither changes edit marks or the playhead.

## v1.5.0-dev01b (development preview)

- Waveform zoom shortcuts: main keyboard +/= and −, plus numpad + and −. Use the same playhead-centered zoom and limits as the buttons, only when the generated waveform is visible. Text fields, drop-downs and modified transport shortcuts retain normal behavior.

## v1.5.0-dev01 (development preview)

- Interactive waveform in Audio Tools: generate or cancel a bounded min/max peak envelope for the first original mono/stereo track using FFmpeg. Align timestamps to the video clock, showing source delay and silent tails. Click to seek while paused, zoom around the playhead, page or fit the recording; show current marks and transport position. The active recording retains the envelope when switching editing tabs, but closing or switching sources cancels generation and releases it. No changes to source files, restoration, export filters, or saved ranges. No persistent cache, sample-level editing, spectrum or EQ yet.
- Close 1.4 as an internal feature-complete milestone after successful Windows split-VOB recovery and AV1 session assembly export; retain strict verification and source protection.

## v1.4.0-dev08c (development preview)

- Split VOB opt-in recovery compares exact equal DTS diagnostics on mapped AC3 tracks in the discarded null decode muxer; identical stream/timestamp/count required in source and output. Decreasing timestamps, unmatched duplicate timestamps, other mux errors, unknown diagnostics or verification mismatches still refuse publication. No timestamp rewriting, no re-encoding and no change to compressed stream checks, ordinary recovery, DVD import or assembly export. Show the actual unrecognized diagnostic and log both decode frame counts and media endpoints.

## v1.4.0-dev08b (development preview)

- Opt-in standalone VOB recovery can accept the exact MPEG-2 `Invalid frame dimensions 0x0.` diagnostic from stream discovery only when an expanded probe (64 MB / 30 s) establishes valid dimensions. Retain strict process exit checks, stream copy, matching compressed checksums, track/geometry checks, decoded frames and timing. Label recovered output and warn about potentially undecodable leading pictures. Other errors still refuse publication; import the full DVD title if available. No change to assembly export or DVD import.

## v1.4.0-dev08 (development preview)

- Remember assembly export dialog width and height independently of the main window, across sessions and application restarts. Clamp restored size to the owner's current monitor work area.
- Cancel assembly exports, await media tool shutdown and drain diagnostics, then retry temporary-file removal for transient sharing violations. Never remove unrelated files. If cleanup fails, report the exact remaining path. Fix the nullable cancellation-button warning.
- Add optional standalone VOB archival recovery, off by default. Strict stream copy remains mandatory; recognized MPEG-2/AC-3 source decode damage can be retained only if compressed stream SHA-256 checksums (including byte counts and codec initialization checksums when supported), decoded video frame counts and timing match, and no new decoder damage is reported. Save recovered files as `-source-errors.mkv`; never overwrite originals or existing outputs. Clean VOB remux stays normal even when recovery is enabled. Unknown errors, failed copy or failed checks refuse publication; full DVD import remains an alternative.

## v1.4.0-dev07 (development preview)

- Restored MP4 session assembly now offers separate 1/2/3-second outer fades, direct cuts, fade-to-black (half of the transition on each side) or overlapping crossfades, finished-audio normalization targeting −16 LUFS and assembly-wide audio offset (±5000 ms). Defaults remain direct cuts with no finishing. The dialog estimates the finished duration; final output uses the common frame clock and reports actual planned duration. Short-range fades shorten proportionally, or fail if no nonzero fade can fit. Crossfades reduce duration by the frame-quantized overlap; dips do not.
- Finishing uses the normalized progressive assembly path even for otherwise compatible Auto video, preserving each range's restoration, fitting to the chosen canvas (Auto uses the first restored range), then applying transitions and overall finishing. Exact output frame count, metadata, timing, full decode, source checks and cancellation remain mandatory; no intermediate files. Audio retains the common source sample rate and mapped channel count. Audio offset/normalization require audio in all sources; all-silent sources support visual fades. Lossless and no-finishing direct cuts keep their existing paths, audio compatibility is unchanged, and single-recording exports are unchanged.
- VOB reverse direction tooltip recommends optional MKV remux if continuous reverse is unreliable. User verified direct VOB reverse frame stepping on a clean source, continuous reverse failing before the beginning regardless of deinterlacing, and normal reverse after lossless remux. No playback-engine workaround or mandatory conversion.

## v1.4.0-dev06b (development preview)

- New, untouched Mark Out follows the shorter valid mpv/FFprobe duration as either report arrives. Mark In, naming and restoration changes do not disable the automatic endpoint; explicitly marking Out or saving a range fixes it. Undo/redo preserves the automatic/explicit distinction. Existing saved marks and range-validation tolerances remain unchanged.
- Add standalone unencrypted VOB to mixed MKV/MP4 recording sessions, or VOB-only sessions, without mandatory remuxing. For session exports, decode VOB inputs sequentially through their selected end and trim on the source-relative clock rather than seeking into potentially partial MPEG-PS audio packets. Use the identical video window for lossless field checks. Later VOB ranges can take longer; remux or DVD import remains optional and recommended for discontinuous timestamps or multi-file DVD titles. Existing audio/archival compatibility, verification and source protection remain in force.

## v1.4.0-dev06 (development preview)

- Normalize mixed-source restored MP4 video to a common progressive cadence and canvas. Deinterlace each interlaced input independently, apply its saved restoration, fit with black padding to avoid stretching, and duplicate/drop frames for the chosen constant output cadence. Auto uses the highest natural progressive motion cadence and first restored canvas when source video specifications differ; explicit cadence/canvas choices also work for compatible recordings. Compatible Auto MP4 retains its existing path. Single-source exports and saved MP4 profiles unchanged.
- Quantize cumulative cut boundaries to the common frame clock, limit final boundary padding, require the exact planned encoded frame count, verify progressive output format/audio metadata, packet timing and full decode before publication. Strict lossless source compatibility and field/frame validation remain unchanged. Audio must still be all absent or present with matching known mono/stereo sample rates and channel counts. Assembly finishing remains deferred.

## v1.4.0-dev05b (development preview)

- Persist the last confirmed assembly output folder separately from normal exports; reuse across sessions and restarts, with normal output-folder fallback when missing. Canceled folder selection does not change settings.
- Use the shuttle multiplier for chronological backward/forward frame steps, retaining the speed selection. Single-step commands are unchanged; multiple steps use native mpv counted frame-step (modern mpv required). Reverse stepping uses precise seek mode and may be less accurate on variable-rate or deinterlaced footage. Frame stepping ends bounded reviews and returns direction to forward as before; preview and audio review still reset to 1×.

## v1.4.0-dev05 (development preview)

- Enable MKV-only, MP4-only and mixed MKV/MP4 recording sessions (case-insensitive extensions); maintain visible source order, distinct paths, independent sidecars and bookmarks, and source-path protection across both formats. Other container types remain single-recording only.
- Keep all lossless and MP4 assembly compatibility, frame-count, decode and publication safeguards unchanged. Different codecs/containers can be combined when their decoded specifications match; mixed scan, cadence or dimensions are not converted automatically. Add mixed-container selection, state, protection and synthetic MPEG-2/AC3 MKV plus H.264/AAC MP4 export checks.

## v1.4.0-dev04b (development preview)

- Fix one-frame loss at fractional lossless assembly boundaries: individual seek/trim and audio limits already bound each input; the extra aggregate duration cap could cut a selected final frame after timestamp rounding. Retain the full concat output and explicitly set the nominal source encoder time base in passthrough mode. Output timestamps are quantized to the nominal frame clock; no cadence conversion filter is applied. Marked duration can differ slightly from final media duration. Keep strict source/output frame count, full field-order, timing and decode checks. Restored MP4 and single-source join behavior unchanged.

## v1.4.0-dev04a (development preview)

- Lossless assembly validates every decoded frame of each selected range using the same input seek and trim as the join, rather than sampling the beginning of each source. Consistent selected field order is required; mixed/unknown or differing order still stops the export. Report the affected range and decoded order.
- Verify full output field flags and the aggregate selected frame count against the lossless output before publishing. Retain compatibility, timing, decode verification, cancellation and source protection. Stream per-frame diagnostic lines without storing them in logs; log summary counts. MP4 export and recording info retain their existing behavior.

## v1.4.0-dev04 (development preview)

- Export compatible session assemblies directly from original sources in their assembled order, without intermediate files. Choose FFV1/PCM16 MKV or H.264/H.265/AV1 MP4 with CPU/NVIDIA encoder options, output name, folder and NVDEC verification preference. The dialog initializes from the current export format and valid MP4 settings; options are local to the dialog.
- Lossless output bypasses restoration and retains matching source video dimensions, aspect, pixel format and cadence. MP4 uses each entry's effective restoration snapshot and the established joined-range processing. Audio timing is aligned/padded as in existing joins; PCM16 is not a bit-exact audio stream copy. Direct cuts only in this build; no assembly transitions, normalization or offset.
- Preflight blocks incompatible dimensions, aspect, cadence, scan type, missing/mixed audio or mismatched sample rate/channel count; lossless additionally requires matching pixel format and sampled field order. Recheck saved-range/restoration snapshots and source identity before publication; all session paths and existing outputs are protected.
- Reuse encoding progress, packet timing, full decode verification and frame-count comparison with temporary output cleanup on failure/cancel. Lossless also checks output metadata. NVDEC is optional for MP4 with existing CPU fallback.
- Correct the two dev03 WPF Thickness constructor calls. Single-recording editor and exports remain source-local.

## v1.4.0-dev03 (development preview)

- Add explicit Selected range and Checked ranges actions for building an in-memory cross-recording assembly. Checked ranges are taken from the active recording in saved-list order only; duplicates from the same source and name are skipped.
- Assembly dialog shows source, original timing, duration, cumulative timing, restoration scope and a proportional combined timeline. Move, remove and clear entries independently of source edits. Opening the dialog pauses playback; its timeline selects entries rather than playing or seeking.
- Snapshot saved marks and effective restoration at addition; warn when a source or edit is unavailable or the saved range/effective restoration changed. Remove and re-add updated entries. Confirm before discarding the assembly on session exit.
- No cross-source export or session persistence yet. Existing per-source export behavior is unchanged.

## v1.4.0-dev02 (development preview)

- Remember each session source's displayed playhead, selected saved range by name and checked-range choices. Restore from the current saved edits, ignore missing names, and keep the playhead independent of the range's Mark In. New sources open paused at the beginning; returning sources open paused at the remembered time, forward 1×.
- Start mpv at the bookmarked source time and query the actual seek result. EOF bookmarks use a playable frame position rather than seeking beyond the recording. A failed load does not replace the previous bookmark.
- State is temporary within the current multi-recording session. Unsaved drafts, undo history, scans, audio previews, shuttle speed and export finishing controls are not retained. Cross-source assembly and persistent sessions remain future builds.

## v1.4.0-dev01b (development preview)

- Add a forward/reverse toggle and 1×/2×/4×/8× speed slider beside Undo/Redo. Native mpv reverse playback is best-effort; actual speed and smoothness depend on source and decoding capability.
- Frame stepping and bounded previews restore forward 1×; reverse-aware marking and splitting preserve chronological source time. Each newly opened source starts forward at 1×. Export and restoration settings are unaffected.
- Cross-recording assembly remains deferred to later 1.4 builds.

## v1.4.0-dev01 (development preview)

- Workspace supports Ctrl/Shift selection of multiple MKV recordings. Open them in a session in the visible workspace sort order; use the source selector to switch between them without returning to Workspace. Each source opens paused in its existing editor. Single-file playback and VOB remux are unchanged.
- The active source keeps its own existing ranges, restoration, audio settings and chapters. Source changes check the file identity, prompt before discarding unapplied changes, and clear source-specific playback and review state.
- Individual and joined-range exports still operate on the active source only; all session source paths are protected against accidental replacement by range or audio exports. Session membership is in-memory only. Cross-recording assembly, export and persistent sessions are planned for later 1.4 builds.

## v1.3.0-dev06b (development preview)

- Restoration numeric fields: Tab/Shift+Tab commits and selects the next/previous visible numeric value, skipping slider and step/reset buttons and collapsed sections. At the ends, normal focus traversal continues; Ctrl+Tab or Ctrl+Shift+Tab uses ordinary navigation to access intervening controls.
- Saved ranges scroll one logical row per mouse-wheel detent rather than multiple rows at once. Scrolling does not select a range or seek; the surrounding editor can still scroll elsewhere.

## v1.3.0-dev06a (development preview)

- Editable numeric values in Video Editing → Restoration (picture, edges, range gain). Enter, Tab or clicking elsewhere commits; Escape discards the current text entry. Values use the existing limits and increments, and invalid text restores the previous number. Sliders, buttons, presets, preview and saved edits remain synchronized. Separate Audio Tools unchanged.

## v1.3.0-dev06 (development preview)

- Previous/next chapter and Go to chapter now retain the playback state. Opening the chapter list temporarily pauses; jumping or dismissing it resumes if previously playing. At end of media, chapter navigation stays paused. Creating editing ranges and seeking to edit points still pause as before.

## v1.3.0-dev05b (development preview)

- Support FFmpeg 9.1 stream checksum format v2 as well as legacy streamhash. Validate mapped stream type/count, compressed byte count, SHA-256 and codec initialization data where v2 provides it; log raw reports. Container time bases and packet side-data checksums are not compared.
- Clear selected title results on retry and scroll to newest import result. Recovery safeguards remain enabled.

## v1.3.0-dev05 (development preview)

- DVD imports default to strict decode verification. Optional archival recovery handles recognized MPEG-2 source decoder errors only; requires independent per-stream compressed SHA-256 matches, full error-tolerant source/output decode, equal frame counts, duration and indexed chapter checks. No re-encoding or repair. Recovered files end in `-source-errors.mkv`. Unrecognized errors and mismatches fail closed.
- Continue through selected titles after individual failures (including existing output conflicts); report verified/recovered/failed titles separately, retain completed files on cancellation, and never overwrite.
- Select relevant media-tool errors instead of truncating the leading DVD library diagnostics; full diagnostics remain in logs. Includes dev04b UI responsiveness changes.

## v1.3.0-dev04b (development preview)

- DVD scan, indexing, source checks, remux, verification and file finalization run off the WPF UI thread. Progress is coalesced and rendered at most every 125 ms; cancellation no longer blocks the UI while process termination runs.
- The modal DVD importer has its own taskbar entry for easier recovery after switching windows. Logs distinguish verified file publication from the dialog receiving results and returning to idle. All dev04 validation checks remain enabled.

## v1.3.0-dev04 (development preview)

- Read existing MKV, MP4 and other supported container chapter metadata in playback; optional timeline markers, previous/next navigation, selectable chapter list with start/duration, and a chapter count in Recording info.
- Append selected chapters as separate saved ranges or combine consecutive selected chapters into one range. Existing range settings remain unchanged, names are made unique, and a batch is one undoable edit.
- DVD import independently reads preindexed chapter timings and compares every start/end and count against the MKV. Checks decoded source duration against output duration rather than relying on fast scan estimates. Chapter timestamps are checked within 0.25 s and decoded duration within 0.5 s.

## v1.3.0-dev03b (development preview)

- Added Settings → Use bundled tools to select the installed FFmpeg and FFprobe together, including from a separate Visual Studio build. Existing custom paths remain available; incomplete bundles do not change the saved selection.
- DVD capability errors identify the resolved executable and direct users to the bundled-tools option.

## v1.3.0-dev03 (development preview)

- Added Import DVD in Workspace. Scan logical titles of an unencrypted DVD folder (including VIDEO_TS or flat backups) or ISO image using FFmpeg/FFprobe dvdvideo capability detection.
- Select one or more titles for separate MKV remuxes. The longest title is initially selected; all readable titles remain available. Copies first video and all detected audio tracks; excludes menus/subtitles and uses angle 1.
- Preindexes chapter markers during import, retains MKV chapter metadata, compares decoded source/output frame counts and verifies all mapped audio. Chapter-to-range conversion and detailed timing validation remain dev04.
- Shows progress, supports cancellation, rejects existing outputs and protects original DVD folders. Already verified titles remain saved if a later title fails or is cancelled.

## v1.3.0-dev02b (development preview)

- Fixed a false failure on DVD MPEG-2 remuxes where stream-copy progress counts differed from decoded picture counts. Now decodes both the original VOB and the new MKV, compares decoded video frame counts, and verifies all mapped audio streams.
- Shows the exact saved path and an Open output folder button on success. Failure and cancellation no longer leave a full progress bar.

## v1.3.0-dev02 (development preview)

- Added a VOB-only Workspace action to remux standalone, unencrypted VOB files to MKV without re-encoding. Copies the first video and all detected audio tracks; excludes DVD subtitles and navigation data.
- Validates stream codecs and decodes the output before publishing the file. Supports cancellation, protects the original and refuses to overwrite existing MKVs.
- Standalone VOB playback, range editing and existing exports use the existing media pipeline. DVD folders, ISO titles and chapters remain planned.

## v1.3.0-dev01 (development preview)

- Added Temperature (cool/warm) and Tint (magenta/green) to Video Restoration, with live comparison, reset, saved presets and recording/range settings.
- MP4 single-range and joined exports use the same white-balance adjustment as preview. Lossless MKV exports remain unadjusted.
- Existing presets and ranges load with neutral new controls. No changes to original captures or bundled tools.
- DVD importing is planned for later development builds.

## v1.2.1

- Added a Windows x64 online installer. Setup downloads and verifies FFmpeg Full, FFprobe and standard x64 mpv. Python, NumPy and SciPy ship with the .NET runtime. Internet access is required during setup.
- Moved Python setup into Settings and added the resolved paths for FFmpeg and FFprobe. Existing users can keep their own tools or switch to the bundled copies.

## v1.2.0

### Added

- Saved audio sections with global presets, override, stack and bypass modes. Split sections, reorder filters, preview 30 seconds and undo or redo edits.
- Python presets for VHS hiss, road noise, periodic projector noise and PA ringing. Custom FFmpeg settings can also be applied globally or per section.
- Cached static detection with sensitivity and duration controls, timeline markers, saved-range filtering, individual review and batch acceptance. Silence or attenuate a transition while keeping its video.
- Restored WAV export and full-length MKV remux using saved audio settings.

### Changed

- Moved recording-wide channel mapping, gain, peak limiting and clipping analysis into Audio Tools. Restored audio actions remain visible with panels collapsed.
- Protected active inputs with an explicit warning. Restored MKVs can replace existing outputs after confirmation and verification.

### Fixed

- Kept the selected section under the pointer during double-click playback and improved section list colors in both themes.
- Prevented duplicate filters within a section and excluded fully silenced candidates from repeat reviews.

Static scanning and Python presets require separate Python, NumPy and SciPy installation. See the [audio guide](docs/audio.md).

## v1.1.2

- Added optional high-pass, low-pass, hum reduction, hiss reduction, speech presence, compression and de-clicking in Audio Tools. Presets include a targeted projector thump cut and a gentle music setting.
- Preview filtered audio, export a filtered PCM WAV or process a replacement WAV during whole-video or range remux. Filters start off and apply to one target at a time.
- Measure integrated loudness, loudness range and true peak with the current settings.
- Fixed the dark theme label for **Silence audio outside range**.

## v1.1.1

- Choose **Entire video** or **Current range (In to Out)** independently of WAV extraction. Range replacement starts at In with a default offset of zero. Whole-video replacement retains the measured source offset.
- Preserve audio outside the range by default or select **Silence audio outside range**. Padding and trimming stay inside the selected interval.
- Preview a range in a separate mpv window or save a 30-second sync test. Remux to a new MKV with the full video stream copied unchanged.

## v1.1.0

### Find and review audio peaks

- Scan the original mono or stereo audio for possible clipping in an entire recording or the current In/Out range. The report shows elapsed time, full-scale samples, isolated hits, runs and the longest run per channel.
- Review left-channel marks above the timeline and right-channel marks below it. Red marks flag three or more consecutive samples at the same limit. Optional yellow marks show shorter peaks.
- Step through red marks with a two-second lead-in. Reuse a saved scan for the same recording and interval, or force a fresh scan.

### Replace a soundtrack

- Switch between Video Editing and Audio Tools without picking the video again. Extract a whole track or one range as PCM WAV.
- Load a cleaned full-length WAV, compare durations and preview it against the picture. The offset starts at the measured difference between the original audio and video timestamps.
- Save a sync test of up to 30 seconds from the playhead or remux to a new MKV. The full remux copies the first video stream and replaces the audio. Keep the master for other tracks, subtitles and attachments.

### Finish MP4 exports

- Set one-, two- or three-second opening and closing fades separately for individual exports and joined movies.
- Choose direct cuts, fades to black or crossfades between checked ranges. Crossfades shorten the movie by the overlap. VCS adjusts the displayed duration, progress and verification, and warns when short ranges need shorter fades.
- Keep lossless MKV trims free of MP4 finishing effects.

### Fixes

- Play selected, Enter, double-click and Open externally now check the current workspace row after changing folders, refreshing or sorting while lengths load.
- Short normalized joins retain their audio through the ending fade.

## v1.0.0

Capture VHS tapes as lossless masters, trim them into separate recordings, and create restored viewing copies while keeping the originals.

- Record FFV1 level 3 video and 48 kHz stereo PCM audio in MKV. Save device profiles, run a 30-second test, monitor audio levels, and set an optional recording timer.
- Mark, split, reorder and join ranges. Save edits and revisit them later.
- Adjust picture settings, edge treatment, audio channels, gain and peak limiting for a recording or a single range.
- Export lossless MKV trims or create AV1, H.264 and H.265 MP4 viewing copies using CPU or supported NVIDIA hardware.
- Choose a separate output drive and verify exported files by decoding them.
- Inspect decoded field flags when FFV1 stream metadata conflicts with field order. This display change leaves existing recordings intact.

### Windows installation

Download `VCS-1.0.0-win-x64-SelfContained-Setup.exe` from the release assets. Close VCS before installing. The installer includes the .NET desktop runtime. Capture hardware drivers, FFmpeg, FFprobe and mpv are separate requirements.

[Watch the demonstration](https://www.spryguy.com/public/VCS-Demonstration.mp4) · [Start the illustrated guide](docs/capture.md)
