<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Shot">

# Gimbo Shot

**Capture the screen, edit it, pass it on.**

Image or video of a region, window or screen · with editor, text recognition and history · free, no ads, no uploads

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Shot?label=Version&color=b5693f)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![License](https://img.shields.io/badge/License-GPL--3.0-f5a623)

[**Download**](../../releases/latest) · [**All versions**](../../releases) · [**Changelog**](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · German and English</sub>

</div>

<p align="center"><img src="docs/editor.en.png" width="900" alt="Editor with highlighter, counters, arrow, speech bubble and a pixelated number"></p>

## Quick start

1. Run the [setup](../../releases/latest) (no admin rights) or unpack the portable ZIP: a single EXE.
2. Press **Print** and drag a region.
3. Decide in the small menu at the mouse where the picture goes.

> SmartScreen warning: *More info* → *Run anyway*. Gimbo Shot has no purchased certificate; updates are signed with the Gimbo key.

> Gimbo Shot takes over the Print key, even if Windows would otherwise open the Snipping Tool with it. If another program still holds any keys, Gimbo Shot tells you; everything can be changed under *Settings › Keys*.

## As a video

Right-click the tray icon, choose **Record video**, drag a region or click a window: Gimbo Shot counts down and records, with the sound of your PC and your microphone if you like.

<p align="center"><img src="docs/video-beispiel.en.gif" width="720" alt="Recording as a GIF: the mouse moves to a button and clicks"></p>

- **Pause and Done** sit in a small bar. It doesn't show in the video.
- **Trim:** drag the start and end on the film strip, or set them with **I** and **O**.
- **Cut out:** **X** takes a piece out of the middle, several if you like. Drag their edges in the film strip.
- **Zoom on clicks:** **Z** moves in on every spot you clicked, 1.5, 2 or 3 times. Leave out single spots with **Del**. It works in the window right after recording, not with older videos or ones saved at once.
- **Draw:** with the pen in the bar you draw on the screen while recording, freehand, as an arrow or as a frame. It shows in the video.
- **Show clicks:** every click gets a circle, and if you like, shortcuts such as **Ctrl + S** appear in the picture too. Typed text never does.
- **Pixelate:** press **V** and drag over whatever nobody should read. *From here* and *Until here* limit it to that time.
- **MP4 or GIF:** for GIFs you choose the width and frames per second.
- **Still:** **B** opens the frame shown in the editor.
- After a crash or power cut Gimbo Shot offers the recording again on the next start.

<p align="center"><img src="docs/video.en.png" width="820" alt="Finished video with a pixelated booking number, film strip with two handles for trimming and the choice between MP4 and GIF"></p>

<p align="center"><img src="docs/schnitt.en.png" width="820" alt="Video window with a piece cut out in the film strip and zoom on two clicks"></p>

<p align="center"><img src="docs/zeichnen.en.png" width="560" alt="Recording bar with pen, arrow, frame and three colours"></p>

> FFmpeg is built in, there is nothing to download. It is unpacked with your first video and takes about 230 MB. When there is a newer version, Gimbo Shot asks, tests it before switching and keeps the current one as a way back. You find it under *Settings › Updates and info*.

## Just the button, please

Press **E** while selecting and click what you need: a button, input field, icon or image. Gimbo Shot recognises the element, follows its rounded corners and makes everything around it transparent.

<p align="center"><img src="docs/elemente.en.png" width="900" alt="Left: four buttons selected, right: the same buttons cut out on a transparent background"></p>

- **Several at once:** click with **Ctrl**, **Enter** finishes. They keep their position to each other.
- **All alike:** **A** adds, for example, every button of the same kind in the window.
- **Measure gaps:** with one element selected, point at another to see the distance in pixels.
- **Larger or smaller:** **Page up** takes the group around it, **Page down** the part inside.
- Works in programs and on websites that tell Windows about their controls; otherwise you get the window or a part of it.
- It cuts out rectangles, rounded corners, pills and circles. Save as PNG, JPG has no transparency.

## All in one image

Is the chat longer than its window? Right-click the tray icon, choose **Scrolling capture**, click the window and leave the mouse alone: Gimbo Shot scrolls to the end and joins everything into a single image.

<p align="center"><img src="docs/scrollen.en.png" width="620" alt="A chat window on the left, the same chat complete in one long image on the right"></p>

- **Stop early:** **Esc** ends the scrolling and keeps the image so far.
- **Just a part:** pick a single list or column in the window with **Page down** or by dragging.
- **With a key:** set one under *Settings › Keys*.
- Fixed headers and footers appear only once.
- If Gimbo Shot can't find where to join, for example with playing videos, it stops and tells you.

## Redact private data

**Ctrl + R** in the editor looks for email addresses, phone numbers, IBANs, card numbers and network addresses. Everything it finds is ticked: untick what should stay visible, then choose black bars or pixels. The search runs only on your PC.

<p align="center"><img src="docs/schwaerzen.en.png" width="900" alt="The list of details found on the left, the same order with contact details blacked out on the right"></p>

**Warned before sharing:** if an IBAN or card number can be read in a picture, Gimbo Shot asks before copying it or attaching it to an email. One click blacks it out. Under *Settings › Afterwards* you can limit this to email or turn it off. It doesn't ask when you save, drag out or open in other programs.

<p align="center"><img src="docs/warnung.en.png" width="480" alt="Message “IBAN in the picture” with the buttons Black out, Copy anyway and Cancel"></p>

> Recognition can miss things and doesn't look for names or passwords. Check the image yourself before sharing.

## Ready to show

**Ctrl + B** in the editor puts the image on a gradient, with rounded corners and a shadow. You set the margin and rounding yourself.

<p align="center"><img src="docs/hintergrund.en.png" width="900" alt="Three captures on gradients in copper, blue and evening red"></p>

## Find it again

The **history** shows all captures and also searches the text in them. You decide how many days and entries it keeps, or turn it off. **F** makes a capture a favourite that cleanup never deletes; filter by images, videos and favourites at the top. Deleted captures stay in the recycle bin until your time limit is up.

<p align="center"><img src="docs/verlauf.en.png" width="820" alt="History with a search for “Rain jacket”, found in the text of three images"></p>

## A guide while you click

Start **Record a guide** and go through the steps once: every click becomes an image with a mark and a matching sentence. Then sort, add text, cover private data and save it as a PDF.

<p align="center"><img src="docs/anleitung.en.png" width="760" alt="Guide with two steps, the clicks are circled in red"></p>

> What you type isn't logged. It may still be visible in the images, so check them before passing them on.

## What has changed?

**Before/after** captures the same spot twice and frames every change. Side by side or with a slider if you prefer.

<p align="center"><img src="docs/vergleich.en.png" width="760" alt="Comparison of two captures, the changed time and the changed price are framed in red"></p>

## Select text in an image

The text tool in the editor makes writing in an image selectable like in a document: drag the mouse over it, **Ctrl + C**, done.

<p align="center"><img src="docs/text.en.png" width="820" alt="Editor with three selected lines of text in an image"></p>

## A table from an image

A price list, bill or timetable that only exists as an image? Pick **Copy table** in the menu after a capture or in the editor behind the three dots, then paste into your spreadsheet: rows and columns are kept.

<p align="center"><img src="docs/tabelle.en.png" width="900" alt="A price list as an image on the left, the same values in the cells of a spreadsheet on the right"></p>

> Check the values, recognition can misread.

## Keys

| Key | Captures |
|---|---|
| **Print** | A region, Space switches to windows and elements |
| **Shift + Print** | The last region again |
| **Alt + Print** | The active window |
| **Ctrl + Print** | The full screen |

Video, scrolling, elements, text recognition, QR code, guide, comparison and history have no key at first. Set them under *Settings › Keys*.

While selecting: the arrow keys move pixel by pixel, with **Ctrl** by ten, **Shift** keeps a square, **Page up/down** picks parts of a window, **M** toggles the magnifier, **C** copies the colour under the mouse, **F** takes the whole screen, **Esc** cancels.

<p align="center"><img src="docs/aufnahme.en.png" width="900" alt="Selecting a region with dimensions and magnifier"></p>

**G** switches to a fixed size: 16:9, 4:3, 1:1 or exact pixels such as 1280 × 720. For exact pixels the frame follows the mouse and one click captures it. Choose which sizes are offered under *Settings › Capture*.

<p align="center"><img src="docs/groesse.en.png" width="900" alt="Fixed frame of 1280 × 720 pixels, with the bar of sizes at the top"></p>

## Features

| Area | What it does |
|---|---|
| **Capture** | Several displays, even with different scaling and HDR; fixed sizes, delay, mouse pointer, single elements cut out, transparent rounded window corners |
| **Video** | Region, window or screen at 15, 30 or 60 frames per second, PC sound and microphone, pause, drawing, clicks and shortcuts in the picture, cutting out, zoom on clicks, pixelating; on the graphics card if it can |
| **Presets** | Kind of capture, effect, folder and target on a key of its own |
| **History** | Search by title, date and text in the image; favourites and filters; time limits and recycle bin adjustable or off |
| **Scrolling** | Long pages and chats in one image: click a window or a part of it, Gimbo Shot scrolls to the end, **Esc** stops earlier |
| **Pinning** | A capture stays above all windows; the wheel changes its size, with **Ctrl** its opacity, double-click closes it |
| **Targets** | Editor, file, clipboard, pinning, text, table, QR code, printer, email and your own programs such as Paint.NET; ask every time or set fixed targets, several at once if you like |
| **Editor** | Rectangle, ellipse, line, arrow, freehand, text, speech bubble, counter, highlighter, magnifier, pixelate, blur; guides snap to edges and centres, **Alt** suspends them |
| **Drag out** | Drag pictures from the editor, the history and the tray card into a mail, chat or folder |
| **Change the image** | Background with a colour gradient, Crop (also trims a plain border by itself), rotate, resize, drop shadow, torn edge, border, greyscale, invert |
| **Keep working** | Save as a project and every element stays movable |
| **Text recognition** | Text from a region to the clipboard, using the recognition built into Windows |
| **Copy table** | Rows and columns from the picture to the clipboard, to paste into a spreadsheet |
| **QR codes** | Content to the clipboard, barcodes too; links only open when you click |
| **Saving** | PNG, JPG, WebP, BMP, GIF, TIF; file name from date, window title and counter, subfolders included |
| **Tray** | Left click: capture and recent pictures, right click: menu, middle click: a region right away |
| **Settings** | Back up to a file and load again, also on another PC; unknown programs in it only with your approval |
| **Warning** | Asks before a picture with an IBAN or card number is copied or sent by email |

<p align="center"><img src="docs/einstellungen.en.png" width="900" alt="Settings, tray card and the menu after a capture"></p>

Dark, light, warm or like Windows:

<p align="center"><img src="docs/designs.png" width="900" alt="Settings in light and warm"></p>

## Privacy

Everything stays on your PC. Only the check for updates of Gimbo Shot and FFmpeg goes online, to GitHub. Pixelated parts are really gone in the saved image or video, whereas a project file (`.gimboshot`) contains the original. That goes for blacked-out parts too.

For the search Gimbo Shot reads the text in your images and stores it unencrypted in `verlauf.json`. You can turn this off under *Settings › History*, which also deletes the text.

Shortcuts in videos are off at first. When on, Gimbo Shot watches the keys only while recording and shows shortcuts only; none of it is stored. The clicks for the zoom are kept with the recording and disappear with it.

Settings, history and recycle bin are stored in `%APPDATA%\Gimbo Shot`, FFmpeg and running video recordings in `%LOCALAPPDATA%\Gimbo Shot`.

## Build it yourself

```powershell
dotnet test tests/GimboShot.Tests -c Release
dotnet publish src/GimboShot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Needs the .NET 10 SDK. Only the build on GitHub includes FFmpeg; your own version uses one from `FFMPEG_DIR` or the search path. With `GIMBO_SHOT_LIVE=1` the tests on the real screen run too, they briefly move the mouse.

## License

[GPL-3.0](LICENSE). Videos are made by [FFmpeg](https://ffmpeg.org) (GPL-3.0), sound by [NAudio](https://github.com/naudio/NAudio) (MIT), QR codes are read by [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0). Details: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
