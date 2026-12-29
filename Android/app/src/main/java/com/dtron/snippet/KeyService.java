package com.dtron.snippet;

import android.accessibilityservice.AccessibilityService;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.os.Build;
import android.view.Display;
import android.view.KeyEvent;
import android.view.accessibility.AccessibilityEvent;
import android.widget.Toast;

/**
 * Keyboard shortcut: Fn+F1 (or the key you choose) opens and closes the Capture ribbon from any app.
 * Android only lets an accessibility service see keys pressed in other apps, so this is one; it reads nothing on screen.
 * It can also take screenshots directly, so screenshots don't need the "start recording" prompt.
 */
public final class KeyService extends AccessibilityService {
    static KeyService on;
    static boolean learning;
    static final int MODS = KeyEvent.META_CTRL_ON | KeyEvent.META_ALT_ON | KeyEvent.META_SHIFT_ON | KeyEvent.META_META_ON;

    /** b is null when it failed; secure = the app on screen blocks screenshots. */
    interface Shot { void done(Bitmap b, boolean secure); }

    @Override protected void onServiceConnected() { on = this; }
    @Override public boolean onUnbind(Intent i) { on = null; return super.onUnbind(i); }
    @Override public void onDestroy() { on = null; super.onDestroy(); }
    @Override public void onAccessibilityEvent(AccessibilityEvent e) { }
    @Override public void onInterrupt() { }

    static boolean isOn() { return on != null; }
    static boolean canShoot() { return on != null && Build.VERSION.SDK_INT >= 30; }

    static int mods(KeyEvent e) {
        int m = 0;
        if (e.isCtrlPressed()) m |= KeyEvent.META_CTRL_ON;
        if (e.isAltPressed()) m |= KeyEvent.META_ALT_ON;
        if (e.isShiftPressed()) m |= KeyEvent.META_SHIFT_ON;
        if (e.isMetaPressed()) m |= KeyEvent.META_META_ON;
        return m;   // Fn isn't counted: most keyboards handle Fn themselves and just send F1
    }

    static boolean modifier(int code) { return KeyEvent.isModifierKey(code) || code == KeyEvent.KEYCODE_FUNCTION; }

    static int key(Context c) { return Store.num(c, "hotkey", KeyEvent.KEYCODE_F1); }
    static int keyMods(Context c) { return Store.num(c, "hotmods", 0); }

    /** "Fn+F1", "Ctrl+Shift+S" … */
    static String name(Context c) {
        int code = key(c), m = keyMods(c);
        String k = KeyEvent.keyCodeToString(code).replace("KEYCODE_", "").replace('_', ' ');
        if (k.length() > 1) k = k.charAt(0) + k.substring(1).toLowerCase();
        if (code >= KeyEvent.KEYCODE_F1 && code <= KeyEvent.KEYCODE_F12) k = "F" + (code - KeyEvent.KEYCODE_F1 + 1);
        String s = ((m & KeyEvent.META_CTRL_ON) != 0 ? "Ctrl+" : "") + ((m & KeyEvent.META_ALT_ON) != 0 ? "Alt+" : "")
                + ((m & KeyEvent.META_SHIFT_ON) != 0 ? "Shift+" : "") + ((m & KeyEvent.META_META_ON) != 0 ? "Win+" : "") + k;
        return code == KeyEvent.KEYCODE_F1 && m == 0 ? "Fn+F1" : s;
    }

    @Override protected boolean onKeyEvent(KeyEvent e) {
        int code = e.getKeyCode();
        if (learning) {
            if (modifier(code)) return false;
            if (e.getAction() == KeyEvent.ACTION_DOWN) {
                Store.setNum(this, "hotkey", code);
                Store.setNum(this, "hotmods", mods(e));
                learning = false;
                Toast.makeText(this, "Shortcut set: " + name(this), Toast.LENGTH_SHORT).show();
                if (MainActivity.live != null) MainActivity.live.refresh();
            }
            return true;
        }
        if (code != key(this) || mods(e) != keyMods(this)) return false;
        if (e.getAction() == KeyEvent.ACTION_UP) toggleRibbon();
        return true;    // the app underneath doesn't get the key
    }

    void toggleRibbon() {
        if (CaptureService.running != null) { CaptureService.running.toggleRibbon(); return; }
        try { startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_TOGGLE)); }
        catch (Exception ex) { Toast.makeText(this, "Open Sozin Snippet Tool once, then try " + name(this) + " again", Toast.LENGTH_SHORT).show(); }
    }

    /** Takes a screenshot of the whole screen (Android 11+). Calls back on the main thread.
     *  Android allows about 3 a second and sometimes fails right after you switch apps, so it tries again a few times;
     *  a black picture (the new app not drawn yet) is retried too. */
    void shoot(final Shot done) { shoot(done, 0); }

    void shoot(final Shot done, final int attempt) {
        if (Build.VERSION.SDK_INT < 30) { done.done(null, false); return; }
        final android.os.Handler h = new android.os.Handler(getMainLooper());
        try {
            takeScreenshot(Display.DEFAULT_DISPLAY, getMainExecutor(), new TakeScreenshotCallback() {
                @Override public void onSuccess(ScreenshotResult r) {
                    Bitmap b = null;
                    try {
                        Bitmap hw = Bitmap.wrapHardwareBuffer(r.getHardwareBuffer(), r.getColorSpace());
                        if (hw != null) { b = hw.copy(Bitmap.Config.ARGB_8888, true); hw.recycle(); }
                    } catch (Exception ignored) { }
                    try { r.getHardwareBuffer().close(); } catch (Exception ignored) { }
                    if ((b == null || CaptureService.isBlack(b)) && attempt < 3) {
                        h.postDelayed(() -> shoot(done, attempt + 1), 380);
                        return;
                    }
                    done.done(b, false);
                }
                @Override public void onFailure(int code) {
                    if (code == 6) { done.done(null, true); return; }          // ERROR_TAKE_SCREENSHOT_SECURE_WINDOW
                    if (attempt < 3) { h.postDelayed(() -> shoot(done, attempt + 1), 400); return; }   // too soon after the last one, or the switch
                    done.done(null, false);
                }
            });
        } catch (Exception e) {
            if (attempt < 3) h.postDelayed(() -> shoot(done, attempt + 1), 400); else done.done(null, false);
        }
    }
}
