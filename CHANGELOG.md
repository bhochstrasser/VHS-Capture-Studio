# VHS Capture Studio release notes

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
