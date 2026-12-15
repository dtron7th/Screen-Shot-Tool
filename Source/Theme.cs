// Sozin - X · Snippet Tool — theme: names for the shared Sozin UI colours and fonts, vector icons, dark menus
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Sozin
{
    static class Theme
    {
        public const string AppName = "Sozin Snippet Tool";

        // ---- colours (the shared Sozin UI, see SozinUI.cs) ----
        public static readonly Color Header = Sui.Solid;                        // pop-ups, menus, native boxes: solid
        public static readonly Color Body = Sui.Ink;
        public static readonly Color Line = Sui.Line;                           // the rest is laid over glass
        public static readonly Color Circle = Sui.Lift;
        public static readonly Color CircleHover = Sui.LiftHover;
        public static readonly Color CirclePress = Sui.LiftDown;
        public static readonly Color CircleOff = Color.FromArgb(10, 255, 255, 255);
        public static readonly Color Text = Sui.Text;
        public static readonly Color Muted = Sui.Muted;
        public static readonly Color Faint = Sui.Faint;
        public static readonly Color Off = Color.FromArgb(84, 93, 120);         // icons of things you can't do right now
        public static readonly Color Accent = Color.FromArgb(150, 144, 255);    // indigo for icons, text and outlines
        public static readonly Color AccentFill = Sui.Accent;                   // indigo behind white text
        public static readonly Color AccentHover = Sui.AccentHi;
        public static readonly Color AccentDown = Sui.AccentLo;
        public static readonly Color Paused = Sui.Amber;
        public static readonly Color Rec = Color.FromArgb(222, 52, 70);
        public static readonly Color RecHover = Color.FromArgb(240, 78, 95);
        public static readonly Color Soft = Color.FromArgb(255, 140, 150);      // coral for small text
        public static readonly Color Hover = Sui.Lift;

        public static float Scale = 1f;
        public static int D(float v) { return (int)Math.Round(v * Scale); }

        public static Font Ui(float pt) { return Sui.Regular(pt); }
        public static Font UiSemi(float pt) { return Sui.Medium(pt); }
        public static Font Mono(float pt) { return Sui.Mono(pt); }
        // for native boxes and menus, which draw their own text
        public static Font Box(float pt) { return Sui.Native(pt); }
        static Font boxMono;
        public static Font BoxMono { get { if (boxMono == null) boxMono = new Font("Consolas", 12f); return boxMono; } }

        // room a painted label needs
        public static Size TextSize(string text, Font f)
        {
            SizeF s = Sui.Measure(text, f);
            return new Size((int)Math.Ceiling(s.Width) + D(8), (int)Math.Ceiling(s.Height));
        }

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

        public static void FillRound(Graphics g, RectangleF r, float radius, Color fill, Color border)
        {
            using (GraphicsPath p = Round(r, radius))
            {
                if (fill.A > 0) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border.A > 0) using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, p);
            }
        }

        public static void Text_(Graphics g, string text, Font font, Color color, RectangleF r, StringAlignment h)
        {
            using (StringFormat sf = new StringFormat())
            using (SolidBrush b = new SolidBrush(color))
            {
                sf.Alignment = h; sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text ?? "", font, b, r, sf);
            }
        }

        public static Bitmap IconBitmap(string name, int size, Color color)
        {
            Bitmap b = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(b)) { Hq(g); Icon(g, name, new RectangleF(0, 0, size, size), color, 1.6f); }
            return b;
        }

        // ---- vector icons on a 24×24 grid (Fluent / Game Bar style outlines) ----
        public static void Icon(Graphics g, string name, RectangleF box, Color color, float stroke)
        {
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y);
            g.ScaleTransform(box.Width / 24f, box.Height / 24f);
            using (Pen p = new Pen(color, stroke))
            using (SolidBrush b = new SolidBrush(color))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "camera":   // Game Bar screenshot camera
                        using (GraphicsPath r = new GraphicsPath())
                        {
                            r.AddLine(3, 8, 3, 8);
                            r.AddArc(3, 7, 3, 3, 180, 90);
                            r.AddLine(4.5f, 7, 7.5f, 7); r.AddLine(7.5f, 7, 9, 4.5f); r.AddLine(9, 4.5f, 15, 4.5f); r.AddLine(15, 4.5f, 16.5f, 7);
                            r.AddArc(18, 7, 3, 3, 270, 90);
                            r.AddArc(18, 16.5f, 3, 3, 0, 90);
                            r.AddArc(3, 16.5f, 3, 3, 90, 90);
                            r.CloseFigure();
                            g.DrawPath(p, r);
                        }
                        g.DrawEllipse(p, 8.5f, 9.5f, 7, 7);
                        break;
                    case "record": g.FillEllipse(b, 6.5f, 6.5f, 11, 11); break;
                    case "stop": using (GraphicsPath r = Round(new RectangleF(7, 7, 10, 10), 1.5f)) g.FillPath(b, r); break;
                    case "pause":
                        using (GraphicsPath r = Round(new RectangleF(7, 6, 3.6f, 12), 1.2f)) g.FillPath(b, r);
                        using (GraphicsPath r = Round(new RectangleF(13.4f, 6, 3.6f, 12), 1.2f)) g.FillPath(b, r);
                        break;
                    case "play":
                        using (GraphicsPath r = new GraphicsPath()) { r.AddPolygon(new[] { new PointF(8.5f, 5.8f), new PointF(18.5f, 12), new PointF(8.5f, 18.2f) }); g.FillPath(b, r); }
                        break;
                    case "monitor":
                        using (GraphicsPath r = Round(new RectangleF(2.5f, 4, 19, 13), 2)) g.DrawPath(p, r);
                        g.DrawLine(p, 8, 20.5f, 16, 20.5f); g.DrawLine(p, 12, 17, 12, 20.5f); break;
                    case "window":
                        using (GraphicsPath r = Round(new RectangleF(2.5f, 4, 19, 16), 2)) g.DrawPath(p, r);
                        g.DrawLine(p, 2.5f, 8.5f, 21.5f, 8.5f);
                        g.FillEllipse(b, 16.2f, 5.4f, 1.6f, 1.6f); g.FillEllipse(b, 18.6f, 5.4f, 1.6f, 1.6f); break;
                    case "toolbar":
                        using (GraphicsPath r = Round(new RectangleF(2, 8, 20, 8), 2)) g.DrawPath(p, r);
                        using (GraphicsPath r = Round(new RectangleF(4.5f, 10.5f, 3, 3), 0.6f)) g.FillPath(b, r);
                        using (GraphicsPath r = Round(new RectangleF(9, 10.5f, 3, 3), 0.6f)) g.FillPath(b, r);
                        using (GraphicsPath r = Round(new RectangleF(13.5f, 10.5f, 3, 3), 0.6f)) g.FillPath(b, r);
                        g.DrawLine(p, 18.5f, 10.5f, 18.5f, 13.5f); break;
                    case "rect":
                        using (Pen d = (Pen)p.Clone())
                        {
                            d.DashPattern = new[] { 1.6f, 1.6f };
                            d.StartCap = LineCap.Flat; d.EndCap = LineCap.Flat;
                            g.DrawRectangle(d, 3.5f, 5, 17, 14);
                        }
                        g.DrawLines(p, new[] { new PointF(3.5f, 9), new PointF(3.5f, 5), new PointF(7.5f, 5) });
                        g.DrawLines(p, new[] { new PointF(16.5f, 19), new PointF(20.5f, 19), new PointF(20.5f, 15) });
                        break;
                    case "panes":   // a window split into separate panels, one highlighted
                        using (GraphicsPath r = Round(new RectangleF(2.5f, 4, 19, 16), 2)) g.DrawPath(p, r);
                        g.DrawLine(p, 9.5f, 4, 9.5f, 20); g.DrawLine(p, 9.5f, 12, 21.5f, 12);
                        using (SolidBrush f = new SolidBrush(Color.FromArgb(110, color))) g.FillRectangle(f, 11, 13.5f, 9, 5);
                        break;
                    case "ui":   // a single button with a pointer on it
                        using (GraphicsPath r = Round(new RectangleF(2.5f, 5, 15, 9), 2.5f)) g.DrawPath(p, r);
                        g.DrawLine(p, 6, 9.5f, 11, 9.5f);
                        g.FillPolygon(b, new[] { new PointF(13, 11), new PointF(13, 21), new PointF(15.6f, 18.4f), new PointF(17.6f, 22), new PointF(19.2f, 21.2f), new PointF(17.3f, 17.6f), new PointF(20.8f, 17.4f) });
                        break;
                    case "undo":
                        g.DrawLines(p, new[] { new PointF(8, 5), new PointF(4, 9), new PointF(8, 13) });
                        g.DrawLine(p, 4, 9, 14, 9); g.DrawArc(p, 9, 9, 10, 10, 270, 180); g.DrawLine(p, 14, 19, 9, 19); break;
                    case "redo":
                        g.DrawLines(p, new[] { new PointF(16, 5), new PointF(20, 9), new PointF(16, 13) });
                        g.DrawLine(p, 20, 9, 10, 9); g.DrawArc(p, 5, 9, 10, 10, 90, 180); g.DrawLine(p, 10, 19, 15, 19); break;
                    case "crop":
                        g.DrawLines(p, new[] { new PointF(6, 2), new PointF(6, 18), new PointF(22, 18) });
                        g.DrawLines(p, new[] { new PointF(2, 6), new PointF(18, 6), new PointF(18, 22) }); break;
                    case "pen":
                        g.DrawPolygon(p, new[] { new PointF(4, 20), new PointF(5, 15), new PointF(16, 4), new PointF(20, 8), new PointF(9, 19) });
                        g.DrawLine(p, 13.5f, 6.5f, 17.5f, 10.5f); break;
                    case "marker":
                        g.DrawPolygon(p, new[] { new PointF(7, 13), new PointF(15, 5), new PointF(19, 9), new PointF(11, 17) });
                        g.DrawLines(p, new[] { new PointF(7, 13), new PointF(5, 17), new PointF(7, 19), new PointF(11, 17) });
                        g.DrawLine(p, 3, 21.5f, 13, 21.5f); break;
                    case "arrow":
                        g.DrawLine(p, 5, 19, 19, 5); g.DrawLines(p, new[] { new PointF(10, 5), new PointF(19, 5), new PointF(19, 14) }); break;
                    case "box": using (GraphicsPath r = Round(new RectangleF(3.5f, 6, 17, 12), 2)) g.DrawPath(p, r); break;
                    case "text":
                        g.DrawLine(p, 6, 5, 18, 5); g.DrawLine(p, 12, 5, 12, 19); g.DrawLine(p, 9, 19, 15, 19); break;
                    case "blur":
                        for (int i = 0; i < 3; i++)
                            for (int j = 0; j < 3; j++)
                                using (SolidBrush f = new SolidBrush(Color.FromArgb((i + j) % 2 == 0 ? 255 : 100, color)))
                                    g.FillRectangle(f, 4.5f + i * 5.3f, 4.5f + j * 5.3f, 4.3f, 4.3f);
                        break;
                    case "eraser":
                        g.DrawPolygon(p, new[] { new PointF(9, 20), new PointF(3, 14), new PointF(13, 4), new PointF(21, 12), new PointF(13, 20) });
                        g.DrawLine(p, 8, 9, 16, 17); g.DrawLine(p, 13, 20.5f, 21, 20.5f); break;
                    case "rot90": case "rot180": case "rot270": case "rot360":
                        {
                            // outer arc sweeps the angle (clockwise from 12 o'clock); the small arrow inside shows where an
                            // arrow drawn pointing right ends up: 90 = down, 180 = left, 270 = up, 360 = right again
                            int deg = name == "rot90" ? 90 : name == "rot180" ? 180 : name == "rot270" ? 270 : 360;
                            float sweep = deg == 360 ? 320 : deg;
                            using (Pen arc = new Pen(color, stroke * 0.9f)) { arc.StartCap = LineCap.Round; arc.EndCap = LineCap.Round; g.DrawArc(arc, 2.5f, 2.5f, 19, 19, -90, sweep); }
                            double e = (-90 + sweep) * Math.PI / 180;
                            PointF end = new PointF((float)(12 + 9.5 * Math.Cos(e)), (float)(12 + 9.5 * Math.Sin(e)));
                            PointF t = new PointF((float)-Math.Sin(e), (float)Math.Cos(e));
                            PointF nn = new PointF(-t.Y, t.X);
                            g.FillPolygon(b, new[] { new PointF(end.X + t.X * 2.6f, end.Y + t.Y * 2.6f),
                                                     new PointF(end.X - t.X * 1.6f + nn.X * 2.6f, end.Y - t.Y * 1.6f + nn.Y * 2.6f),
                                                     new PointF(end.X - t.X * 1.6f - nn.X * 2.6f, end.Y - t.Y * 1.6f - nn.Y * 2.6f) });
                            double r = (deg % 360) * Math.PI / 180;
                            PointF d = new PointF((float)Math.Cos(r), (float)Math.Sin(r)), q = new PointF(-d.Y, d.X);
                            PointF tail = new PointF(12 - d.X * 4.2f, 12 - d.Y * 4.2f), tip = new PointF(12 + d.X * 4.6f, 12 + d.Y * 4.6f);
                            g.DrawLine(p, tail, new PointF(12 + d.X * 2.4f, 12 + d.Y * 2.4f));
                            g.FillPolygon(b, new[] { tip, new PointF(tip.X - d.X * 3.4f + q.X * 2.5f, tip.Y - d.Y * 3.4f + q.Y * 2.5f),
                                                          new PointF(tip.X - d.X * 3.4f - q.X * 2.5f, tip.Y - d.Y * 3.4f - q.Y * 2.5f) });
                            break;
                        }
                    case "fliph":   // MS Paint "Flip horizontal": a solid and an outlined triangle mirrored across a dashed line
                        using (Pen d = new Pen(color, stroke * 0.8f)) { d.DashPattern = new[] { 1.5f, 1.5f }; g.DrawLine(d, 12, 3, 12, 21); }
                        g.FillPolygon(b, new[] { new PointF(10, 6), new PointF(10, 18), new PointF(3, 18) });
                        g.DrawPolygon(p, new[] { new PointF(14, 6), new PointF(14, 18), new PointF(21, 18) });
                        break;
                    case "flipv":   // MS Paint "Flip vertical"
                        using (Pen d = new Pen(color, stroke * 0.8f)) { d.DashPattern = new[] { 1.5f, 1.5f }; g.DrawLine(d, 3, 12, 21, 12); }
                        g.FillPolygon(b, new[] { new PointF(6, 10), new PointF(18, 10), new PointF(18, 3) });
                        g.DrawPolygon(p, new[] { new PointF(6, 14), new PointF(18, 14), new PointF(18, 21) });
                        break;
                    case "chevron": g.DrawLines(p, new[] { new PointF(7, 10), new PointF(12, 15), new PointF(17, 10) }); break;
                    case "picker":   // eyedropper
                        g.DrawLine(p, 4, 20, 6, 18);
                        g.DrawPolygon(p, new[] { new PointF(6, 18), new PointF(6, 15.5f), new PointF(13, 8.5f), new PointF(15.5f, 11), new PointF(8.5f, 18) });
                        g.DrawLine(p, 11.5f, 7, 17, 12.5f);
                        using (GraphicsPath r = new GraphicsPath())
                        {
                            r.AddArc(14, 3, 7, 7, 225, 180);
                            r.AddLine(16, 11.5f, 12.5f, 8);
                            r.CloseFigure();
                            g.FillPath(b, r);
                        }
                        break;
                    case "textscan":   // text extractor: scan corners around a "T"
                        g.DrawLines(p, new[] { new PointF(3, 8), new PointF(3, 3), new PointF(8, 3) });
                        g.DrawLines(p, new[] { new PointF(16, 3), new PointF(21, 3), new PointF(21, 8) });
                        g.DrawLines(p, new[] { new PointF(21, 16), new PointF(21, 21), new PointF(16, 21) });
                        g.DrawLines(p, new[] { new PointF(8, 21), new PointF(3, 21), new PointF(3, 16) });
                        g.DrawLine(p, 8, 8, 16, 8); g.DrawLine(p, 12, 8, 12, 17); break;
                    case "mic":
                        using (GraphicsPath r = Round(new RectangleF(9, 3, 6, 11), 3)) g.DrawPath(p, r);
                        g.DrawArc(p, 5.5f, 7, 13, 10.5f, 0, 180); g.DrawLine(p, 12, 17.5f, 12, 21); break;
                    case "mic-off":
                        using (GraphicsPath r = Round(new RectangleF(9, 3, 6, 11), 3)) g.DrawPath(p, r);
                        g.DrawArc(p, 5.5f, 7, 13, 10.5f, 0, 180); g.DrawLine(p, 12, 17.5f, 12, 21); g.DrawLine(p, 4, 4, 20, 20); break;
                    case "pin":
                        g.DrawPolygon(p, new[] { new PointF(14.5f, 3.5f), new PointF(20.5f, 9.5f), new PointF(17, 11), new PointF(13.5f, 14.5f), new PointF(13.5f, 18), new PointF(6, 10.5f), new PointF(9.5f, 10.5f), new PointF(13, 7) });
                        g.DrawLine(p, 9.5f, 14.5f, 4, 20); break;
                    case "pin-on":
                        g.FillPolygon(b, new[] { new PointF(14.5f, 3.5f), new PointF(20.5f, 9.5f), new PointF(17, 11), new PointF(13.5f, 14.5f), new PointF(13.5f, 18), new PointF(6, 10.5f), new PointF(9.5f, 10.5f), new PointF(13, 7) });
                        g.DrawLine(p, 9.5f, 14.5f, 4, 20); break;
                    case "x": g.DrawLine(p, 6, 6, 18, 18); g.DrawLine(p, 18, 6, 6, 18); break;
                    case "gallery":   // "See my captures"
                        using (GraphicsPath r = Round(new RectangleF(5, 3, 16, 13), 2)) g.DrawPath(p, r);
                        g.DrawLines(p, new[] { new PointF(5.5f, 14), new PointF(10, 9.5f), new PointF(14, 13), new PointF(16.5f, 11), new PointF(20.5f, 14.5f) });
                        g.DrawEllipse(p, 15, 5.5f, 2.5f, 2.5f);
                        g.DrawLines(p, new[] { new PointF(3, 7), new PointF(3, 18), new PointF(4, 19.5f), new PointF(17, 19.5f) });
                        break;
                    case "gear":
                        g.DrawEllipse(p, 9, 9, 6, 6);
                        using (GraphicsPath gp = new GraphicsPath())
                        {
                            List<PointF> pts = new List<PointF>();
                            for (int i = 0; i < 16; i++)
                            {
                                double a0 = i * Math.PI / 8 - Math.PI / 16;
                                double rr = (i % 2 == 0) ? 9 : 7;
                                pts.Add(new PointF((float)(12 + rr * Math.Cos(a0)), (float)(12 + rr * Math.Sin(a0))));
                                pts.Add(new PointF((float)(12 + rr * Math.Cos(a0 + Math.PI / 8)), (float)(12 + rr * Math.Sin(a0 + Math.PI / 8))));
                            }
                            gp.AddPolygon(pts.ToArray());
                            g.DrawPath(p, gp);
                        }
                        break;
                    case "copy":
                        using (GraphicsPath r = Round(new RectangleF(8, 8, 12, 13), 2)) g.DrawPath(p, r);
                        g.DrawLines(p, new[] { new PointF(5, 16), new PointF(4, 15), new PointF(4, 5), new PointF(5, 3.5f), new PointF(14, 3.5f), new PointF(15.5f, 5) });
                        break;
                    case "check": g.DrawLines(p, new[] { new PointF(5, 12.5f), new PointF(10, 17.5f), new PointF(19, 7) }); break;
                    case "folder":
                        g.DrawPolygon(p, new[] { new PointF(3, 6), new PointF(9, 6), new PointF(11, 8), new PointF(21, 8), new PointF(21, 19), new PointF(3, 19) });
                        break;
                    case "keyboard":
                        using (GraphicsPath r = Round(new RectangleF(2.5f, 6, 19, 12), 2)) g.DrawPath(p, r);
                        for (int i = 0; i < 5; i++) g.FillRectangle(b, 5 + i * 3.1f, 9, 1.4f, 1.4f);
                        g.DrawLine(p, 8, 14.5f, 16, 14.5f); break;
                    case "grip": g.DrawLine(p, 6, 12, 18, 12); break;
                    case "logo":   // app mark: snip corners + orange dot (dot drawn by caller)
                        g.DrawLines(p, new[] { new PointF(3, 9), new PointF(3, 3), new PointF(9, 3) });
                        g.DrawLines(p, new[] { new PointF(15, 3), new PointF(21, 3), new PointF(21, 9) });
                        g.DrawLines(p, new[] { new PointF(21, 15), new PointF(21, 21), new PointF(15, 21) });
                        g.DrawLines(p, new[] { new PointF(9, 21), new PointF(3, 21), new PointF(3, 15) });
                        using (SolidBrush o = new SolidBrush(Sui.Spark)) g.FillEllipse(o, 8.5f, 8.5f, 7, 7);
                        break;
                }
            }
            g.Restore(st);
        }

        // Snip-mode metadata shared by the panel, the menu and the overlay
        public static readonly string[] Modes = { "full", "window", "ui", "rect" };
        public static string ModeName(string m)
        {
            switch (m)
            {
                case "full": return "Full screen";
                case "window": return "Window";
                case "panes": return "Individual windows";
                case "toolbar": return "Individual toolbar";
                case "ui": return "Individual UI";
                default: return "Free rectangle";
            }
        }
        public static string ModeIcon(string m)
        {
            switch (m) { case "full": return "monitor"; case "window": return "window"; case "panes": return "panes"; case "toolbar": return "toolbar"; case "ui": return "ui"; default: return "rect"; }
        }
    }

    // Dark context menus that match the widget
    sealed class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new DarkColors()) { RoundedEdges = false; }

        public static ContextMenuStrip Create()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new DarkMenu();
            m.BackColor = Theme.Header;
            m.ForeColor = Theme.Text;
            m.Font = Theme.Box(10f);
            m.ShowImageMargin = true;
            m.ImageScalingSize = new Size(Theme.D(18), Theme.D(18));
            m.Padding = new Padding(Theme.D(2), Theme.D(4), Theme.D(2), Theme.D(4));
            m.HandleCreated += delegate { Native.RoundCorners(m.Handle); Native.ExcludeFromCapture(m.Handle); };
            GlassMenu.Attach(m);
            return m;
        }

        public static ToolStripMenuItem Item(ContextMenuStrip m, string text, string icon, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            if (icon != null) it.Image = Theme.IconBitmap(icon, Theme.D(18), Theme.Text);
            it.ForeColor = Theme.Text;
            it.Padding = new Padding(0, Theme.D(3), 0, Theme.D(3));
            if (click != null) it.Click += click;
            m.Items.Add(it);
            return it;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { if (!GlassMenu.Paint(e)) base.OnRenderToolStripBackground(e); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { if (!GlassMenu.Has(e.ToolStrip)) base.OnRenderImageMargin(e); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { GlassMenu.Highlight(e); }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { GlassMenu.Separator(e); }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            Theme.Hq(e.Graphics);
            Theme.Icon(e.Graphics, "check", new RectangleF(r.X, r.Y, r.Width, r.Height), Theme.Accent, 2f);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Muted; base.OnRenderArrow(e); }

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Header; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Header; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Header; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Header; } }
            public override Color MenuBorder { get { return Sui.SolidHi; } }
            public override Color MenuItemBorder { get { return Color.FromArgb(46, 44, 110); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(46, 44, 110); } }
            public override Color MenuItemSelectedGradientBegin { get { return Color.FromArgb(46, 44, 110); } }
            public override Color MenuItemSelectedGradientEnd { get { return Color.FromArgb(46, 44, 110); } }
            public override Color SeparatorDark { get { return Sui.SolidHi; } }
            public override Color SeparatorLight { get { return Theme.Header; } }
            public override Color CheckBackground { get { return Theme.Header; } }
            public override Color CheckSelectedBackground { get { return Color.FromArgb(46, 44, 110); } }
            public override Color CheckPressedBackground { get { return Color.FromArgb(46, 44, 110); } }
        }
    }
}
