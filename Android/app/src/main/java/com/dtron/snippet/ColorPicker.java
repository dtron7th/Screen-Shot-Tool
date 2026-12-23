package com.dtron.snippet;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ComposeShader;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.PorterDuff;
import android.graphics.RectF;
import android.graphics.Shader;
import android.text.Editable;
import android.text.InputFilter;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Pick any colour: a shade square, a hue bar and a hex code box — the tablet version of the Windows colour picker. */
final class ColorPicker {
    interface Done { void color(int c); }

    static void show(final Activity a, int start, final Done done) {
        final float[] hsv = new float[3];
        Color.colorToHSV(start, hsv);
        final int d = Ui.dp(a, 1);
        LinearLayout root = new LinearLayout(a);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(d * 20, d * 8, d * 20, 0);

        final View swatch = new View(a);
        final EditText hex = new EditText(a);
        final boolean[] typing = {false};
        final Runnable[] update = new Runnable[1];

        final SVSquare sv = new SVSquare(a, hsv, () -> update[0].run());
        final HueBar hue = new HueBar(a, hsv, () -> { sv.invalidate(); update[0].run(); });
        update[0] = () -> {
            int c = Color.HSVToColor(hsv);
            android.graphics.drawable.GradientDrawable g = Ui.round(c, d * 10);
            g.setStroke(Math.max(1, d), Ui.LINE);
            swatch.setBackground(g);
            if (!typing[0]) { String h = Ui.hex(c); if (!h.equals("#" + hex.getText().toString().replace("#", "").toUpperCase())) hex.setText(h.substring(1)); }
        };

        root.addView(sv, new LinearLayout.LayoutParams(-1, d * 220));
        LinearLayout.LayoutParams hl = new LinearLayout.LayoutParams(-1, d * 30);
        hl.topMargin = d * 14;
        root.addView(hue, hl);

        LinearLayout row = new LinearLayout(a);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setPadding(0, d * 14, 0, d * 4);
        row.addView(swatch, new LinearLayout.LayoutParams(d * 44, d * 44));
        TextView hash = Ui.label(a, "  #", 18, Ui.MUTED, true);
        row.addView(hash);
        hex.setSingleLine(true);
        hex.setTextColor(Ui.TEXT);
        hex.setTextSize(18);
        hex.setTypeface(android.graphics.Typeface.MONOSPACE);
        hex.setFilters(new InputFilter[]{new InputFilter.LengthFilter(6), new InputFilter.AllCaps()});
        hex.setInputType(android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        hex.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int st, int c, int af) { }
            @Override public void onTextChanged(CharSequence s, int st, int b, int c) { }
            @Override public void afterTextChanged(Editable e) {
                String t = e.toString().trim();
                if (t.length() == 3) t = "" + t.charAt(0) + t.charAt(0) + t.charAt(1) + t.charAt(1) + t.charAt(2) + t.charAt(2);
                if (t.length() != 6) return;
                try {
                    int c = 0xFF000000 | Integer.parseInt(t, 16);
                    typing[0] = true;
                    Color.colorToHSV(c, hsv);
                    sv.invalidate(); hue.invalidate();
                    update[0].run();
                } catch (NumberFormatException ignored) { }
                finally { typing[0] = false; }
            }
        });
        row.addView(hex, new LinearLayout.LayoutParams(d * 130, -2));
        root.addView(row);
        update[0].run();

        new AlertDialog.Builder(a, android.R.style.Theme_DeviceDefault_Dialog_Alert)
                .setTitle("Pick a colour")
                .setView(root)
                .setPositiveButton("Use colour", (dl, w) -> done.color(Color.HSVToColor(hsv)))
                .setNegativeButton("Cancel", null)
                .show();
    }

    /** Saturation (left → right) and brightness (top → bottom) for the current hue. */
    static final class SVSquare extends View {
        final float[] hsv; final Runnable changed;
        final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG), ring = new Paint(Paint.ANTI_ALIAS_FLAG);
        SVSquare(Context c, float[] hsv, Runnable changed) {
            super(c); this.hsv = hsv; this.changed = changed;
            ring.setStyle(Paint.Style.STROKE); ring.setStrokeWidth(Ui.dp(c, 3));
        }
        @Override protected void onDraw(Canvas c) {
            float w = getWidth(), h = getHeight(), r = Ui.dp(getContext(), 12);
            int pure = Color.HSVToColor(new float[]{hsv[0], 1, 1});
            Shader sat = new LinearGradient(0, 0, w, 0, Color.WHITE, pure, Shader.TileMode.CLAMP);
            Shader val = new LinearGradient(0, 0, 0, h, Color.WHITE, Color.BLACK, Shader.TileMode.CLAMP);
            p.setShader(new ComposeShader(val, sat, PorterDuff.Mode.MULTIPLY));
            c.drawRoundRect(new RectF(0, 0, w, h), r, r, p);
            float x = hsv[1] * w, y = (1 - hsv[2]) * h;
            ring.setColor(hsv[2] > 0.6f && hsv[1] < 0.4f ? Color.BLACK : Color.WHITE);
            c.drawCircle(x, y, Ui.dp(getContext(), 10), ring);
        }
        @Override public boolean onTouchEvent(MotionEvent e) {
            getParent().requestDisallowInterceptTouchEvent(true);
            hsv[1] = Math.max(0, Math.min(1, e.getX() / getWidth()));
            hsv[2] = Math.max(0, Math.min(1, 1 - e.getY() / getHeight()));
            invalidate(); changed.run();
            return true;
        }
    }

    /** The rainbow bar for the hue. */
    static final class HueBar extends View {
        final float[] hsv; final Runnable changed;
        final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG), knob = new Paint(Paint.ANTI_ALIAS_FLAG);
        HueBar(Context c, float[] hsv, Runnable changed) {
            super(c); this.hsv = hsv; this.changed = changed;
            knob.setStyle(Paint.Style.STROKE); knob.setStrokeWidth(Ui.dp(c, 3)); knob.setColor(Color.WHITE);
        }
        @Override protected void onDraw(Canvas c) {
            float w = getWidth(), h = getHeight();
            int[] cols = new int[7];
            for (int i = 0; i < 7; i++) cols[i] = Color.HSVToColor(new float[]{i * 60f, 1, 1});
            p.setShader(new LinearGradient(0, 0, w, 0, cols, null, Shader.TileMode.CLAMP));
            c.drawRoundRect(new RectF(0, h * 0.2f, w, h * 0.8f), h * 0.3f, h * 0.3f, p);
            float x = hsv[0] / 360f * w;
            c.drawCircle(Math.max(h / 2, Math.min(w - h / 2, x)), h / 2, h / 2 - Ui.dp(getContext(), 2), knob);
        }
        @Override public boolean onTouchEvent(MotionEvent e) {
            getParent().requestDisallowInterceptTouchEvent(true);
            hsv[0] = Math.max(0, Math.min(359.9f, e.getX() / getWidth() * 360f));
            invalidate(); changed.run();
            return true;
        }
    }
}
