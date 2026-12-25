# VHS Capture Studio 1.2.1 • Third-party software

The MIT license in LICENSE covers VHS Capture Studio. Each component below retains its own copyright, license terms and notices.

## Included in Setup

- Microsoft .NET 11 Desktop Runtime, Microsoft and contributors. [Runtime license](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) and [third-party notices](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT). See also the Windows Desktop runtime pack notices under Licenses when present.
- [CPython 3.14.6](https://www.python.org/downloads/release/python-3146/), Python Software Foundation and contributors. The Windows embeddable distribution includes its license in Tools/Python. VCS configures python314._pth to load the private site-packages directory.
- [NumPy 2.4.6](https://pypi.org/project/numpy/2.4.6/) and [SciPy 1.17.1](https://pypi.org/project/scipy/1.17.1/), their respective developers and contributors. The complete wheel contents include BSD-style licenses and additional library notices under Tools/Python/Lib/site-packages in the corresponding .dist-info directories.
- Setup uses [Inno Setup](https://jrsoftware.org/isinfo.php) by Jordan Russell and Martijn Laan and its [LZMA SDK decoder](https://www.7-zip.org/sdk.html) by Igor Pavlov.

## Retrieved by Setup from third-party publishers

Setup checks each archive against a fixed SHA-256 digest before extraction. VCS starts the tools as separate applications. The downloaded executables are outside the VCS MIT license.

- FFmpeg and FFprobe 9.1 Full, FFmpeg developers, GPL version 3. [Gyan Windows builds](https://www.gyan.dev/ffmpeg/builds/) • [FFmpeg revision](https://github.com/FFmpeg/FFmpeg/commit/74e4393595). See Tools/FFmpeg/LICENSE and README.txt.
- mpv standard Windows x86-64, mpv and MPlayer contributors. [shinchiro release 20261210](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210) • [mpv revision and copyright](https://github.com/mpv-player/mpv/blob/afd386480c/Copyright) • [GNU GPL](https://www.gnu.org/licenses/gpl-2.0.html). The upstream default is GPL version 2 or later. Additional components carry their respective terms.

Do not repackage the installed Tools folder as part of a VCS release. The project build distributes the online installer.
