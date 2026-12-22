# Sozin Snippet Tool (C# desktop app)

A Print Screen capture app for Windows, in the Sozin UI look shared by all the Sozin apps (see-through glass, Geist type, indigo highlights).

## Android tablet version
The `Android/` folder holds the tablet app (APK). GitHub builds it automatically and puts it on the **Releases** page as `android-v…`. See [Android/README.md](Android/README.md) for installing and updating it.

## First run

1. Double-click **Snippet Tool.exe** (or `Start.bat`).
2. The app asks: **Replace the Windows screen capture tool?**
   - **Replace**: the **Print Screen** key opens Sozin Snippet Tool instead of the Windows Snipping Tool. The app also starts with Windows and waits in the system tray.
   - **Not now**: the app opens anyway, and asks again the next time you double-click it.
3. The Capture panel opens at the top of your screen.

Nothing needs installing. .NET Framework 4.8 comes with Windows 10 and 11.

## The Capture panel

| Group | Button | What it does |
|---|---|---|
| 1 | 📷 **Screenshot** | Captures the whole screen (every monitor) |
| 1 | ● **Record** | Records part or all of the screen to MP4 — see *Screen recording* below |
| 2 | **Snipping area ▾** | Click the left side to snip. Click ▾ to choose the area: **Full screen**, **Window**, **Individual UI** or **Free rectangle** |
| 3 | 💧 **Color picker** | Shows a magnifier. Click a pixel to copy its HEX code. The result window also shows RGB and HSL, plus your recent colors |
| 3 | [T] **Text extractor** | Drag a box around any text on screen. Every word inside is highlighted in place, ready to copy (see below) |
| 3 | ✏️ **Editor** | Opens the snippet editor with your latest capture. If you haven't captured anything since the app started, it opens the newest picture in Sozin Snippets; if there are none, it asks you to pick a screenshot file |

Footer: **See my captures** opens the folder with all your captures. The 🎤 button turns the microphone on or off for recordings. ⚙ opens the settings.

**Thin bar:** in ⚙ settings, turn on **Thin bar at the top of the screen**. The panel then becomes one slim row docked at the top centre of your screen, with the same buttons. Hover over a button to see what it does. Drag the Sozin logo on the left to move the bar. Turn the setting off to get the full panel back.

The 📌 pin keeps the panel open after each capture. When the panel isn't pinned, it hides when you click somewhere else, like Game Bar does.

### Window area and the taskbar

Picking a window (the **Window** area, or clicking a window in **Free rectangle**) never includes the Windows taskbar: the selection is trimmed to the usable part of the screen. Hovering the taskbar selects nothing, and hovering the desktop selects the screen without the taskbar. This works the same for snips and recordings.

### Screen recording

1. Press **● Record**. The area chooser opens in the area picked in the ribbon's drop-down; press **1** Full screen, **2** Window, **3** UI or **4** Free select to switch.
2. Click a screen, window or UI element, or drag a free area. Recording starts right away, and a red outline shows what's being recorded (it never appears in the video).
3. While recording, the ribbon turns into the **recording ribbon**: a timer, **Pause / Resume** and **Stop**. Paused time isn't counted and isn't in the video; the outline turns orange while paused. Press **Tab** to hide the recording ribbon and Tab again to bring it back (it comes back without taking the keyboard from what you're recording; Tab doesn't reach other apps while recording, Alt+Tab still works).
4. **Stop** finishes the video and opens Windows' **Save As** window so you choose where the MP4 goes (it remembers the last folder). Cancel keeps it in *Pictures › Sozin Snippets › Recordings*. A message then lets you open it. If Windows is still holding the new video (antivirus or search indexing), it keeps trying for a few seconds and copies it if moving won't work. If the folder can't be written to at all, it says why and opens Save As again; the video is safe in Recordings meanwhile, and the details go to `error.log` in `%APPDATA%\Sozin Snippet Tool`.

The 🎤 button in the footer decides whether the microphone is recorded. The first recording downloads the video engine (ffmpeg) once if no other Sozin app has it.

### Text extractor

This works like the Text Actions feature in the Windows Snipping Tool.

1. Drag a box around the text. The screen stays frozen while the text is read.
2. Every word in the box is highlighted in indigo, and all of it starts selected.
3. To pick part of the text:
   - **Drag starting on a word** to select from there in reading order, like selecting text in a document.
   - **Drag starting on empty space** to draw a box. Every word the box touches is selected, which is handy for one block in the middle of a page.
   - **Click** a word to select just that word.
   - **Ctrl+click** adds or removes single words, and **Ctrl+drag a box** adds to what's already selected.
   - **Shift+click** extends the selection from the last word you clicked.
   - **Click empty space** to clear the selection (copying then takes all the text).
