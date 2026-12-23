package com.dtron.snippet;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.view.Gravity;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.ArrayList;
import java.util.List;

/** Home screen: permissions to turn on, the big capture buttons, settings and updates. */
public final class MainActivity extends Activity {
    static MainActivity live;
    LinearLayout list, perms, keyCard;
    TextView version;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(Ui.BG);
        getWindow().setNavigationBarColor(Ui.BG);
        ScrollView sv = new ScrollView(this);
        sv.setBackgroundColor(Ui.BG);
        LinearLayout outer = new LinearLayout(this);
        outer.setGravity(Gravity.CENTER_HORIZONTAL);
        list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        int p = dp(24);
        list.setPadding(p, p, p, p);
        outer.addView(list, new LinearLayout.LayoutParams(Math.min(getResources().getDisplayMetrics().widthPixels, dp(720)), -2));
        sv.addView(outer);
        setContentView(sv);

        LinearLayout head = row();
        View logo = new View(this);
        logo.setBackground(Ui.round(0xFF7A1F2B, dp(14)));
        logo.setForeground(new Ui.IconDrawable("logo", Ui.TEXT, 0.6f));
        head.addView(logo, new LinearLayout.LayoutParams(dp(52), dp(52)));
        LinearLayout tt = new LinearLayout(this);
        tt.setOrientation(LinearLayout.VERTICAL);
        tt.setPadding(dp(14), 0, 0, 0);
        tt.addView(Ui.label(this, "Sozin Snippet Tool", 24, Ui.TEXT, true));
        version = Ui.label(this, "Version " + Updater.current(this), 13, Ui.MUTED, false);
        tt.addView(version);
        head.addView(tt);
        list.addView(head);

        perms = new LinearLayout(this);
        perms.setOrientation(LinearLayout.VERTICAL);
        list.addView(perms, margins(0, 20));

