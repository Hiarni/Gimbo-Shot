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

<sub>Windows 10 from 1809 and Windows 11 (64-bit) · setup or portable ZIP · German and English</sub>

</div>

<p align="center"><img src="docs/editor.en.png" width="900" alt="Editor with highlighter, counters, arrow, speech bubble and a pixelated number"></p>

<p align="center"><a href="#capture">Capture</a> · <a href="#video">Video</a> · <a href="#edit">Edit</a> · <a href="#protect-private-data">Protect</a> · <a href="#find-again-and-explain">Find again</a> · <a href="#set-up">Set up</a> · <a href="#everything-at-a-glance">Everything at a glance</a> · <a href="#privacy">Privacy</a></p>

## Quick start

1. Run the [setup](../../releases/latest) (no admin rights) or unpack the portable ZIP: a single EXE.
2. Press **Print** and drag a region.
3. Decide in the small menu at the mouse where the picture goes.

> SmartScreen warning: *More info* → *Run anyway*. Gimbo Shot has no purchased certificate; updates are signed with the Gimbo key.

> Gimbo Shot takes over the Print key, even if Windows would otherwise open the Snipping Tool with it. If another program still holds any keys, Gimbo Shot tells you.

## Capture

| Key | Captures |
|---|---|
| **Print** | A region, Space switches to windows and elements |
| **Shift + Print** | The last region again |
| **Alt + Print** | The active window |
| **Ctrl + Print** | The full screen |

Everything else is in the menu: right-click the tray icon. Set your own keys under *Settings › Keys*, also for video, text recognition and QR codes.

<p align="center"><img src="docs/aufnahme.en.png" width="900" alt="Selecting a region with dimensions and magnifier"></p>

While selecting: the arrow keys move pixel by pixel, with **Ctrl** by ten, **Shift** keeps a square, holding **Space** moves the region, **Page up/down** picks parts of a window, **M** toggles the magnifier, **C** copies the colour under the mouse as a hex value, **F** takes the whole screen, **Esc** cancels.

### Just the button, please

Press **E** while selecting and click what you need: a button, input field, icon or image. Gimbo Shot recognises the element, follows its rounded corners and makes everything around it transparent.

<p align="center"><img src="docs/elemente.en.png" width="900" alt="Left: four buttons selected, right: the same buttons cut out on a transparent background"></p>

- **Several at once:** click with **Ctrl**, **Enter** finishes. They keep their position to each other.
- **All alike:** **A** adds, for example, every button of the same kind in the window.
- **Measure gaps:** with one element selected, point at another to see the distance in pixels.
- **Larger or smaller:** **Page up** takes the group around it, **Page down** the part inside.

> Works in programs and on websites that tell Windows about their controls; otherwise you get the window or a part of it. It cuts out rectangles, rounded corners, pills and circles. Save as PNG, JPG has no transparency.

### All in one image

Is the chat longer than its window? Choose **Scrolling capture** in the menu, click the window and leave the mouse alone: Gimbo Shot scrolls to the end and joins everything into a single image. Fixed headers and footers appear only once.

<p align="center"><img src="docs/scrollen.en.png" width="620" alt="A chat window on the left, the same chat complete in one long image on the right"></p>

- **Stop early:** **Esc** ends the scrolling and keeps the image so far.
- **Just a part:** pick a single list or column in the window with **Page down** or by dragging.
- It ends at a height of 30,000 pixels. If Gimbo Shot can't find where to join, for example with playing videos, it stops and tells you.

### Fixed sizes

While selecting, **G** switches to 16:9, 4:3, 1:1 or exact pixels such as 1280 × 720. For exact pixels the frame follows the mouse and one click captures it. Choose which sizes are offered under *Settings › Capture*.

<p align="center"><img src="docs/groesse.en.png" width="900" alt="Fixed frame of 1280 × 720 pixels, with the bar of sizes at the top"></p>

### Pinning

A pinned capture stays above all windows, for example the map next to the chat. Drag to move it, the wheel changes its size, with **Ctrl** its opacity, a double-click closes it. **Enter** opens it in the editor.

