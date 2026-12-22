package com.dtron.snippet;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BlurMaskFilter;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.DashPathEffect;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PointF;
import android.graphics.PorterDuff;
import android.graphics.PorterDuffXfermode;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.view.MotionEvent;
import android.view.ScaleGestureDetector;
import android.view.View;

import java.util.ArrayList;
import java.util.List;

/**
 * The editing canvas. One finger uses the current tool; two fingers pinch to zoom and drag to move around.
 * Marks (strokes, arrows, boxes, text, blur, pasted pictures) stay editable: tap one to select it, drag its handles.
 */
final class EditorView extends View {
    // ---------------- marks ----------------
    static final class Mark {
        String kind;                         // pen, hl, arrow, box, text, blur, image
        int color = Color.RED; float width = 6, opacity = 1;
        String style = "straight";           // arrow: straight, open, double, curve, dashed · box: outline, tint, filled · blur: pixel, soft
        boolean round, bold, shadow = true;
        List<PointF> pts = new ArrayList<>();
        PointF a = new PointF(), b = new PointF();
        String text = ""; float size = 48;
        Bitmap img; float angle;

        Mark copy() {
            Mark m = new Mark();
            m.kind = kind; m.color = color; m.width = width; m.opacity = opacity; m.style = style; m.round = round; m.bold = bold; m.shadow = shadow;
            for (PointF p : pts) m.pts.add(new PointF(p.x, p.y));
            m.a = new PointF(a.x, a.y); m.b = new PointF(b.x, b.y);
            m.text = text; m.size = size; m.img = img; m.angle = angle;
            return m;
        }

        RectF box() { return new RectF(Math.min(a.x, b.x), Math.min(a.y, b.y), Math.max(a.x, b.x), Math.max(a.y, b.y)); }
        PointF centre() { RectF r = box(); return new PointF(r.centerX(), r.centerY()); }
    }

    interface Listener { void changed(); void selected(Mark m); void textAt(PointF p, Mark existing); void extract(Rect r); void zoomed(); }

    Bitmap img;
    final List<Mark> marks = new ArrayList<>();
    Rect crop;
    final List<List<Mark>> undo = new ArrayList<>(), redo = new ArrayList<>();
    final List<Rect> undoCrop = new ArrayList<>(), redoCrop = new ArrayList<>();

    String tool = "pen";
    int color = 0xFFF44336; float width = 6, hlOpacity = 0.4f, textSize = 48;
    String arrowStyle = "straight", boxStyle = "outline", blurStyle = "pixel";
    boolean boxRound, textBold, textShadow = true;
    Mark sel;                    // selected mark (its settings show in the options row)
    Listener listener;
    boolean dirty;

    // view: picture → screen = fit * zoom, then pan
    float zoom = 1, panX, panY, fit = 1, ox, oy;
    final ScaleGestureDetector pinch;
    boolean pinching; float lastMidX, lastMidY;

    EditorView(Context c) {
        super(c);
        setLayerType(LAYER_TYPE_HARDWARE, null);
        pinch = new ScaleGestureDetector(c, new ScaleGestureDetector.SimpleOnScaleGestureListener() {
            @Override public boolean onScale(ScaleGestureDetector d) {
                float nz = Math.max(0.1f, Math.min(10f, zoom * d.getScaleFactor()));
                // keep the picture point under the fingers still
                PointF ip = toImg(d.getFocusX(), d.getFocusY());
                zoom = nz;
                layoutView();
                PointF sp = toScreen(ip.x, ip.y);
                panX += d.getFocusX() - sp.x; panY += d.getFocusY() - sp.y;
                layoutView();
                if (listener != null) listener.zoomed();
                invalidate();
                return true;
            }
        });
    }

    void setPicture(Bitmap b) {
        img = b;
        marks.clear(); undo.clear(); redo.clear(); undoCrop.clear(); redoCrop.clear();
        crop = new Rect(0, 0, b.getWidth(), b.getHeight());
        sel = null; zoom = 1; panX = panY = 0; dirty = false;
        requestLayout(); invalidate();
    }

    // ---------------- view math ----------------
    void layoutView() {
        if (img == null || getWidth() == 0) return;
        float pad = 24 * getResources().getDisplayMetrics().density;
        fit = Math.min((getWidth() - pad * 2) / crop.width(), (getHeight() - pad * 2) / crop.height());
        float s = fit * zoom, w = crop.width() * s, h = crop.height() * s;
        if (zoom <= 1.0001f) { panX = panY = 0; }
        ox = (getWidth() - w) / 2f + panX - crop.left * s;
        oy = (getHeight() - h) / 2f + panY - crop.top * s;
    }

