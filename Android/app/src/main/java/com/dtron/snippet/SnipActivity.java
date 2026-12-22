package com.dtron.snippet;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.graphics.RectF;
import android.net.Uri;
import android.os.Bundle;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

/**
 * The frozen screen after a capture. mode "rect": drag the area to snip (or tap Full screen); "color": touch and slide
 * to pick a colour with a magnifier; "text": drag a box around text to extract it (or Read all).
 */
public final class SnipActivity extends Activity {
    String mode;
    Bitmap shot;
    SnipView view;
    TextView hint;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS);
        shot = Store.shot;
        mode = getIntent().getStringExtra("mode");
        if (mode == null) mode = "rect";
        if (shot == null) { finish(); return; }
        FrameLayout root = new FrameLayout(this);
        view = new SnipView(this);
        root.addView(view);

        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.HORIZONTAL);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        int p = Ui.dp(this, 8);
        bar.setPadding(Ui.dp(this, 14), p, p, p);
        bar.setBackground(Ui.round(0xF0202020, Ui.dp(this, 24)));
        hint = Ui.label(this, hintText(), 14, Ui.TEXT, false);
        bar.addView(hint);
        LinearLayout.LayoutParams gl = new LinearLayout.LayoutParams(Ui.dp(this, 12), 1);
        bar.addView(new View(this), gl);
        if ("rect".equals(mode)) bar.addView(Ui.pill(this, "Full screen", false, v -> finishSnip(new Rect(0, 0, shot.getWidth(), shot.getHeight()))));
        if ("text".equals(mode)) bar.addView(Ui.pill(this, "Read all", false, v -> readText(new Rect(0, 0, shot.getWidth(), shot.getHeight()))));
        bar.addView(new View(this), new LinearLayout.LayoutParams(Ui.dp(this, 6), 1));
        bar.addView(Ui.pill(this, "Cancel", false, v -> finish()));
        FrameLayout.LayoutParams bl = new FrameLayout.LayoutParams(FrameLayout.LayoutParams.WRAP_CONTENT, FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        bl.topMargin = Ui.dp(this, 28);
        root.addView(bar, bl);
        setContentView(root);
    }

    String hintText() {
        switch (mode) {
            case "color": return "Touch and slide to pick a colour";
            case "text": return "Drag a box around the text";
            default: return "Drag to choose the area";
        }
    }

    // ---- results ----
    void finishSnip(Rect r) {
        Bitmap part = Ocr.crop(shot, r);
        if (part == null) return;
        Store.shot = part;
        Uri u = Store.savePicture(this, part, "Snip " + Store.stamp());
        if (u != null) {
            ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
            try { cm.setPrimaryClip(ClipData.newUri(getContentResolver(), "Snip", u)); } catch (Exception ignored) { }
            startService(new Intent(this, CaptureService.class).setAction(CaptureService.ACT_PROMPT).putExtra("uri", u.toString()).putExtra("title", "Snip saved"));
        } else Toast.makeText(this, "Couldn't save the snip", Toast.LENGTH_SHORT).show();
        finish();
    }

    void pickColor(int c) {
        ClipboardManager cm = (ClipboardManager) getSystemService(CLIPBOARD_SERVICE);
        String hex = Ui.hex(c);
        cm.setPrimaryClip(ClipData.newPlainText("Colour", hex));
        String rgb = Color.red(c) + ", " + Color.green(c) + ", " + Color.blue(c);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.HORIZONTAL);
        box.setGravity(Gravity.CENTER_VERTICAL);
        int p = Ui.dp(this, 20);
        box.setPadding(p, p, p, p);
        View sw = new View(this);
        sw.setBackground(Ui.round(c | 0xFF000000, Ui.dp(this, 10)));
        box.addView(sw, new LinearLayout.LayoutParams(Ui.dp(this, 56), Ui.dp(this, 56)));
        TextView t = Ui.label(this, hex + "\nRGB " + rgb, 18, Ui.TEXT, true);
        t.setPadding(Ui.dp(this, 16), 0, 0, 0);
        t.setTextIsSelectable(true);
        box.addView(t);
        new AlertDialog.Builder(this, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Colour picked — " + hex + " copied")
                .setView(box)
                .setPositiveButton("Done", (d, w) -> finish())
                .setNeutralButton("Copy RGB", (d, w) -> { cm.setPrimaryClip(ClipData.newPlainText("Colour", rgb)); finish(); })
                .setOnCancelListener(d -> finish())
                .show();
    }

    void readText(Rect r) {
        Bitmap part = Ocr.crop(shot, r);
        if (part == null) return;
        hint.setText("Reading the text…");
        Ocr.read(part, new Ocr.Done() {
            @Override public void text(String text, int lines) { showText(this0(), text); }
            @Override public void failed(String why) { hint.setText(why); }
        });
    }

    Activity this0() { return this; }

    /** Found text in an editable, selectable box — copy all, or select part of it and copy. */
    static void showText(final Activity a, String text) {
        if (text == null || text.trim().length() == 0) {
            Toast.makeText(a, "No text found there", Toast.LENGTH_SHORT).show();
            if (a instanceof SnipActivity) ((SnipActivity) a).hint.setText("No text found — try a bigger box");
            return;
        }
        final EditText e = new EditText(a);
        e.setText(text);
        e.setTextColor(Ui.TEXT);
        e.setTextSize(TypedValue.COMPLEX_UNIT_SP, 16);
        e.setBackground(Ui.round(0xFF161616, Ui.dp(a, 10)));
        int p = Ui.dp(a, 14);
        e.setPadding(p, p, p, p);
        e.setMinLines(4);
        FrameLayout wrap = new FrameLayout(a);
        wrap.setPadding(Ui.dp(a, 20), Ui.dp(a, 8), Ui.dp(a, 20), 0);
        wrap.addView(e);
        final ClipboardManager cm = (ClipboardManager) a.getSystemService(Context.CLIPBOARD_SERVICE);
        new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Text extractor")
                .setView(wrap)
                .setPositiveButton("Copy all", (d, w) -> {
                    cm.setPrimaryClip(ClipData.newPlainText("Text", e.getText().toString()));
                    Toast.makeText(a, "Text copied", Toast.LENGTH_SHORT).show();
                    if (a instanceof SnipActivity) a.finish();
                })
                .setNeutralButton("Copy selected", (d, w) -> {
                    int s = Math.min(e.getSelectionStart(), e.getSelectionEnd()), en = Math.max(e.getSelectionStart(), e.getSelectionEnd());
                    String part = s >= 0 && en > s ? e.getText().toString().substring(s, en) : e.getText().toString();
                    cm.setPrimaryClip(ClipData.newPlainText("Text", part));
                    Toast.makeText(a, "Text copied", Toast.LENGTH_SHORT).show();
                    if (a instanceof SnipActivity) a.finish();
                })
                .setNegativeButton("Close", (d, w) -> { if (a instanceof SnipActivity) a.finish(); })
                .show();
    }

    // ---- the frozen screen ----
    final class SnipView extends View {
        final Paint dim = new Paint(), line = new Paint(Paint.ANTI_ALIAS_FLAG), loupe = new Paint(Paint.FILTER_BITMAP_FLAG);
        final Rect src = new Rect();
        final RectF dst = new RectF();
        float sx, sy, ex, ey, scale = 1, ox, oy;
        boolean dragging;

        SnipView(Context c) {
            super(c);
            dim.setColor(0x88000000);
            line.setStyle(Paint.Style.STROKE);
            line.setStrokeWidth(Ui.dp(c, 2));
            line.setColor(Ui.ACCENT);
        }

        void fit() {
            scale = Math.min(getWidth() / (float) shot.getWidth(), getHeight() / (float) shot.getHeight());
            ox = (getWidth() - shot.getWidth() * scale) / 2f;
            oy = (getHeight() - shot.getHeight() * scale) / 2f;
        }

        int imgX(float x) { return Math.round((x - ox) / scale); }
        int imgY(float y) { return Math.round((y - oy) / scale); }

        @Override protected void onDraw(Canvas c) {
            fit();
            c.drawColor(Color.BLACK);
            dst.set(ox, oy, ox + shot.getWidth() * scale, oy + shot.getHeight() * scale);
            c.drawBitmap(shot, null, dst, loupe);
            if (!"color".equals(mode)) {
                RectF r = sel();
                if (dragging && r.width() > 2) {
                    // darken everything outside the box
                    c.drawRect(0, 0, getWidth(), r.top, dim);
                    c.drawRect(0, r.bottom, getWidth(), getHeight(), dim);
                    c.drawRect(0, r.top, r.left, r.bottom, dim);
                    c.drawRect(r.right, r.top, getWidth(), r.bottom, dim);
                    c.drawRect(r, line);
                } else c.drawRect(0, 0, getWidth(), getHeight(), dim);
            } else if (dragging) drawLoupe(c);
        }

        RectF sel() { return new RectF(Math.min(sx, ex), Math.min(sy, ey), Math.max(sx, ex), Math.max(sy, ey)); }

        void drawLoupe(Canvas c) {
            int px = imgX(ex), py = imgY(ey);
            px = Math.max(0, Math.min(shot.getWidth() - 1, px));
            py = Math.max(0, Math.min(shot.getHeight() - 1, py));
            int col = shot.getPixel(px, py);
            float r = Ui.dp(getContext(), 64);
            float cx = ex, cy = ey - r - Ui.dp(getContext(), 40);
            if (cy - r < 0) cy = ey + r + Ui.dp(getContext(), 40);
            int n = 9;                                   // 9×9 pixels, magnified
            src.set(px - n / 2, py - n / 2, px + n / 2 + 1, py + n / 2 + 1);
            c.save();
            android.graphics.Path clip = new android.graphics.Path();
            clip.addCircle(cx, cy, r, android.graphics.Path.Direction.CW);
            c.clipPath(clip);
            Paint nn = new Paint();                      // no smoothing: show real pixels
            c.drawColor(Color.BLACK);
            c.drawBitmap(shot, src, new RectF(cx - r, cy - r, cx + r, cy + r), nn);
            c.restore();
            Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG);
            ring.setStyle(Paint.Style.STROKE);
            ring.setStrokeWidth(Ui.dp(getContext(), 4));
            ring.setColor(col | 0xFF000000);
            c.drawCircle(cx, cy, r, ring);
            float cell = 2 * r / n;
            Paint box = new Paint();
            box.setStyle(Paint.Style.STROKE);
            box.setStrokeWidth(2);
            box.setColor(Ui.lum(col) > 128 ? Color.BLACK : Color.WHITE);
            c.drawRect(cx - cell / 2, cy - cell / 2, cx + cell / 2, cy + cell / 2, box);
            Paint t = new Paint(Paint.ANTI_ALIAS_FLAG);
            t.setColor(Color.WHITE);
            t.setTextSize(Ui.dp(getContext(), 14));
            t.setTextAlign(Paint.Align.CENTER);
            Paint pill = new Paint(Paint.ANTI_ALIAS_FLAG);
            pill.setColor(0xE0202020);
            float ty = cy + r + Ui.dp(getContext(), 22);
            c.drawRoundRect(new RectF(cx - Ui.dp(getContext(), 44), ty - Ui.dp(getContext(), 16), cx + Ui.dp(getContext(), 44), ty + Ui.dp(getContext(), 8)), 20, 20, pill);
            c.drawText(Ui.hex(col), cx, ty, t);
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN: sx = ex = e.getX(); sy = ey = e.getY(); dragging = true; invalidate(); return true;
                case MotionEvent.ACTION_MOVE: ex = e.getX(); ey = e.getY(); invalidate(); return true;
                case MotionEvent.ACTION_UP:
                    ex = e.getX(); ey = e.getY(); dragging = false; invalidate();
                    if ("color".equals(mode)) {
                        int px = Math.max(0, Math.min(shot.getWidth() - 1, imgX(ex))), py = Math.max(0, Math.min(shot.getHeight() - 1, imgY(ey)));
                        pickColor(shot.getPixel(px, py));
                        return true;
                    }
                    RectF r = sel();
                    if (r.width() < Ui.dp(getContext(), 12) || r.height() < Ui.dp(getContext(), 12)) return true;   // a tap: keep waiting
                    Rect ir = new Rect(imgX(r.left), imgY(r.top), imgX(r.right), imgY(r.bottom));
                    if ("text".equals(mode)) readText(ir); else finishSnip(ir);
                    return true;
                case MotionEvent.ACTION_CANCEL: dragging = false; invalidate(); return true;
            }
            return false;
        }
    }
}