        section("Capture");
        LinearLayout big = row();
        big.setGravity(Gravity.CENTER);
        big.addView(Ui.circleButton(this, "logo", "Ribbon", 64, v -> {
            startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_OPEN));
            moveTaskToBack(true);
        }), margins(10, 0));
        big.addView(Ui.circleButton(this, "camera", "Screenshot", 64, v -> run(CaptureService.ACT_SHOT)), margins(10, 0));
        big.addView(Ui.circleButton(this, "rect", "Snip area", 64, v -> run(CaptureService.ACT_FREE)), margins(10, 0));
        big.addView(Ui.circleButton(this, "record", "Record", 64, v -> run(CaptureService.ACT_RECORD)), margins(10, 0));
        big.addView(Ui.circleButton(this, "picker", "Color", 64, v -> run(CaptureService.ACT_COLOR)), margins(10, 0));
        big.addView(Ui.circleButton(this, "textscan", "Text", 64, v -> run(CaptureService.ACT_TEXT)), margins(10, 0));
        big.addView(Ui.circleButton(this, "pen", "Editor", 64, v -> startActivity(new Intent(this, EditorActivity.class))), margins(10, 0));
        list.addView(big, margins(0, 8));
        TextView tip = Ui.label(this, "The Capture ribbon works over any app: press the keyboard shortcut, tap the floating button, or tap Ribbon in the notification.", 13, Ui.MUTED, false);
        list.addView(tip, margins(0, 12));

        section("Keyboard shortcut");
        keyCard = new LinearLayout(this);
        keyCard.setOrientation(LinearLayout.VERTICAL);
        list.addView(keyCard, margins(0, 8));

        section("Settings");
        toggle("Floating button", "A small button over every app that opens the Capture ribbon", "ribbon", true, on -> {
            Intent i = new Intent(this, CaptureService.class).setAction(on ? CaptureService.ACT_RIBBON : CaptureService.ACT_HIDE);
            startForegroundService(i);
        });
        toggle("Thin ribbon bar", "One slim row along the top, like the Windows thin bar. Off: the bigger Capture panel", "thin", true, on -> {
            if (CaptureService.running != null) CaptureService.running.relayoutRibbon();
        });
        toggle("Edit or Close after screenshots", "Also when you take one with the tablet's own buttons", "watch", true, on -> startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_RIBBON)));
        toggle("Record the microphone", "Adds your voice to screen recordings", "mic", true, on -> { if (on) askMic(); });

        section("App");
        LinearLayout btns = row();
        btns.addView(Ui.pill(this, "Check for updates", false, v -> checkUpdates(true)));
        btns.addView(gap(10));
        btns.addView(Ui.pill(this, "Quit", false, v -> {
            startService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_QUIT));
            finishAndRemoveTask();
        }));
        list.addView(btns, margins(0, 8));

        if (getIntent().getBooleanExtra("update", false)) checkUpdates(true);
    }

    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); if (i.getBooleanExtra("update", false)) checkUpdates(true); }

    @Override protected void onResume() {
        super.onResume();
        live = this;
        buildPerms();
        buildKeyCard();
        if (Settings.canDrawOverlays(this) && Store.flag(this, "ribbon", true))
            try { startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_RIBBON)); } catch (Exception ignored) { }
        checkUpdates(false);
    }

    @Override protected void onPause() { super.onPause(); if (live == this) live = null; KeyService.learning = false; }

    void refresh() { runOnUiThread(this::buildKeyCard); }

    /** Keyboard shortcut: on/off, which key, and how to turn it on (it's an accessibility setting on Android). */
    void buildKeyCard() {
        if (keyCard == null) return;
        keyCard.removeAllViews();
        boolean on = KeyService.isOn();
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        card.setBackground(Ui.round(Ui.PANEL, dp(14)));
        card.setPadding(dp(16), dp(14), dp(14), dp(14));
        LinearLayout top = row();
        View kb = new View(this);
        kb.setForeground(new Ui.IconDrawable("keyboard", on ? Ui.ACCENT : Ui.MUTED, 0.9f));
        top.addView(kb, new LinearLayout.LayoutParams(dp(28), dp(28)));
        LinearLayout txt = new LinearLayout(this);
        txt.setOrientation(LinearLayout.VERTICAL);
        txt.setPadding(dp(12), 0, 0, 0);
        txt.addView(Ui.label(this, KeyService.learning ? "Press the key you want to use…" : KeyService.name(this) + " opens the Capture ribbon", 15, Ui.TEXT, true));
        txt.addView(Ui.label(this, on ? "On — works in any app. Press it again to close the ribbon." : "Off — turn it on in Android's Accessibility settings.", 12, on ? 0xFF6FCF7F : Ui.MUTED, false));
        top.addView(txt, new LinearLayout.LayoutParams(0, -2, 1));
        card.addView(top);
        LinearLayout btns = row();
        btns.setPadding(0, dp(12), 0, 0);
        if (!on) {
            btns.addView(Ui.pill(this, "Turn on", true, v -> {
                Toast.makeText(this, "Tap Installed apps (or Downloaded apps) → Sozin Snippet Tool keyboard shortcut → turn it on", Toast.LENGTH_LONG).show();
                try { startActivity(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)); } catch (Exception ignored) { }
            }));
            btns.addView(gap(8));
            btns.addView(Ui.pill(this, "App info", false, v -> {
                try { startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))); } catch (Exception ignored) { }
            }));
        } else {
            btns.addView(Ui.pill(this, KeyService.learning ? "Cancel" : "Change key", false, v -> {
                KeyService.learning = !KeyService.learning;
                buildKeyCard();
            }));
            if (KeyService.key(this) != android.view.KeyEvent.KEYCODE_F1 || KeyService.keyMods(this) != 0) {
                btns.addView(gap(8));
                btns.addView(Ui.pill(this, "Back to Fn+F1", false, v -> {
                    Store.setNum(this, "hotkey", android.view.KeyEvent.KEYCODE_F1); Store.setNum(this, "hotmods", 0); buildKeyCard();
                }));
            }
        }
        card.addView(btns);
        if (!on) {
            TextView help = Ui.label(this, "If Android says \"Restricted setting\": tap App info → ⋮ (top right) → Allow restricted settings, then try Turn on again. "
                    + "Android asks this for apps installed from outside the Play Store.", 12, Ui.MUTED, false);
            help.setPadding(0, dp(10), 0, 0);
            card.addView(help);
        } else {
            TextView help = Ui.label(this, "If " + KeyService.name(this) + " does nothing on your keyboard, tap Change key and press the key combination you want (for example Fn+F1).", 12, Ui.MUTED, false);
            help.setPadding(0, dp(10), 0, 0);
            card.addView(help);
        }
        keyCard.addView(card, new LinearLayout.LayoutParams(-1, -2));
    }

    void run(String what) {
        if (!Settings.canDrawOverlays(this) && !CaptureService.ACT_SHOT.equals(what))
            Toast.makeText(this, "Tip: allow \"Display over other apps\" for the floating buttons", Toast.LENGTH_SHORT).show();
        startForegroundService(new Intent(this, CaptureService.class).setAction(what));
        moveTaskToBack(true);   // get out of the way so the screen behind is what gets captured
    }

    void checkUpdates(final boolean asked) {
        Updater.check(this, asked, r -> Updater.ask(this, r), asked ? () -> Toast.makeText(this, "You have the newest version (" + Updater.current(this) + ")", Toast.LENGTH_SHORT).show() : null);
    }

    // ---------------- permissions ----------------
    void buildPerms() {
        perms.removeAllViews();
        List<String[]> need = new ArrayList<>();
        if (!Settings.canDrawOverlays(this)) need.add(new String[]{"overlay", "Display over other apps", "Needed for the floating ribbon and the Edit / Close popup"});
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            need.add(new String[]{"notify", "Notifications", "Shows the capture buttons in the notification shade"});
        String img = Build.VERSION.SDK_INT >= 33 ? Manifest.permission.READ_MEDIA_IMAGES : Manifest.permission.READ_EXTERNAL_STORAGE;
        if (checkSelfPermission(img) != PackageManager.PERMISSION_GRANTED)
            need.add(new String[]{"photos", "Photos", "Lets the app notice screenshots you take with the tablet's buttons"});
        if (Store.flag(this, "mic", true) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
            need.add(new String[]{"mic", "Microphone", "Records your voice with screen recordings"});
        if (need.isEmpty()) return;
        TextView t = Ui.label(this, "Turn these on", 15, Ui.ACCENT, true);
        perms.addView(t, margins(0, 0));
        for (final String[] n : need) {
            LinearLayout card = row();
            card.setBackground(Ui.round(Ui.PANEL, dp(14)));
            card.setPadding(dp(16), dp(12), dp(12), dp(12));
            LinearLayout txt = new LinearLayout(this);
            txt.setOrientation(LinearLayout.VERTICAL);
            txt.addView(Ui.label(this, n[1], 15, Ui.TEXT, true));
            txt.addView(Ui.label(this, n[2], 12, Ui.MUTED, false));
            card.addView(txt, new LinearLayout.LayoutParams(0, -2, 1));
            card.addView(Ui.pill(this, "Allow", true, v -> allow(n[0])));
            perms.addView(card, margins(0, 8));
        }
    }

    void allow(String what) {
        switch (what) {
            case "overlay":
                startActivity(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName())));
                break;
            case "notify": requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 1); break;
            case "photos":
                requestPermissions(new String[]{Build.VERSION.SDK_INT >= 33 ? Manifest.permission.READ_MEDIA_IMAGES : Manifest.permission.READ_EXTERNAL_STORAGE}, 2);
                break;
            case "mic": askMic(); break;
        }
    }

    void askMic() {
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 3);
    }

    @Override public void onRequestPermissionsResult(int req, String[] p, int[] r) { buildPerms(); }

    // ---------------- layout helpers ----------------
    interface OnToggle { void set(boolean on); }

    void toggle(String title, String sub, final String key, boolean def, final OnToggle t) {
        LinearLayout card = row();
        card.setBackground(Ui.round(Ui.PANEL, dp(14)));
        card.setPadding(dp(16), dp(12), dp(12), dp(12));
        LinearLayout txt = new LinearLayout(this);
        txt.setOrientation(LinearLayout.VERTICAL);
        txt.addView(Ui.label(this, title, 15, Ui.TEXT, true));
        txt.addView(Ui.label(this, sub, 12, Ui.MUTED, false));
        card.addView(txt, new LinearLayout.LayoutParams(0, -2, 1));
        final Switch s = new Switch(this);
        s.setChecked("areaRect".equals(key) ? def : Store.flag(this, key, def));
        s.setOnCheckedChangeListener((v, on) -> {
            if (!"areaRect".equals(key)) Store.setFlag(this, key, on);
            try { t.set(on); } catch (Exception ignored) { }
        });
        card.setOnClickListener(v -> s.toggle());
        card.addView(s);
        list.addView(card, margins(0, 8));
    }

    void section(String t) { list.addView(Ui.label(this, t, 13, Ui.MUTED, true), margins(0, 28)); }
    int dp(float v) { return Ui.dp(this, v); }
    LinearLayout row() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.HORIZONTAL); l.setGravity(Gravity.CENTER_VERTICAL); return l; }
    View gap(int w) { View v = new View(this); v.setLayoutParams(new LinearLayout.LayoutParams(dp(w), 1)); return v; }
    LinearLayout.LayoutParams margins(int side, int top) {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(side == 0 ? -1 : -2, -2);
        lp.leftMargin = lp.rightMargin = dp(side); lp.topMargin = dp(top);
        return lp;
    }
}
