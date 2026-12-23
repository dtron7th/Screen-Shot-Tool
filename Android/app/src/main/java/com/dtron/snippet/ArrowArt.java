package com.dtron.snippet;

import android.graphics.Canvas;
import android.graphics.DashPathEffect;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PointF;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Random;

/** The 20 arrow styles of the editor's Arrow tab — the same drawing as the Windows app (ArrowArt.cs). */
final class ArrowArt {
    static final class Style {
        final String id, name, group;
        Style(String id, String name, String group) { this.id = id; this.name = name; this.group = group; }
    }

    static final String[] GROUPS = {"Straight", "Curved", "Wavy & loops", "Bold & special"};

    static final Style[] ALL = {
            new Style("straight", "Arrow", "Straight"),
            new Style("open", "Open arrow", "Straight"),
            new Style("double", "Double arrow", "Straight"),
            new Style("dashed", "Dashed", "Straight"),
            new Style("dotted", "Dotted", "Straight"),

            new Style("curve", "Curve", "Curved"),
            new Style("curve2", "Curve (other side)", "Curved"),
            new Style("curvedash", "Dashed curve", "Curved"),
            new Style("scurve", "S-curve", "Curved"),
            new Style("elbow", "Elbow", "Curved"),

            new Style("wavy", "Wavy", "Wavy & loops"),
            new Style("wavydot", "Dotted wavy", "Wavy & loops"),
            new Style("loop", "Loop", "Wavy & loops"),
            new Style("coil", "Coil", "Wavy & loops"),
            new Style("zigzag", "Zigzag", "Wavy & loops"),

            new Style("block", "Block", "Bold & special"),
            new Style("blocksolid", "Solid block", "Bold & special"),
            new Style("doubleline", "Double line", "Bold & special"),
            new Style("taper", "Tapered", "Bold & special"),
            new Style("sketch", "Sketch", "Bold & special"),
    };

    static Style get(String id) { for (Style s : ALL) if (s.id.equals(id)) return s; return ALL[0]; }

    // ---- small vector helpers ----
    static PointF add(PointF a, PointF b) { return new PointF(a.x + b.x, a.y + b.y); }
    static PointF sub(PointF a, PointF b) { return new PointF(a.x - b.x, a.y - b.y); }
    static PointF mul(PointF a, float k) { return new PointF(a.x * k, a.y * k); }
    static float dist(PointF a, PointF b) { float x = a.x - b.x, y = a.y - b.y; return (float) Math.sqrt(x * x + y * y); }
    static PointF norm(PointF v) { float l = (float) Math.sqrt(v.x * v.x + v.y * v.y); return l < 1e-4f ? new PointF(1, 0) : new PointF(v.x / l, v.y / l); }
    static PointF perp(PointF u) { return new PointF(-u.y, u.x); }

    static List<PointF> quad(PointF a, PointF c, PointF b, int n) {
        List<PointF> l = new ArrayList<>();
        for (int i = 0; i <= n; i++) {
            float t = i / (float) n, m = 1 - t;
            l.add(new PointF(m * m * a.x + 2 * m * t * c.x + t * t * b.x, m * m * a.y + 2 * m * t * c.y + t * t * b.y));
        }
        return l;
    }

    static List<PointF> cubic(PointF a, PointF c1, PointF c2, PointF b, int n) {
        List<PointF> l = new ArrayList<>();
        for (int i = 0; i <= n; i++) {
            float t = i / (float) n, m = 1 - t;
            float k0 = m * m * m, k1 = 3 * m * m * t, k2 = 3 * m * t * t, k3 = t * t * t;
            l.add(new PointF(k0 * a.x + k1 * c1.x + k2 * c2.x + k3 * b.x, k0 * a.y + k1 * c1.y + k2 * c2.y + k3 * b.y));
        }
        return l;
    }