4. To copy, press **Ctrl+C** or **Enter**, or use the bar under the box:
   - **Copy all text** copies every word.
   - **Copy selected** copies only the highlighted words.
   - **Open as text** opens the text in a window where you can edit it, with spell check.
   - **✕** closes without copying.
5. After copying, the screen closes and a note shows how many words were copied. Paste anywhere with Ctrl+V.

**Ctrl+A** selects everything again, and **Esc** closes.

**How it reads everything:** the area is read several ways with Windows' built-in OCR and the results are combined — at two sizes (small UI text is enlarged, big headings read better smaller); as captured, high-contrast and high-contrast reversed (light text on dark); and with *local contrast* both ways round, so text on coloured buttons, bars and panels stands out from its own surroundings. Big areas are cut into overlapping tiles. Where the passes read a word differently, the reading most of them agree on wins. Reading a whole screen can take a few seconds.

### Snipping areas

Whichever area is chosen, the snip screen highlights its target under the mouse the moment it opens, ready to click. It never picks up the Snippet Tool's own windows.

- **Free rectangle**: the window under the mouse is highlighted. **Click** to snip that window, or **drag** to draw your own box.
- **Window**: hover over a window and click it.
- **Individual UI**: hover over a single button, icon, text field or label, then click it. Scroll the wheel to grow the selection to its parent.
- **Full screen**: snips the monitor you click. With only one monitor, it snips immediately.

In every mode, **Esc** or a right-click cancels and **Enter** confirms.

**Keys while snipping:**
- **1** Full screen · **2** Window · **3** Individual UI · **4** Free rectangle. These switch the area straight away on the same frozen screen, and your choice also becomes the ribbon's snipping area. The number pad works too.
- **Tab** cancels the snip and brings back the ribbon (the Capture panel). This works in the text extractor too.

## Editing a screenshot

After every screenshot or snip, a preview pops up in the bottom-right corner with two buttons:

- **Edit**, or a click on the preview picture, opens the editor straight away, in front of whatever you were using.
- **Close** dismisses the preview. The capture is still saved and copied.

The editor is dark-themed and modelled on Android's screenshot markup:

- **Top bar:** ✕ close, undo and redo, copy, and **Save**.
- **Tools (bottom row):** each tool is a tab. Selecting it opens that tool's own settings above the row. Every setting is remembered for next time.
  - **Crop:** shape presets (Free, Original, 1:1, 4:3, 16:9, 9:16), **Reset**, and the size in pixels.
  - **Pen:** colour and size.
  - **Highlighter:** colour, size and opacity.
  - **Arrow:** colour, thickness, and a **Style** dropdown with 20 arrows in four groups:
    - **Straight:** Arrow, Open, Double, Dashed, Dotted
    - **Curved:** Curve, Curve (other side), Dashed curve, S-curve, Elbow
    - **Wavy & loops:** Wavy, Dotted wavy, Loop, Coil, Zigzag
    - **Bold & special:** Block, Solid block, Double line, Tapered, Sketch
    - **Side toolbar** (left of the picture, icons only, hover for names):
      - **Rotate 90°, 180°, 270°, 360°** turn the arrow clockwise from the way you drew it. Each icon shows the turn and the way the arrow will end up pointing. **360°** puts it back to the original, and the current rotation is lit.
      - **Flip horizontal** and **Flip vertical** (MS Paint-style icons) mirror the arrow.
      - These act on the arrow inside the dashed box, which is the last one you drew. Click a different arrow to work on that one instead. Each change can be undone.
  - **Box:** colour, thickness, fill (Outline, Tint or Filled) and corners (Square or Round).
    - **Click** a box you've already drawn (on it or inside it) to select it. An indigo dashed outline shows it's selected, and its settings appear in the tab. While it's selected, the colour swatches, the hex colour picker, Thickness, fill and corners all change that box. Each change is one Ctrl+Z.
    - **Delete** removes the selected box, and **Esc** or a click on empty space deselects it.
    - Arrows work the same way in the Arrow tab: click an arrow to change its colour, thickness or style.
  - **Text:** font list (searchable, each font shown in its own style), **Import Font** (.ttf, .otf or .ttc), size, **B** / *I* / U / S styles, **No shadow / Shadow**, and colour.
    - **Drag** text you've already placed to move it (one Ctrl+Z puts it back).
    - **Click** placed text without dragging to edit its words, font, size, style, shadow or colour.
    - **Spell check:** uses the spell checker built into Windows, in your Windows language.
      - **While typing:** misspelled words get red squiggles. Right-click one for suggestions, **Add to dictionary** or **Ignore**.
      - **Placed text:** text already on the picture also shows red squiggles under mistakes in the editor. They never appear in the saved or copied picture. Click the text to fix it.
  - **Extract:** the text extractor inside the editor. Draw a box over the picture and every word in it is highlighted, including text you added. Choose words the same way as the ribbon's extractor (drag from a word, draw a box from empty space, Ctrl+click, Shift+click), then **Copy all text**, **Copy selected** or **Ctrl+C**. **Ctrl+A** selects all, and **Esc** or **Clear** removes the box.
  - **Blur:** Pixelate or Blur, plus strength.
  - **Eraser:** tap or drag over a mark to remove it, or **Clear all**.
