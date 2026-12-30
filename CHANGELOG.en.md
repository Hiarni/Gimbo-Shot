<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="72" alt="Gimbo Shot">

# Changelog

**Everything new in Gimbo Shot, latest version first.**

[README](README.en.md)

</div>

## 1.3.0

- Video: cut out pieces in the middle, as many as you like, and drag their edges in the film strip
- Video: zoom on mouse clicks, right after recording at 1.5×, 2× or 3×; each spot can be left out
- Draw while recording: pen, arrow and frame in three colours
- Favourites in the history that cleanup never deletes, and filters for images, videos and favourites
- Copy table: from the picture to the clipboard, with rows and columns for your spreadsheet
- A warning before a picture with an IBAN or card number is copied or emailed, blacked out right away if you like

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Shot@main/docs/badges/fix-en-3.svg" alt="3 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/History-10B981?style=flat-square" alt="History"></picture> | A long history needs only a fraction of the memory, and the End key jumps to the end right away |
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | When you set the end with O during playback, the video stops there instead of running on past the new end |
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | When FFmpeg is rolled back, the abandoned version is removed right away instead of sometimes only at the next start |

</details>

## 1.2.0

- Fixed sizes when selecting: G switches to 16:9, 4:3, 1:1 or exact pixels such as 1280 × 720, you decide what is on the list
- Video: every click gets a circle, and keyboard shortcuts can appear in the picture too
- Video: pixelate areas, for the whole video or just for a time span
- Guide lines in the editor: elements snap to edges and centres
- Drag images from the editor, the history and the tray card into mail, chat or a folder
- Captures of HDR screens with correct colours
- WebP as an image format
- Back up settings to a file and load them again, also on another PC; unknown programs in it only with your approval

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Shot@main/docs/badges/fix-en-10.svg" alt="10 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | “This frame to the editor” takes exactly the frame on screen, also at the very end |
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | If a trimmed version overwrites the saved full video, the window says so and asks before it is lost |
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | Trimmed videos with a variable frame rate, such as from a phone, start with the frame that was visible there |
| <picture><img src="https://img.shields.io/badge/Video-8B5CF6?style=flat-square" alt="Video"></picture> | If a video's picture starts after its sound, the sound before it is no longer missing after trimming |
| <picture><img src="https://img.shields.io/badge/Selection-F59E0B?style=flat-square" alt="Selection"></picture> | With a square held by Shift, the frame no longer jumps when you move it with Space |
| <picture><img src="https://img.shields.io/badge/Settings-0EA5E9?style=flat-square" alt="Settings"></picture> | “Reset” leaves history and recycle bin as they are, including their limits; old captures could disappear before |
| <picture><img src="https://img.shields.io/badge/Settings-0EA5E9?style=flat-square" alt="Settings"></picture> | Hand-edited hotkeys that would block typing are no longer applied |
| <picture><img src="https://img.shields.io/badge/Settings-0EA5E9?style=flat-square" alt="Settings"></picture> | An empty entry in a hand-edited file no longer causes trouble |
| <picture><img src="https://img.shields.io/badge/Security-EF4444?style=flat-square" alt="Security"></picture> | A project file from someone else can no longer trigger a network connection through a colour or font |
| <picture><img src="https://img.shields.io/badge/Updates-3B82F6?style=flat-square" alt="Updates"></picture> | After an update from within the app, Windows shows the right version under “Installed apps” |

</details>

## 1.1.1

- The Print key now opens Gimbo Shot instead of the Windows Snipping Tool, with no change to Windows settings

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Shot@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Keys-B87333?style=flat-square" alt="Keys"></picture> | When you set a shortcut in the settings, the Print key reaches the field instead of opening the Snipping Tool |
| <picture><img src="https://img.shields.io/badge/Keys-B87333?style=flat-square" alt="Keys"></picture> | If another program only holds Alt, Ctrl or Shift + Print, the notice no longer names the Snipping Tool |

</details>

## 1.1.0

- Record the screen as a video: a region, a window or everything, with PC sound and microphone
- Trim videos on the film strip and save them as MP4 or GIF, FFmpeg is built in and can be updated with one click
- History of all captures, searchable by the text in the images too
- Recycle bin and time limits for the history, set in days or turned off
- Record guides: every click becomes a step with image and text, ready as a PDF
- Compare before and after, every change is framed
- Select and copy text in an image in the editor, just like in a document
- Presets: kind of capture, effect, folder and target on a key of its own

## 1.0.0

- Capture a region, a window, the full screen or the last region with one key
- Select to the pixel: magnifier, dimensions, arrow keys and single parts of a window
- Click single buttons, fields or images, several with Ctrl: cut out with transparent corners
- Capture long pages and chats by scrolling, all in one image
- Pin captures so they stay above all windows
- Find email addresses, phone numbers and IBANs and black them out
- Editor with arrows, shapes, text, speech bubbles, counters, highlighter, pixelation and cropping
- Then wherever you like: file, clipboard, printer, email or a program of your own
- Grab text from the screen to the clipboard, without the internet
- Read QR codes, copy the colour under the mouse and measure gaps between elements
- Background with a colour gradient, rounded corners and shadow for images worth showing
- Interface in light, warm and dark, in German and English
