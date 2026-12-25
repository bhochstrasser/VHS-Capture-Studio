# VHS Capture Studio

**v1.2.1** · Windows x64 · [Installation](#installation) · [Release notes](CHANGELOG.md) · [MIT License](LICENSE)

**Capture faithfully. Restore carefully. Preserve permanently.**

VHS Capture Studio is a Windows application for digitizing VHS tapes. Record a lossless master, mark the moments you want to keep, and make smaller copies for family and friends. You can revisit your edits without playing the tape again.

[![A basketball game being captured from VHS with live stereo meters and 32 seconds remaining on a one-minute timer](Screenshots/04-VCS-Timed-Recording.png)](docs/capture.md#4-record-the-tape)

[Watch the 5:06 demonstration](https://www.spryguy.com/public/VCS-Demonstration.mp4) · Follow a basketball tape from the VCR to the finished MP4.

[Capture your first tape](docs/capture.md) · [Edit and restore](docs/edit.md) · [Export and verify](docs/export.md)

## New in v1.2.1

**Internet access is required during installation and upgrades.** Setup downloads FFmpeg Full, FFprobe and the standard x64 build of mpv directly from their publishers. It verifies both archives before installation. The .NET runtime, Python, NumPy and SciPy are included in the installer. Local capture, playback and restoration work offline after setup. Open **Settings** to see exactly which copies VCS uses. Capture hardware still needs its own driver.

![Settings showing the bundled media tools and Python environment under Program Files](Screenshots/26-Bundled-Dependencies.png)

## Audio restoration in v1.2.0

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

1. Download `VCS-1.2.1-win-x64-Online-Setup.exe` from the [v1.2.1 release](https://github.com/bhochstrasser/VHS-Capture-Studio/releases/tag/v1.2.1). Choose the installer under **Assets**.
2. Close VCS and run the installer. Allow Setup to connect to Gyan and GitHub. Keep about 2 GB free for temporary files. If a download fails, check your connection and choose **Retry**. If a checksum error persists, stop and check for an updated installer.
3. If you're capturing from a VCR, install the driver for your capture device. You can open an existing recording without capture hardware.
4. Choose a workspace and [run a 30-second test](docs/capture.md#3-run-a-30-second-test) before recording a full tape.

**Upgrading?** VCS can keep your saved paths. To switch to the installed copies, open **Settings** and select **Auto-detect** for FFmpeg and FFprobe, **Reset path** for mpv and [**Use bundled Python**](docs/audio.md#choose-a-workflow). Check the paths shown under each tool.

<details>
<summary>What does Setup install?</summary>

![VHS Capture Studio 1.2.1 installer downloading FFmpeg 9.1 Full from Gyan before archive verification](Screenshots/29-Setup-Installer-ffmpeg.png)

In the default installation, open `C:\Program Files\VHS Capture Studio\Tools` to see the three tool folders and `manifest.json`, which records Python package and runtime hashes. See [third-party notices](THIRD-PARTY-NOTICES.md) for software sources.

![Installed FFmpeg, mpv and Python folders alongside the bundle manifest](Screenshots/28-Installed-Tools.png)

</details>

## Before you start

- Use a Windows x64 PC, a VCR, and a DirectShow capture device with its drivers installed. The walkthrough uses a VIDBOX VCDE8.
- Choose an uncompressed 4:2:2 capture mode in [Capture setup](docs/capture.md#2-set-up-the-capture-device). Some compressed camera modes support preview only.
- Leave space for the master and your exports. A short test gives you a storage estimate for your tape.

### Build from source

Open `VHSStudio.sln` on Windows with the .NET 11 SDK and WPF development tools installed. A Visual Studio run uses the tools available on your development machine.

To create the online installer, install Python 3.10 or later and Inno Setup 7.1.1 on the build PC. Close VCS and run `Build-Installer.cmd`. The first build downloads and verifies the embedded Python runtime and scientific packages. Subsequent builds reuse the verified cache. Setup obtains the media tools at installation time using the URLs and archive hashes in `VCS.iss`.

Look in `bin\Installer` for the online installer and its SHA-256 checksum.

## Illustrated guide

The guide follows a short basketball recording from live input to a verified AV1 export. Open **Audio Tools** in the editor to [restore a soundtrack](docs/audio.md). The capture settings and installation screenshots show v1.2.1. Earlier walkthroughs show v0.9.8 and v1.2.0, so some controls may look different.

1. [Set up a workspace, test the signal, and record with a timer](docs/capture.md)
2. [Mark ranges and adjust the sound of one scene](docs/edit.md)
3. [Choose a format, join clips, and check the finished file](docs/export.md)

[Build and test instructions](docs/testing.md) · [Roadmap](VCS-TODO.md)

## Credits

Designed and tested by Bryan Hochstrasser. Developed with coding assistance from ChatGPT.

## License

VHS Capture Studio is distributed under the [MIT License](LICENSE). Copyright © 2026 Bryan Hochstrasser.

The .NET runtime and bundled third-party tools and libraries retain their own licenses.
