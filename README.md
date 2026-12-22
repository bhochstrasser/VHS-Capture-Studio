# VHS Capture Studio

**v1.1.2** · Windows x64 · [Installation](#installation) · [Release notes](CHANGELOG.md) · [MIT License](LICENSE)

**Capture faithfully. Restore carefully. Preserve permanently.**

VHS Capture Studio is a Windows application for digitizing VHS tapes. Record a lossless master, mark the moments you want to keep, and make smaller copies for family and friends. You can revisit your edits without playing the tape again.

[![A basketball game being captured from VHS with live stereo meters and 32 seconds remaining on a one-minute timer](Screenshots/04-VCS-Timed-Recording.png)](docs/capture.md#4-record-the-tape)

[Watch the 5:06 demonstration](https://www.spryguy.com/public/VCS-Demonstration.mp4) · Follow a basketball tape from the VCR to the finished MP4.

[Capture your first tape](docs/capture.md) · [Edit and restore](docs/edit.md) · [Export and verify](docs/export.md)

## New in v1.1.2

Open **Edit → Audio Tools** and expand **Audio restoration** to reduce rumble, hiss, hum or clicks. Preview the result, measure loudness and save a filtered WAV. If you already cleaned the sound in another editor, you can apply a preset to that WAV while VCS copies the original video to a new MKV.

[![Audio Tools with the projector thump preset applied to a replacement WAV](Screenshots/18-VCS-Audio-Restoration.png)](docs/edit.md#reduce-a-recurring-projector-thump)

*In this home movie, a projector thump repeats under the narration. [See how to compare the cleaned WAV with and without the preset](docs/edit.md#reduce-a-recurring-projector-thump) before saving the full movie.*

## Also in the 1.1 series

- **[Replace audio in one range](docs/edit.md#replace-audio-in-one-range).** Replace one scene’s sound and keep or silence the audio on either side.
- **[Find possible clipping](docs/edit.md#scan-for-clipping).** Scan a full recording or just the marked range. Use Previous mark and Next mark to hear the two seconds leading up to a peak. VCS saves results so you can reopen a long tape without scanning it again.
- **[Clean up sound in another editor](docs/edit.md#audio-tools).** Extract a WAV, preview the cleaned track against the original picture and save a 30-second sync test. Remux the full recording to a new MKV without re-encoding the video.
- **[Choose how scenes meet](docs/export.md#set-mp4-fades).** Set independent opening and closing fades for individual MP4s and joined movies. Fade to black between events or crossfade related scenes.

**Screenshots** · [Clipping analysis](Screenshots/15-VCS-Clipping-Analysis.png) · [MP4 transitions](Screenshots/16-VCS-MP4-Transitions.png) · [Audio Tools](Screenshots/17-VCS-Audio-Tools.png) · [Audio restoration](Screenshots/18-VCS-Audio-Restoration.png)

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

1. Open the [v1.1.2 release](https://github.com/bhochstrasser/VHS-Capture-Studio/releases/tag/v1.1.2) and download `VCS-1.1.2-win-x64-SelfContained-Setup.exe` under **Assets**. The source archives are for developers.
2. Close any running copy of VHS Capture Studio and run the installer. The setup includes the .NET desktop runtime.
3. Install your capture device drivers and obtain [FFmpeg and FFprobe](https://ffmpeg.org/download.html) and [mpv](https://mpv.io/installation/) separately. Open **Settings** to select the FFmpeg bin folder and `mpv.exe`.
4. Choose a workspace and [run a 30-second test](docs/capture.md#3-run-a-30-second-test) before recording a full tape.

## Before you start

- Use a Windows x64 PC, a VCR, and a DirectShow capture device with its drivers installed. The walkthrough uses a VIDBOX VCDE8.
- Choose an uncompressed 4:2:2 capture mode in [Capture setup](docs/capture.md#2-set-up-the-capture-device). Some compressed camera modes support preview only.
- Leave space for the master and your exports. A short test gives you a storage estimate for your tape.

### Build from source

Open `VHSStudio.sln` on Windows with the .NET 11 SDK and WPF development tools installed. Build **Release** and run the application. To make a self-contained Windows installer, install Inno Setup, close the running app, and run `Build-Installer.cmd`. Look in `bin\Installer` for the setup program and its SHA-256 checksum.

## Illustrated guide

The guide follows a short basketball recording from live input to a verified AV1 export. Screenshots 01–14 show v0.9.8. Screenshots 15–18 show clipping analysis, MP4 transitions, audio replacement and restoration in the 1.1 series.

1. [Set up a workspace, test the signal, and record with a timer](docs/capture.md)
2. [Mark ranges and adjust the sound of one scene](docs/edit.md)
3. [Choose a format, join clips, and check the finished file](docs/export.md)

[Build and test instructions](docs/testing.md) · [Roadmap](VCS-TODO.md)

## Credits

Designed and tested by Bryan Hochstrasser. Developed with coding assistance from ChatGPT.

## License

VHS Capture Studio is distributed under the [MIT License](LICENSE). Copyright © 2026 Bryan Hochstrasser.

The .NET runtime and external tools such as FFmpeg, FFprobe and mpv retain their own licenses.
