package com.dtron.snippet;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.graphics.Typeface;
import android.net.Uri;
import android.view.Gravity;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.io.File;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.FileOutputStream;
import java.util.ArrayList;
import java.util.List;

/** Fonts for the Text tab: Android's own fonts, plus .ttf / .otf files you import (kept inside the app). */
final class Fonts {
    interface Picked { void font(String f); }

    static final String[][] SYSTEM = {
            {"sans-serif", "Sans"}, {"sans-serif-medium", "Sans Medium"}, {"sans-serif-light", "Sans Light"},
            {"sans-serif-thin", "Sans Thin"}, {"sans-serif-black", "Sans Black"}, {"sans-serif-condensed", "Condensed"},
            {"sans-serif-smallcaps", "Small Caps"}, {"serif", "Serif"}, {"monospace", "Monospace"},
            {"serif-monospace", "Typewriter"}, {"casual", "Casual"}, {"cursive", "Cursive"},
    };

    static String name(String f) {
        if (f == null) return "Sans";
        if (f.startsWith("/")) {
            String n = new File(f).getName();
            int dot = n.lastIndexOf('.');
            return dot > 0 ? n.substring(0, dot) : n;
        }
        for (String[] s : SYSTEM) if (s[0].equals(f)) return s[1];
        return f;
    }

    static Typeface typeface(String f) {
        try { return f.startsWith("/") ? Typeface.createFromFile(f) : Typeface.create(f, Typeface.NORMAL); }
        catch (Exception e) { return Typeface.DEFAULT; }
    }

    static File dir(Context c) { File d = new File(c.getFilesDir(), "fonts"); d.mkdirs(); return d; }

    static List<String> importedList(Context c) {
        List<String> l = new ArrayList<>();
        File[] fs = dir(c).listFiles();
        if (fs != null) for (File f : fs) l.add(f.getAbsolutePath());
        java.util.Collections.sort(l);
        return l;
    }

    /** The font list — each name drawn in its own font — with Import Font at the bottom. */
    static void pick(final Activity a, String current, final Picked done) {
        final AlertDialog[] dlg = new AlertDialog[1];
        LinearLayout list = new LinearLayout(a);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(Ui.dp(a, 12), Ui.dp(a, 4), Ui.dp(a, 12), Ui.dp(a, 8));
        List<String> all = new ArrayList<>();
        for (String[] s : SYSTEM) all.add(s[0]);
        List<String> mine = importedList(a);
        for (int i = 0; i < all.size() + mine.size(); i++) {
            final String f = i < all.size() ? all.get(i) : mine.get(i - all.size());
            if (i == all.size()) {
                TextView h = Ui.label(a, "Imported", 12, Ui.MUTED, true);
                h.setPadding(Ui.dp(a, 8), Ui.dp(a, 12), 0, Ui.dp(a, 4));
                list.addView(h);
            }
            boolean sel = f.equals(current);
            TextView t = Ui.label(a, name(f), 18, sel ? Ui.ACCENT : Ui.TEXT, false);
            t.setTypeface(typeface(f));
            t.setSingleLine(true);
            t.setGravity(Gravity.CENTER_VERTICAL);
            t.setPadding(Ui.dp(a, 12), 0, Ui.dp(a, 12), 0);
            t.setBackground(sel ? Ui.round(0x33FF9900, Ui.dp(a, 8)) : Ui.pressable(0, Ui.HOVER, Ui.dp(a, 8)));
            t.setOnClickListener(v -> { if (dlg[0] != null) dlg[0].dismiss(); done.font(f); });
            list.addView(t, new LinearLayout.LayoutParams(-1, Ui.dp(a, 48)));
        }
        ScrollView sv = new ScrollView(a);
        sv.addView(list);
        dlg[0] = new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Font")
                .setView(sv)
                .setPositiveButton("Import Font…", (d, w) -> importFont(a))
                .setNegativeButton("Close", null)
                .show();
    }

    static void importFont(Activity a) {
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*")
                .putExtra(Intent.EXTRA_MIME_TYPES, new String[]{"font/ttf", "font/otf", "font/sfnt", "application/x-font-ttf",
                        "application/x-font-otf", "application/vnd.ms-opentype", "application/font-sfnt", "application/octet-stream"});
        try { a.startActivityForResult(i, EditorActivity.REQ_FONT); } catch (Exception ignored) { }
    }

    /** Copies a picked .ttf / .otf into the app and returns its path, or null if it isn't a readable font. */
    static String imported(Context c, Uri u) {
        String name = "Font";
        try (android.database.Cursor q = c.getContentResolver().query(u, new String[]{android.provider.OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            if (q != null && q.moveToFirst()) name = q.getString(0);
        } catch (Exception ignored) { }
        String lower = name.toLowerCase();
        if (!lower.endsWith(".ttf") && !lower.endsWith(".otf")) name = name + ".ttf";
        File out = new File(dir(c), name.replaceAll("[\\\\/:*?\"<>|]", "_"));
        try (InputStream in = c.getContentResolver().openInputStream(u); OutputStream o = new FileOutputStream(out)) {
            byte[] buf = new byte[16384]; int n;
            while ((n = in.read(buf)) > 0) o.write(buf, 0, n);
        } catch (Exception e) { out.delete(); return null; }
        try {
            Typeface t = Typeface.createFromFile(out);
            if (t == null || t == Typeface.DEFAULT) { out.delete(); return null; }
        } catch (Exception e) { out.delete(); return null; }
        EditorView.fonts.remove(out.getAbsolutePath());
        return out.getAbsolutePath();
    }
}
