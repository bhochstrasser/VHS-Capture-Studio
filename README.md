# VHS Capture Studio

**v1.2.0** · Windows x64 · [Installation](#installation) · [Release notes](CHANGELOG.md) · [MIT License](LICENSE)

**Capture faithfully. Restore carefully. Preserve permanently.**

VHS Capture Studio is a Windows application for digitizing VHS tapes. Record a lossless master, mark the moments you want to keep, and make smaller copies for family and friends. You can revisit your edits without playing the tape again.

[![A basketball game being captured from VHS with live stereo meters and 32 seconds remaining on a one-minute timer](Screenshots/04-VCS-Timed-Recording.png)](docs/capture.md#4-record-the-tape)

[Watch the 5:06 demonstration](https://www.spryguy.com/public/VCS-Demonstration.mp4) · Follow a basketball tape from the VCR to the finished MP4.

[Capture your first tape](docs/capture.md) · [Edit and restore](docs/edit.md) · [Export and verify](docs/export.md)

## New in v1.2.0

A single tape can hold a quiet conversation, a wedding toast through a loud PA and a burst of static between them. **Audio Tools** lets you give each passage its own treatment while keeping the original capture intact.

[![Saved audio sections with two filters applied to a wedding toast](Screenshots/22-Audio-Sections.png)](docs/audio.md)

- **[Quiet recording gaps](docs/audio.md#review-recording-gaps).** Review orange markers with two seconds of context on each side. Silence or attenuate the gaps you choose, individually or in one undoable batch.
- **[Restore one scene](docs/audio.md#restore-one-scene).** Set a global preset, combine filters in order or bypass processing for a passage you want to keep as recorded.
- **[Fix one-sided audio](docs/audio.md#correct-the-channels).** Copy the clear channel to both speakers, swap channels, adjust gain or limit peaks.
- **[Listen before exporting](docs/audio.md#preview-and-save).** Preview 30 seconds, save a restored WAV or remux the soundtrack into a new MKV without re-encoding the video.

[Audio Tools overview](Screenshots/19-Audio-Tools-Overview.png) · [Clipping analysis](docs/edit.md#scan-for-clipping) · [External WAV workflow](docs/edit.md#replace-the-whole-soundtrack) · [Light mode](Screenshots/25-Light-Mode.png)

## One tape, several ways to keep it

Imagine a tape with two basketball games and a few minutes of static between them. Capture it once. Mark each game as a range, leave out the static, and export the games separately. If one game has a loud crowd, lower the gain for just that game. To make a highlight reel, check your favorite plays and join them in the order you want.

| What you want | What to use |
| --- | --- |
| External sound cleanup | Use **Edit → Audio Tools** to extract WAV, preview replacement audio and remux a new MKV. |
| An untouched copy of the full capture | Keep the original FFV1 MKV with stereo PCM audio. |
| A shorter lossless master | Export a range as **Lossless MKV**. It keeps the source cadence and skips restoration. |
| A restored copy for viewing | Export an **AV1**, **H.264**, or **H.265** MP4 with AAC audio. |

[![Three saved ranges in the editor with the second play selected on the timeline](Screenshots/07-VCS-Range-Editing.png)](docs/edit.md)

## Installation

1. Open the [v1.2.0 release](https://github.com/bhochstrasser/VHS-Capture-Studio/releases/tag/v1.2.0) and download `VCS-1.2.0-win-x64-SelfContained-Setup.exe` under **Assets**. The source archives are for developers.
2. Close any running copy of VHS Capture Studio and run the installer. The setup includes the .NET desktop runtime.
3. Install your capture device drivers and obtain [FFmpeg and FFprobe](https://ffmpeg.org/download.html) and [mpv](https://mpv.io/installation/) separately. Open **Settings** to select the FFmpeg bin folder and `mpv.exe`.
4. For static scanning and Python restoration presets, install Python with NumPy and SciPy separately. See [Audio Tools setup](docs/audio.md#choose-a-workflow).
5. Choose a workspace and [run a 30-second test](docs/capture.md#3-run-a-30-second-test) before recording a full tape.

## Before you start

- Use a Windows x64 PC, a VCR, and a DirectShow capture device with its drivers installed. The walkthrough uses a VIDBOX VCDE8.
- Choose an uncompressed 4:2:2 capture mode in [Capture setup](docs/capture.md#2-set-up-the-capture-device). Some compressed camera modes support preview only.
- Leave space for the master and your exports. A short test gives you a storage estimate for your tape.

### Build from source

Open `VHSStudio.sln` on Windows with the .NET 11 SDK and WPF development tools installed. Build **Release** and run the application. To make a self-contained Windows installer, install Inno Setup, close the running app, and run `Build-Installer.cmd`. Look in `bin\Installer` for the setup program and its SHA-256 checksum.

## Illustrated guide

The guide follows a short basketball recording from live input to a verified AV1 export. Screenshots 01–14 show v0.9.8. Some controls vary by version. In v1.2.0, the editor opens on **Video Editing**. Select **Audio Tools** to [restore a soundtrack](docs/audio.md). Screenshots 19–25 show v1.2.0.

1. [Set up a workspace, test the signal, and record with a timer](docs/capture.md)
2. [Mark ranges and adjust the sound of one scene](docs/edit.md)
3. [Choose a format, join clips, and check the finished file](docs/export.md)

[Build and test instructions](docs/testing.md) · [Roadmap](VCS-TODO.md)

## Credits

Designed and tested by Bryan Hochstrasser. Developed with coding assistance from ChatGPT.

## License

VHS Capture Studio is distributed under the [MIT License](LICENSE). Copyright © 2026 Bryan Hochstrasser.

The .NET runtime and external tools such as FFmpeg, FFprobe and mpv retain their own licenses.
