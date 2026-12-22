# Sozin Snippet Tool for Android

The tablet version of Sozin Snippet Tool. It's tablet-first and works on phones too, on Android 8.0 or newer.

## What it does
- **Floating ribbon** over every app: Screenshot, Record, area toggle (full screen / snip an area), Color, Text and Editor. Drag the grip to move it.
- **Edit / Close popup** after every screenshot, including ones taken with the tablet's own buttons.
- **Screen recording** with the microphone, Pause / Resume, a timer and Stop. When you stop, you choose where to save it. Cancel keeps it in *Movies › Sozin Snippets*.
- **Color picker** with a magnifier. Copies the hex value and shows RGB.
- **Text extractor** using Google ML Kit on the device. Drag a box or use Read all, then Copy all or Copy selected.
- **Editor** tools:
  - Crop, Pen, Highlighter, Arrows (straight, open, double, curve, dashed), Boxes (outline, tint, filled, round), Text, Blur (pixel / soft) and Eraser.
  - Select, move and resize anything you've drawn.
  - Pinch to zoom from 10% to 1000%. Tap the % to go back to 100%.
  - Undo / Redo, and colours down the right side.
  - Paste an image (**A** add on top, **B** open as new). Pasted pictures can be resized and turned.
  - Open, Save, Save as, Copy and Share.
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