- **Open a screenshot:** the 📁 button next to Save (or Ctrl+O) opens a picture from a file (PNG, JPG, BMP, GIF, TIFF) to edit, starting in the folder you last opened from. You can also drop a picture file onto the editor. If you have unsaved edits it asks first. Save then suggests that picture's folder.
- **Paste an image (Ctrl+V):** copy an image anywhere (in Chrome or Google Images: right-click › *Copy image*), then press Ctrl+V in the editor. A small window asks what to do with it:
  - **A — Add on top:** it lands on the screenshot as a picture you can drag to move, resize from the corners (keeps its shape) or edges (stretches), and remove with Delete. **Rotate** it with the round handle on the stem above its top edge (it snaps to straight angles; hold **Shift** for 15° steps). Click it in any drawing tab to select it again.
  - **B — Open as new picture:** it replaces the screenshot, like the 📁 button (asks first if you have unsaved edits).
  Press **Ctrl+V on the capture ribbon** (or use *Paste image to edit* in the tray menu) to open a copied image straight in the editor.
- **Zoom:** scroll the **mouse wheel** over the picture to zoom in or out (10%–1000%), centred on the spot under the mouse — that spot stays put. Zooming out stops at 100% (the default, whole picture fits) before going smaller. Zooming and wheel scrolling glide smoothly (smooth damping). The **− 100% +** control next to Undo/Redo zooms in steps, clicking the percentage opens a list of zoom levels, and the **⛶ button** after **+** (or Ctrl+0) animates back to 100% with cubic-bezier(0,1,0,1). Turning off *Window animations* in settings makes zoom instant. When zoomed in, middle-drag or hold Space and drag to move around (Shift+wheel moves sideways, Ctrl+wheel up/down). Thickness and text sizes stay the same in the picture at any zoom.
- **Selecting marks:** every setting in a tab updates the selected mark live: colour, thickness or size, opacity, arrow style, fill, corners, blur style and strength, and the text's font, size, B/I/U/S, shadow and colour. A selected mark shows its control points (no dashed borders), and each change is one Ctrl+Z.
  - A new arrow, box, blur or text stays selected after you make it, so you can adjust it right away.
  - Click a mark in its own tab to select it (tap a pen or highlighter stroke; moving text also selects it).
  - **Control points:** a selected mark shows handles. Arrows get a round handle on each end: drag one to move just that end, and the curve keeps the way it bends. Boxes, blur, pen and highlighter strokes get square handles on the corners and edge middles to resize or stretch them (drag past the opposite side to flip). Text gets corner handles that scale the text while the opposite corner stays put.
  - Drag a selected mark anywhere on its body to move it. Each drag is one Ctrl+Z.
  - Click an empty spot (or anywhere outside the picture) or press **Esc** to deselect, so the next settings only apply to new marks. **Delete** removes the selected mark.
- **Colours:** in every tab that has a colour (Pen, Highlighter, Arrow, Box, Text), the colours sit in a toolbar down the right side of the picture: 8 quick colours, a 🌈 button that opens the colour picker, and the **#hex** code. In a short window the swatches split into two columns. Click the hex code to type an exact colour, or use the picker's saturation square and hue bar.
- **Crop:** drag the white corner and edge handles, or drag inside the frame to move it.
- **Text:** click where the text should go and type. Enter places it; Shift+Enter starts a new line.
- **Save** opens the Windows **Save As** window, so you choose the folder, the file name, and the format (PNG, JPG or BMP). It remembers the last folder and format you used, and the edited picture is also copied to the clipboard. Your original capture stays as it was.
- **Shortcuts:** Ctrl+Z undo, Ctrl+Y redo, Ctrl+C copy, Ctrl+S save, Esc close. If you close with unsaved edits, the editor asks first.

## Where captures go

- Screenshots and snips: `Pictures\Sozin Snippets`, and also copied to the clipboard.
- Recordings: `Pictures\Sozin Snippets\Recordings`.

After each capture, a preview pops up in the bottom-right corner. Click the preview to open the file.