    /** The centre line of the arrow (used for drawing and for the eraser). */
    static List<PointF> path(String id, PointF A, PointF B, float w, float hand) {
        float len = dist(A, B);
        List<PointF> pts = new ArrayList<>();
        if (len < 1) { pts.add(A); pts.add(B); return pts; }
        PointF u = norm(sub(B, A)), n = mul(perp(u), hand), mid = mul(add(A, B), 0.5f);
        switch (id) {
            case "curve": return quad(A, add(mid, mul(n, len * 0.28f)), B, 48);
            case "curve2": return quad(A, add(mid, mul(n, -len * 0.28f)), B, 48);
            case "curvedash": return quad(A, add(mid, mul(n, len * 0.22f)), B, 48);
            case "scurve":
                return cubic(A, add(add(A, mul(u, len * 0.35f)), mul(n, len * 0.3f)), add(add(A, mul(u, len * 0.65f)), mul(n, -len * 0.3f)), B, 64);
            case "elbow": {
                pts.add(A);
                // bend so the last leg (the one with the head) is the longer one
                PointF corner = Math.abs(B.x - A.x) >= Math.abs(B.y - A.y) ? new PointF(A.x, B.y) : new PointF(B.x, A.y);
                if (dist(corner, A) > 2 && dist(corner, B) > 2) pts.add(corner);
                pts.add(B);
                return pts;
            }
            case "wavy": case "wavydot": {
                float amp = Math.max(len * 0.045f, w * 1.6f);
                int waves = Math.max(2, Math.min(12, Math.round(len / (amp * 7))));
                int N = waves * 18;
                for (int i = 0; i <= N; i++) {
                    float t = i / (float) N;
                    float env = Math.min(1f, Math.min((1 - t) / 0.15f, t / 0.04f + 0.001f));   // flatten near the head so it points straight
                    float off = amp * (float) Math.sin(2 * Math.PI * waves * t) * env;
                    pts.add(add(add(A, mul(u, len * t)), mul(n, off)));
                }
                return pts;
            }
            case "zigzag": {
                float amp = Math.max(len * 0.05f, w * 2f);
                int segs = Math.max(4, Math.min(24, Math.round(len / (amp * 1.6f))));
                for (int i = 0; i <= segs; i++) {
                    float t = i / (float) segs * 0.84f;
                    float off = i == 0 || i == segs ? 0 : (i % 2 == 1 ? amp : -amp);
                    pts.add(add(add(A, mul(u, len * t)), mul(n, off)));
                }
                pts.add(B);
                return pts;
            }
            case "loop": {
                float R = Math.max(len * 0.11f, w * 3);
                PointF M = add(A, mul(u, len * 0.45f)), c = add(M, mul(n, -R));
                pts.add(A);
                for (int i = 0; i <= 48; i++) {
                    double f = (-90 + 360.0 * i / 48) * Math.PI / 180;   // a full circle that leaves and returns to M heading forward
                    pts.add(add(c, add(mul(u, R * (float) Math.cos(f)), mul(n, -R * (float) Math.sin(f)))));
                }
                pts.add(B);
                return pts;
            }
            case "coil": {
                float body = len * 0.84f;
                int k = Math.max(2, Math.min(6, Math.round(body / (w * 9 + 18))));
                float a = body / (float) (2 * Math.PI * k), b = a * 2.3f;
                int N = k * 40;
                for (int i = 0; i <= N; i++) {
                    double th = 2 * Math.PI * k * i / N;
                    float x = (float) (a * th - b * Math.sin(th)), y = (float) (-b * (1 - Math.cos(th)));
                    pts.add(add(add(A, mul(u, x)), mul(n, y)));
                }
                pts.add(B);
                return pts;
            }
        }
        pts.add(A); pts.add(B);
        return pts;
    }

    static String headOf(String id) {
        switch (id) {
            case "open": case "dotted": case "curve2": case "curvedash": case "wavy": case "wavydot": case "loop": case "sketch": return "open";
            case "double": return "double";
            default: return "filled";
        }
    }

    static int dashOf(String id) {
        switch (id) { case "dashed": case "curvedash": return 1; case "dotted": case "wavydot": return 2; }
        return 0;
    }

    /** Walk back from the end (or start) of the line by `back` and return the point there. */
    static PointF back(List<PointF> pts, float back, boolean fromStart) {
        int n = pts.size();
        float acc = 0;
        for (int i = 0; i < n - 1; i++) {
            PointF p = fromStart ? pts.get(i) : pts.get(n - 1 - i), q = fromStart ? pts.get(i + 1) : pts.get(n - 2 - i);
            float d = dist(p, q);
            if (acc + d >= back) { float t = (back - acc) / Math.max(d, 1e-4f); return add(p, mul(sub(q, p), t)); }
            acc += d;
        }
        return fromStart ? pts.get(n - 1) : pts.get(0);
    }

    /** Remove `cut` length from the end (or start) of a polyline. */
    static List<PointF> trim(List<PointF> pts, float cut, boolean atStart) {
        List<PointF> l = new ArrayList<>(pts);
        if (atStart) Collections.reverse(l);
        float left = cut;
        while (l.size() > 1) {
            PointF last = l.get(l.size() - 1), prev = l.get(l.size() - 2);
            float d = dist(last, prev);
            if (d > left) { l.set(l.size() - 1, add(last, mul(sub(prev, last), left / d))); break; }
            left -= d;
            l.remove(l.size() - 1);
        }
        if (atStart) Collections.reverse(l);
        return l;
    }

