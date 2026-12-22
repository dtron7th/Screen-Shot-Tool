package com.dtron.snippet;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.LinearLayout;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/**
 * Updates from GitHub: reads the newest "android-v…" Release of dtron7th/Screen-Shot-Tool (published by the GitHub build on
 * every push with a new versionName), and if it is newer than this app, offers to download its APK and install it.
 * (The Windows app in the same repo updates from version.txt, so the two never mix.)
 */
final class Updater {
    static final String REPO = "dtron7th/Screen-Shot-Tool";

    static final class Release { String version, notes, apkUrl; long size; }

    interface Found { void found(Release r); }

    private static final Handler ui = new Handler(Looper.getMainLooper());
    private static long lastCheck;

    static String current(Context c) {
        try { return c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionName; } catch (Exception e) { return "0"; }
    }

    static boolean newer(String remote, String local) {
        String[] a = remote.replaceAll("[^0-9.]", "").split("\\."), b = local.replaceAll("[^0-9.]", "").split("\\.");
        for (int i = 0; i < Math.max(a.length, b.length); i++) {
            int x = i < a.length && a[i].length() > 0 ? Integer.parseInt(a[i]) : 0, y = i < b.length && b[i].length() > 0 ? Integer.parseInt(b[i]) : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    /** Checks in the background (at most once a minute); calls found() on the main thread only when there is a newer version. */
    static void check(final Context c, final boolean force, final Found found, final Runnable none) {
        if (!force && System.currentTimeMillis() - lastCheck < 60000) return;
        lastCheck = System.currentTimeMillis();
        new Thread(new Runnable() {
            @Override public void run() {
                Release r = null;
                try {
                    HttpURLConnection h = (HttpURLConnection) new URL("https://api.github.com/repos/" + REPO + "/releases?per_page=30").openConnection();
                    h.setRequestProperty("Accept", "application/vnd.github+json");
                    h.setRequestProperty("User-Agent", "Sozin-Snippet-Android");
                    h.setConnectTimeout(10000); h.setReadTimeout(15000);
                    if (h.getResponseCode() == 200) {
                        JSONArray list = new JSONArray(readAll(h.getInputStream()));
                        for (int k = 0; k < list.length(); k++) {
                            JSONObject j = list.getJSONObject(k);
                            String tagName = j.optString("tag_name", "");
                            if (j.optBoolean("draft") || !tagName.toLowerCase().startsWith("android-v")) continue;
                            String tag = tagName.substring("android-v".length());
                            if (r != null && !newer(tag, r.version)) continue;
                            JSONArray assets = j.optJSONArray("assets");
                            if (assets == null) continue;
                            for (int i = 0; i < assets.length(); i++) {
                                JSONObject a = assets.getJSONObject(i);
                                if (a.optString("name").toLowerCase().endsWith(".apk")) {
                                    r = new Release();
                                    r.version = tag; r.notes = j.optString("body", "").trim();
                                    r.apkUrl = a.optString("browser_download_url"); r.size = a.optLong("size");
                                    break;
                                }
                            }
                        }
                    }
                    h.disconnect();
                } catch (Exception ignored) { }
                final Release fr = r;
                ui.post(new Runnable() {
                    @Override public void run() {
                        if (fr != null && newer(fr.version, current(c))) found.found(fr);
                        else if (none != null) none.run();
                    }
                });
            }
        }).start();
    }

    /** "Update available" in the middle of the screen; Update downloads and starts the installer. */
    static void ask(final Activity a, final Release r) {
        if (a.isFinishing()) return;
        String msg = "Sozin Snippet Tool " + r.version + " is ready. You have " + current(a) + ".";
        if (r.notes != null && r.notes.length() > 0) msg += "\n\n" + r.notes;
        new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Update available")
                .setMessage(msg)
                .setPositiveButton("Update", (d, w) -> download(a, r))
                .setNegativeButton("Later", null)
                .show();
    }

    static void download(final Activity a, final Release r) {
        if (Build.VERSION.SDK_INT >= 26 && !a.getPackageManager().canRequestPackageInstalls()) {
            // Android asks once whether this app may install updates
            new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                    .setTitle("Allow updates")
                    .setMessage("To install updates, allow Sozin Snippet Tool to install apps on the next screen, then press Update again.")
                    .setPositiveButton("Open settings", (d, w) -> a.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + a.getPackageName()))))
                    .setNegativeButton("Later", null).show();
            return;
        }
        LinearLayout box = new LinearLayout(a);
        box.setOrientation(LinearLayout.VERTICAL);
        int p = Ui.dp(a, 20);
        box.setPadding(p, p, p, p);
        final TextView t = new TextView(a);
        t.setText("Downloading version " + r.version + "…");
        final ProgressBar bar = new ProgressBar(a, null, android.R.attr.progressBarStyleHorizontal);
        bar.setMax(100);
        box.addView(t);
        box.addView(bar);
        final AlertDialog dlg = new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Updating").setView(box).setCancelable(false).show();
        new Thread(new Runnable() {
            @Override public void run() {
                String err = null;
                File out = new File(FileShare.dir(a), "update.apk");
                try {
                    HttpURLConnection h = (HttpURLConnection) new URL(r.apkUrl).openConnection();
                    h.setInstanceFollowRedirects(true);
                    h.setRequestProperty("User-Agent", "Sozin-Snippet-Android");
                    long total = h.getContentLength() > 0 ? h.getContentLength() : r.size;
                    InputStream in = h.getInputStream();
                    FileOutputStream os = new FileOutputStream(out);
                    byte[] buf = new byte[1 << 16];
                    long got = 0; int n;
                    while ((n = in.read(buf)) > 0) {
                        os.write(buf, 0, n); got += n;
                        final int pct = total > 0 ? (int) (got * 100 / total) : 0;
                        ui.post(() -> bar.setProgress(pct));
                    }
                    os.close(); in.close(); h.disconnect();
                    if (out.length() < 100 * 1024) err = "The download was not a complete app.";
                } catch (Exception e) { err = e.getMessage(); }
                final String fe = err;
                ui.post(() -> {
                    dlg.dismiss();
                    if (fe != null) {
                        new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert).setTitle("Update failed")
                                .setMessage(fe + "\nTry again in a few minutes.").setPositiveButton("OK", null).show();
                        return;
                    }
                    Intent i = new Intent(Intent.ACTION_VIEW);
                    i.setDataAndType(FileShare.uriFor(out), "application/vnd.android.package-archive");
                    i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
                    a.startActivity(i);   // Android's installer takes it from here
                });
            }
        }).start();
    }

    static String readAll(InputStream in) throws java.io.IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = in.read(buf)) > 0) b.write(buf, 0, n);
        in.close();
        return b.toString("UTF-8");
    }
}