## Settings (⚙ or the tray icon)

- **Use the Print Screen key**: turn the takeover on or off. Turning it off gives Print Screen back to Windows.
- **Print Screen opens**: a snip in your current area (default), the capture panel, or a whole-screen screenshot. With the Window or Free rectangle area, the window under the mouse is selected as soon as you press Print Screen. If the mouse is over the desktop or taskbar, the app you were using is selected instead, so one click snips it.
- **Window animations**: every window slides and fades in with the easing curve `cubic-bezier(0, 1, 0, 1)`, and closes by playing it backwards. The curve covers most of the distance in the first moment and then settles slowly, so windows travel far enough for that glide to show. Turn this off for instant windows.
- **Start with Windows**, **Copy captures to the clipboard**, **Save captures automatically**.
- **Exit**.

Shift, Ctrl, Alt and Win combinations with Print Screen (for example Win+Shift+S) are left to Windows.

## Notes

- **Recording** uses ffmpeg. If the Streamer or the Youtube Downloader already downloaded ffmpeg, the Snippet Tool uses that copy. Otherwise it downloads ffmpeg once (about 100 MB).
- **Text extractor** uses the OCR engine built into Windows. Each snip is read three ways (as captured, high contrast, and inverted), and the results are merged, so light text on dark backgrounds is found too. It reads the languages you have installed in Windows (Settings › Time & language › Language).
- The app's own windows (the panel, the recording ribbon, toasts and the recording outline) never appear in your screenshots or recordings.
- Imported fonts are kept in `%APPDATA%\Sozin Snippet Tool\Fonts`, so they're still there next time.
- If the app crashes, details are saved to `%APPDATA%\Sozin Snippet Tool\error.log`.

## Rebuild from source

Edit the files in `Source\`, then double-click `Source\build.bat`. Keep to C# 5 and .NET Framework 4.8, which is what the built-in Windows compiler supports.

| File | What it does |
|---|---|
| `Program.cs` | Entry point, single instance, `--tray` start |
| `App.cs` | Tray icon, Print Screen hook, capture flow, settings menu |
| `CapturePanel.cs` | The Capture panel |
| `LiveGlass.cs` | The see-through glass: blurs and tints whatever is behind each window |
| `WindowBar.cs` | The top bar: Minimize, Maximize, Close, dragging, resizing and snapping |
| `SozinUI.cs`, `Fonts/` | The shared Sozin look: colours, fonts, glass panels |
| `Overlay.cs` | Snipping overlay: rectangle, window, UI element, full screen, color magnifier, text extractor |
| `SpellCheck.cs` | Windows spell checker and the spell-checked typing box |
| `TextPick.cs` | Word highlighting and selection shared by both text extractors |
| `Engines.cs` | ffmpeg screen recorder and Windows OCR |
| `Editor.cs` | The Android-style screenshot editor and its tool tabs |
| `EditorPopups.cs` | Imported fonts, the font list, the hex colour picker, and the arrow style dropdown |
| `ArrowArt.cs` | Drawing for the 20 arrow styles |
| `Popups.cs` | Replace prompt, confirm box, color result, extracted text, Edit/Close toast, REC bar |
| `Anim.cs` | cubic-bezier(0, 1, 0, 1) open and close animations for every window |
| `Widget.cs`, `Theme.cs` | Shared window frame, colors, icons, dark menus |
| `Native.cs` | Win32 capture, keyboard and mouse hooks, UI Automation |
| `Store.cs` | Settings, and the Print Screen / start-up registry switches |

## Updates

Every time Snippet Tool starts, and every time you press **Print Screen**, it checks [github.com/dtron7th/Screen-Shot-Tool](https://github.com/dtron7th/Screen-Shot-Tool) for a newer version. If there is one, a window in the middle of the screen asks you to update.

- **Update** downloads the new `Snippet Tool.exe`, swaps it in when the app closes, and starts the new version (a "Snippet Tool updated" message confirms it).
- **Later** skips it until the next start or Print Screen press.
- If the check finds an update while you're snipping, the window waits until the snip is finished, so it never ends up in a capture.
- The tray menu has **Check for updates** too, which also shows the version you're on.

The app reads `version.txt` through GitHub's API (fresh within about a minute of a push), falling back to the raw file. Before installing, it checks that the downloaded exe really is the new version, so a copy GitHub hasn't refreshed yet is never installed.

**Publishing an update:** raise `Version` in `Source/Updater.cs`, rebuild, then push the new `Snippet Tool.exe` together with `version.txt` to the `main` branch. The first line of `version.txt` is the new version number (e.g. `1.0.1`); any lines after it are shown in the update window as what's new.