    float scale() { return fit * zoom; }
    PointF toImg(float x, float y) { float s = scale(); return new PointF((x - ox) / s, (y - oy) / s); }
    PointF toScreen(float x, float y) { float s = scale(); return new PointF(ox + x * s, oy + y * s); }

    void setZoom(float z) { zoom = Math.max(0.1f, Math.min(10f, z)); if (zoom <= 1.0001f) panX = panY = 0; layoutView(); invalidate(); if (listener != null) listener.zoomed(); }

    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { layoutView(); }

    // ---------------- undo ----------------
    List<Mark> snapshot() { List<Mark> l = new ArrayList<>(); for (Mark m : marks) l.add(m.copy()); return l; }

    void push() {
        undo.add(snapshot()); undoCrop.add(new Rect(crop));
        if (undo.size() > 60) { undo.remove(0); undoCrop.remove(0); }
        redo.clear(); redoCrop.clear();
        dirty = true;
        if (listener != null) listener.changed();
    }

    void undo() {
        if (undo.isEmpty()) return;
        redo.add(snapshot()); redoCrop.add(new Rect(crop));
        restore(undo.remove(undo.size() - 1), undoCrop.remove(undoCrop.size() - 1));
    }

    void redo() {
        if (redo.isEmpty()) return;
        undo.add(snapshot()); undoCrop.add(new Rect(crop));
        restore(redo.remove(redo.size() - 1), redoCrop.remove(redoCrop.size() - 1));
    }

    void restore(List<Mark> l, Rect c) {
        marks.clear(); marks.addAll(l); crop = c; sel = null;
        layoutView(); invalidate();
        if (listener != null) { listener.changed(); listener.selected(null); }
    }

    /** Applies a settings change to the selected mark (one undo step). */
    interface Change { void apply(Mark m); }
    void changeSel(Change c) {
        if (sel == null || "image".equals(sel.kind)) return;
        push();
        int i = marks.indexOf(sel);
        Mark m = sel.copy();
        c.apply(m);
        if (i >= 0) marks.set(i, m);
        sel = m;
        invalidate();
    }

    void deleteSel() {
        if (sel == null) return;
        push();
        marks.remove(sel);
        sel = null;
        if (listener != null) listener.selected(null);
        invalidate();
    }

    void addPicture(Bitmap b) {
        RectF view = new RectF(crop);
        float f = Math.min(1f / fit, Math.min(view.width() * 0.6f / b.getWidth(), view.height() * 0.6f / b.getHeight()));
        float w = b.getWidth() * f, h = b.getHeight() * f;
        Mark m = new Mark();
        m.kind = "image"; m.img = b;
        m.a = new PointF(view.centerX() - w / 2, view.centerY() - h / 2);
        m.b = new PointF(m.a.x + w, m.a.y + h);
        push();
        marks.add(m);
        sel = m;
        if (listener != null) listener.selected(m);
        invalidate();
    }

    void applyCrop() {
        if (cropDraft == null) return;
        Rect r = new Rect(Math.round(cropDraft.left), Math.round(cropDraft.top), Math.round(cropDraft.right), Math.round(cropDraft.bottom));
        r.sort();
        if (!r.intersect(0, 0, img.getWidth(), img.getHeight()) || r.width() < 8 || r.height() < 8) return;
        push();
        crop = r; cropDraft = null; zoom = 1;
        layoutView(); invalidate();
    }

    RectF cropDraft;

    // ---------------- drawing ----------------
    final Paint bmpPaint = new Paint(Paint.FILTER_BITMAP_FLAG);

    @Override protected void onDraw(Canvas c) {
        if (img == null) return;
        layoutView();
        c.drawColor(0xFF141414);
        c.save();
        float s = scale();
        c.translate(ox, oy);
        c.scale(s, s);
        c.clipRect(crop);
        c.drawBitmap(img, 0, 0, bmpPaint);
        for (Mark m : marks) draw(c, m, img);
        if (drawing != null) draw(c, drawing, img);
        c.restore();
        Paint out = new Paint(Paint.ANTI_ALIAS_FLAG);
        out.setColor(0x33FFFFFF); out.setStyle(Paint.Style.STROKE);
        PointF tl = toScreen(crop.left, crop.top), br = toScreen(crop.right, crop.bottom);
        c.drawRect(tl.x, tl.y, br.x, br.y, out);
        if ("crop".equals(tool)) drawCrop(c);
        if ("extract".equals(tool) && dragBox != null) drawDragBox(c, dragBox);
        if (sel != null && drawing == null) drawHandles(c, sel);
    }

