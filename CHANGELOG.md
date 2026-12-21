# VHS Capture Studio release notes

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
