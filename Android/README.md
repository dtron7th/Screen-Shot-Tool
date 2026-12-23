# Sozin Snippet Tool for Android

The tablet version of Sozin Snippet Tool. It's tablet-first and works on phones too, on Android 8.0 or newer.

## What it does
- **Capture ribbon**, laid out like the Windows one, over any app:
  - Screenshot and Record.
  - The Snip pill, with ▾ to pick the snipping area (Full screen or Free select).
  - Color picker, Text extractor and Editor.
  - Footer: See my captures, Mic and Settings.
  - Pin keeps it open. Drag the top bar to move it.
- **Keyboard shortcut Fn+F1** opens and closes the ribbon from any app. Change it to any key on the app's home screen. To turn it on, go to Android Settings › Accessibility › Installed apps › *Sozin Snippet Tool keyboard shortcut*. If Android says "Restricted setting", go to App info › ⋮ › Allow restricted settings first. With the shortcut on, screenshots no longer ask "Start recording?".
- **Floating button** opens the ribbon when there's no keyboard. Tap **Ribbon** in the notification to do the same.
- **Edit / Close popup** after every screenshot, including ones taken with the tablet's own buttons.
- **Screen recording** with the microphone, Pause / Resume, a timer and Stop. When you stop, you choose where to save it. Cancel keeps it in *Movies › Sozin Snippets*.
- **Color picker** with a magnifier. Copies the hex value and shows RGB.
- **Text extractor** using Google ML Kit on the device. Drag a box or use Read all, then Copy all or Copy selected.
- **Editor**: the same tabs and options as the Windows editor:
  - **Crop**: Free, Original, 1:1, 4:3, 16:9 or 9:16, the crop size, Apply and Reset.
  - **Pen** and **Highlighter**: size, plus opacity for the highlighter.
  - **Arrow**: thickness and the **20 arrow styles** from Windows (straight, curved, wavy, loops, block, tapered, sketch…). **Rotate 90° / 180° / 270° / 360°** and **Flip horizontal / vertical** work on the selected arrow, or the last one drawn.
  - **Box**: Outline, Tint or Filled, and Square or Round corners.
  - **Text**: font list (Android's fonts plus **Import Font** for .ttf / .otf), size − / +, **B I U S**, shadow.
  - **Blur**: Pixelate or Blur, and strength.
  - **Eraser**: tap or drag over marks, or **Clear all**.
  - **Extract** (text).
  - **Colours** down the right side, with **+** to pick any colour and the hex code shown below.
  - **Select** to move and resize anything, including pasted pictures, which you can also turn.
  - Also: pinch to zoom from 10% to 1000%, Undo / Redo, paste an image (A on top / B as new), Open, Save, **Save as PNG or JPG**, Copy and Share.
- **Updates itself** from this repo's Releases.

## Install on the tablet
1. On the tablet, open this repo's **Releases** page and download the newest `Sozin-Snippet-Tool-x.y.z.apk` (tag `android-v…`).
2. Open it. If Android asks, allow "Install unknown apps" for your browser.
3. Open **Sozin Snippet Tool** and tap **Allow** on each permission card.

## How a new version gets published
1. Change the code in `Android/`.
2. Raise **both** numbers in `Android/version.properties` (for example `versionCode=2`, `versionName=1.0.1`).
3. Commit and push with GitHub Desktop.
4. GitHub Actions (**Android APK** workflow) builds the APK and creates the release `android-v1.0.1`.
5. Installed copies show **Update available** the next time they're opened or take a screenshot.

The Windows app in this repo still updates from `version.txt`. The two never mix.

## Signing key (one-time setup)
Android only installs an update when it is signed with the same key as the installed app. The key is **not** in this repo. It is kept on your PC in `Desktop\Sozin Apps\Android Signing Key`.
Add two secrets in GitHub: **Settings › Secrets and variables › Actions › New repository secret**.

| Name | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | everything in `keystore-base64.txt` |
| `ANDROID_KEYSTORE_PASSWORD` | the password in `READ ME.txt` |

Keep that folder backed up. If the key is lost, the tablet app has to be uninstalled once before a build signed with a new key will install.

## Build on a PC instead (optional)
Open the `Android` folder in Android Studio and run it, or run `gradle assembleRelease` with JDK 17.