<p align="center"><img src="docs/anheften.en.png" width="820" alt="A map and a see-through list pinned above a chat window"></p>

## Video

Choose **Record video** in the menu, drag a region or click a window: Gimbo Shot counts down and records at 15, 30 or 60 frames per second, with the sound of your PC and your microphone if you like. The graphics card does the work if it can.

<p align="center"><img src="docs/video-beispiel.en.gif" width="720" alt="Recording as a GIF: the mouse moves to a button and clicks"></p>

**While recording**, Pause and Done sit in a small bar that doesn't show in the video.

- **Draw:** with the pen you draw on the screen, freehand, as an arrow or as a frame. It shows in the video.
- **Show clicks:** every click gets a circle, and if you like, shortcuts such as **Ctrl + S** appear in the picture too. Typed text never does.

<p align="center"><img src="docs/zeichnen.en.png" width="560" alt="Recording bar with pen, arrow, frame and three colours"></p>

**Afterwards** in the video window:

- **Trim:** drag the start and end on the film strip, or set them with **I** and **O**.
- **Cut out:** **X** takes a piece out of the middle, several if you like. Drag their edges in the film strip.
- **Zoom on clicks:** **Z** moves in on every spot you clicked, 1.5, 2 or 3 times. Leave out single spots with **Del**.
- **Pixelate:** press **V** and drag over whatever nobody should read. *From here* and *Until here* limit it to that time.
- **Still:** **B** opens the frame shown in the editor.
- **MP4 or GIF:** for GIFs you choose the width and frames per second.
- **Other videos too:** **Open image or video** in the menu takes MP4, MKV, WebM and MOV for trimming, cutting out and pixelating.

<p align="center"><img src="docs/video.en.png" width="820" alt="Finished video with a pixelated booking number, film strip with two handles for trimming and the choice between MP4 and GIF"></p>

<p align="center"><img src="docs/schnitt.en.png" width="820" alt="Video window with a piece cut out in the film strip and zoom on two clicks"></p>

> The zoom only works in the window right after recording, not with older videos or ones saved at once. After a crash or power cut Gimbo Shot offers the recording again on the next start.

> FFmpeg is built in, there is nothing to download. It is unpacked with your first video and takes about 230 MB. When there is a newer version, Gimbo Shot asks, tests it before switching and keeps the current one as a way back.

## Edit

The editor has rectangle, ellipse, line, arrow, freehand, text, speech bubble, counter, highlighter, magnifier, pixelate and blur.

- **Counters** number themselves, **Ctrl + Z** takes back up to 100 steps.
- **Add images:** paste with **Ctrl + V** or drag them in from a folder.
- **Save as a project** and every element stays movable. A double-click on the file opens it again if Gimbo Shot was installed with the setup.
- **Guides** snap to edges and centres, **Alt** suspends them.

<p align="center"><img src="docs/hilfslinien.en.png" width="820" alt="Editor: a speech bubble snaps to a guide while being moved"></p>

### Ready to show

**Ctrl + B** puts the image on a gradient, with rounded corners and a shadow. You set the margin and rounding yourself.

<p align="center"><img src="docs/hintergrund.en.png" width="900" alt="Three captures on gradients in copper, blue and evening red"></p>

### Select text in an image

The text tool makes writing in an image selectable like in a document: drag the mouse over it, **Ctrl + C**, done.

<p align="center"><img src="docs/text.en.png" width="820" alt="Editor with three selected lines of text in an image"></p>

### A table from an image

A price list, bill or timetable that only exists as an image? Pick **Copy table** in the menu after a capture or in the editor behind the three dots, then paste into your spreadsheet: rows and columns are kept.

<p align="center"><img src="docs/tabelle.en.png" width="900" alt="A price list as an image on the left, the same values in the cells of a spreadsheet on the right"></p>

> Check the values, recognition can misread.

## Protect private data

**Ctrl + R** in the editor looks for email addresses, phone numbers, IBANs, card numbers and network addresses. Everything it finds is ticked: untick what should stay visible, then choose black bars or pixels. The search runs only on your PC.