    /** Draws one mark in picture pixels (also used for the saved picture). */
    static void draw(Canvas c, Mark m, Bitmap base) {
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        p.setColor(m.color);
        switch (m.kind) {
            case "pen": case "hl": {
                if (m.pts.size() == 0) return;
                p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(m.width);
                p.setStrokeCap("hl".equals(m.kind) ? Paint.Cap.SQUARE : Paint.Cap.ROUND); p.setStrokeJoin(Paint.Join.ROUND);
                if ("hl".equals(m.kind)) p.setAlpha(Math.round(255 * m.opacity));
                Path path = new Path();
                path.moveTo(m.pts.get(0).x, m.pts.get(0).y);
                if (m.pts.size() == 1) path.lineTo(m.pts.get(0).x + 0.1f, m.pts.get(0).y);
                for (int i = 1; i < m.pts.size(); i++) {
                    PointF q = m.pts.get(i - 1), r = m.pts.get(i);
                    path.quadTo(q.x, q.y, (q.x + r.x) / 2, (q.y + r.y) / 2);
                }
                PointF last = m.pts.get(m.pts.size() - 1);
                path.lineTo(last.x, last.y);
                c.drawPath(path, p);
                return;
            }
            case "arrow": drawArrow(c, m, p); return;
            case "box": {
                RectF r = m.box();
                float rr = m.round ? Math.min(r.width(), r.height()) * 0.18f + m.width : 0;
                if ("filled".equals(m.style) || "tint".equals(m.style)) {
                    Paint f = new Paint(p); f.setStyle(Paint.Style.FILL);
                    if ("tint".equals(m.style)) f.setAlpha(70);
                    c.drawRoundRect(r, rr, rr, f);
                }
                if (!"filled".equals(m.style)) { p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(m.width); p.setStrokeJoin(Paint.Join.ROUND); c.drawRoundRect(r, rr, rr, p); }
                return;
            }
            case "text": {
                p.setTextSize(m.size);
                p.setTypeface(Typeface.create(Typeface.DEFAULT, m.bold ? Typeface.BOLD : Typeface.NORMAL));
                if (m.shadow) p.setShadowLayer(m.size * 0.08f, m.size * 0.04f, m.size * 0.04f, 0xAA000000);
                Paint.FontMetrics fm = p.getFontMetrics();
                float y = m.a.y - fm.ascent;
                for (String line : m.text.split("\n", -1)) { c.drawText(line, m.a.x, y, p); y += fm.descent - fm.ascent; }
                return;
            }
            case "blur": {
                RectF r = m.box();
                Rect ir = new Rect(Math.round(r.left), Math.round(r.top), Math.round(r.right), Math.round(r.bottom));
                if (!ir.intersect(0, 0, base.getWidth(), base.getHeight()) || ir.width() < 2 || ir.height() < 2) return;
                int block = Math.max(2, Math.round(m.width * 2));
                int sw = Math.max(1, ir.width() / block), sh = Math.max(1, ir.height() / block);
                Bitmap part = Bitmap.createBitmap(base, ir.left, ir.top, ir.width(), ir.height());
                Bitmap small = Bitmap.createScaledBitmap(part, sw, sh, true);
                Paint bp = new Paint();
                bp.setFilterBitmap("soft".equals(m.style));   // pixelate keeps hard blocks; soft smooths them out
                c.drawBitmap(small, null, new RectF(ir), bp);
                part.recycle(); small.recycle();
                return;
            }
            case "image": {
                if (m.img == null) return;
                RectF r = m.box();
                c.save();
                c.rotate(m.angle, r.centerX(), r.centerY());
                c.drawBitmap(m.img, null, r, new Paint(Paint.FILTER_BITMAP_FLAG));
                c.restore();
            }
        }
    }

    static Path arrowPath(Mark m) {
        Path path = new Path();
        path.moveTo(m.a.x, m.a.y);
        if ("curve".equals(m.style)) {
            float mx = (m.a.x + m.b.x) / 2, my = (m.a.y + m.b.y) / 2, dx = m.b.x - m.a.x, dy = m.b.y - m.a.y;
            path.quadTo(mx - dy * 0.25f, my + dx * 0.25f, m.b.x, m.b.y);
        } else path.lineTo(m.b.x, m.b.y);
        return path;
    }

