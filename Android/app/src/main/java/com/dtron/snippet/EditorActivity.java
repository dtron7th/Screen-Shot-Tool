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
    static final int REQ_OPEN = 1, REQ_SAVE_AS = 2;
    static final int[] COLORS = {0xFFF44336, 0xFFFF9800, 0xFFFFEB3B, 0xFF4CAF50, 0xFF00BCD4, 0xFF2196F3, 0xFF9C27B0, 0xFFE91E63,
            0xFFFFFFFF, 0xFF9E9E9E, 0xFF000000, 0xFF795548};

    EditorView ed;
    LinearLayout tools, options, colorCol;
    TextView zoomLabel, empty;
    View undoB, redoB;
    final Map<String, View> toolButtons = new LinkedHashMap<>();
    final Map<Integer, View> swatches = new LinkedHashMap<>();
    Uri sourceUri;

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
            sw.setBackground(Ui.round(c, dp(16)));
            sw.setOnClickListener(v -> setColor(c));
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(32), dp(32));
            lp.bottomMargin = dp(8);
            colorCol.addView(sw, lp);
            swatches.put(c, sw);
        }
        ScrollView cs = new ScrollView(this);
        cs.addView(colorCol);
        cs.setBackgroundColor(Ui.PANEL);
        middle.addView(cs, new LinearLayout.LayoutParams(-2, -1));
        root.addView(middle, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(root);

        ed.color = Store.num(this, "color", COLORS[0]);
        ed.width = Store.num(this, "width", 6);
        setTool(Store.str(this, "tool", "pen"));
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
        for (Map.Entry<Integer, View> e : swatches.entrySet()) {
            android.graphics.drawable.GradientDrawable g = Ui.round(e.getKey(), dp(16));
            if (e.getKey() == c) g.setStroke(dp(3), Ui.ACCENT); else g.setStroke(dp(1), Ui.LINE);
            e.getValue().setBackground(g);
        }
        ed.changeSel(m -> m.color = c);
    }

    /** The options row shows what the current tool (or the selected mark) can change. */
    void buildOptions() {
        options.removeAllViews();
        EditorView.Mark s = ed.sel;
        String k = s != null ? s.kind : ed.tool;
        switch (k) {
            case "crop":
                options.addView(hint("Drag the corners or edges, or draw a new area"));
                options.addView(gap(12));
                options.addView(Ui.pill(this, "Apply crop", true, v -> { ed.applyCrop(); setTool("pen"); }));
                options.addView(gap(8));
                options.addView(Ui.pill(this, "Reset", false, v -> { ed.cropDraft = null; ed.invalidate(); }));
                return;
            case "extract":
                options.addView(hint("Drag a box around the text to read it"));
                options.addView(gap(12));
                options.addView(Ui.pill(this, "Read all", true, v -> extract(new Rect(0, 0, ed.crop.width(), ed.crop.height()))));
                return;
            case "eraser": options.addView(hint("Tap a mark to remove it")); return;
            case "select": options.addView(hint(s == null ? "Tap a mark to select it — drag to move, handles to resize" : "")); break;
            case "image":
                options.addView(hint("Drag to move · corners resize · top handle turns it"));
                options.addView(gap(8));
                options.addView(Ui.pill(this, "Straighten", false, v -> { if (ed.sel != null) { ed.push(); ed.sel.angle = 0; ed.invalidate(); } }));
                break;
            case "pen": case "hl": case "arrow": case "box": case "blur":
                options.addView(hint("blur".equals(k) ? "Strength" : "Thickness"));
                options.addView(slider(1, 40, s != null ? Math.round(s.width * ed.fit) : Math.round(ed.width), v -> {
                    ed.width = v; Store.setNum(this, "width", v);
                    ed.changeSel(m -> m.width = v / ed.fit);
                }));
                break;
            case "text":
                options.addView(hint("Size"));
                options.addView(slider(10, 160, Math.round(s != null ? s.size * ed.fit : ed.textSize), v -> { ed.textSize = v; ed.changeSel(m -> m.size = v / ed.fit); }));
                options.addView(toggle("Bold", s != null ? s.bold : ed.textBold, on -> { ed.textBold = on; ed.changeSel(m -> m.bold = on); }));
                options.addView(toggle("Shadow", s != null ? s.shadow : ed.textShadow, on -> { ed.textShadow = on; ed.changeSel(m -> m.shadow = on); }));
                break;
        }
        if ("hl".equals(k)) {
            options.addView(hint("Opacity"));
            options.addView(slider(10, 90, Math.round((s != null ? s.opacity : ed.hlOpacity) * 100), v -> { ed.hlOpacity = v / 100f; ed.changeSel(m -> m.opacity = v / 100f); }));
        }
        if ("arrow".equals(k)) styles(new String[]{"straight", "open", "double", "curve", "dashed"}, s != null ? s.style : ed.arrowStyle, v -> { ed.arrowStyle = v; ed.changeSel(m -> m.style = v); });
        if ("box".equals(k)) {
            styles(new String[]{"outline", "tint", "filled"}, s != null ? s.style : ed.boxStyle, v -> { ed.boxStyle = v; ed.changeSel(m -> m.style = v); });
            options.addView(toggle("Round", s != null ? s.round : ed.boxRound, on -> { ed.boxRound = on; ed.changeSel(m -> m.round = on); }));
        }
        if ("blur".equals(k)) styles(new String[]{"pixel", "soft"}, s != null ? s.style : ed.blurStyle, v -> { ed.blurStyle = v; ed.changeSel(m -> m.style = v); });
        if (s != null) {
            options.addView(gap(12));
            if ("text".equals(s.kind)) { options.addView(Ui.pill(this, "Edit text", false, v -> textAt(ed.sel.a, ed.sel))); options.addView(gap(8)); }
            options.addView(Ui.pill(this, "Delete", false, v -> ed.deleteSel()));
        }
    }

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

    void styles(String[] names, String current, final StrSet set) {
        options.addView(gap(8));
        for (final String n : names) {
            TextView p = Ui.pill(this, n.substring(0, 1).toUpperCase() + n.substring(1), n.equals(current), v -> { set.set(n); buildOptions(); });
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-2, -2);
            lp.leftMargin = dp(6);
            options.addView(p, lp);
        }
    }

    // ---------------- EditorView.Listener ----------------
    @Override public void changed() { updateButtons(); }

    @Override public void selected(EditorView.Mark m) {
        if (m != null && !"image".equals(m.kind)) {
            ed.color = m.color;
            for (Map.Entry<Integer, View> e : swatches.entrySet()) {
                android.graphics.drawable.GradientDrawable g = Ui.round(e.getKey(), dp(16));
                g.setStroke(e.getKey() == m.color ? dp(3) : dp(1), e.getKey() == m.color ? Ui.ACCENT : Ui.LINE);
                e.getValue().setBackground(g);
            }
        }
        buildOptions();
    }

    @Override public void zoomed() { zoomLabel.setText(Math.round(ed.zoom * 100) + "%"); }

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
            Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("image/png")
                    .putExtra(Intent.EXTRA_TITLE, "Snip " + Store.stamp() + ".png");
            try { startActivityForResult(i, REQ_SAVE_AS); } catch (Exception e) { save(false); }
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
        if (req == REQ_OPEN) {
            final Bitmap b = Store.load(this, u);
            if (b == null) { Toast.makeText(this, "Couldn't open that picture", Toast.LENGTH_SHORT).show(); return; }
            confirmDiscard(() -> show(b, u));
        } else if (req == REQ_SAVE_AS) {
            try {
                OutputStream o = getContentResolver().openOutputStream(u);
                ed.render().compress(Bitmap.CompressFormat.PNG, 100, o);
                o.close();
                ed.dirty = false;
                Toast.makeText(this, "Saved", Toast.LENGTH_SHORT).show();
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
