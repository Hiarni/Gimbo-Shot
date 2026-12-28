# Third-party notices / Hinweise zu Drittanbietern

Gimbo Shot is licensed under the GNU General Public License v3.0 (see [LICENSE](LICENSE)). The components below keep their own licenses.

Gimbo Shot steht unter der GNU General Public License v3.0 (siehe [LICENSE](LICENSE)). Die folgenden Bestandteile behalten ihre eigenen Lizenzen.

---

## FFmpeg

- **Included / Enthalten:** `ffmpeg.exe` and the shared FFmpeg libraries (`avcodec-*.dll`, `avformat-*.dll`, `avfilter-*.dll`,
  `avutil-*.dll`, `avdevice-*.dll`, `swscale-*.dll`, `swresample-*.dll`) from the unmodified **full shared builds by Gyan Doshi**
  ([gyan.dev](https://www.gyan.dev/ffmpeg/builds/), `ffmpeg-<version>-full_build-shared`), embedded in `Gimbo Shot.exe` and
  unpacked to `%LOCALAPPDATA%\Gimbo Shot\ffmpeg` on first use; the folder name shows the exact version.
  `ffplay.exe` and `ffprobe.exe` are not included.
- **License / Lizenz:** GNU General Public License, version 3 or later (the build is configured with `--enable-gpl --enable-version3`).
  Full text: [licenses/GPL-3.0.txt](licenses/GPL-3.0.txt) (also included in the release ZIP as `FFmpeg-GPL-3.0.txt`).
- **Libraries used by Gimbo Shot / Von Gimbo Shot genutzte Bibliotheken** (each under its own license / jeweils unter eigener Lizenz):

  | Library / Bibliothek | Used for / Wofür | License / Lizenz |
  |---|---|---|
  | [x264](https://www.videolan.org/developers/x264.html) | H.264 video / Video | GPL-2.0-or-later |
  | FFmpeg native AAC, GIF | sound, GIF / Ton, GIF | part of FFmpeg / Teil von FFmpeg |

  The complete list of libraries, versions and licenses of each build is published at
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/) (and in `README.txt` of the build).
  Die vollständige Liste der Bibliotheken, Versionen und Lizenzen jedes Builds steht bei
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/) (und in der `README.txt` des Builds).
- **Copyright:** © the FFmpeg developers, see [ffmpeg.org](https://ffmpeg.org/). FFmpeg is a trademark of Fabrice Bellard.
- **Source code / Quellcode:** FFmpeg source releases are available at [ffmpeg.org/download.html](https://ffmpeg.org/download.html),
  build information and the sources of the libraries contained in the builds at
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/). On request, the author of Gimbo Shot provides the
  corresponding source code of the included FFmpeg version for at least three years after the release.
- Gimbo Shot runs FFmpeg as a separate program and does not link against it.
  Gimbo Shot startet FFmpeg als eigenständiges Programm und bindet es nicht als Bibliothek ein.

## NAudio

- **Version:** 3.4.0 (NuGet `NAudio.Wasapi`, `NAudio.Core`) · [github.com/naudio/NAudio](https://github.com/naudio/NAudio)
- **License / Lizenz:** MIT, © Mark Heath & Contributors. Records and plays sound. Nimmt Ton auf und spielt ihn ab.

## ZXing.Net

- **Version:** 0.16.11 (NuGet `ZXing.Net`) · [github.com/micjahn/ZXing.Net](https://github.com/micjahn/ZXing.Net)
- **License / Lizenz:** Apache License 2.0, © Michael Jahn and the ZXing authors. Reads QR codes. Liest QR-Codes.

## .NET and WPF

- **License / Lizenz:** MIT, © .NET Foundation and Contributors · [github.com/dotnet](https://github.com/dotnet). Included in the EXE. In der EXE enthalten.
