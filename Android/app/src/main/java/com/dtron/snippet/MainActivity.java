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
    LinearLayout list, perms;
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
        big.addView(Ui.circleButton(this, "camera", "Screenshot", 64, v -> run(CaptureService.ACT_SHOT)), margins(10, 0));
        big.addView(Ui.circleButton(this, "rect", "Snip area", 64, v -> run(CaptureService.ACT_SNIP)), margins(10, 0));
        big.addView(Ui.circleButton(this, "record", "Record", 64, v -> run(CaptureService.ACT_RECORD)), margins(10, 0));
        big.addView(Ui.circleButton(this, "picker", "Color", 64, v -> run(CaptureService.ACT_COLOR)), margins(10, 0));
        big.addView(Ui.circleButton(this, "textscan", "Text", 64, v -> run(CaptureService.ACT_TEXT)), margins(10, 0));
        big.addView(Ui.circleButton(this, "pen", "Editor", 64, v -> startActivity(new Intent(this, EditorActivity.class))), margins(10, 0));
        list.addView(big, margins(0, 8));
        TextView tip = Ui.label(this, "The app hides itself while it captures. The floating ribbon and the notification give you the same buttons from any app.", 13, Ui.MUTED, false);
        list.addView(tip, margins(0, 12));

        section("Settings");
        toggle("Floating ribbon", "Screenshot, Record, Color and Text buttons over every app", "ribbon", true, on -> {
            Intent i = new Intent(this, CaptureService.class).setAction(on ? CaptureService.ACT_RIBBON : CaptureService.ACT_HIDE);
            startForegroundService(i);
        });
        toggle("Edit or Close after screenshots", "Also when you take one with the tablet's own buttons", "watch", true, on -> startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_RIBBON)));
        toggle("Record the microphone", "Adds your voice to screen recordings", "mic", true, on -> { if (on) askMic(); });
        toggle("Screenshot button snips an area", "Off: the whole screen. On: drag to choose the area", "areaRect", "rect".equals(Store.str(this, "area", "full")), on -> Store.setStr(this, "area", on ? "rect" : "full"));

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
        buildPerms();
        if (Settings.canDrawOverlays(this) && Store.flag(this, "ribbon", true))
            try { startForegroundService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_RIBBON)); } catch (Exception ignored) { }
        checkUpdates(false);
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
