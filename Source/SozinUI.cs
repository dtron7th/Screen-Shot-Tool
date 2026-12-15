// Sozin UI — the shared look of every Sozin desktop app.
// This file is identical in every app's Source folder; the master copy lives in "Sozin Apps\Sozin UI".
// It holds: colours, fonts, the painted backdrops, glass panels, the side navigation, scroll areas and gauges.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sozin
{
    // A window that has a painted backdrop behind its glass
    interface IBackdropHost { Backdrop Back { get; } }

    // A container that paints itself as glass; children paint it behind themselves so panels look see-through
    interface IGlass { void PaintGlass(Graphics g, RectangleF r); }

    static class Sui
    {
        // ---------------- colours ----------------
        public static readonly Color Ink = Color.FromArgb(5, 7, 15);              // behind everything
        public static readonly Color Solid = Color.FromArgb(16, 20, 36);          // menus, native text boxes' surroundings
        public static readonly Color SolidHi = Color.FromArgb(28, 34, 58);
        public static readonly Color Well = Color.FromArgb(9, 12, 24);            // text fields
        public static readonly Color Text = Color.FromArgb(242, 245, 255);
        public static readonly Color Muted = Color.FromArgb(163, 174, 204);
        public static readonly Color Faint = Color.FromArgb(112, 123, 155);
        public static readonly Color Line = Color.FromArgb(26, 255, 255, 255);    // hairlines on glass
        public static readonly Color LineHi = Color.FromArgb(56, 255, 255, 255);
        public static readonly Color Lift = Color.FromArgb(20, 255, 255, 255);    // resting control on glass
        public static readonly Color LiftHover = Color.FromArgb(38, 255, 255, 255);
        public static readonly Color LiftDown = Color.FromArgb(12, 255, 255, 255);
        public static readonly Color Accent = Color.FromArgb(99, 91, 255);        // indigo: buttons, selection
        public static readonly Color AccentHi = Color.FromArgb(122, 116, 255);
        public static readonly Color AccentLo = Color.FromArgb(78, 69, 224);
        public static readonly Color AccentInk = Color.FromArgb(176, 172, 255);   // indigo that reads as text
        public static readonly Color AccentSoft = Color.FromArgb(62, 99, 91, 255);
        public static readonly Color AccentLine = Color.FromArgb(130, 122, 116, 255);
        public static readonly Color Spark = Color.FromArgb(255, 153, 0);         // Sozin orange: the mark only
        public static readonly Color Azure = Color.FromArgb(64, 160, 255);
        public static readonly Color Mint = Color.FromArgb(61, 220, 151);
        public static readonly Color Amber = Color.FromArgb(255, 190, 85);
        public static readonly Color Coral = Color.FromArgb(255, 93, 108);
        public static readonly Color CoralHi = Color.FromArgb(255, 121, 133);
        public static readonly Color CoralLo = Color.FromArgb(214, 62, 78);
        public static readonly Color CoralFill = Color.FromArgb(206, 48, 66);     // white text reads on this

        static int D(float v) { return Theme.D(v); }

        // ---------------- fonts (Geist + Geist Mono embedded; Segoe UI / Consolas if they can't load) ----------------
        static readonly PrivateFontCollection pfc = new PrivateFontCollection();
        static readonly Dictionary<string, FontFamily> fams = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static readonly string[] FontFiles = { "Geist-Regular.ttf", "Geist-Medium.ttf", "Geist-SemiBold.ttf", "GeistMono-Regular.ttf", "Geist-Thin.ttf" };

        public static void LoadFonts(string appName)
        {
            if (Environment.GetEnvironmentVariable("SOZIN_SYSTEM_FONTS") == "1")
            {
                foreach (string n in new[] { "Geist", "Geist Medium", "Geist SemiBold", "Geist Mono", "Geist Thin" }) try { fams[n] = new FontFamily(n); } catch { }
                return;
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), appName, "fonts");
            foreach (string name in FontFiles)
            {
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    {
                        if (s == null) continue;
                        Directory.CreateDirectory(dir);
                        string file = Path.Combine(dir, name);
                        if (!File.Exists(file) || new FileInfo(file).Length != s.Length)
                            using (FileStream f = File.Create(file)) s.CopyTo(f);
                        pfc.AddFontFile(file);
                    }
                }
                catch { }
            }
            try { foreach (FontFamily f in pfc.Families) fams[f.Name] = f; } catch { }
        }

        public static FontFamily Family(string name) { FontFamily f; return fams.TryGetValue(name, out f) ? f : null; }

        static Font Get(string family, string fallback, float pt)
        {
            string key = family + pt;
            Font f;
            if (fonts.TryGetValue(key, out f)) return f;
            FontFamily fam;
            try
            {
                if (fams.TryGetValue(family, out fam)) f = new Font(fam, pt, FontStyle.Regular, GraphicsUnit.Point);
                else f = new Font(fallback, pt, FontStyle.Regular, GraphicsUnit.Point);
            }
            catch { f = new Font(FontFamily.GenericSansSerif, pt); }
            fonts[key] = f;
            return f;
        }

        public static Font Regular(float pt) { return Get("Geist", "Segoe UI", pt); }
        public static Font Medium(float pt) { return Get("Geist Medium", "Segoe UI Semibold", pt); }
        public static Font Semi(float pt) { return Get("Geist SemiBold", "Segoe UI Semibold", pt); }
        public static Font Mono(float pt) { return Get("Geist Mono", "Consolas", pt); }
        public static Font Native(float pt) { return Get("*", "Segoe UI", pt); }   // text boxes and menus

        // ---------------- painting helpers ----------------
        public static void Hq(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float radius, Color fill, Color border)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, radius))
            {
                if (fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border.A > 0) using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
        }

        // Vertical two-colour fill (buttons, progress)
        public static void Grade(Graphics g, RectangleF r, float radius, Color top, Color bottom, Color border)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, LinearGradientMode.Vertical))
            {
                g.FillPath(b, p);
                if (border.A > 0) using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
        }

        // The glass panel: a dark smoked pane, brighter along its top edge
        public static void Glass(Graphics g, RectangleF r, float radius) { Glass(g, r, radius, 1f); }
        public static void Glass(Graphics g, RectangleF r, float radius, float density)
        {
            if (r.Width <= 2 || r.Height <= 2) return;
            RectangleF q = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (GraphicsPath p = Round(q, radius))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)Math.Min(235, 150 * density), 9, 13, 28))) g.FillPath(b, p);
                RectangleF gr = new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2);
                using (LinearGradientBrush b = new LinearGradientBrush(gr, Color.FromArgb(26, 196, 212, 255), Color.FromArgb(5, 196, 212, 255), LinearGradientMode.Vertical)) g.FillPath(b, p);
                using (LinearGradientBrush b = new LinearGradientBrush(gr, Color.FromArgb(62, 214, 224, 255), Color.FromArgb(20, 214, 224, 255), LinearGradientMode.Vertical))
                using (Pen pen = new Pen(b, 1f)) g.DrawPath(pen, p);
            }
        }

        static readonly Bitmap measureBmp = new Bitmap(1, 1);
        public static SizeF Measure(string text, Font font)
        {
            lock (measureBmp)
                using (Graphics g = Graphics.FromImage(measureBmp))
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    return g.MeasureString(string.IsNullOrEmpty(text) ? " " : text, font, PointF.Empty, StringFormat.GenericTypographic);
                }
        }

        public static void Draw(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment h, StringAlignment v, StringTrimming trim)
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = h; sf.LineAlignment = v; sf.Trimming = trim;
                sf.FormatFlags = (sf.FormatFlags | StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces) & ~StringFormatFlags.LineLimit;
                GraphicsState st = g.Save();
                g.IntersectClip(r);
                using (SolidBrush b = new SolidBrush(color)) g.DrawString(text ?? "", font, b, r, sf);
                g.Restore(st);
            }
        }
        public static void Draw(Graphics g, string text, Font font, Color color, RectangleF r) { Draw(g, text, font, color, r, StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter); }
        public static void Draw(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment h) { Draw(g, text, font, color, r, h, StringAlignment.Center, StringTrimming.EllipsisCharacter); }

        // Small monospace caption, e.g. "AUDIO MIXER": the instrument-panel voice of the UI
        public static void Caption(Graphics g, string text, Color c, RectangleF r) { Draw(g, (text ?? "").ToUpperInvariant(), Mono(7.5f), c, r); }
        public static void Caption(Graphics g, string text, Color c, RectangleF r, StringAlignment h) { Draw(g, (text ?? "").ToUpperInvariant(), Mono(7.5f), c, r, h); }

        // Crop marks just outside a frame: marks what the camera sees (Streamer preview, snip areas)
        public static void CropMarks(Graphics g, RectangleF r, float gap, float len, Color c)
        {
            using (Pen p = new Pen(c, 1f))
            {
                foreach (int sx in new[] { -1, 1 })
                    foreach (int sy in new[] { -1, 1 })
                    {
                        float x = sx < 0 ? r.X : r.Right, y = sy < 0 ? r.Y : r.Bottom;
                        g.DrawLine(p, x + sx * gap, y, x + sx * (gap + len), y);
                        g.DrawLine(p, x, y + sy * gap, x, y + sy * (gap + len));
                    }
            }
        }

        // Ring gauge, value 0..1, with a label in the middle
        public static void Ring(Graphics g, RectangleF r, float value, float width, Color c, string label, Font f)
        {
            RectangleF q = RectangleF.Inflate(r, -width / 2f, -width / 2f);
            using (Pen p = new Pen(Color.FromArgb(30, 255, 255, 255), width)) g.DrawEllipse(p, q);
            value = Math.Max(0, Math.Min(1, value));
            if (value > 0.004f)
                using (Pen p = new Pen(c, width)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawArc(p, q, -90, 360f * value); }
            if (label != null) Draw(g, label, f, Text, r, StringAlignment.Center, StringAlignment.Center, StringTrimming.None);
        }

        // Filled line chart of real values
        public static void Spark_(Graphics g, RectangleF r, float[] v, Color c)
        {
            if (v == null || v.Length < 2) return;
            float max = 0; foreach (float x in v) max = Math.Max(max, x);
            if (max <= 0) max = 1;
            PointF[] pts = new PointF[v.Length];
            for (int i = 0; i < v.Length; i++) pts[i] = new PointF(r.X + r.Width * i / (v.Length - 1), r.Bottom - 2 - (r.Height - 4) * v[i] / max);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddLines(pts); p.AddLine(pts[pts.Length - 1], new PointF(r.Right, r.Bottom)); p.AddLine(new PointF(r.Right, r.Bottom), new PointF(r.X, r.Bottom)); p.CloseFigure();
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(90, c), Color.FromArgb(0, c), LinearGradientMode.Vertical)) g.FillPath(b, p);
            }
            using (Pen p = new Pen(c, Math.Max(1.2f, D(1.5f)))) { p.LineJoin = LineJoin.Round; g.DrawLines(p, pts); }
        }

        // Column chart of real values; the last column is highlighted
        public static void Bars(Graphics g, RectangleF r, float[] v, Color c)
        {
            if (v == null || v.Length == 0) return;
            float max = 0; foreach (float x in v) max = Math.Max(max, x);
            float gap = D(3), w = (r.Width - gap * (v.Length - 1)) / v.Length;
            for (int i = 0; i < v.Length; i++)
            {
                float h = max > 0 ? r.Height * v[i] / max : 0;
                h = Math.Max(D(3), h);
                Fill(g, new RectangleF(r.X + i * (w + gap), r.Bottom - h, w, h), D(2), v[i] <= 0 ? Color.FromArgb(34, 255, 255, 255) : i == v.Length - 1 ? c : Color.FromArgb(120, c), Color.Empty);
            }
        }

        // ---------------- what is behind a control: backdrop, then every glass container around it ----------------
        public static void PaintBehind(Control c, Graphics g, Rectangle clip)
        {
            int x = 0, y = 0;
            List<Control> chain = new List<Control>();
            Control p = c;
            while (p != null && !(p is Form)) { x += p.Left; y += p.Top; p = p.Parent; if (p != null && !(p is Form)) chain.Add(p); }
            IBackdropHost host = p as IBackdropHost;
            if (host == null) { using (SolidBrush b = new SolidBrush(Solid)) g.FillRectangle(b, clip); return; }
            host.Back.Paint(g, -x, -y, clip, p.ClientSize);
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                IGlass gl = chain[i] as IGlass;
                if (gl == null) continue;
                int ax = 0, ay = 0;
                for (Control q = chain[i]; q != null && !(q is Form); q = q.Parent) { ax += q.Left; ay += q.Top; }
                gl.PaintGlass(g, new RectangleF(ax - x, ay - y, chain[i].Width, chain[i].Height));
            }
            g.Restore(st);
        }

        // ---------------- native window touches ----------------
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string ids);

        // Windows 11: rounded corners and a dark frame. Older Windows ignores both.
        public static void DressWindow(IntPtr h)
        {
            try { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); } catch { }
            try { int v = 1; DwmSetWindowAttribute(h, 20, ref v, 4); } catch { }
        }
        // Dark scroll bars on a native text box or list
        public static void DarkScroll(Control c)
        {
            EventHandler go = delegate { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } };
            if (c.IsHandleCreated) go(c, EventArgs.Empty);
            c.HandleCreated += go;
        }
    }

    // ---------------- backdrops ----------------
    // One painting per app, all from the same light: soft glow on near-black.
    //   orbit: rim-lit planets · halftone: blue bloom with printed dots · aurora: blurred sea-green light
    //   dusk: out-of-focus evening sky · strata: navy with fine diagonal lines
    class Backdrop : IDisposable
    {
        public readonly string Kind;
        Bitmap bmp;

        public Color Veil = Color.Empty;   // optional darkening laid over the picture

        public Backdrop(string kind) { Kind = kind; }
        public void Dispose() { if (bmp != null) { bmp.Dispose(); bmp = null; } }

        public void Paint(Graphics g, int dx, int dy, Rectangle clip, Size form)
        {
            if (form.Width < 1 || form.Height < 1) return;
            const int step = 160;   // repaint the picture only when the window has grown or shrunk a good bit
            int w = (form.Width + step - 1) / step * step, h = (form.Height + step - 1) / step * step;
            if (bmp == null || bmp.Width != w || bmp.Height != h) { if (bmp != null) bmp.Dispose(); bmp = Render(Kind, w, h); }
            Rectangle src = new Rectangle(clip.X - dx, clip.Y - dy, clip.Width, clip.Height);
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(bmp, clip, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
            if (Veil.A > 0) using (SolidBrush b = new SolidBrush(Veil)) g.FillRectangle(b, clip);
            g.Restore(st);
        }

        static float Gauss(float x, float y, float cx, float cy, float rx, float ry)
        {
            float a = (x - cx) / rx, b = (y - cy) / ry;
            return (float)Math.Exp(-(a * a + b * b));
        }
        static void Add(float[] c, float k, float r, float g, float b) { c[0] += r * k; c[1] += g * k; c[2] += b * k; }

        static void Orb(float[] c, float x, float y, float cx, float cy, float r, float lx, float ly, float power)
        {
            float dx = x - cx, dy = y - cy, d = (float)Math.Sqrt(dx * dx + dy * dy), e = d - r;
            float dir = d > 0.0001f ? (dx * lx + dy * ly) / d : 0;        // rim is lit from one side
            dir = Math.Max(0, 0.22f + 0.78f * dir); dir *= dir * power;
            float edge = Math.Max(0, Math.Min(1, 0.5f - e / 0.006f));     // soft step across the rim, so it never looks jagged
            if (edge > 0)
            {
                Add(c, edge * dir * (float)Math.Exp(Math.Min(0, e) / (r * 0.030f)), 108, 148, 245);
                Add(c, edge * dir * (float)Math.Exp(Math.Min(0, e) / (r * 0.20f)), 18, 52, 190);
            }
            if (edge < 1) Add(c, (1 - edge) * dir * (float)Math.Exp(-Math.Max(0, e) / (r * 0.045f)), 14, 36, 120);
        }

        static void Shade(string kind, float u, float v, float a, float[] c)   // u 0..1, v 0..1, a = width/height
        {
            float x = u * a;
            c[0] = 4; c[1] = 6; c[2] = 14;
            switch (kind)
            {
                case "orbit":
                    Add(c, 1 - v, 2, 4, 12);
                    Orb(c, x, v, a * 0.60f, -0.22f, 0.62f, -0.5f, 0.86f, 0.62f);
                    Orb(c, x, v, a * 0.00f, 0.62f, 0.36f, 0.95f, -0.30f, 0.95f);
                    Orb(c, x, v, a * 0.86f, 1.16f, 0.42f, -0.55f, -0.83f, 0.80f);
                    break;
                case "halftone":
                    Add(c, 1, 0, 4, 22);
                    Add(c, Gauss(x, v, a * 0.46f, -0.08f, a * 0.36f, 0.50f), 12, 50, 122);
                    Add(c, Gauss(x, v, a * 0.28f, 0.10f, a * 0.12f, 0.66f), 18, 48, 96);
                    Add(c, Gauss(x, v, a * 0.95f, 1.02f, a * 0.42f, 0.50f), 7, 38, 118);
                    Add(c, Gauss(x, v, 0, 1.0f, a * 0.30f, 0.5f), 3, 18, 66);
                    break;
                case "aurora":
                    Add(c, 1, 1, 7, 13);
                    Add(c, Gauss(x, v, -0.05f * a, 0.80f, a * 0.17f, 0.40f), 70, 150, 132);
                    Add(c, Gauss(x, v, 0.04f * a, 0.55f, a * 0.30f, 0.60f), 5, 58, 66);
                    Add(c, Gauss(x, v, a * 0.50f, -0.10f, a * 0.40f, 0.36f), 8, 58, 64);
                    Add(c, Gauss(x, v, a * 0.80f, 0.24f, a * 0.22f, 0.20f), 24, 70, 70);
                    Add(c, Gauss(x, v, a * 1.02f, 0.92f, a * 0.30f, 0.50f), 10, 62, 74);
                    break;
                case "dusk":
                    Add(c, Gauss(x, v, a * 0.5f, 0.10f, a * 1.2f, 0.16f), 14, 24, 22);
                    Add(c, Gauss(x, v + (u - 0.5f) * 0.10f, a * 0.62f, 0.36f, a * 0.9f, 0.16f), 48, 74, 104);
                    Add(c, Gauss(x, v + (u - 0.5f) * 0.16f, a * 0.30f, 0.50f, a * 0.8f, 0.09f), 92, 58, 40);
                    Add(c, Gauss(x, v, a * 1.02f, 0.78f, a * 0.26f, 0.30f), 120, 78, 30);
                    Add(c, Gauss(x, v, a * 0.10f, 0.95f, a * 0.5f, 0.2f), 16, 18, 30);
                    break;
                default:   // strata
                    Add(c, 1, 10, 16, 34);
                    Add(c, Gauss(x, v, a * 0.2f, 0, a * 0.6f, 0.7f), 16, 30, 62);
                    Add(c, Gauss(x, v, a * 0.9f, 1, a * 0.5f, 0.6f), 10, 24, 56);
                    break;
            }
        }

        static Bitmap Render(string kind, int w, int h)
        {
            // the light is soft, so compute it small and enlarge it; rims and dots need the finer grid
            int q = kind == "orbit" ? 2 : 4, sw = Math.Max(2, w / q), sh = Math.Max(2, h / q);
            Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppRgb);
            BitmapData bd = small.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            int[] row = new int[sw];
            float[] c = new float[3];
            Random rnd = new Random(7);
            float a = w / (float)h;
            for (int y = 0; y < sh; y++)
            {
                for (int x = 0; x < sw; x++)
                {
                    Shade(kind, (x + 0.5f) / sw, (y + 0.5f) / sh, a, c);
                    float n = (float)rnd.NextDouble();   // dither: keeps the dark gradients from banding
                    row[x] = (Clamp(c[0] + n) << 16) | (Clamp(c[1] + n) << 8) | Clamp(c[2] + n);
                }
                Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), sw);
            }
            small.UnlockBits(bd);

            Bitmap big = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(big))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(small, new Rectangle(0, 0, w, h), 0, 0, sw, sh, GraphicsUnit.Pixel, ia);
                }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (kind == "halftone") Dots(g, w, h);
                if (kind == "strata") Lines(g, w, h);
            }
            small.Dispose();
            return big;
        }

        static int Clamp(float v) { return v <= 0 ? 0 : v >= 255 ? 255 : (int)v; }

        static void Dots(Graphics g, int w, int h)
        {
            float pitch = Theme.D(11);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(84, 78, 148, 255)))
                for (float y = pitch / 2; y < h; y += pitch)
                    for (float x = pitch / 2; x < w; x += pitch)
                    {
                        float u = x / w, v = y / h;
                        float k = Math.Max(Gauss(u, v, 1.02f, 0.0f, 0.30f, 0.34f), Gauss(u, v, 0.98f, 1.04f, 0.34f, 0.26f));
                        k = Math.Max(k, 0.8f * Gauss(u, v, 0.02f, 1.04f, 0.22f, 0.22f));
                        float r = pitch * 0.40f * (k - 0.12f);
                        if (r > 0.45f) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
                    }
        }

        static void Lines(Graphics g, int w, int h)
        {
            using (Pen p = new Pen(Color.FromArgb(16, 130, 170, 255), Theme.D(5)))
                for (int x = -h; x < w; x += Theme.D(26)) g.DrawLine(p, x, h, x + h, 0);
        }
    }

    // ---------------- a plain see-through panel ----------------
    class ClearPanel : Panel
    {
        public ClearPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Sui.Solid;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { Sui.PaintBehind(this, e.Graphics, e.ClipRectangle); }
    }

    // ---------------- scroll area with a thin painted bar (native bars would cut through the glass) ----------------
    // Put children at their natural positions; the panel moves them when you scroll.
    class ScrollArea : ClearPanel
    {
        int offset; bool drag; int dragY, dragOff; bool hot;
        public int PadBottom = 0;
        public int BarW { get { return Theme.D(10); } }

        public int Offset { get { return offset; } }

        public int ContentHeight
        {
            get { int b = 0; foreach (Control c in Controls) if (c.Visible) b = Math.Max(b, c.Bottom + offset); return b + PadBottom; }
        }
        public bool Overflows { get { return ContentHeight > Height; } }

        public void ScrollTo(int v)
        {
            v = Math.Max(0, Math.Min(v, Math.Max(0, ContentHeight - Height)));
            int d = offset - v;
            if (d == 0) return;
            offset = v;
            SuspendLayout();
            foreach (Control c in Controls) c.Top += d;
            ResumeLayout(false);
            Refresh();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Overflows || offset > 0)
            {
                ScrollTo(offset - e.Delta * Theme.D(60) / 120);
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ScrollTo(offset); }

        Rectangle Thumb()
        {
            int ch = ContentHeight;
            if (ch <= Height || Height < 10) return Rectangle.Empty;
            int th = Math.Max(Theme.D(28), Height * Height / ch);
            return new Rectangle(Width - Theme.D(7), (int)((long)(Height - th) * offset / Math.Max(1, ch - Height)), Theme.D(5), th);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Rectangle t = Thumb();
            if (t.IsEmpty || e.X < Width - BarW) return;
            if (e.Y >= t.Y && e.Y < t.Bottom) { drag = true; dragY = e.Y; dragOff = offset; Capture = true; }
            else ScrollTo(offset + (e.Y < t.Y ? -Height : Height));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = e.X >= Width - BarW;
            if (h != hot) { hot = h; Invalidate(); }
            if (!drag) return;
            Rectangle t = Thumb();
            int range = Height - t.Height;
            if (range > 0) ScrollTo(dragOff + (int)((long)(e.Y - dragY) * (ContentHeight - Height) / range));
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; Capture = false; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle t = Thumb();
            if (t.IsEmpty) return;
            Sui.Hq(e.Graphics);
            Sui.Fill(e.Graphics, t, t.Width / 2f, Color.FromArgb(drag || hot ? 110 : 52, 255, 255, 255), Color.Empty);
        }
    }

    // ---------------- side navigation ----------------
    class NavItem
    {
        public string Id, Text, Icon, Badge;
        public bool Section, Enabled = true;
        public Action Click;
        public Rectangle R;
    }

    class SideNav : Control, IGlass
    {
        public readonly List<NavItem> Items = new List<NavItem>();
        public string Selected = "";
        public string AppTitle = "", AppIcon = "";
        // the block at the bottom: a status light, a title and a line of detail
        public string FootTitle = "", FootSub = "";
        public Color FootColor = Sui.Faint;
        public int HeadH = Theme.D(76);
        public int FootH = Theme.D(64);
        NavItem hot; bool down;
        readonly ToolTip tip = new ToolTip();

        public SideNav(string title, string icon)
        {
            AppTitle = title; AppIcon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Sui.Solid;
        }

        public NavItem Section(string text) { NavItem n = new NavItem(); n.Section = true; n.Text = text; Items.Add(n); return n; }
        public NavItem Add(string id, string text, string icon, Action click)
        {
            NavItem n = new NavItem(); n.Id = id; n.Text = text; n.Icon = icon; n.Click = click; Items.Add(n); return n;
        }
        public NavItem Find(string id) { return Items.Find(delegate(NavItem n) { return n.Id == id; }); }
        public int ItemsBottom { get; private set; }

        void LayoutItems()
        {
            int y = HeadH, m = Theme.D(10);
            foreach (NavItem n in Items)
            {
                if (n.Section) { y += y > HeadH ? Theme.D(12) : 0; n.R = new Rectangle(m, y, Width - m * 2, Theme.D(26)); y += Theme.D(28); }
                else { n.R = new Rectangle(m, y, Width - m * 2 - 1, Theme.D(34)); y += Theme.D(36); }
            }
            ItemsBottom = y;
        }

        protected override void OnResize(EventArgs e) { LayoutItems(); base.OnResize(e); }
        NavItem At(Point p) { foreach (NavItem n in Items) if (!n.Section && n.R.Contains(p)) return n; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            NavItem n = At(e.Location);
            if (n != null && !n.Enabled) n = null;
            if (n != hot) { hot = n; Cursor = n != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool was = down; down = false; Invalidate();
            NavItem n = At(e.Location);
            if (was && e.Button == MouseButtons.Left && n != null && n.Enabled && n.Click != null) n.Click();
        }

        // Empty parts of the bar drag (and edge-resize) the window, like a title bar
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 && Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                long lp = m.LParam.ToInt64();
                Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (At(p) == null) { m.Result = (IntPtr)(-1); return; }   // HTTRANSPARENT
            }
            base.WndProc(ref m);
        }

        public void PaintGlass(Graphics g, RectangleF r)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(128, 6, 9, 20))) g.FillRectangle(b, r);
            using (Pen p = new Pen(Sui.Line)) g.DrawLine(p, r.Right - 0.5f, r.Y, r.Right - 0.5f, r.Bottom);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Sui.PaintBehind(this, e.Graphics, e.ClipRectangle);
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            PaintGlass(e.Graphics, new RectangleF(0, 0, Width, Height));
        }

        public static void Mark(Graphics g, RectangleF r, string icon)
        {
            Sui.Grade(g, r, r.Width * 0.26f, Color.FromArgb(58, 44, 72), Color.FromArgb(16, 14, 28), Color.FromArgb(70, 255, 255, 255));
            float s = r.Width * 0.56f;
            Theme.Icon(g, icon, new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), Color.White, 2f);
            float d = r.Width * 0.19f;
            using (SolidBrush b = new SolidBrush(Sui.Spark)) g.FillEllipse(b, r.Right - d * 1.55f, r.Bottom - d * 1.55f, d, d);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Sui.Hq(g);
            LayoutItems();
            float ms = Theme.D(34), mx = Theme.D(18), my = Theme.D(19);
            Mark(g, new RectangleF(mx, my, ms, ms), AppIcon);
            float tx = mx + ms + Theme.D(11);
            Sui.Draw(g, AppTitle, Sui.Semi(10.5f), Sui.Text, new RectangleF(tx, my - Theme.D(1), Width - tx - Theme.D(8), Theme.D(20)));
            Sui.Caption(g, "Sozin - X", Sui.Faint, new RectangleF(tx, my + Theme.D(18), Width - tx - Theme.D(8), Theme.D(16)));

            foreach (NavItem n in Items)
            {
                if (n.Section) { Sui.Caption(g, n.Text, Sui.Faint, new RectangleF(n.R.X + Theme.D(10), n.R.Y, n.R.Width - Theme.D(16), n.R.Height)); continue; }
                bool sel = n.Id == Selected && Selected != "";
                if (sel) Sui.Fill(g, new RectangleF(n.R.X + 0.5f, n.R.Y + 0.5f, n.R.Width - 1, n.R.Height - 1), Theme.D(8), Sui.AccentSoft, Color.FromArgb(70, 122, 116, 255));
                else if (n == hot) Sui.Fill(g, n.R, Theme.D(8), down ? Sui.LiftDown : Sui.Lift, Color.Empty);
                Color c = !n.Enabled ? Sui.Faint : sel || n == hot ? Sui.Text : Sui.Muted;
                float s = Theme.D(16), x = n.R.X + Theme.D(11);
                Theme.Icon(g, n.Icon, new RectangleF(x, n.R.Y + (n.R.Height - s) / 2f, s, s), !n.Enabled ? Sui.Faint : sel ? Sui.AccentInk : c, 1.9f);
                x += s + Theme.D(11);
                float right = n.R.Right - Theme.D(10);
                if (!string.IsNullOrEmpty(n.Badge))
                {
                    float bw = Sui.Measure(n.Badge, Sui.Mono(8f)).Width + Theme.D(4);
                    Sui.Draw(g, n.Badge, Sui.Mono(8f), sel ? Sui.AccentInk : Sui.Faint, new RectangleF(right - bw, n.R.Y, bw, n.R.Height), StringAlignment.Far);
                    right -= bw + Theme.D(6);
                }
                Sui.Draw(g, n.Text, sel ? Sui.Medium(9.25f) : Sui.Regular(9.25f), c, new RectangleF(x, n.R.Y, right - x, n.R.Height));
            }

            if (FootTitle != "" && Height - FootH > ItemsBottom)
            {
                float fy = Height - FootH;
                using (Pen p = new Pen(Sui.Line)) g.DrawLine(p, Theme.D(18), fy, Width - Theme.D(18), fy);
                float d = Theme.D(8);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(50, FootColor))) g.FillEllipse(b, Theme.D(16), fy + Theme.D(17), d * 2, d * 2);
                using (SolidBrush b = new SolidBrush(FootColor)) g.FillEllipse(b, Theme.D(16) + d / 2f, fy + Theme.D(17) + d / 2f, d, d);
                float x = Theme.D(42);
                Sui.Draw(g, FootTitle, Sui.Medium(9f), Sui.Text, new RectangleF(x, fy + Theme.D(12), Width - x - Theme.D(10), Theme.D(20)));
                Sui.Draw(g, FootSub, Sui.Regular(8f), Sui.Muted, new RectangleF(x, fy + Theme.D(31), Width - x - Theme.D(10), Theme.D(18)));
            }
        }
    }
}
