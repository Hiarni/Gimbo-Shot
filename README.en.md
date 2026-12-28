<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Shot">

# Gimbo Shot

**Capture the screen, edit it, pass it on.**

Region, window or full screen with one key · with editor and text recognition · free, no ads, no uploads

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

> Only one program can own the Print key. If Greenshot, ShareX or the Snipping Tool is still running, Gimbo Shot tells you; everything can be changed under *Settings › Keys*.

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

> Recognition can miss things and doesn't look for names or passwords. Check the image yourself before sharing.

## Ready to show

**Ctrl + B** in the editor puts the image on a gradient, with rounded corners and a shadow. You set the margin and rounding yourself.

<p align="center"><img src="docs/hintergrund.en.png" width="900" alt="Three captures on gradients in copper, blue and evening red"></p>

## Keys

| Key | Captures |
|---|---|
| **Print** | A region, Space switches to windows and elements |
| **Shift + Print** | The last region again |
| **Alt + Print** | The active window |
| **Ctrl + Print** | The full screen |

While selecting: the arrow keys move pixel by pixel, **Shift** keeps a square, **Page up/down** picks parts of a window, **M** toggles the magnifier, **C** copies the colour under the mouse, **Esc** cancels.

<p align="center"><img src="docs/aufnahme.en.png" width="900" alt="Selecting a region with dimensions and magnifier"></p>

## Features

| Area | What it does |
|---|---|
| **Capture** | Several displays, even with different scaling; delay, mouse pointer, single elements cut out, transparent rounded window corners |
| **Scrolling** | Long pages and chats in one image: click a window or a part of it, Gimbo Shot scrolls to the end, **Esc** stops earlier |
| **Pinning** | A capture stays above all windows; the wheel changes its size, with **Ctrl** its opacity, double-click closes it |
| **Targets** | Editor, file, clipboard, printer, email and your own programs such as Paint.NET; ask every time or set fixed targets, several at once if you like |
| **Editor** | Rectangle, ellipse, line, arrow, freehand, text, speech bubble, counter, highlighter, magnifier, pixelate, blur |
| **Change the image** | Background with a colour gradient, Crop (also trims a plain border by itself), rotate, resize, drop shadow, torn edge, border, greyscale, invert |
| **Keep working** | Save as a project and every element stays movable |
| **Text recognition** | Text from a region to the clipboard, using the recognition built into Windows |
| **QR codes** | Content to the clipboard, barcodes too; links only open when you click |
| **Saving** | PNG, JPG, BMP, GIF, TIF; file name from date, window title and counter, subfolders included |
| **Tray** | Left click: capture and recent pictures, right click: menu, middle click: a region right away |

<p align="center"><img src="docs/einstellungen.en.png" width="900" alt="Settings, tray card and the menu after a capture"></p>

Dark, light, warm or like Windows:

<p align="center"><img src="docs/designs.png" width="900" alt="Settings in light and warm"></p>

## Privacy

Everything stays on your PC. Only the update check goes online, to GitHub. Pixelated parts are really gone in the saved image, whereas a project file (`.gimboshot`) contains the original. That goes for blacked-out parts too.

Settings are stored in `%APPDATA%\Gimbo Shot`.

## Build it yourself

```powershell
dotnet test tests/GimboShot.Tests -c Release
dotnet publish src/GimboShot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Needs the .NET 10 SDK, nothing else. With `GIMBO_SHOT_LIVE=1` the tests on the real screen run too, they briefly move the mouse.

## License

[GPL-3.0](LICENSE). The feature set is modelled on [Greenshot](https://getgreenshot.org); none of its code is included. QR codes are read by [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0).
