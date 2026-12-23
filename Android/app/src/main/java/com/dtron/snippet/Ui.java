package com.dtron.snippet;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ColorFilter;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PixelFormat;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Shared look: Xbox Game Bar–style dark colours, rounded pills and the vector icons (drawn in code, 24-unit grid). */
final class Ui {
    static final int BG = 0xFF1B1B1B, PANEL = 0xFF262626, HEADER = 0xFF202020, CIRCLE = 0xFF3A3A3A, HOVER = 0xFF474747,
            LINE = 0xFF3C3C3C, TEXT = 0xFFF2F2F2, MUTED = 0xFFA8A8A8, ACCENT = 0xFFFF9900, REC = 0xFFE81123;

    /** cubic-bezier(0,1,0,1), the same easing as the Windows app's window animations */
    static final android.animation.TimeInterpolator EASE = new android.view.animation.PathInterpolator(0f, 1f, 0f, 1f);

    static int dp(Context c, float v) {
        return Math.round(TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, v, c.getResources().getDisplayMetrics()));
    }

    static GradientDrawable round(int color, float radiusPx) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(color);
        g.setCornerRadius(radiusPx);
        return g;
    }

    static StateListDrawable pressable(int normal, int pressed, float r) {
        StateListDrawable s = new StateListDrawable();
        s.addState(new int[]{android.R.attr.state_pressed}, round(pressed, r));
        s.addState(new int[]{android.R.attr.state_selected}, round(0x40FF9900, r));
        s.addState(new int[]{}, round(normal, r));
        return s;
    }

    static TextView label(Context c, String t, float sp, int color, boolean bold) {
        TextView v = new TextView(c);
        v.setText(t);
        v.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp);
        v.setTextColor(color);
        if (bold) v.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        return v;
    }

    /** A round icon button with a caption under it (the ribbon's style). */
    static LinearLayout circleButton(Context c, String icon, String caption, int sizeDp, View.OnClickListener click) {
        LinearLayout col = new LinearLayout(c);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setGravity(Gravity.CENTER_HORIZONTAL);
        View b = new View(c);
        int s = dp(c, sizeDp);
        b.setBackground(pressable(CIRCLE, HOVER, s / 2f));
        b.setForeground(new IconDrawable(icon, TEXT, 0.5f));
        b.setOnClickListener(click);
        b.setContentDescription(caption);
        col.addView(b, new LinearLayout.LayoutParams(s, s));
        if (caption != null) {
            TextView t = label(c, caption, 11, MUTED, false);
            t.setGravity(Gravity.CENTER);
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
            lp.topMargin = dp(c, 4);
            col.addView(t, lp);
        }
        return col;
    }

    /** Flat icon button (toolbars). */
    static View iconButton(Context c, String icon, int sizeDp, String desc, View.OnClickListener click) {
        View b = new View(c);
        int s = dp(c, sizeDp);
        b.setBackground(pressable(0x00000000, HOVER, s / 2f));
        b.setForeground(new IconDrawable(icon, TEXT, 0.55f));
        b.setOnClickListener(click);
        b.setContentDescription(desc);
        b.setLayoutParams(new LinearLayout.LayoutParams(s, s));
        return b;
    }

    static TextView pill(Context c, String t, boolean primary, View.OnClickListener click) {
        TextView v = label(c, t, 14, primary ? 0xFF111111 : TEXT, true);
        v.setGravity(Gravity.CENTER);
        int r = dp(c, 20);
        v.setBackground(primary ? pressable(ACCENT, 0xFFFFB13D, r) : pressable(CIRCLE, HOVER, r));
        v.setPadding(dp(c, 18), dp(c, 10), dp(c, 18), dp(c, 10));
        v.setOnClickListener(click);
        return v;
    }

    static String hex(int c) { return String.format("#%06X", c & 0xFFFFFF); }

    // ---------------- vector icons ----------------
    static final class IconDrawable extends Drawable {
        String name; int color; final float frac;
        IconDrawable(String name, int color, float frac) { this.name = name; this.color = color; this.frac = frac; }

        @Override public void draw(Canvas cv) {
            android.graphics.Rect b = getBounds();
            float size = Math.min(b.width(), b.height()) * frac;
            cv.save();
            cv.translate(b.exactCenterX() - size / 2, b.exactCenterY() - size / 2);
            cv.scale(size / 24f, size / 24f);
            Icons.draw(cv, name, color);
            cv.restore();
        }
        @Override public void setAlpha(int a) { }
        @Override public void setColorFilter(ColorFilter f) { }
        @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
    }

    static final class Icons {
        static void draw(Canvas c, String n, int color) {
            Paint s = new Paint(Paint.ANTI_ALIAS_FLAG);
            s.setStyle(Paint.Style.STROKE); s.setStrokeWidth(1.9f); s.setColor(color);
            s.setStrokeCap(Paint.Cap.ROUND); s.setStrokeJoin(Paint.Join.ROUND);
            Paint f = new Paint(Paint.ANTI_ALIAS_FLAG); f.setColor(color);
            Path p = new Path();
            switch (n) {
                case "camera":
                    c.drawRoundRect(new RectF(3, 7, 21, 19), 2.5f, 2.5f, s);
                    p.moveTo(8, 7); p.lineTo(9.5f, 4.5f); p.lineTo(14.5f, 4.5f); p.lineTo(16, 7); c.drawPath(p, s);
                    c.drawCircle(12, 13, 3.4f, s); break;
                case "record":
                    c.drawCircle(12, 12, 8, s); f.setColor(REC); c.drawCircle(12, 12, 4.6f, f); break;
                case "stop": c.drawRoundRect(new RectF(7, 7, 17, 17), 1.5f, 1.5f, f); break;
                case "pause": c.drawRoundRect(new RectF(7, 6, 10.6f, 18), 1.2f, 1.2f, f); c.drawRoundRect(new RectF(13.4f, 6, 17, 18), 1.2f, 1.2f, f); break;
                case "play": p.moveTo(8.5f, 5.8f); p.lineTo(18.5f, 12); p.lineTo(8.5f, 18.2f); p.close(); c.drawPath(p, f); break;
                case "full": corners(c, s, 4, 4, 20, 20); break;
                case "rect": s.setPathEffect(new android.graphics.DashPathEffect(new float[]{2.5f, 2f}, 0)); c.drawRect(4, 6, 20, 18, s); break;
                case "picker":   // eyedropper: bulb at the top right, glass tube down to the tip
                    c.save(); c.rotate(45, 12, 12);
                    c.drawRoundRect(new RectF(9.2f, 1.8f, 14.8f, 7.2f), 2.6f, 2.6f, s);
                    c.drawLine(7.5f, 8.2f, 16.5f, 8.2f, s);
                    p.moveTo(10, 8.2f); p.lineTo(10, 18.5f); p.lineTo(12, 21.5f); p.lineTo(14, 18.5f); p.lineTo(14, 8.2f); c.drawPath(p, s);
                    c.restore(); break;
                case "textscan":
                    corners(c, s, 3.5f, 3.5f, 20.5f, 20.5f);
                    c.drawLine(8, 8.5f, 16, 8.5f, s); c.drawLine(12, 8.5f, 12, 16, s); break;
                case "pen":
                    p.moveTo(15, 4.5f); p.lineTo(19.5f, 9); p.lineTo(9, 19.5f); p.lineTo(4.5f, 19.5f); p.lineTo(4.5f, 15); p.close(); c.drawPath(p, s); break;
                case "hl": c.drawRect(9, 4, 15, 13, s); p.moveTo(9, 13); p.lineTo(10, 18); p.lineTo(14, 18); p.lineTo(15, 13); c.drawPath(p, s); c.drawLine(5, 21, 19, 21, s); break;
                case "arrow": c.drawLine(5, 19, 18, 6, s); p.moveTo(10, 6); p.lineTo(18, 6); p.lineTo(18, 14); c.drawPath(p, s); break;
                case "box": c.drawRoundRect(new RectF(4, 6, 20, 18), 2, 2, s); break;
                case "text": c.drawLine(6, 6, 18, 6, s); c.drawLine(12, 6, 12, 19, s); break;
                case "blur":
                    for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) if ((x + y) % 2 == 0) c.drawRect(5 + x * 5, 5 + y * 5, 9 + x * 5, 9 + y * 5, f);
                    break;
                case "eraser":
                    p.moveTo(14, 5); p.lineTo(20, 11); p.lineTo(11, 20); p.lineTo(6, 20); p.lineTo(3.5f, 17.5f); p.close(); c.drawPath(p, s);
                    c.drawLine(9, 10, 15, 16, s); break;
                case "crop": p.moveTo(7, 3); p.lineTo(7, 17); p.lineTo(21, 17); p.moveTo(3, 7); p.lineTo(17, 7); p.lineTo(17, 21); c.drawPath(p, s); break;
                case "undo": p.moveTo(9, 7); p.lineTo(5, 11); p.lineTo(9, 15); p.moveTo(5, 11); p.lineTo(14, 11); p.cubicTo(18, 11, 19, 14, 19, 15.5f); p.cubicTo(19, 17, 18, 19, 15, 19); c.drawPath(p, s); break;
                case "redo": c.save(); c.scale(-1, 1, 12, 12); draw(c, "undo", color); c.restore(); break;
                case "x": c.drawLine(6, 6, 18, 18, s); c.drawLine(18, 6, 6, 18, s); break;
                case "save": p.moveTo(12, 4); p.lineTo(12, 15); p.moveTo(7.5f, 10.5f); p.lineTo(12, 15); p.lineTo(16.5f, 10.5f); c.drawPath(p, s); c.drawLine(5, 19.5f, 19, 19.5f, s); break;
                case "share": c.drawCircle(17, 6, 2.5f, s); c.drawCircle(7, 12, 2.5f, s); c.drawCircle(17, 18, 2.5f, s); c.drawLine(9.2f, 10.8f, 14.8f, 7.2f, s); c.drawLine(9.2f, 13.2f, 14.8f, 16.8f, s); break;
                case "folder": p.moveTo(3.5f, 7); p.lineTo(3.5f, 18.5f); p.lineTo(20.5f, 18.5f); p.lineTo(20.5f, 8.5f); p.lineTo(11.5f, 8.5f); p.lineTo(9.5f, 6); p.lineTo(4.5f, 6); p.close(); c.drawPath(p, s); break;
                case "paste": c.drawRoundRect(new RectF(5, 5, 19, 21), 2, 2, s); c.drawRoundRect(new RectF(9, 3, 15, 7), 1.5f, 1.5f, s); break;
                case "copy": c.drawRoundRect(new RectF(8, 8, 20, 20), 2, 2, s); p.moveTo(16, 8); p.lineTo(16, 4); p.lineTo(4, 4); p.lineTo(4, 16); p.lineTo(8, 16); c.drawPath(p, s); break;
                case "select": p.moveTo(6, 4); p.lineTo(6, 19); p.lineTo(10, 15); p.lineTo(13, 21); p.lineTo(15, 20); p.lineTo(12, 14); p.lineTo(18, 14); p.close(); c.drawPath(p, s); break;
                case "gear":
                    c.drawCircle(12, 12, 3, s);
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; c.drawLine(12 + (float) Math.cos(a) * 6, 12 + (float) Math.sin(a) * 6, 12 + (float) Math.cos(a) * 8.5f, 12 + (float) Math.sin(a) * 8.5f, s); }
                    c.drawCircle(12, 12, 6, s); break;
                case "grip": for (int y = 0; y < 3; y++) for (int x = 0; x < 2; x++) c.drawCircle(9.5f + x * 5, 7 + y * 5, 1.3f, f); break;
                case "mic": c.drawRoundRect(new RectF(9, 3, 15, 14), 3, 3, s); p.moveTo(6, 11); p.cubicTo(6, 18, 18, 18, 18, 11); c.drawPath(p, s); c.drawLine(12, 17, 12, 21, s); break;
                case "micoff": draw(c, "mic", color); c.drawLine(4, 4, 20, 20, s); break;
                case "rotate": c.drawArc(new RectF(5, 5, 19, 19), -60, 270, false, s); p.moveTo(16.5f, 3.5f); p.lineTo(17, 7.5f); p.lineTo(13, 8); c.drawPath(p, s); break;
                case "pin": p.moveTo(9, 4); p.lineTo(15, 4); p.lineTo(14, 10); p.lineTo(17, 13); p.lineTo(7, 13); p.lineTo(10, 10); p.close(); c.drawPath(p, s); c.drawLine(12, 13, 12, 20, s); break;
                case "pinned": f.setColor(color); p.moveTo(9, 4); p.lineTo(15, 4); p.lineTo(14, 10); p.lineTo(17, 13); p.lineTo(7, 13); p.lineTo(10, 10); p.close(); c.drawPath(p, f); c.drawLine(12, 13, 12, 20, s); break;
                case "chevron": p.moveTo(7, 10); p.lineTo(12, 15); p.lineTo(17, 10); c.drawPath(p, s); break;
                case "keyboard": c.drawRoundRect(new RectF(2.5f, 6, 21.5f, 18), 2.5f, 2.5f, s);
                    for (int i = 0; i < 4; i++) { c.drawCircle(6.5f + i * 3.7f, 9.8f, 0.9f, f); c.drawCircle(6.5f + i * 3.7f, 12.6f, 0.9f, f); }
                    c.drawLine(8, 15.4f, 16, 15.4f, s); break;
                case "rot90": case "rot180": case "rot270": case "rot360": {
                    // a turning arrow around the angle's number of quarter-turns
                    int q = Integer.parseInt(n.substring(3)) / 90;
                    float sweep = q * 82f;
                    c.drawArc(new RectF(5, 5, 19, 19), -90, sweep, false, s);
                    double end = Math.toRadians(-90 + sweep);
                    float ex = 12 + 7 * (float) Math.cos(end), ey = 12 + 7 * (float) Math.sin(end);
                    double tan = end + Math.PI / 2;
                    float hx = (float) Math.cos(tan), hy = (float) Math.sin(tan);
                    p.moveTo(ex - hx * 3 - hy * 2.6f, ey - hy * 3 + hx * 2.6f); p.lineTo(ex, ey); p.lineTo(ex - hx * 3 + hy * 2.6f, ey - hy * 3 - hx * 2.6f);
                    c.drawPath(p, s);
                    Paint t = new Paint(Paint.ANTI_ALIAS_FLAG); t.setColor(color); t.setTextSize(6.2f); t.setTextAlign(Paint.Align.CENTER);
                    t.setFakeBoldText(true);
                    c.drawText(String.valueOf(q * 90), 12, 14.2f, t);
                    break;
                }
                case "fliph":   // two mirrored triangles either side of a dashed line
                    s.setPathEffect(new android.graphics.DashPathEffect(new float[]{1.6f, 1.6f}, 0)); c.drawLine(12, 3, 12, 21, s); s.setPathEffect(null);
                    p.moveTo(10, 6); p.lineTo(3.5f, 18); p.lineTo(10, 18); p.close(); c.drawPath(p, s);
                    Path q2 = new Path(); q2.moveTo(14, 6); q2.lineTo(20.5f, 18); q2.lineTo(14, 18); q2.close(); c.drawPath(q2, f); break;
                case "flipv":
                    c.save(); c.rotate(90, 12, 12); draw(c, "fliph", color); c.restore(); break;
                case "plus": c.drawLine(12, 5, 12, 19, s); c.drawLine(5, 12, 19, 12, s); break;
                case "minus": c.drawLine(5, 12, 19, 12, s); break;
                case "logo": corners(c, s, 4, 4, 20, 20); f.setColor(ACCENT); c.drawCircle(12, 12, 2.6f, f); break;
                default: c.drawCircle(12, 12, 6, s);
            }
        }

        static void corners(Canvas c, Paint s, float l, float t, float r, float b) {
            float k = (r - l) * 0.3f;
            Path p = new Path();
            p.moveTo(l, t + k); p.lineTo(l, t); p.lineTo(l + k, t);
            p.moveTo(r - k, t); p.lineTo(r, t); p.lineTo(r, t + k);
            p.moveTo(r, b - k); p.lineTo(r, b); p.lineTo(r - k, b);
            p.moveTo(l + k, b); p.lineTo(l, b); p.lineTo(l, b - k);
            c.drawPath(p, s);
        }
    }

    static int lum(int c) { return (Color.red(c) * 299 + Color.green(c) * 587 + Color.blue(c) * 114) / 1000; }
}