<p align="center"><img src="docs/schwaerzen.en.png" width="900" alt="The list of details found on the left, the same order with contact details blacked out on the right"></p>

**Warned before sharing:** if an IBAN or card number can be read in a picture, Gimbo Shot asks before copying it or attaching it to an email. One click blacks it out. Under *Settings › Afterwards* you can limit this to email or turn it off. It doesn't ask when you save, drag out or open in other programs.

<p align="center"><img src="docs/warnung.en.png" width="480" alt="Message “IBAN in the picture” with the buttons Black out, Copy anyway and Cancel"></p>

> Recognition can miss things and doesn't look for names or passwords. Check the image yourself before sharing.

## Find again and explain

### History

It shows all captures and searches their title, date and the text in them. You decide how many days and entries it keeps, or turn it off. If you like, it also keeps what you only copied. Copy, delete or drag out several selected captures at once. **F** makes a capture a favourite that cleanup never deletes; filter by images, videos and favourites at the top. Deleted captures stay in the recycle bin until your time limit is up.

<p align="center"><img src="docs/verlauf.en.png" width="820" alt="History with a search for “Rain jacket”, found in the text of three images"></p>

### A guide while you click

Start **Record a guide** and go through the steps once: every click becomes an image with a mark and a matching sentence. Then sort, add text, cover private data and save it as a PDF or as single images. Up to 200 steps, with pause.

<p align="center"><img src="docs/anleitung.en.png" width="760" alt="Guide with two steps, the clicks are circled in red"></p>

> What you type isn't logged. It may still be visible in the images, so check them before passing them on.

### What has changed?

**Before/after** captures the same spot twice and frames every change. Side by side or with a slider if you prefer. The tolerance sets how closely it looks.

<p align="center"><img src="docs/vergleich.en.png" width="760" alt="Comparison of two captures, the changed time and the changed price are framed in red"></p>

## Set up

### Presets

Kind of capture, delay, effect, format, folder and target together on a key of their own. The first six are in the menu too.

<p align="center"><img src="docs/vorlagen.en.png" width="900" alt="Settings with two presets, next to them the form of a preset"></p>

### Look

Dark, light, warm or like Windows:

<p align="center"><img src="docs/designs.en.png" width="900" alt="Settings in light and warm"></p>

### Updates

They arrive by themselves once no image is open any more; you can turn this off. Read what's new in the program under *Settings › Updates and info*.

<p align="center"><img src="docs/neuerungen.en.png" width="620" alt="“What's new” window with the points of the latest version"></p>

## Everything at a glance

What isn't mentioned above:

| Area | What it does |
|---|---|
| **Displays** | Several at once, even with different scaling and HDR; delay, mouse pointer and transparent rounded window corners as you like |
| **Targets** | Editor, file, clipboard, pinning, text, table, QR code, printer, email and your own programs such as Paint.NET; ask every time (mouse or digits **1** to **9**) or set fixed targets, several at once if you like |
| **Drag out** | Drag pictures from the editor, the history and the tray card into a mail, chat or folder |
| **Change the image** | Crop (also trims a plain border by itself), rotate, resize, drop shadow, torn edge, border, greyscale, invert |
| **Text recognition** | Text from a region to the clipboard, using the recognition built into Windows |
| **QR codes** | Content to the clipboard, barcodes too; links only open when you click |
| **Saving** | PNG, JPG, WebP, BMP, GIF, TIF; file name from date, window title and counter, subfolders included; never overwrites an existing file; a message with preview if you like |
| **Tray** | Left click: capture and recent pictures, right click: menu, middle click: a region right away; starts quietly with Windows if you like, preselected in the setup |
| **Opening** | Images, videos and projects from files or an image from the clipboard |
| **Settings** | Back up to a file and load again, also on another PC; unknown programs in it only with your approval |

<p align="center"><img src="docs/einstellungen.en.png" width="900" alt="Settings, tray card and the menu after a capture"></p>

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
