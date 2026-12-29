# VHS Capture Studio roadmap

See the [v1.2.0 release notes](CHANGELOG.md#v120) for audio restoration and static detection. Future plans may change.

## Release plan

1.3 and 1.4 were internal development milestones. The consolidated 1.5.0 release source includes both, plus advanced audio restoration. Final Windows release checks, installer and GitHub publication remain to be completed. Keep source checkpoints at each internal milestone.

## 1.4.0 — Multi-recording editing (feature-complete internal milestone)

- [x] dev01: Multi-select MKVs in Workspace and open a session with a source selector. Source-local editor and exports, protection of all selected source paths. User confirmed multi-selection and switching in Windows.
- [x] dev01b: Forward/reverse playback and stepped shuttle speeds; user confirmed all speeds and range preview in Windows (8× reverse slightly choppy).
- [x] dev02: Independent source playhead, saved range selection and checked ranges within the session. User confirmed all tests in Windows.
- [x] dev03: Cross-recording assembly, ordering and combined timeline. User confirmed assembly UI, duration and single-source layout in Windows.
- [x] dev04: Compatible cross-recording lossless and restored MP4 exports, independent source settings, verification and source protection. Windows AV1 MP4 export and NVDEC verification confirmed.
- [x] dev04a: Validate actual selected range field flags and full lossless output; Windows field checks passed; frame-count check detected one lost frame.
- [x] dev04b: Preserve final selected frame at fractional boundaries. Windows Palmer Picnic lossless export and CPU verification confirmed.
- [x] dev05: Mixed MKV/MP4 session selection and compatible exports. Windows mixed selection, stale-range guard and incompatible cadence/scan rejection confirmed; matching-format mixed export still pending.
- [x] dev05b: Independent persistent assembly output folder and multiplier-based frame stepping. Windows frame-step multiplier confirmed; assembly folder appears retained in subsequent export dialogs. Compatible MKV/MKV assembly (17:31) completed lossless and AV1/NVDEC with seamless transition.
- [x] dev06: Different video specifications for restored MP4 assembly (explicit common output cadence/canvas; preserve archival safeguards). Windows three-source MKV/MP4 tests confirmed forced 29.97p and 1280×720/59.94p, per-range restoration, NVDEC verification and incompatible lossless rejection; mixed audio compatibility deferred.
- [x] dev06b: Fix default Mark Out duration refinement; standalone VOB sessions and sequential VOB assembly trim. Windows Mark Out fix, mixed MKV/MP4/VOB AV1/NVDEC output (12:00 in 39 s) and good-VOB backstep confirmed. Continuous VOB reverse stalls with either deinterlace setting; remuxed MKV reverse works.
- [x] dev07: Assembly finishing options; frame-quantized outer fades, dip and crossfade, normalization and global audio shift. VOB reverse tooltip. Windows fades, crossfades, short-range adjustment and −5000 ms audio advance confirmed. Normalization export verified; measured loudness not independently checked.
- [x] dev08: Assembly export window size persistence, cancellation cleanup retries, nullable warning fix, opt-in standalone VOB archival recovery. Windows build warning cleared; real HannahBirth first VOB recovered (60,842 frames, matching compressed checksums). Windows cancels confirmed during encoding and decode verification with no temporary files left; window size validation pending.
- [x] dev08b: Time-boxed split VOB header probe recovery, same verification requirements. Windows split probe and compressed V2 hashes matched; source decode rejected duplicate AC3 DTS.
- [x] dev08c: Compare exact equal AC3 null-mux DTS diagnostics in split source/output; reject mismatches and all other mux errors. Windows HannahBirth split VOB recovery confirmed (46,988 frames; compressed checksums matched); recovered MKV range + healthy MKV AV1 assembly verified with NVDEC.
- [ ] Future session improvements: persistence, assembly undo/redo, expanded compatibility diagnostics.

## 1.3.0 — Restoration and DVD import (internal milestone)

- [x] dev01: Temperature and Tint in live preview, presets, range overrides and MP4 output.
- [x] dev02: Native VOB editing and lossless remux.
- [x] dev03: Import unencrypted DVD folders/ISO, title enumeration and selection, capability detection.
- [x] dev04: Chapter-to-range conversion and import verification. Validate decoded duration and indexed chapter timing. Windows/real-disc validation pending.

- [x] dev05: Opt-in MPEG-2 archival recovery with per-stream compressed hash comparison, strict default, per-title batch results. Windows DVD regression testing pending.

- [x] dev06: Preserve playback state during chapter navigation.
- [x] dev06a: Editable numeric Restoration values. User confirmed Windows UI behavior.

- [x] dev06b: Fast numeric field tab navigation and one-row saved-range wheel scrolling. User confirmed both in Windows.

## Completed in 1.2.1 — Tool setup

- [x] Online installer for FFmpeg Full, FFprobe, mpv and bundled Python, NumPy and SciPy; custom paths remain supported.

## 1.5.0 — Advanced audio restoration

- [x] dev01: Interactive original-audio peak waveform and navigation (Windows Seattle Center generation confirmed: 10:34 in 1.9 s, independent stereo lanes, zoom).
- [x] dev01b: Main keyboard and numeric keypad waveform zoom shortcuts. Windows zoom, paging and range highlighting confirmed.
- [x] dev02: Effective audio monitoring across tabs, recording/original audition choices, Follow playhead and Fit range (Windows Seattle Center mapping/original source waveform, Follow and Fit range confirmed; continuous stereo AAC waveform and clipping scan confirmed).
- [x] dev03: Parametric EQ, response curve, preview and presets (Windows EQ preview and application confirmed in subsequent builds).
- [x] dev03b: Select EQ field text on focus, disable Apply for unchanged/invalid drafts, theme preset name (Windows Apply, response curve and dark preset field confirmed).
- [x] dev04: Original-audio interval spectrum, independent channels, peak frequency list and low-frequency view; effective monitor mapping label (Windows spectrum, peak list, full/low views, monitor label and draft EQ audition confirmed).
- [x] dev05: A/B EQ bypass, measured comparison on retained interval, peak delta, mpv filter acknowledgment and expanded-header styling (Windows A/B, measured peak reduction and theme feedback confirmed).
- [x] dev06: Recording/range silence, shared expander theme, configurable offline broadband noise reduction and draft preview (Windows range silence and broadband listening comparison confirmed).
- [x] dev06b: Reverse disclosure emphasis per Windows feedback: full contrast expanded, muted collapsed (Windows confirmed).
- [x] dev07: Complete draft-chain audio-only A/B comparison and preview scroll retention (A/B confirmed by user).
- [x] dev08: Save per-recording/range FFmpeg cleanup and integrate the complete chain with restored MP4 exports (Palmer Picnic AV1 export and Broadband balanced/strong listening comparison confirmed).
- [x] dev09: Independent channel-mapping inheritance, effective-setting summaries and mixed silent/restored joins (synthetic FFmpeg validation passed; Windows inheritance and matching L/R playback confirmed; final joined export regression pending).
- [x] Persist broadband cleanup as recording/range restoration for direct restored MP4 exports (dev08).
- [ ] Explore de-clipping with careful preview and verification.
- [x] Add current v1.5.0 feature screenshots and update the README and illustrated guides.
- [ ] Complete final Windows regression checks, installer smoke test and GitHub publication.

## 1.6.0 — Archival packaging

- [ ] Plan M-DISC, Blu-ray and 100 GB BDXL sets by usable capacity. Detect oversized files, stage masters and related files, write an inventory and checksums, and verify discs. Direct burning remains undecided.

## 1.7.0 — Transcription

- [ ] Whisper transcription and subtitle editing.

## Future — Field order analysis

- [ ] Recommend field order from motion, report uncertainty, show expected export rate and separate advanced field order overrides from deinterlacing rate.

## Later ideas

- [ ] Exclude intervals within a range and preview both sides of cuts.
- [ ] Keep HD webcam and HDHomeRun experiments deferred while VCS focuses on VHS preservation.