    static void drawArrow(Canvas c, Mark m, Paint p) {
        float len = (float) Math.hypot(m.b.x - m.a.x, m.b.y - m.a.y);
        if (len < 1) return;
        p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(m.width); p.setStrokeCap(Paint.Cap.ROUND); p.setStrokeJoin(Paint.Join.ROUND);
        if ("dashed".equals(m.style)) p.setPathEffect(new DashPathEffect(new float[]{m.width * 3, m.width * 2}, 0));
        c.drawPath(arrowPath(m), p);
        p.setPathEffect(null);
        float head = Math.max(m.width * 3.5f, 14);
        // the head points along the end of the line (for curves, the tangent at the end)
        float ex = m.b.x, ey = m.b.y, tx, ty;
        if ("curve".equals(m.style)) {
            float mx = (m.a.x + m.b.x) / 2, my = (m.a.y + m.b.y) / 2, dx = m.b.x - m.a.x, dy = m.b.y - m.a.y;
            tx = ex - (mx - dy * 0.25f); ty = ey - (my + dx * 0.25f);
        } else { tx = m.b.x - m.a.x; ty = m.b.y - m.a.y; }
        head(c, p, ex, ey, tx, ty, head, !"open".equals(m.style));
        if ("double".equals(m.style)) head(c, p, m.a.x, m.a.y, m.a.x - m.b.x, m.a.y - m.b.y, head, true);
    }

    static void head(Canvas c, Paint p, float x, float y, float dx, float dy, float size, boolean filled) {
        float l = (float) Math.hypot(dx, dy);
        if (l < 0.001f) return;
        dx /= l; dy /= l;
        float bx = x - dx * size, by = y - dy * size, nx = -dy * size * 0.55f, ny = dx * size * 0.55f;
        Path h = new Path();
        h.moveTo(bx + nx, by + ny); h.lineTo(x, y); h.lineTo(bx - nx, by - ny);
        if (filled) { h.close(); Paint f = new Paint(p); f.setStyle(Paint.Style.FILL_AND_STROKE); c.drawPath(h, f); }
        else c.drawPath(h, p);
    }

    /** The finished picture: crop area with every mark drawn in. */
    Bitmap render() {
        Bitmap out = Bitmap.createBitmap(crop.width(), crop.height(), Bitmap.Config.ARGB_8888);
        Canvas c = new Canvas(out);
        c.translate(-crop.left, -crop.top);
        c.drawBitmap(img, 0, 0, bmpPaint);
        for (Mark m : marks) draw(c, m, img);
        return out;
    }

    // ---------------- handles ----------------
    static final class Handle { String id; PointF p; Handle(String id, PointF p) { this.id = id; this.p = p; } }

    List<Handle> handles(Mark m) {
        List<Handle> l = new ArrayList<>();
        if ("arrow".equals(m.kind)) { l.add(new Handle("a", toScreen(m.a.x, m.a.y))); l.add(new Handle("b", toScreen(m.b.x, m.b.y))); return l; }
        if ("pen".equals(m.kind) || "hl".equals(m.kind)) return l;
        RectF r = "text".equals(m.kind) ? textBox(m) : m.box();
        float[] pts = {r.left, r.top, r.right, r.top, r.right, r.bottom, r.left, r.bottom};
        String[] ids = {"nw", "ne", "se", "sw"};
        Matrix rot = new Matrix();
        if ("image".equals(m.kind)) rot.setRotate(m.angle, r.centerX(), r.centerY());
        rot.mapPoints(pts);
        for (int i = 0; i < 4; i++) l.add(new Handle(ids[i], toScreen(pts[i * 2], pts[i * 2 + 1])));
        if ("image".equals(m.kind)) {
            float[] top = {r.centerX(), r.top};
            rot.mapPoints(top);
            PointF t = toScreen(top[0], top[1]);
            double ang = Math.toRadians(m.angle);
            float stem = 40 * getResources().getDisplayMetrics().density;
            l.add(new Handle("rot", new PointF(t.x + (float) Math.sin(ang) * stem, t.y - (float) Math.cos(ang) * stem)));
        }
        return l;
    }

    RectF textBox(Mark m) {
        Paint p = new Paint(); p.setTextSize(m.size);
        p.setTypeface(Typeface.create(Typeface.DEFAULT, m.bold ? Typeface.BOLD : Typeface.NORMAL));
        Paint.FontMetrics fm = p.getFontMetrics();
        float w = 0; String[] lines = m.text.split("\n", -1);
        for (String s : lines) w = Math.max(w, p.measureText(s));
        return new RectF(m.a.x, m.a.y, m.a.x + w, m.a.y + (fm.descent - fm.ascent) * lines.length);
    }

