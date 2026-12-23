package com.dtron.snippet;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipDescription;
import android.content.ClipboardManager;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Rect;
import android.net.Uri;
import android.os.Bundle;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.ViewGroup;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.util.LinkedHashMap;
import java.util.Map;

/** The picture editor: top bar (open, paste, save, share, undo/redo, zoom), tools under it, options row, colours on the right. */
public final class EditorActivity extends Activity implements EditorView.Listener {
    static final int REQ_OPEN = 1, REQ_SAVE_AS = 2, REQ_FONT = 3;
    // same colours as the Windows editor, plus a few more for the tall tablet column
    static final int[] COLORS = {0xFFF44336, 0xFFFF9900, 0xFFFFEB3B, 0xFF4CAF50, 0xFF2196F3, 0xFF9C27B0, 0xFFFFFFFF, 0xFF000000,
            0xFF00BCD4, 0xFFE91E63, 0xFF9E9E9E, 0xFF795548};

    EditorView ed;
    LinearLayout tools, options, colorCol;
    TextView zoomLabel, empty;
    View undoB, redoB;
    final Map<String, View> toolButtons = new LinkedHashMap<>();
    final Map<Integer, View> swatches = new LinkedHashMap<>();
    View customSw;
    TextView hexLabel, cropSize;
    Uri sourceUri;
    boolean saveJpg;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(Ui.HEADER);
        getWindow().setNavigationBarColor(Ui.BG);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Ui.BG);

        // ---- top bar ----
        LinearLayout top = row();
        top.setBackgroundColor(Ui.HEADER);
        top.setPadding(dp(8), dp(6), dp(8), dp(6));
        top.addView(Ui.iconButton(this, "folder", 44, "Open picture", v -> openPicker()));
        top.addView(Ui.iconButton(this, "paste", 44, "Paste image", v -> pasteFromClipboard()));
        top.addView(Ui.iconButton(this, "save", 44, "Save", v -> save(false)));
        top.addView(small("Save as", v -> save(true)));
        top.addView(Ui.iconButton(this, "copy", 44, "Copy picture", v -> copyPicture()));
        top.addView(Ui.iconButton(this, "share", 44, "Share", v -> share()));
        top.addView(gap(12));
        undoB = Ui.iconButton(this, "undo", 44, "Undo", v -> ed.undo());
        redoB = Ui.iconButton(this, "redo", 44, "Redo", v -> ed.redo());
        top.addView(undoB); top.addView(redoB);
        zoomLabel = Ui.label(this, "100%", 13, Ui.MUTED, true);
        zoomLabel.setGravity(Gravity.CENTER);
        zoomLabel.setPadding(dp(6), 0, dp(6), 0);
        zoomLabel.setOnClickListener(v -> ed.setZoom(1));      // tap the zoom to go back to 100%
        top.addView(zoomLabel, new LinearLayout.LayoutParams(dp(64), dp(44)));
        top.addView(Ui.iconButton(this, "full", 44, "Back to 100%", v -> ed.setZoom(1)));
        View fill = new View(this);
        top.addView(fill, new LinearLayout.LayoutParams(0, 1, 1));
        top.addView(Ui.iconButton(this, "x", 44, "Close", v -> onBackPressed()));
        root.addView(scrollRow(top));

        // ---- tools ----
        tools = row();
        tools.setPadding(dp(8), dp(4), dp(8), dp(4));
        tools.setBackgroundColor(Ui.PANEL);
        String[][] list = {{"select", "Select"}, {"crop", "Crop"}, {"pen", "Pen"}, {"hl", "Highlighter"}, {"arrow", "Arrow"}, {"box", "Box"},
                {"text", "Text"}, {"blur", "Blur"}, {"eraser", "Eraser"}, {"textscan", "Extract text"}};
        for (final String[] t : list) {
            final String id = "textscan".equals(t[0]) ? "extract" : t[0];
            LinearLayout cell = Ui.circleButton(this, t[0], t[1], 44, v -> setTool(id));
            cell.setPadding(dp(4), 0, dp(4), 0);
            toolButtons.put(id, cell.getChildAt(0));
            tools.addView(cell);
        }
        root.addView(scrollRow(tools));

        // ---- options ----
        options = row();
        options.setPadding(dp(12), dp(4), dp(12), dp(4));
        options.setMinimumHeight(dp(52));
        options.setBackgroundColor(Ui.BG);
        root.addView(scrollRow(options));

        // ---- canvas + colours ----
        LinearLayout middle = new LinearLayout(this);
        middle.setOrientation(LinearLayout.HORIZONTAL);
        FrameLayout canvas = new FrameLayout(this);
        ed = new EditorView(this);
        ed.listener = this;
        canvas.addView(ed);
        empty = Ui.label(this, "Open a picture, or paste one (Ctrl+V)", 16, Ui.MUTED, false);
        empty.setGravity(Gravity.CENTER);
        canvas.addView(empty, new FrameLayout.LayoutParams(-1, -1));
        middle.addView(canvas, new LinearLayout.LayoutParams(0, -1, 1));
        colorCol = new LinearLayout(this);
        colorCol.setOrientation(LinearLayout.VERTICAL);
        colorCol.setGravity(Gravity.CENTER_HORIZONTAL);
        colorCol.setPadding(dp(8), dp(10), dp(8), dp(10));
        colorCol.setBackgroundColor(Ui.PANEL);
        for (final int c : COLORS) {
            View sw = new View(this);
            sw.setOnClickListener(v -> setColor(c));
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(32), dp(32));
            lp.bottomMargin = dp(8);
            colorCol.addView(sw, lp);
            swatches.put(c, sw);
        }
        // your own colour (the last one you picked that isn't in the list)
        customSw = new View(this);
        customSw.setOnClickListener(v -> setColor(Store.num(this, "customColor", 0xFF26C6DA)));
        LinearLayout.LayoutParams cl = new LinearLayout.LayoutParams(dp(32), dp(32));
        cl.bottomMargin = dp(8);
        colorCol.addView(customSw, cl);
        // + : pick any colour
        View plus = new View(this);
        plus.setBackground(new RainbowRing());
        plus.setForeground(new Ui.IconDrawable("plus", Ui.TEXT, 0.5f));
        plus.setContentDescription("Pick any colour");
        if (android.os.Build.VERSION.SDK_INT >= 26) plus.setTooltipText("Pick any colour");
        plus.setOnClickListener(v -> openColorPicker());
        colorCol.addView(plus, new LinearLayout.LayoutParams(dp(32), dp(32)));
        View cline = new View(this);
        cline.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams ll = new LinearLayout.LayoutParams(dp(28), Math.max(1, dp(1)));
        ll.topMargin = dp(10); ll.bottomMargin = dp(10);
        colorCol.addView(cline, ll);
        hexLabel = Ui.label(this, "#000000", 11, Ui.TEXT, true);
        hexLabel.setGravity(Gravity.CENTER);
        hexLabel.setPadding(dp(4), dp(5), dp(4), dp(5));
        hexLabel.setBackground(Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(8)));
        hexLabel.setOnClickListener(v -> openColorPicker());
        colorCol.addView(hexLabel, new LinearLayout.LayoutParams(dp(64), -2));
        ScrollView cs = new ScrollView(this);
        cs.addView(colorCol);
        cs.setBackgroundColor(Ui.PANEL);
        middle.addView(cs, new LinearLayout.LayoutParams(-2, -1));
        root.addView(middle, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(root);

        ed.color = Store.num(this, "color", COLORS[0]);
        ed.width = Store.num(this, "width", 6);
        setTool(Store.str(this, "tool", "pen"));
        ed.textFont = Store.str(this, "font", "sans-serif");
        ed.arrowStyle = Store.str(this, "arrowStyle", "straight");
        setColor(ed.color);
        load(getIntent());
    }

    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); setIntent(i); load(i); }

    void load(Intent i) {
        Uri u = i.getData();
        if (u == null && Intent.ACTION_SEND.equals(i.getAction())) u = i.getParcelableExtra(Intent.EXTRA_STREAM);
        Bitmap bmp = null;
        if (u != null) bmp = Store.load(this, u);
        if (bmp == null && u == null && Store.shot != null) bmp = Store.shot;
        if (bmp == null && u == null && Store.shotUri != null) { u = Store.shotUri; bmp = Store.load(this, u); }
        if (bmp != null) show(bmp, u);
        else if (u != null) Toast.makeText(this, "Couldn't open that picture", Toast.LENGTH_SHORT).show();
        updateButtons();
    }

    void show(Bitmap b, Uri u) {
        if (!b.isMutable() || b.getConfig() != Bitmap.Config.ARGB_8888) b = b.copy(Bitmap.Config.ARGB_8888, false);
        ed.setPicture(b);
        sourceUri = u;
        empty.setVisibility(View.GONE);
        changed(); zoomed();
    }

    // ---------------- tools & options ----------------
    void setTool(String t) {
        if (!"crop".equals(t)) ed.cropDraft = null;
        ed.tool = t;
        if (!"select".equals(t) && ed.sel != null && !t.equals(ed.sel.kind)) ed.select(null);
        Store.setStr(this, "tool", t);
        for (Map.Entry<String, View> e : toolButtons.entrySet())
            e.getValue().setBackground(e.getKey().equals(t) ? Ui.round(Ui.ACCENT, dp(22)) : Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(22)));
        buildOptions();
        ed.invalidate();
    }

    void setColor(int c) {
        ed.color = c;
        Store.setNum(this, "color", c);
        boolean inList = false;
        for (int k : COLORS) if (k == c) inList = true;
        if (!inList) Store.setNum(this, "customColor", c);
        showColor(c);
        ed.changeSel(m -> m.color = c);
    }

    /** Ring the chosen swatch and show its hex code. */
    void showColor(int c) {
        for (Map.Entry<Integer, View> e : swatches.entrySet()) {
            android.graphics.drawable.GradientDrawable g = Ui.round(e.getKey(), dp(16));
            if (e.getKey() == c) g.setStroke(dp(3), Ui.ACCENT); else g.setStroke(dp(1), Ui.LINE);
            e.getValue().setBackground(g);
        }
        if (customSw != null) {
            int cc = Store.num(this, "customColor", 0xFF26C6DA);
            android.graphics.drawable.GradientDrawable g = Ui.round(cc, dp(8));
            g.setStroke(cc == c && !swatches.containsKey(c) ? dp(3) : dp(1), cc == c && !swatches.containsKey(c) ? Ui.ACCENT : Ui.LINE);
            customSw.setBackground(g);
            customSw.setContentDescription("Your colour " + Ui.hex(cc));
        }
        if (hexLabel != null) hexLabel.setText(Ui.hex(c));
    }

    /** Pick any colour: hue / shade picker with a hex code box (like the Windows colour picker). */
    void openColorPicker() {
        ColorPicker.show(this, ed.sel != null && !"image".equals(ed.sel.kind) ? ed.sel.color : ed.color, this::setColor);
    }

    /** Rainbow ring for the + colour button. */
    final class RainbowRing extends android.graphics.drawable.Drawable {
        @Override public void draw(android.graphics.Canvas c) {
            android.graphics.Rect r = getBounds();
            android.graphics.Paint p = new android.graphics.Paint(android.graphics.Paint.ANTI_ALIAS_FLAG);
            p.setStyle(android.graphics.Paint.Style.STROKE);
            p.setStrokeWidth(dp(3));
            p.setShader(new android.graphics.SweepGradient(r.exactCenterX(), r.exactCenterY(),
                    new int[]{0xFFFF0000, 0xFFFFFF00, 0xFF00FF00, 0xFF00FFFF, 0xFF0000FF, 0xFFFF00FF, 0xFFFF0000}, null));
            float rad = Math.min(r.width(), r.height()) / 2f - dp(2);
            c.drawCircle(r.exactCenterX(), r.exactCenterY(), rad, p);
        }
        @Override public void setAlpha(int a) { }
        @Override public void setColorFilter(android.graphics.ColorFilter f) { }
        @Override public int getOpacity() { return android.graphics.PixelFormat.TRANSLUCENT; }
    }

    /** The options row shows what the current tool (or the selected mark) can change — the same groups as Windows. */
    void buildOptions() {
        options.removeAllViews();
        cropSize = null;
        EditorView.Mark s = ed.sel;
        String k = s != null ? s.kind : ed.tool;
        switch (k) {
            case "crop": {
                final String[] names = {"Free", "Original", "1:1", "4:3", "16:9", "9:16"};
                String cur = Store.str(this, "aspect", "Free");
                for (final String n : names) {
                    options.addView(chip(n, n.equals(cur), v -> {
                        Store.setStr(this, "aspect", n);
                        ed.setAspect(aspectOf(n));
                        buildOptions(); zoomed();
                    }));
                }
                options.addView(sep());
                cropSize = Ui.label(this, "", 13, Ui.MUTED, false);
                cropSize.setMinWidth(dp(96));
                options.addView(cropSize);
                options.addView(gap(8));
                options.addView(Ui.pill(this, "Apply crop", true, v -> { ed.applyCrop(); setTool("pen"); }));
                options.addView(gap(8));
                options.addView(Ui.pill(this, "Reset", false, v -> {
                    if (ed.img != null && (ed.crop.width() != ed.img.getWidth() || ed.crop.height() != ed.img.getHeight())) {
                        ed.push(); ed.crop = new Rect(0, 0, ed.img.getWidth(), ed.img.getHeight());
                    }
                    ed.cropDraft = null; ed.zoom = 1;
                    Store.setStr(this, "aspect", "Free"); ed.aspect = 0;
                    ed.layoutView(); ed.invalidate(); buildOptions(); zoomed();
                }));
                ed.aspect = aspectOf(cur);
                zoomed();
                return;
            }
            case "extract":
                options.addView(hint("Drag a box around the text to read it"));
                options.addView(gap(12));
                options.addView(Ui.pill(this, "Read all", true, v -> extract(new Rect(0, 0, ed.crop.width(), ed.crop.height()))));
                return;
            case "eraser":
                options.addView(hint("Tap or drag over a mark to erase it"));
                options.addView(sep());
                options.addView(iconPill("eraser", "Clear all", v -> {
                    if (ed.marks.isEmpty()) return;
                    new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                            .setTitle("Remove every mark?")
                            .setMessage("You can still Undo this.")
                            .setPositiveButton("Clear all", (d, w) -> ed.clearAll())
                            .setNegativeButton("Cancel", null).show();
                }));
                return;
            case "select": options.addView(hint(s == null ? "Tap a mark to select it — drag to move, handles to resize" : "")); break;
            case "image":
                options.addView(hint("Drag to move · corners resize · top handle turns it"));
                options.addView(gap(8));
                options.addView(Ui.pill(this, "Straighten", false, v -> { if (ed.sel != null) { ed.push(); ed.sel.angle = 0; ed.invalidate(); } }));
                break;
            case "pen": case "arrow": case "box":
                options.addView(hint("pen".equals(k) ? "Size" : "Thickness"));
                options.addView(slider(1, "pen".equals(k) ? 40 : 30, s != null ? Math.round(s.width * ed.fit) : Math.round(ed.width), v -> {
                    ed.width = v; Store.setNum(this, "width", v);
                    ed.changeSel(m -> m.width = v / ed.fit);
                }));
                break;
            case "hl":
                options.addView(hint("Size"));
                options.addView(slider(6, 80, s != null ? Math.round(s.width * ed.fit) : Math.max(6, Math.round(ed.width)), v -> {
                    ed.width = v; Store.setNum(this, "width", v);
                    ed.changeSel(m -> m.width = v / ed.fit);
                }));
                options.addView(hint("Opacity"));
                options.addView(slider(10, 90, Math.round((s != null ? s.opacity : ed.hlOpacity) * 100), v -> { ed.hlOpacity = v / 100f; ed.changeSel(m -> m.opacity = v / 100f); }));
                break;
            case "blur":
                styles(new String[][]{{"pixel", "Pixelate"}, {"soft", "Blur"}}, s != null ? s.style : ed.blurStyle, v -> { ed.blurStyle = v; ed.changeSel(m -> m.style = v); });
                options.addView(sep());
                options.addView(hint("Strength"));
                options.addView(slider(2, 60, s != null ? Math.round(s.width * ed.fit) : Math.max(2, Math.round(ed.width)), v -> {
                    ed.width = v; Store.setNum(this, "width", v);
                    ed.changeSel(m -> m.width = v / ed.fit);
                }));
                options.addView(sep());
                options.addView(hint("Drag over anything private"));
                break;
            case "text":
                textOptions(s);
                break;
        }
        if ("arrow".equals(k)) arrowOptions(s);
        if ("box".equals(k)) {
            options.addView(sep());
            styles(new String[][]{{"outline", "Outline"}, {"tint", "Tint"}, {"filled", "Filled"}}, s != null ? s.style : ed.boxStyle, v -> { ed.boxStyle = v; ed.changeSel(m -> m.style = v); });
            options.addView(sep());
            final boolean rnd = s != null ? s.round : ed.boxRound;
            options.addView(chip("Square", !rnd, v -> { ed.boxRound = false; ed.changeSel(m -> m.round = false); buildOptions(); }));
            options.addView(chip("Round", rnd, v -> { ed.boxRound = true; ed.changeSel(m -> m.round = true); buildOptions(); }));
        }
        if (s != null) {
            options.addView(sep());
            if ("text".equals(s.kind)) { options.addView(Ui.pill(this, "Edit text", false, v -> textAt(ed.sel.a, ed.sel))); options.addView(gap(8)); }
            options.addView(Ui.pill(this, "Delete", false, v -> ed.deleteSel()));
        }
    }

    float aspectOf(String n) {
        switch (n) {
            case "1:1": return 1f;
            case "4:3": return 4f / 3f;
            case "16:9": return 16f / 9f;
            case "9:16": return 9f / 16f;
            case "Original": return ed.img == null ? 0f : ed.img.getWidth() / (float) ed.img.getHeight();
            default: return 0f;
        }
    }

    // ---- Arrow tab: thickness · style (20 styles) · rotate 90/180/270/360 · flip horizontal / vertical ----
    void arrowOptions(EditorView.Mark s) {
        options.addView(sep());
        final String cur = s != null ? s.style : ed.arrowStyle;
        LinearLayout st = row();
        st.setPadding(dp(12), 0, dp(6), 0);
        st.setBackground(Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(20)));
        st.addView(Ui.label(this, "Style", 12, Ui.MUTED, false));
        View pv = new View(this);
        pv.setBackground(ArrowArt.preview(cur, Ui.TEXT));
        LinearLayout.LayoutParams pl = new LinearLayout.LayoutParams(dp(70), dp(34));
        pl.leftMargin = dp(8);
        st.addView(pv, pl);
        TextView nm = Ui.label(this, ArrowArt.get(cur).name, 13, Ui.TEXT, false);
        nm.setPadding(dp(6), 0, dp(4), 0);
        st.addView(nm);
        View ch = new View(this);
        ch.setForeground(new Ui.IconDrawable("chevron", Ui.TEXT, 0.7f));
        st.addView(ch, new LinearLayout.LayoutParams(dp(22), dp(22)));
        st.setOnClickListener(v -> openArrowStyles(cur));
        st.setContentDescription("Arrow style — choose from 20 straight, curved, wavy and special arrows");
        options.addView(st, new LinearLayout.LayoutParams(-2, dp(40)));
        options.addView(sep());
        EditorView.Mark t = ed.targetArrow();
        final String ft = " (works on the selected arrow, or the last one drawn)";
        int[] degs = {90, 180, 270, 360};
        for (final int d : degs) {
            boolean on = t != null && t.rotation % 360 == d % 360;
            options.addView(sideBtn("rot" + d, d == 360 ? "Rotate 360° — back the way you drew it" + ft : "Rotate " + d + "° clockwise" + ft, t != null, on, v -> {
                if (!ed.rotateArrow(d)) toast("Draw an arrow first, then rotate it"); else buildOptions();
            }));
        }
        options.addView(sep());
        options.addView(sideBtn("fliph", "Flip horizontal" + ft, t != null, false, v -> { if (!ed.mirrorArrow(true)) toast("Draw an arrow first, then flip it"); else buildOptions(); }));
        options.addView(sideBtn("flipv", "Flip vertical" + ft, t != null, false, v -> { if (!ed.mirrorArrow(false)) toast("Draw an arrow first, then flip it"); else buildOptions(); }));
    }

    View sideBtn(String icon, String tip, boolean enabled, boolean on, View.OnClickListener c) {
        View b = new View(this);
        b.setBackground(on ? Ui.round(0x33FF9900, dp(10)) : Ui.pressable(0, Ui.HOVER, dp(10)));
        b.setForeground(new Ui.IconDrawable(icon, !enabled ? Ui.MUTED : on ? Ui.ACCENT : Ui.TEXT, 0.62f));
        b.setAlpha(enabled ? 1f : 0.45f);
        b.setContentDescription(tip);
        if (android.os.Build.VERSION.SDK_INT >= 26) b.setTooltipText(tip);
        b.setOnClickListener(c);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(42), dp(42));
        lp.leftMargin = dp(2); lp.rightMargin = dp(2);
        b.setLayoutParams(lp);
        return b;
    }

    /** The 20 arrow styles in four groups, each drawn as a little preview. */
    void openArrowStyles(String current) {
        final AlertDialog[] dlg = new AlertDialog[1];
        LinearLayout list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(dp(16), dp(4), dp(16), dp(8));
        for (String g : ArrowArt.GROUPS) {
            TextView gt = Ui.label(this, g, 12, Ui.MUTED, true);
            gt.setPadding(dp(4), dp(10), 0, dp(6));
            list.addView(gt);
            LinearLayout r = row();
            for (final ArrowArt.Style st : ArrowArt.ALL) {
                if (!st.group.equals(g)) continue;
                boolean sel = st.id.equals(current);
                LinearLayout cell = new LinearLayout(this);
                cell.setOrientation(LinearLayout.VERTICAL);
                cell.setGravity(Gravity.CENTER_HORIZONTAL);
                cell.setPadding(dp(4), dp(6), dp(4), dp(6));
                android.graphics.drawable.GradientDrawable bg = Ui.round(sel ? 0x33FF9900 : Ui.CIRCLE, dp(10));
                if (sel) bg.setStroke(dp(2), Ui.ACCENT);
                cell.setBackground(bg);
                View pv = new View(this);
                pv.setBackground(ArrowArt.preview(st.id, sel ? Ui.ACCENT : Ui.TEXT));
                cell.addView(pv, new LinearLayout.LayoutParams(dp(86), dp(46)));
                TextView n = Ui.label(this, st.name, 11, sel ? Ui.ACCENT : Ui.MUTED, false);
                n.setGravity(Gravity.CENTER);
                n.setSingleLine(true);
                cell.addView(n, new LinearLayout.LayoutParams(dp(96), -2));
                cell.setOnClickListener(v -> {
                    ed.arrowStyle = st.id;
                    Store.setStr(this, "arrowStyle", st.id);
                    if (ed.sel != null && "arrow".equals(ed.sel.kind)) ed.changeSel(m -> m.style = st.id);
                    if (dlg[0] != null) dlg[0].dismiss();
                    buildOptions();
                });
                LinearLayout.LayoutParams cl = new LinearLayout.LayoutParams(-2, -2);
                cl.rightMargin = dp(8);
                r.addView(cell, cl);
            }
            HorizontalScrollView hs = new HorizontalScrollView(this);
            hs.setHorizontalScrollBarEnabled(false);
            hs.addView(r);
            list.addView(hs);
        }
        ScrollView sv = new ScrollView(this);
        sv.addView(list);
        dlg[0] = new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Arrow style")
                .setView(sv)
                .setNegativeButton("Close", null)
                .show();
    }

    // ---- Text tab: font · size − / + · B I U S · shadow ----
    void textOptions(EditorView.Mark s) {
        final String font = s != null ? s.font : ed.textFont;
        LinearLayout fb = row();
        fb.setPadding(dp(14), 0, dp(8), 0);
        fb.setBackground(Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(20)));
        TextView fn = Ui.label(this, Fonts.name(font), 14, Ui.TEXT, false);
        fn.setTypeface(Fonts.typeface(font));
        fn.setSingleLine(true);
        fn.setMinWidth(dp(120));
        fb.addView(fn);
        View ch = new View(this);
        ch.setForeground(new Ui.IconDrawable("chevron", Ui.TEXT, 0.7f));
        fb.addView(ch, new LinearLayout.LayoutParams(dp(22), dp(22)));
        fb.setOnClickListener(v -> Fonts.pick(this, font, f -> {
            ed.textFont = f; Store.setStr(this, "font", f);
            ed.changeSel(m -> m.font = f);
            buildOptions();
        }));
        fb.setContentDescription("Font — tap to choose");
        options.addView(fb, new LinearLayout.LayoutParams(-2, dp(40)));
        options.addView(gap(8));
        // size − value +
        final int size = Math.round(s != null ? s.size * ed.fit : ed.textSize);
        LinearLayout sz = row();
        sz.setBackground(Ui.round(Ui.CIRCLE, dp(20)));
        View minus = new View(this);
        minus.setBackground(Ui.pressable(0, Ui.HOVER, dp(20)));
        minus.setForeground(new Ui.IconDrawable("minus", Ui.TEXT, 0.5f));
        minus.setContentDescription("Smaller");
        minus.setOnClickListener(v -> stepFont(-1));
        sz.addView(minus, new LinearLayout.LayoutParams(dp(38), dp(40)));
        TextView val = Ui.label(this, String.valueOf(size), 14, Ui.TEXT, true);
        val.setGravity(Gravity.CENTER);
        sz.addView(val, new LinearLayout.LayoutParams(dp(42), -2));
        View plus = new View(this);
        plus.setBackground(Ui.pressable(0, Ui.HOVER, dp(20)));
        plus.setForeground(new Ui.IconDrawable("plus", Ui.TEXT, 0.5f));
        plus.setContentDescription("Bigger");
        plus.setOnClickListener(v -> stepFont(1));
        sz.addView(plus, new LinearLayout.LayoutParams(dp(38), dp(40)));
        options.addView(sz);
        options.addView(gap(8));
        // B I U S
        styleBtn("B", "Bold", s != null ? s.bold : ed.textBold, on -> { ed.textBold = on; ed.changeSel(m -> m.bold = on); });
        styleBtn("I", "Italic", s != null ? s.italic : ed.textItalic, on -> { ed.textItalic = on; ed.changeSel(m -> m.italic = on); });
        styleBtn("U", "Underline", s != null ? s.underline : ed.textUnderline, on -> { ed.textUnderline = on; ed.changeSel(m -> m.underline = on); });
        styleBtn("S", "Strikethrough", s != null ? s.strike : ed.textStrike, on -> { ed.textStrike = on; ed.changeSel(m -> m.strike = on); });
        options.addView(sep());
        final boolean sh = s != null ? s.shadow : ed.textShadow;
        options.addView(chip("No shadow", !sh, v -> { ed.textShadow = false; ed.changeSel(m -> m.shadow = false); buildOptions(); }));
        options.addView(chip("Shadow", sh, v -> { ed.textShadow = true; ed.changeSel(m -> m.shadow = true); buildOptions(); }));
        options.addView(sep());
        options.addView(iconPill("folder", "Import Font", v -> Fonts.importFont(this)));
    }

    /** − / + font size steps (like Windows): small steps for small text, bigger ones as it grows. */
    void stepFont(int dir) {
        int cur = Math.round(ed.sel != null && "text".equals(ed.sel.kind) ? ed.sel.size * ed.fit : ed.textSize);
        int[] steps = {8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 96, 112, 128, 144, 160, 200};
        int next = cur;
        if (dir > 0) { for (int v : steps) if (v > cur) { next = v; break; } if (next == cur) next = cur + 20; }
        else { for (int i = steps.length - 1; i >= 0; i--) if (steps[i] < cur) { next = steps[i]; break; } if (next == cur) next = Math.max(6, cur - 2); }
        final int n = next;
        ed.textSize = n;
        ed.changeSel(m -> m.size = n / ed.fit);
        buildOptions();
    }

    void styleBtn(final String letter, String tip, boolean on, final BoolSet set) {
        final boolean[] st = {on};
        final TextView b = Ui.label(this, letter, 16, on ? 0xFF111111 : Ui.TEXT, true);
        b.setGravity(Gravity.CENTER);
        if ("I".equals(letter)) b.setTypeface(android.graphics.Typeface.create(android.graphics.Typeface.SERIF, android.graphics.Typeface.BOLD_ITALIC));
        if ("U".equals(letter)) b.setPaintFlags(b.getPaintFlags() | android.graphics.Paint.UNDERLINE_TEXT_FLAG);
        if ("S".equals(letter)) b.setPaintFlags(b.getPaintFlags() | android.graphics.Paint.STRIKE_THRU_TEXT_FLAG);
        b.setBackground(on ? Ui.pressable(Ui.ACCENT, 0xFFFFB13D, dp(10)) : Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(10)));
        b.setContentDescription(tip);
        if (android.os.Build.VERSION.SDK_INT >= 26) b.setTooltipText(tip);
        b.setOnClickListener(v -> {
            st[0] = !st[0];
            b.setBackground(st[0] ? Ui.pressable(Ui.ACCENT, 0xFFFFB13D, dp(10)) : Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(10)));
            b.setTextColor(st[0] ? 0xFF111111 : Ui.TEXT);
            set.set(st[0]);
        });
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(40), dp(40));
        lp.leftMargin = dp(3); lp.rightMargin = dp(3);
        options.addView(b, lp);
    }

    TextView chip(String t, boolean on, View.OnClickListener c) {
        TextView p = Ui.pill(this, t, on, c);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-2, -2);
        lp.leftMargin = dp(3); lp.rightMargin = dp(3);
        p.setLayoutParams(lp);
        return p;
    }

    View iconPill(String icon, String text, View.OnClickListener c) {
        LinearLayout l = row();
        l.setPadding(dp(12), 0, dp(16), 0);
        l.setBackground(Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(20)));
        View i = new View(this);
        i.setForeground(new Ui.IconDrawable(icon, Ui.TEXT, 0.85f));
        l.addView(i, new LinearLayout.LayoutParams(dp(20), dp(20)));
        TextView t = Ui.label(this, text, 13, Ui.TEXT, true);
        t.setPadding(dp(8), 0, 0, 0);
        l.addView(t);
        l.setOnClickListener(c);
        l.setLayoutParams(new LinearLayout.LayoutParams(-2, dp(40)));
        return l;
    }

    View sep() {
        View v = new View(this);
        v.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(Math.max(1, dp(1)), dp(26));
        lp.leftMargin = dp(12); lp.rightMargin = dp(12);
        v.setLayoutParams(lp);
        return v;
    }

    void toast(String t) { Toast.makeText(this, t, Toast.LENGTH_SHORT).show(); }

    interface IntSet { void set(int v); }
    interface BoolSet { void set(boolean v); }
    interface StrSet { void set(String v); }

    View slider(int min, int max, int value, final IntSet set) {
        SeekBar sb = new SeekBar(this);
        sb.setMax(max - min);
        sb.setProgress(Math.max(0, Math.min(max - min, value - min)));
        final TextView num = Ui.label(this, String.valueOf(value), 13, Ui.TEXT, true);
        sb.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar s, int p, boolean user) { num.setText(String.valueOf(p + min)); }
            @Override public void onStartTrackingTouch(SeekBar s) { }
            @Override public void onStopTrackingTouch(SeekBar s) { set.set(s.getProgress() + min); }   // one undo step per drag
        });
        LinearLayout l = row();
        l.addView(sb, new LinearLayout.LayoutParams(dp(170), -2));
        l.addView(num, new LinearLayout.LayoutParams(dp(36), -2));
        return l;
    }

    View toggle(String t, boolean on, final BoolSet set) {
        final boolean[] st = {on};
        final TextView v = Ui.pill(this, t, on, null);
        v.setOnClickListener(x -> {
            st[0] = !st[0];
            v.setBackground(st[0] ? Ui.pressable(Ui.ACCENT, 0xFFFFB13D, dp(20)) : Ui.pressable(Ui.CIRCLE, Ui.HOVER, dp(20)));
            v.setTextColor(st[0] ? 0xFF111111 : Ui.TEXT);
            set.set(st[0]);
        });
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-2, -2);
        lp.leftMargin = dp(8);
        v.setLayoutParams(lp);
        return v;
    }

    void styles(String[][] names, String current, final StrSet set) {
        for (final String[] n : names) options.addView(chip(n[1], n[0].equals(current), v -> { set.set(n[0]); buildOptions(); }));
    }

    // ---------------- EditorView.Listener ----------------
    @Override public void changed() { updateButtons(); }

    @Override public void selected(EditorView.Mark m) {
        if (m != null && !"image".equals(m.kind)) {
            ed.color = m.color;
            showColor(m.color);
            if ("text".equals(m.kind)) {
                ed.textFont = m.font; ed.textBold = m.bold; ed.textItalic = m.italic; ed.textUnderline = m.underline; ed.textStrike = m.strike; ed.textShadow = m.shadow;
            }
        }
        buildOptions();
    }

    @Override public void zoomed() {
        zoomLabel.setText(Math.round(ed.zoom * 100) + "%");
        if (cropSize != null && "crop".equals(ed.tool)) {
            android.graphics.RectF r = ed.cropDraft != null ? ed.cropDraft : new android.graphics.RectF(ed.crop);
            cropSize.setText(Math.round(Math.abs(r.width())) + " × " + Math.round(Math.abs(r.height())));
        }
    }

    @Override public void textAt(final android.graphics.PointF p, final EditorView.Mark existing) {
        final EditText e = new EditText(this);
        e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
        e.setTextColor(Ui.TEXT);
        e.setTextSize(TypedValue.COMPLEX_UNIT_SP, 18);
        if (existing != null) { e.setText(existing.text); e.setSelection(existing.text.length()); }
        FrameLayout w = new FrameLayout(this);
        w.setPadding(dp(20), dp(8), dp(20), 0);
        w.addView(e);
        new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle(existing != null ? "Edit text" : "Add text")
                .setView(w)
                .setPositiveButton("OK", (d, x) -> {
                    String t = e.getText().toString();
                    if (existing != null) {
                        if (t.trim().length() == 0) { ed.sel = existing; ed.deleteSel(); return; }
                        ed.sel = existing; ed.changeSel(m -> m.text = t);
                    } else if (t.trim().length() > 0) {
                        EditorView.Mark m = ed.newMark("text");
                        m.text = t; m.a = new android.graphics.PointF(p.x, p.y);
                        ed.push(); ed.marks.add(m); ed.select(m);
                    }
                    ed.invalidate();
                })
                .setNegativeButton("Cancel", null)
                .show();
        e.requestFocus();
        getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_STATE_VISIBLE);
    }

    @Override public void extract(Rect r) {
        if (ed.img == null) return;
        Bitmap all = ed.render();
        Bitmap part = Ocr.crop(all, r);
        if (part == null) return;
        Toast.makeText(this, "Reading the text…", Toast.LENGTH_SHORT).show();
        Ocr.read(part, new Ocr.Done() {
            @Override public void text(String text, int lines) { SnipActivity.showText(EditorActivity.this, text); }
            @Override public void failed(String why) { Toast.makeText(EditorActivity.this, why, Toast.LENGTH_LONG).show(); }
        });
    }

    void updateButtons() {
        if (undoB == null) return;
        undoB.setAlpha(ed.undo.isEmpty() ? 0.35f : 1f);
        redoB.setAlpha(ed.redo.isEmpty() ? 0.35f : 1f);
    }

    // ---------------- open / paste ----------------
    void openPicker() {
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("image/*");
        try { startActivityForResult(i, REQ_OPEN); } catch (Exception e) { Toast.makeText(this, "No file picker found", Toast.LENGTH_SHORT).show(); }
    }

    /** Paste a copied image (e.g. "Copy image" in Chrome): A adds it on top, B opens it as a new picture. */
    void pasteFromClipboard() {
        ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        ClipData clip = cm.getPrimaryClip();
        Bitmap b = null;
        if (clip != null)
            for (int i = 0; i < clip.getItemCount() && b == null; i++) {
                ClipData.Item it = clip.getItemAt(i);
                if (it.getUri() != null) b = Store.load(this, it.getUri());
                if (b == null && it.getText() != null) b = dataUrl(it.getText().toString());
                if (b == null && it.getHtmlText() != null) b = dataUrl(it.getHtmlText());
            }
        if (b == null) { Toast.makeText(this, "There's no picture on the clipboard", Toast.LENGTH_SHORT).show(); return; }
        if (ed.img == null) { show(b, null); return; }
        final Bitmap pic = b.copy(Bitmap.Config.ARGB_8888, false);
        new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Paste image")
                .setItems(new CharSequence[]{"A   Add on top of this picture", "B   Open as a new picture"}, (d, w) -> {
                    if (w == 0) { setTool("select"); ed.addPicture(pic); }
                    else confirmDiscard(() -> show(pic, null));
                })
                .setNegativeButton("Cancel", null)
                .show();
    }

    static Bitmap dataUrl(String s) {
        java.util.regex.Matcher m = java.util.regex.Pattern.compile("data:image/[a-zA-Z+]+;base64,([A-Za-z0-9+/=\\s]+)").matcher(s);
        if (!m.find()) return null;
        try {
            byte[] bytes = android.util.Base64.decode(m.group(1), android.util.Base64.DEFAULT);
            return android.graphics.BitmapFactory.decodeByteArray(bytes, 0, bytes.length);
        } catch (Exception e) { return null; }
    }

    @Override public boolean onKeyDown(int code, KeyEvent e) {
        if (e.isCtrlPressed()) {   // keyboards on tablets
            switch (code) {
                case KeyEvent.KEYCODE_V: pasteFromClipboard(); return true;
                case KeyEvent.KEYCODE_Z: if (e.isShiftPressed()) ed.redo(); else ed.undo(); return true;
                case KeyEvent.KEYCODE_Y: ed.redo(); return true;
                case KeyEvent.KEYCODE_S: save(e.isShiftPressed()); return true;
                case KeyEvent.KEYCODE_C: copyPicture(); return true;
                case KeyEvent.KEYCODE_O: openPicker(); return true;
                case KeyEvent.KEYCODE_0: ed.setZoom(1); return true;
            }
        }
        if (code == KeyEvent.KEYCODE_FORWARD_DEL && ed.sel != null) { ed.deleteSel(); return true; }
        return super.onKeyDown(code, e);
    }

    // ---------------- save / share ----------------
    void save(boolean as) {
        if (ed.img == null) return;
        if (as) {
            // like Windows "Save as": choose the format, then the folder and file name
            new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                    .setTitle("Save as")
                    .setItems(new CharSequence[]{"PNG — best quality", "JPG — smaller file"}, (d, w) -> {
                        saveJpg = w == 1;
                        Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(saveJpg ? "image/jpeg" : "image/png")
                                .putExtra(Intent.EXTRA_TITLE, "Snip " + Store.stamp() + (saveJpg ? ".jpg" : ".png"));
                        try { startActivityForResult(i, REQ_SAVE_AS); } catch (Exception e) { save(false); }
                    })
                    .setNegativeButton("Cancel", null)
                    .show();
            return;
        }
        Uri u = Store.savePicture(this, ed.render(), "Snip " + Store.stamp());
        if (u != null) { ed.dirty = false; Toast.makeText(this, "Saved to Pictures › " + Store.FOLDER, Toast.LENGTH_SHORT).show(); }
        else Toast.makeText(this, "Couldn't save the picture", Toast.LENGTH_LONG).show();
    }

    void copyPicture() {
        File f = shareFile();
        if (f == null) return;
        ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        cm.setPrimaryClip(ClipData.newUri(getContentResolver(), "Snip", FileShare.uriFor(f)));
        Toast.makeText(this, "Picture copied", Toast.LENGTH_SHORT).show();
    }

    void share() {
        File f = shareFile();
        if (f == null) return;
        Intent s = new Intent(Intent.ACTION_SEND).setType("image/png").putExtra(Intent.EXTRA_STREAM, FileShare.uriFor(f))
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        startActivity(Intent.createChooser(s, "Share picture"));
    }

    File shareFile() {
        if (ed.img == null) return null;
        try {
            File f = new File(FileShare.dir(this), "Snip " + Store.stamp() + ".png");
            OutputStream o = new FileOutputStream(f);
            ed.render().compress(Bitmap.CompressFormat.PNG, 100, o);
            o.close();
            return f;
        } catch (Exception e) { Toast.makeText(this, "Couldn't prepare the picture", Toast.LENGTH_SHORT).show(); return null; }
    }

    @Override protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (res != RESULT_OK || data == null || data.getData() == null) return;
        final Uri u = data.getData();
        if (req == REQ_FONT) {
            String f = Fonts.imported(this, u);
            if (f == null) { toast("That isn't a font file Android can read (.ttf or .otf)"); return; }
            ed.textFont = f; Store.setStr(this, "font", f);
            ed.changeSel(m -> m.font = f);
            toast("Imported " + Fonts.name(f));
            buildOptions();
            return;
        }
        if (req == REQ_OPEN) {
            final Bitmap b = Store.load(this, u);
            if (b == null) { Toast.makeText(this, "Couldn't open that picture", Toast.LENGTH_SHORT).show(); return; }
            confirmDiscard(() -> show(b, u));
        } else if (req == REQ_SAVE_AS) {
            try {
                OutputStream o = getContentResolver().openOutputStream(u);
                Bitmap out = ed.render();
                if (saveJpg) {   // JPG has no see-through parts: put it on white
                    Bitmap w = Bitmap.createBitmap(out.getWidth(), out.getHeight(), Bitmap.Config.ARGB_8888);
                    android.graphics.Canvas cv = new android.graphics.Canvas(w);
                    cv.drawColor(0xFFFFFFFF);
                    cv.drawBitmap(out, 0, 0, null);
                    w.compress(Bitmap.CompressFormat.JPEG, 92, o);
                } else out.compress(Bitmap.CompressFormat.PNG, 100, o);
                o.close();
                ed.dirty = false;
                copyPicture();   // like Windows: a saved snip is also on the clipboard
                Toast.makeText(this, "Saved — also copied to the clipboard", Toast.LENGTH_SHORT).show();
            } catch (Exception e) { Toast.makeText(this, "Couldn't save there", Toast.LENGTH_LONG).show(); }
        }
    }

    void confirmDiscard(final Runnable then) {
        if (ed.img == null || !ed.dirty) { then.run(); return; }
        new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Save your changes?")
                .setPositiveButton("Save", (d, w) -> { save(false); then.run(); })
                .setNegativeButton("Don't save", (d, w) -> then.run())
                .setNeutralButton("Cancel", null)
                .show();
    }

    @Override public void onBackPressed() { confirmDiscard(this::finish); }

    // ---------------- little layout helpers ----------------
    int dp(float v) { return Ui.dp(this, v); }
    LinearLayout row() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.HORIZONTAL); l.setGravity(Gravity.CENTER_VERTICAL); return l; }
    View gap(int w) { View v = new View(this); v.setLayoutParams(new LinearLayout.LayoutParams(dp(w), 1)); return v; }
    TextView hint(String t) { TextView v = Ui.label(this, t, 13, Ui.MUTED, false); v.setPadding(0, 0, dp(8), 0); return v; }
    TextView small(String t, View.OnClickListener c) {
        TextView v = Ui.label(this, t, 13, Ui.TEXT, true);
        v.setGravity(Gravity.CENTER);
        v.setPadding(dp(10), 0, dp(10), 0);
        v.setBackground(Ui.pressable(0, Ui.HOVER, dp(18)));
        v.setOnClickListener(c);
        v.setLayoutParams(new LinearLayout.LayoutParams(-2, dp(40)));
        return v;
    }
    View scrollRow(LinearLayout l) {
        HorizontalScrollView h = new HorizontalScrollView(this);
        h.setHorizontalScrollBarEnabled(false);
        h.setFillViewport(true);
        h.setBackground(l.getBackground());
        h.addView(l, new ViewGroup.LayoutParams(-2, -2));
        return h;
    }
}