    static Paint stroke(int c, float w) {
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        p.setStyle(Paint.Style.STROKE); p.setColor(c); p.setStrokeWidth(w);
        p.setStrokeCap(Paint.Cap.ROUND); p.setStrokeJoin(Paint.Join.ROUND);
        return p;
    }

    static Paint fill(int c) { Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); p.setStyle(Paint.Style.FILL); p.setColor(c); return p; }

    static Path poly(PointF[] pts, boolean close) {
        Path p = new Path();
        p.moveTo(pts[0].x, pts[0].y);
        for (int i = 1; i < pts.length; i++) p.lineTo(pts[i].x, pts[i].y);
        if (close) p.close();
        return p;
    }

    static Path lines(List<PointF> pts) { return poly(pts.toArray(new PointF[0]), false); }

    static void head(Canvas g, PointF tip, PointF from, float hl, int c, float w, boolean filled) {
        PointF d = norm(sub(tip, from)), p = perp(d);
        float hw = hl * 0.58f;
        PointF baseP = sub(tip, mul(d, hl));
        if (filled) {
            Path tri = poly(new PointF[]{tip, add(baseP, mul(p, hw)), sub(tip, mul(d, hl * 0.8f)), sub(baseP, mul(p, hw))}, true);
            g.drawPath(tri, fill(c));
            g.drawPath(tri, stroke(c, Math.max(1f, w * 0.35f)));
        } else g.drawPath(poly(new PointF[]{add(baseP, mul(p, hw)), tip, sub(baseP, mul(p, hw))}, false), stroke(c, w));
    }

    static void draw(Canvas g, String id, PointF A, PointF B, int c, float w, float hand) {
        float len = dist(A, B);
        if (len < 0.5f) return;
        float hl = Math.max(w * 3.4f, 7f);
        hl = Math.min(hl, len * 0.45f);
        PointF u = norm(sub(B, A)), n = mul(perp(u), hand);

        switch (id) {
            case "block": case "blocksolid": {
                float sw = Math.max(w * 2.2f, len * 0.07f), hw = sw * 2.3f, hb = Math.min(len * 0.45f, hw * 1.8f);
                PointF bs = sub(B, mul(u, hb));
                Path pl = poly(new PointF[]{add(A, mul(n, sw)), add(bs, mul(n, sw)), add(bs, mul(n, hw)), B, sub(bs, mul(n, hw)), sub(bs, mul(n, sw)), sub(A, mul(n, sw))}, true);
                if ("blocksolid".equals(id)) g.drawPath(pl, fill(c));
                g.drawPath(pl, stroke(c, Math.max(1f, w * 0.75f)));
                return;
            }
            case "doubleline": {
                float gap = w * 1.4f + 1, h2 = hl * 1.3f;
                PointF bs = sub(B, mul(u, h2 * 0.75f));
                Paint p = stroke(c, w);
                PointF a1 = add(A, mul(n, gap)), b1 = add(bs, mul(n, gap)), a2 = sub(A, mul(n, gap)), b2 = sub(bs, mul(n, gap));
                g.drawLine(a1.x, a1.y, b1.x, b1.y, p);
                g.drawLine(a2.x, a2.y, b2.x, b2.y, p);
                PointF hb = sub(B, mul(u, h2));
                float hw = gap + h2 * 0.6f;
                g.drawPath(poly(new PointF[]{add(hb, mul(n, hw)), B, sub(hb, mul(n, hw))}, false), p);
                return;
            }
            case "taper": {
                PointF bs = sub(B, mul(u, hl * 0.75f));
                float wa = Math.max(0.6f, w * 0.15f), wb = w * 0.95f;
                g.drawPath(poly(new PointF[]{add(A, mul(n, wa)), add(bs, mul(n, wb)), sub(bs, mul(n, wb)), sub(A, mul(n, wa))}, true), fill(c));
                head(g, B, A, Math.max(hl, w * 3.6f), c, w, true);
                return;
            }
            case "sketch": {
                Random r = new Random((int) (A.x * 7 + A.y * 13 + B.x * 17 + B.y * 19));
                int alpha = Math.min(255, ((c >>> 24) * 200) / 255);
                Paint p = stroke((c & 0xFFFFFF) | (alpha << 24), Math.max(0.8f, w * 0.75f));
                for (int pass = 0; pass < 3; pass++) {
                    List<PointF> l = new ArrayList<>();
                    float jitter = w * 0.7f, off = (float) (r.nextDouble() - 0.5) * jitter;
                    for (int i = 0; i <= 24; i++) {
                        off += (float) (r.nextDouble() - 0.5) * jitter * 0.6f;
                        off = Math.max(-jitter, Math.min(jitter, off));
                        l.add(add(add(A, mul(u, len * i / 24f)), mul(n, off)));
                    }
                    g.drawPath(lines(l), p);
                    PointF hb = sub(B, mul(u, hl * (1.05f + 0.1f * pass)));
                    float hw = hl * 0.6f;
                    PointF j1 = mul(n, (float) (r.nextDouble() - 0.5) * jitter), j2 = mul(u, (float) (r.nextDouble() - 0.5) * jitter);
                    g.drawPath(poly(new PointF[]{add(add(hb, mul(n, hw)), j1), add(B, j2), add(sub(hb, mul(n, hw)), j1)}, false), p);
                }
                return;
            }
        }

        List<PointF> pts = path(id, A, B, w, hand);
        String head = headOf(id);
        PointF endFrom = back(pts, hl, false), startFrom = back(pts, hl, true);
        List<PointF> line = pts;
        if ("filled".equals(head) || "double".equals(head)) line = trim(line, hl * 0.72f, false);
        if ("double".equals(head)) line = trim(line, hl * 0.72f, true);
        Paint p = stroke(c, w);
        int dash = dashOf(id);
        if (dash == 1) p.setPathEffect(new DashPathEffect(new float[]{2.6f * w, 1.9f * w}, 0));
        else if (dash == 2) p.setPathEffect(new DashPathEffect(new float[]{0.01f * w, 2.1f * w}, 0));
        if (line.size() >= 2) g.drawPath(lines(line), p);
        head(g, pts.get(pts.size() - 1), endFrom, hl, c, w, !"open".equals(head));
        if ("double".equals(head)) head(g, pts.get(0), startFrom, hl, c, w, true);
    }

    /** Distance from a point to the arrow (for tapping it and for the eraser). */
    static float distanceTo(String id, PointF A, PointF B, float w, PointF p, float hand) {
        List<PointF> pts = path(id, A, B, w, hand);
        float best = Float.MAX_VALUE;
        for (int i = 0; i < pts.size() - 1; i++) {
            PointF a = pts.get(i), b = pts.get(i + 1);
            float dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
            float t = l2 == 0 ? 0 : Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l2));
            float x = a.x + t * dx - p.x, y = a.y + t * dy - p.y;
            best = Math.min(best, (float) Math.sqrt(x * x + y * y));
        }
        if ("block".equals(id) || "blocksolid".equals(id)) best -= Math.max(w * 2.2f, dist(A, B) * 0.07f);
        if ("doubleline".equals(id)) best -= w * 1.4f + 1;
        return best;
    }

    /** Little preview of a style, for the style list (drawn in a w×h box). */
    static android.graphics.drawable.Drawable preview(final String id, final int color) {
        return new android.graphics.drawable.Drawable() {
            @Override public void draw(Canvas c) {
                android.graphics.Rect rr = getBounds();
                android.graphics.RectF r = new android.graphics.RectF(rr);
                float px = r.width() * 0.16f, py = r.height() * 0.2f;
                PointF a = new PointF(r.left + px, r.bottom - py - r.height() * 0.12f), b = new PointF(r.right - px, r.top + py + r.height() * 0.12f);
                if ("elbow".equals(id)) { a = new PointF(r.left + px, r.top + py + 2); b = new PointF(r.right - px, r.bottom - py); }
                if (java.util.Arrays.asList("loop", "coil", "wavy", "wavydot", "zigzag", "curve", "curve2", "curvedash", "scurve").contains(id)) {
                    a = new PointF(r.left + px, r.top + r.height() * 0.62f); b = new PointF(r.right - px, r.top + r.height() * 0.5f);
                }
                if ("curve".equals(id) || "curvedash".equals(id)) { a.y += r.height() * 0.12f; b.y += r.height() * 0.12f; }
                if ("curve2".equals(id)) { a.y -= r.height() * 0.12f; b.y -= r.height() * 0.12f; }
                if ("loop".equals(id)) { a.y += r.height() * 0.1f; b.y += r.height() * 0.1f; }
                if ("coil".equals(id)) { a.y += r.height() * 0.12f; b.y += r.height() * 0.12f; }
                c.save(); c.clipRect(r);
                float w = Math.max(2f, r.height() * 0.055f);
                ArrowArt.draw(c, id, a, b, color, w, 1);
                c.restore();
            }
            @Override public void setAlpha(int a) { }
            @Override public void setColorFilter(android.graphics.ColorFilter f) { }
            @Override public int getOpacity() { return android.graphics.PixelFormat.TRANSLUCENT; }
        };
    }
}