    void drawHandles(Canvas c, Mark m) {
        float d = getResources().getDisplayMetrics().density;
        Paint stroke = new Paint(Paint.ANTI_ALIAS_FLAG); stroke.setStyle(Paint.Style.STROKE); stroke.setStrokeWidth(2 * d); stroke.setColor(Ui.ACCENT);
        Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG); fill.setColor(Color.WHITE);
        List<Handle> hs = handles(m);
        if ("image".equals(m.kind) && hs.size() == 5) {
            Path q = new Path(); q.moveTo(hs.get(0).p.x, hs.get(0).p.y);
            for (int i = 1; i < 4; i++) q.lineTo(hs.get(i).p.x, hs.get(i).p.y);
            q.close();
            Paint dash = new Paint(stroke); dash.setPathEffect(new DashPathEffect(new float[]{8 * d, 6 * d}, 0));
            c.drawPath(q, dash);
            PointF tm = new PointF((hs.get(0).p.x + hs.get(1).p.x) / 2, (hs.get(0).p.y + hs.get(1).p.y) / 2);
            c.drawLine(tm.x, tm.y, hs.get(4).p.x, hs.get(4).p.y, stroke);
        }
        for (Handle h : hs) {
            float r = ("rot".equals(h.id) ? 13 : 9) * d;
            c.drawCircle(h.p.x, h.p.y, r, fill);
            c.drawCircle(h.p.x, h.p.y, r, stroke);
            if ("rot".equals(h.id)) {
                c.save(); c.translate(h.p.x - 9 * d, h.p.y - 9 * d); c.scale(18 * d / 24f, 18 * d / 24f);
                Ui.Icons.draw(c, "rotate", Ui.ACCENT); c.restore();
            }
        }
    }

    void drawCrop(Canvas c) {
        RectF r = cropDraft != null ? cropDraft : new RectF(crop);
        PointF a = toScreen(r.left, r.top), b = toScreen(r.right, r.bottom);
        Paint dim = new Paint(); dim.setColor(0x99000000);
        c.drawRect(0, 0, getWidth(), a.y, dim); c.drawRect(0, b.y, getWidth(), getHeight(), dim);
        c.drawRect(0, a.y, a.x, b.y, dim); c.drawRect(b.x, a.y, getWidth(), b.y, dim);
        Paint s = new Paint(Paint.ANTI_ALIAS_FLAG); s.setStyle(Paint.Style.STROKE); s.setColor(Color.WHITE); s.setStrokeWidth(2 * getResources().getDisplayMetrics().density);
        c.drawRect(a.x, a.y, b.x, b.y, s);
        float L = 22 * getResources().getDisplayMetrics().density; s.setStrokeWidth(5 * getResources().getDisplayMetrics().density);
        c.drawLine(a.x, a.y, a.x + L, a.y, s); c.drawLine(a.x, a.y, a.x, a.y + L, s);
        c.drawLine(b.x, a.y, b.x - L, a.y, s); c.drawLine(b.x, a.y, b.x, a.y + L, s);
        c.drawLine(b.x, b.y, b.x - L, b.y, s); c.drawLine(b.x, b.y, b.x, b.y - L, s);
        c.drawLine(a.x, b.y, a.x + L, b.y, s); c.drawLine(a.x, b.y, a.x, b.y - L, s);
    }

    void drawDragBox(Canvas c, RectF r) {
        PointF a = toScreen(r.left, r.top), b = toScreen(r.right, r.bottom);
        Paint s = new Paint(Paint.ANTI_ALIAS_FLAG); s.setStyle(Paint.Style.STROKE); s.setColor(Ui.ACCENT); s.setStrokeWidth(2 * getResources().getDisplayMetrics().density);
        s.setPathEffect(new DashPathEffect(new float[]{12, 8}, 0));
        c.drawRect(Math.min(a.x, b.x), Math.min(a.y, b.y), Math.max(a.x, b.x), Math.max(a.y, b.y), s);
    }

    // ---------------- hit testing ----------------
    boolean hits(Mark m, PointF p, float tol) {
        switch (m.kind) {
            case "image": {
                RectF r = m.box();
                float[] q = {p.x, p.y};
                Matrix inv = new Matrix(); inv.setRotate(-m.angle, r.centerX(), r.centerY()); inv.mapPoints(q);
                return r.contains(q[0], q[1]);
            }
            case "text": { RectF r = textBox(m); r.inset(-tol, -tol); return r.contains(p.x, p.y); }
            case "box": case "blur": { RectF r = m.box(); r.inset(-tol - m.width / 2, -tol - m.width / 2); return r.contains(p.x, p.y); }
            case "arrow": return distToSeg(p, m.a, m.b) < tol + m.width;
            default:
                for (int i = 0; i < m.pts.size(); i++) {
                    PointF a = m.pts.get(i), b = i + 1 < m.pts.size() ? m.pts.get(i + 1) : a;
                    if (distToSeg(p, a, b) < tol + m.width / 2) return true;
                }
                return false;
        }
    }

    static float distToSeg(PointF p, PointF a, PointF b) {
        float dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy;
        float t = l < 0.001f ? 0 : Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l));
        return (float) Math.hypot(p.x - (a.x + t * dx), p.y - (a.y + t * dy));
    }

    Mark markAt(PointF p, String kind) {
        float tol = 14 * getResources().getDisplayMetrics().density / scale();
        for (int i = marks.size() - 1; i >= 0; i--) {
            Mark m = marks.get(i);
            if ((kind == null || kind.equals(m.kind) || "image".equals(m.kind)) && hits(m, p, tol)) return m;
        }
        return null;
    }

    // ---------------- touch ----------------
    Mark drawing;
    RectF dragBox;
    String grabbed;          // handle being dragged, "move", or "crop:<edge>"
    Mark grabOrig;
    PointF down, downScreen;
    boolean moved;

    @Override public boolean onTouchEvent(MotionEvent e) {
        pinch.onTouchEvent(e);
        int n = e.getPointerCount();
        if (n >= 2) {
            // two fingers: zoom and move around; anything half-drawn is dropped
            float mx = (e.getX(0) + e.getX(1)) / 2, my = (e.getY(0) + e.getY(1)) / 2;
            if (!pinching) { pinching = true; drawing = null; dragBox = null; grabbed = null; lastMidX = mx; lastMidY = my; }
            else if (zoom > 1.0001f) { panX += mx - lastMidX; panY += my - lastMidY; lastMidX = mx; lastMidY = my; layoutView(); }
            invalidate();
            return true;
        }
        if (pinching) { if (e.getActionMasked() == MotionEvent.ACTION_UP) pinching = false; return true; }
        PointF ip = toImg(e.getX(), e.getY());
        float touch = 24 * getResources().getDisplayMetrics().density;
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN: {
                down = ip; downScreen = new PointF(e.getX(), e.getY()); moved = false;
                if ("crop".equals(tool)) { grabbed = "crop:" + cropEdge(e.getX(), e.getY(), touch); if (cropDraft == null) cropDraft = new RectF(crop); return true; }
                if (sel != null) {
                    for (Handle h : handles(sel)) if (Math.hypot(h.p.x - e.getX(), h.p.y - e.getY()) < touch) { grabbed = h.id; grabOrig = sel.copy(); return true; }
                    if (!"pen".equals(sel.kind) && !"hl".equals(sel.kind) && hits(sel, ip, touch / scale())) { grabbed = "move"; grabOrig = sel.copy(); return true; }
                }
                grabbed = null;
                if ("pen".equals(tool) || "hl".equals(tool)) {
                    drawing = newMark(tool);
                    drawing.pts.add(ip);
                } else if ("arrow".equals(tool) || "box".equals(tool) || "blur".equals(tool)) {
                    drawing = newMark(tool);
                    drawing.a = ip; drawing.b = new PointF(ip.x, ip.y);
                } else if ("extract".equals(tool)) dragBox = new RectF(ip.x, ip.y, ip.x, ip.y);
                invalidate();
                return true;
            }
            case MotionEvent.ACTION_MOVE: {
                if (Math.hypot(e.getX() - downScreen.x, e.getY() - downScreen.y) > 6 * getResources().getDisplayMetrics().density) moved = true;
                if (grabbed != null && grabbed.startsWith("crop:")) { dragCrop(grabbed.substring(5), ip); invalidate(); return true; }
                if (grabbed != null && moved) { dragHandle(ip); invalidate(); return true; }
                if (drawing != null) {
                    if (drawing.pts.size() > 0 || "pen".equals(drawing.kind) || "hl".equals(drawing.kind)) {
                        PointF last = drawing.pts.get(drawing.pts.size() - 1);
                        if (Math.hypot(ip.x - last.x, ip.y - last.y) * scale() > 2) drawing.pts.add(ip);
                    } else drawing.b = ip;
                } else if (dragBox != null) { dragBox.right = ip.x; dragBox.bottom = ip.y; }
                invalidate();
                return true;
            }
            case MotionEvent.ACTION_UP: {
                if (grabbed != null) {
                    String g = grabbed; grabbed = null;
                    if (g.startsWith("crop:")) { cropStart = null; invalidate(); return true; }
                    if (!moved && "move".equals(g) && "text".equals(sel.kind) && listener != null) listener.textAt(sel.a, sel);   // tap selected text: edit it
                    invalidate();
                    return true;
                }
                if (!moved) { tap(ip); drawing = null; dragBox = null; invalidate(); return true; }
                if (drawing != null) {
                    Mark d = drawing; drawing = null;
                    boolean big = d.pts.size() > 1 || Math.hypot(d.b.x - d.a.x, d.b.y - d.a.y) * scale() > 10;
                    if (big) {
                        push(); marks.add(d);
                        boolean keepSelected = !"pen".equals(d.kind) && !"hl".equals(d.kind);
                        sel = keepSelected ? d : null;
                        if (listener != null) listener.selected(sel);
                    }
                } else if (dragBox != null) {
                    RectF r = new RectF(dragBox); r.sort(); dragBox = null;
                    if (listener != null && r.width() * scale() > 12 && r.height() * scale() > 12)
                        listener.extract(new Rect(Math.round(r.left) - crop.left, Math.round(r.top) - crop.top, Math.round(r.right) - crop.left, Math.round(r.bottom) - crop.top));
                }
                invalidate();
                return true;
            }
            case MotionEvent.ACTION_CANCEL: drawing = null; dragBox = null; grabbed = null; invalidate(); return true;
        }
        return false;
    }

    /** A tap without a drag: select a mark, erase it, or place text. */
    void tap(PointF ip) {
        if ("eraser".equals(tool)) {
            Mark m = markAt(ip, null);
            if (m != null) { push(); marks.remove(m); if (sel == m) { sel = null; if (listener != null) listener.selected(null); } }
            return;
        }
        if ("crop".equals(tool) || "extract".equals(tool)) return;
        if ("text".equals(tool)) {
            Mark m = markAt(ip, "text");
            if (m != null && "text".equals(m.kind)) { select(m); if (listener != null) listener.textAt(m.a, m); }
            else if (m != null) select(m);
            else if (listener != null) { select(null); listener.textAt(ip, null); }
            return;
        }
        Mark m = markAt(ip, "select".equals(tool) ? null : tool);
        select(m);
    }

    void select(Mark m) { sel = m; if (listener != null) listener.selected(m); invalidate(); }

    Mark newMark(String kind) {
        Mark m = new Mark();
        m.kind = kind; m.color = color;
        m.width = width / fit;            // thickness is in screen pixels at 100% zoom
        m.opacity = hlOpacity;
        m.style = "arrow".equals(kind) ? arrowStyle : "box".equals(kind) ? boxStyle : "blur".equals(kind) ? blurStyle : "straight";
        m.round = boxRound; m.bold = textBold; m.shadow = textShadow; m.size = textSize / fit;
        if ("blur".equals(kind)) m.width = Math.max(4, width) / fit;
        return m;
    }

    void dragHandle(PointF ip) {
        if (sel == null || grabOrig == null) return;
        int i = marks.indexOf(sel);
        if (i < 0) return;
        if (!moved) return;
        if (undoPending) { push(); undoPending = false; }
        Mark c = grabOrig.copy();
        float dx = ip.x - down.x, dy = ip.y - down.y;
        String g = grabbed;
        if ("move".equals(g)) {
            c.a.offset(dx, dy); c.b.offset(dx, dy);
            for (PointF p : c.pts) p.offset(dx, dy);
        } else if ("a".equals(g)) c.a.offset(dx, dy);
        else if ("b".equals(g)) c.b.offset(dx, dy);
        else if ("rot".equals(g)) {
            PointF cc = grabOrig.centre();
            double a0 = Math.atan2(down.y - cc.y, down.x - cc.x), a1 = Math.atan2(ip.y - cc.y, ip.x - cc.x);
            double ang = grabOrig.angle + Math.toDegrees(a1 - a0);
            ang = ((ang % 360) + 540) % 360 - 180;
            double q = Math.round(ang / 90) * 90;
            if (Math.abs(ang - q) < 4) ang = q;            // snaps to straight
            c.angle = (float) ang;
        } else if ("text".equals(c.kind)) {
            RectF r0 = textBox(grabOrig);
            float ax = g.contains("w") ? r0.right : r0.left, ay = g.contains("n") ? r0.bottom : r0.top;
            float nx = (g.contains("w") ? r0.left : r0.right) + dx, ny = (g.contains("n") ? r0.top : r0.bottom) + dy;
            float f = Math.max(0.15f, Math.max(Math.abs(nx - ax) / Math.max(1, r0.width()), Math.abs(ny - ay) / Math.max(1, r0.height())));
            c.size = grabOrig.size * f;
            RectF r1 = textBox(c);
            c.a = new PointF(g.contains("w") ? ax - r1.width() : ax, g.contains("n") ? ay - r1.height() : ay);
        } else {
            // corners of a box / blur / picture (pictures keep their shape and can be turned)
            RectF r0 = grabOrig.box();
            float[] lp = {ip.x, ip.y, down.x, down.y};
            if ("image".equals(c.kind) && grabOrig.angle != 0) { Matrix inv = new Matrix(); inv.setRotate(-grabOrig.angle, r0.centerX(), r0.centerY()); inv.mapPoints(lp); }
            float ldx = lp[0] - lp[2], ldy = lp[1] - lp[3];
            float L = r0.left, T = r0.top, R = r0.right, B = r0.bottom;
            if (g.contains("w")) L += ldx; if (g.contains("e")) R += ldx;
            if (g.contains("n")) T += ldy; if (g.contains("s")) B += ldy;
            if ("image".equals(c.kind)) {
                float ax = g.contains("w") ? r0.right : r0.left, ay = g.contains("n") ? r0.bottom : r0.top;
                float f = Math.max(Math.abs((g.contains("w") ? L : R) - ax) / Math.max(1, r0.width()), Math.abs((g.contains("n") ? T : B) - ay) / Math.max(1, r0.height()));
                f = Math.max(f, 0.05f);
                float w = r0.width() * f, h = r0.height() * f;
                L = g.contains("w") ? ax - w : ax; T = g.contains("n") ? ay - h : ay; R = L + w; B = T + h;
            }
            c.a = new PointF(L, T); c.b = new PointF(R, B);
            if ("image".equals(c.kind) && grabOrig.angle != 0) {
                // worked out unturned around the old centre: slide it so it turns around its own centre without the anchor moving
                RectF nb = c.box();
                float[] cw = {nb.centerX(), nb.centerY()};
                Matrix m = new Matrix(); m.setRotate(grabOrig.angle, r0.centerX(), r0.centerY()); m.mapPoints(cw);
                float sx = cw[0] - nb.centerX(), sy = cw[1] - nb.centerY();
                c.a.offset(sx, sy); c.b.offset(sx, sy);
            }
        }
        marks.set(i, c);
        sel = c;
    }

    boolean undoPending;

    @Override public boolean dispatchTouchEvent(MotionEvent e) {
        if (e.getActionMasked() == MotionEvent.ACTION_DOWN) undoPending = true;   // a handle drag becomes one undo step once it moves
        return super.dispatchTouchEvent(e);
    }

    String cropEdge(float x, float y, float touch) {
        RectF r = cropDraft != null ? cropDraft : new RectF(crop);
        PointF a = toScreen(r.left, r.top), b = toScreen(r.right, r.bottom);
        String v = Math.abs(y - a.y) < touch ? "n" : Math.abs(y - b.y) < touch ? "s" : "";
        String h = Math.abs(x - a.x) < touch ? "w" : Math.abs(x - b.x) < touch ? "e" : "";
        String id = v + h;
        return id.length() > 0 ? id : (x > a.x && x < b.x && y > a.y && y < b.y ? "move" : "new");
    }

    RectF cropStart;
    void dragCrop(String edge, PointF ip) {
        if (cropStart == null || !moved) cropStart = new RectF(cropDraft);
        RectF r = new RectF(cropStart);
        float dx = ip.x - down.x, dy = ip.y - down.y;
        if ("new".equals(edge)) r = new RectF(Math.min(down.x, ip.x), Math.min(down.y, ip.y), Math.max(down.x, ip.x), Math.max(down.y, ip.y));
        else if ("move".equals(edge)) r.offset(dx, dy);
        else {
            if (edge.contains("w")) r.left += dx; if (edge.contains("e")) r.right += dx;
            if (edge.contains("n")) r.top += dy; if (edge.contains("s")) r.bottom += dy;
        }
        r.left = Math.max(0, r.left); r.top = Math.max(0, r.top);
        r.right = Math.min(img.getWidth(), r.right); r.bottom = Math.min(img.getHeight(), r.bottom);
        cropDraft = r;
    }

    void endCropDrag() { cropStart = null; }
}
