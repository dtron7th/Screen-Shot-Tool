// Sozin - X · Snippet Tool — the 20 arrow styles of the editor's Arrow tab.
// Every style is drawn between the two points you drag (A → B); heads follow the line's direction, even on curves.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Sozin
{
    static class ArrowArt
    {
        public sealed class Style
        {
            public readonly string Id, Name, Group;
            public Style(string id, string name, string group) { Id = id; Name = name; Group = group; }
        }

        public static readonly string[] Groups = { "Straight", "Curved", "Wavy & loops", "Bold & special" };

        public static readonly Style[] All =
        {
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

        public static Style Get(string id)
        {
            foreach (Style s in All) if (s.Id == id) return s;
            return All[0];
        }

        // ---- small vector helpers ----
        static PointF Add(PointF a, PointF b) { return new PointF(a.X + b.X, a.Y + b.Y); }
        static PointF Sub(PointF a, PointF b) { return new PointF(a.X - b.X, a.Y - b.Y); }
        static PointF Mul(PointF a, float k) { return new PointF(a.X * k, a.Y * k); }
        static float Dist(PointF a, PointF b) { float x = a.X - b.X, y = a.Y - b.Y; return (float)Math.Sqrt(x * x + y * y); }
        static PointF Norm(PointF v) { float l = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y); return l < 1e-4f ? new PointF(1, 0) : new PointF(v.X / l, v.Y / l); }
        static PointF Perp(PointF u) { return new PointF(-u.Y, u.X); }

        static List<PointF> Quad(PointF a, PointF c, PointF b, int n)
        {
            List<PointF> l = new List<PointF>();
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, m = 1 - t;
                l.Add(new PointF(m * m * a.X + 2 * m * t * c.X + t * t * b.X, m * m * a.Y + 2 * m * t * c.Y + t * t * b.Y));
            }
            return l;
        }

        static List<PointF> Cubic(PointF a, PointF c1, PointF c2, PointF b, int n)
        {
            List<PointF> l = new List<PointF>();
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, m = 1 - t;
                float k0 = m * m * m, k1 = 3 * m * m * t, k2 = 3 * m * t * t, k3 = t * t * t;
                l.Add(new PointF(k0 * a.X + k1 * c1.X + k2 * c2.X + k3 * b.X, k0 * a.Y + k1 * c1.Y + k2 * c2.Y + k3 * b.Y));
            }
            return l;
        }

        // The centre line of the arrow (used for drawing and for the eraser)
        public static List<PointF> Path(string id, PointF A, PointF B, float w, float hand = 1)
        {
            float len = Dist(A, B);
            List<PointF> pts = new List<PointF>();
            if (len < 1) { pts.Add(A); pts.Add(B); return pts; }
            PointF u = Norm(Sub(B, A)), n = Mul(Perp(u), hand), mid = Mul(Add(A, B), 0.5f);
            switch (id)
            {
                case "curve": return Quad(A, Add(mid, Mul(n, len * 0.28f)), B, 48);
                case "curve2": return Quad(A, Add(mid, Mul(n, -len * 0.28f)), B, 48);
                case "curvedash": return Quad(A, Add(mid, Mul(n, len * 0.22f)), B, 48);
                case "scurve":
                    return Cubic(A, Add(Add(A, Mul(u, len * 0.35f)), Mul(n, len * 0.3f)), Add(Add(A, Mul(u, len * 0.65f)), Mul(n, -len * 0.3f)), B, 64);
                case "elbow":
                    {
                        pts.Add(A);
                        // bend so the last leg (the one with the head) is the longer one
                        PointF corner = Math.Abs(B.X - A.X) >= Math.Abs(B.Y - A.Y) ? new PointF(A.X, B.Y) : new PointF(B.X, A.Y);
                        if (Dist(corner, A) > 2 && Dist(corner, B) > 2) pts.Add(corner);
                        pts.Add(B);
                        return pts;
                    }
                case "wavy":
                case "wavydot":
                    {
                        float amp = Math.Max(len * 0.045f, w * 1.6f);
                        int waves = Math.Max(2, Math.Min(12, (int)Math.Round(len / (amp * 7))));
                        int N = waves * 18;
                        for (int i = 0; i <= N; i++)
                        {
                            float t = i / (float)N;
                            float env = Math.Min(1f, Math.Min((1 - t) / 0.15f, t / 0.04f + 0.001f));   // flatten near the head so it points straight
                            float off = amp * (float)Math.Sin(2 * Math.PI * waves * t) * env;
                            pts.Add(Add(Add(A, Mul(u, len * t)), Mul(n, off)));
                        }
                        return pts;
                    }
                case "zigzag":
                    {
                        float amp = Math.Max(len * 0.05f, w * 2f);
                        int segs = Math.Max(4, Math.Min(24, (int)Math.Round(len / (amp * 1.6f))));
                        for (int i = 0; i <= segs; i++)
                        {
                            float t = i / (float)segs * 0.84f;
                            float off = i == 0 || i == segs ? 0 : (i % 2 == 1 ? amp : -amp);
                            pts.Add(Add(Add(A, Mul(u, len * t)), Mul(n, off)));
                        }
                        pts.Add(B);
                        return pts;
                    }
                case "loop":
                    {
                        float R = Math.Max(len * 0.11f, w * 3);
                        PointF M = Add(A, Mul(u, len * 0.45f)), c = Add(M, Mul(n, -R));
                        pts.Add(A);
                        for (int i = 0; i <= 48; i++)
                        {
                            double f = (-90 + 360.0 * i / 48) * Math.PI / 180;   // a full circle that leaves and returns to M heading forward
                            pts.Add(Add(c, Add(Mul(u, R * (float)Math.Cos(f)), Mul(n, -R * (float)Math.Sin(f)))));
                        }
                        pts.Add(B);
                        return pts;
                    }
                case "coil":
                    {
                        float body = len * 0.84f;
                        int k = Math.Max(2, Math.Min(6, (int)Math.Round(body / (w * 9 + 18))));
                        float a = body / (float)(2 * Math.PI * k), b = a * 2.3f;
                        int N = k * 40;
                        for (int i = 0; i <= N; i++)
                        {
                            double th = 2 * Math.PI * k * i / N;
                            float x = (float)(a * th - b * Math.Sin(th)), y = (float)(-b * (1 - Math.Cos(th)));
                            pts.Add(Add(Add(A, Mul(u, x)), Mul(n, y)));
                        }
                        pts.Add(B);
                        return pts;
                    }
            }
            pts.Add(A); pts.Add(B);
            return pts;
        }

        static string HeadOf(string id)
        {
            switch (id)
            {
                case "open": case "dotted": case "curve2": case "curvedash": case "wavy": case "wavydot": case "loop": case "sketch": return "open";
                case "double": return "double";
                default: return "filled";
            }
        }

        static int DashOf(string id)
        {
            switch (id) { case "dashed": case "curvedash": return 1; case "dotted": case "wavydot": return 2; }
            return 0;
        }

        // Walk back from the end of the line by `back` and return the point there
        static PointF Back(List<PointF> pts, float back, bool fromStart)
        {
            int n = pts.Count;
            float acc = 0;
            for (int i = 0; i < n - 1; i++)
            {
                PointF p = fromStart ? pts[i] : pts[n - 1 - i], q = fromStart ? pts[i + 1] : pts[n - 2 - i];
                float d = Dist(p, q);
                if (acc + d >= back) { float t = (back - acc) / Math.Max(d, 1e-4f); return Add(p, Mul(Sub(q, p), t)); }
                acc += d;
            }
            return fromStart ? pts[n - 1] : pts[0];
        }

        // Remove `cut` length from the end (or start) of a polyline
        static List<PointF> Trim(List<PointF> pts, float cut, bool atStart)
        {
            List<PointF> l = new List<PointF>(pts);
            if (atStart) l.Reverse();
            float left = cut;
            while (l.Count > 1)
            {
                PointF last = l[l.Count - 1], prev = l[l.Count - 2];
                float d = Dist(last, prev);
                if (d > left) { l[l.Count - 1] = Add(last, Mul(Sub(prev, last), left / d)); break; }
                left -= d;
                l.RemoveAt(l.Count - 1);
            }
            if (atStart) l.Reverse();
            return l;
        }

        static void Head(Graphics g, PointF tip, PointF from, float hl, Color c, float w, bool filled)
        {
            PointF d = Norm(Sub(tip, from)), p = Perp(d);
            float hw = hl * 0.58f;
            PointF baseP = Sub(tip, Mul(d, hl));
            if (filled)
            {
                PointF[] tri = { tip, Add(baseP, Mul(p, hw)), Sub(tip, Mul(d, hl * 0.8f)), Sub(baseP, Mul(p, hw)) };
                using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, tri);
                using (Pen pen = new Pen(c, Math.Max(1f, w * 0.35f))) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, tri); }
            }
            else
                using (Pen pen = new Pen(c, w))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] { Add(baseP, Mul(p, hw)), tip, Sub(baseP, Mul(p, hw)) });
                }
        }

        public static void Draw(Graphics g, string id, PointF A, PointF B, Color c, float w, float hand = 1)
        {
            float len = Dist(A, B);
            if (len < 0.5f) return;
            float hl = Math.Max(w * 3.4f, 7f);
            hl = Math.Min(hl, len * 0.45f);
            PointF u = Norm(Sub(B, A)), n = Mul(Perp(u), hand);

            switch (id)
            {
                case "block":
                case "blocksolid":
                    {
                        float sw = Math.Max(w * 2.2f, len * 0.07f), hw = sw * 2.3f, hb = Math.Min(len * 0.45f, hw * 1.8f);
                        PointF bs = Sub(B, Mul(u, hb));
                        PointF[] poly = { Add(A, Mul(n, sw)), Add(bs, Mul(n, sw)), Add(bs, Mul(n, hw)), B, Sub(bs, Mul(n, hw)), Sub(bs, Mul(n, sw)), Sub(A, Mul(n, sw)) };
                        if (id == "blocksolid") using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, poly);
                        using (Pen p = new Pen(c, Math.Max(1f, w * 0.75f))) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, poly); }
                        return;
                    }
                case "doubleline":
                    {
                        float gap = w * 1.4f + 1, h2 = hl * 1.3f;
                        PointF bs = Sub(B, Mul(u, h2 * 0.75f));
                        using (Pen p = new Pen(c, w))
                        {
                            p.StartCap = p.EndCap = LineCap.Round;
                            g.DrawLine(p, Add(A, Mul(n, gap)), Add(bs, Mul(n, gap)));
                            g.DrawLine(p, Sub(A, Mul(n, gap)), Sub(bs, Mul(n, gap)));
                            p.LineJoin = LineJoin.Round;
                            PointF hb = Sub(B, Mul(u, h2));
                            float hw = gap + h2 * 0.6f;
                            g.DrawLines(p, new[] { Add(hb, Mul(n, hw)), B, Sub(hb, Mul(n, hw)) });
                        }
                        return;
                    }
                case "taper":
                    {
                        PointF bs = Sub(B, Mul(u, hl * 0.75f));
                        float wa = Math.Max(0.6f, w * 0.15f), wb = w * 0.95f;
                        PointF[] poly = { Add(A, Mul(n, wa)), Add(bs, Mul(n, wb)), Sub(bs, Mul(n, wb)), Sub(A, Mul(n, wa)) };
                        using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, poly);
                        Head(g, B, A, Math.Max(hl, w * 3.6f), c, w, true);
                        return;
                    }
                case "sketch":
                    {
                        Random r = new Random((int)(A.X * 7 + A.Y * 13 + B.X * 17 + B.Y * 19));
                        using (Pen p = new Pen(Color.FromArgb(Math.Min(255, c.A * 200 / 255), c), Math.Max(0.8f, w * 0.75f)))
                        {
                            p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                            for (int pass = 0; pass < 3; pass++)
                            {
                                List<PointF> l = new List<PointF>();
                                float jitter = w * 0.7f, off = (float)(r.NextDouble() - 0.5) * jitter;
                                for (int i = 0; i <= 24; i++)
                                {
                                    off += (float)(r.NextDouble() - 0.5) * jitter * 0.6f;
                                    off = Math.Max(-jitter, Math.Min(jitter, off));
                                    l.Add(Add(Add(A, Mul(u, len * i / 24f)), Mul(n, off)));
                                }
                                g.DrawLines(p, l.ToArray());
                                PointF hb = Sub(B, Mul(u, hl * (1.05f + 0.1f * pass)));
                                float hw = hl * 0.6f;
                                PointF j1 = Mul(n, (float)(r.NextDouble() - 0.5) * jitter), j2 = Mul(u, (float)(r.NextDouble() - 0.5) * jitter);
                                g.DrawLines(p, new[] { Add(Add(hb, Mul(n, hw)), j1), Add(B, j2), Add(Sub(hb, Mul(n, hw)), j1) });
                            }
                        }
                        return;
                    }
            }

            List<PointF> pts = Path(id, A, B, w, hand);
            string head = HeadOf(id);
            PointF endFrom = Back(pts, hl, false), startFrom = Back(pts, hl, true);
            List<PointF> line = pts;
            if (head == "filled" || head == "double") line = Trim(line, hl * 0.72f, false);
            if (head == "double") line = Trim(line, hl * 0.72f, true);
            using (Pen p = new Pen(c, w))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                int dash = DashOf(id);
                if (dash == 1) { p.DashPattern = new[] { 2.6f, 1.9f }; p.DashCap = DashCap.Round; }
                else if (dash == 2) { p.DashPattern = new[] { 0.01f, 2.1f }; p.DashCap = DashCap.Round; }
                if (line.Count >= 2) g.DrawLines(p, line.ToArray());
            }
            Head(g, pts[pts.Count - 1], endFrom, hl, c, w, head != "open");
            if (head == "double") Head(g, pts[0], startFrom, hl, c, w, true);
        }

        // Distance from a point to the arrow, for the eraser
        public static float DistanceTo(string id, PointF A, PointF B, float w, PointF p, float hand = 1)
        {
            List<PointF> pts = Path(id, A, B, w, hand);
            float best = float.MaxValue;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                PointF a = pts[i], b = pts[i + 1];
                float dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
                float t = l2 == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2));
                float x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
                best = Math.Min(best, (float)Math.Sqrt(x * x + y * y));
            }
            if (id == "block" || id == "blocksolid") best -= Math.Max(w * 2.2f, Dist(A, B) * 0.07f);
            if (id == "doubleline") best -= w * 1.4f + 1;
            return best;
        }
    }
}
