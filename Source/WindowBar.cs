// Sozin UI — the top bar: Minimize, Maximize and Close on one pane of glass, and how a window without a Windows frame
// is dragged, resized, maximized and snapped. Shared by every Sozin desktop app.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Sozin
{
    class WindowButtons : Control
    {
        readonly Form form;
        readonly bool closeOnly;
        readonly ToolTip tip = new ToolTip();
        readonly string[] ids;
        int hot = -1, down = -1, tipFor = -1;
        public Action CloseClicked;

        // the same real size in every app, however compact the rest of its UI is
        static int U(float v) { return (int)Math.Round(v * Theme.Scale / Sui.Zoom); }

        public WindowButtons(Form form, bool closeOnly)
        {
            this.form = form; this.closeOnly = closeOnly;
            ids = closeOnly ? new[] { "close" } : new[] { "min", "max", "close" };
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);
            BackColor = Sui.Solid;
            Size = new Size(U(38) * ids.Length, U(28));
            tip.InitialDelay = 500;
            form.Resize += delegate { Invalidate(); };
            form.Activated += delegate { Invalidate(); };
            form.Deactivate += delegate { hot = -1; Invalidate(); };
        }

        string Name_(int i) { return ids[i] == "min" ? "Minimize" : ids[i] == "close" ? "Close" : form.WindowState == FormWindowState.Maximized ? "Restore" : "Maximize"; }

        int At(Point p) { return ClientRectangle.Contains(p) ? Math.Min(ids.Length - 1, p.X * ids.Length / Width) : -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = At(e.Location);
            if (i == hot) return;
            hot = i; Invalidate();
            if (i >= 0 && i != tipFor) { tipFor = i; tip.SetToolTip(this, Name_(i)); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; tipFor = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { down = At(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int was = down; down = -1; Invalidate();
            if (was < 0 || At(e.Location) != was) return;
            tip.Hide(this); hot = -1;
            if (ids[was] == "min") form.WindowState = FormWindowState.Minimized;
            else if (ids[was] == "max") WindowChrome.ToggleMax(form);
            else if (CloseClicked != null) CloseClicked();
            else form.Close();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { Sui.PaintBehind(this, e.Graphics, e.ClipRectangle); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Sui.Hq(g);
            float w = Width / (float)ids.Length;
            RectangleF all = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Sui.Round(all, U(8)))
            {
                using (SolidBrush b = new SolidBrush(Sui.Lift)) g.FillPath(b, p);
                if (hot >= 0)
                {
                    GraphicsState st = g.Save();
                    g.SetClip(new RectangleF(hot * w, 0, w, Height));
                    Color c = ids[hot] == "close" ? (down == hot ? Sui.CoralLo : Sui.CoralFill) : down == hot ? Sui.LiftDown : Sui.LiftHover;
                    using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
                    g.Restore(st);
                }
                using (Pen pen = new Pen(Color.FromArgb(44, 255, 255, 255))) g.DrawPath(pen, p);
            }
            using (Pen sep = new Pen(Sui.Line)) for (int i = 1; i < ids.Length; i++) if (i != hot && i != hot + 1) g.DrawLine(sep, i * w, U(7), i * w, Height - U(8));

            float s = U(10);
            for (int i = 0; i < ids.Length; i++)
            {
                Color c = i == hot ? Color.White : Form.ActiveForm == form ? Sui.Text : Sui.Muted;
                float x = (float)Math.Round(i * w + (w - s) / 2f), y = (float)Math.Round((Height - s) / 2f);
                using (Pen p = new Pen(c, Math.Max(1f, U(13) / 10f)))
                {
                    if (ids[i] == "min") g.DrawLine(p, x, y + s / 2f, x + s, y + s / 2f);
                    else if (ids[i] == "close") { g.DrawLine(p, x, y, x + s, y + s); g.DrawLine(p, x + s, y, x, y + s); }
                    else if (form.WindowState != FormWindowState.Maximized) using (GraphicsPath q = Sui.Round(new RectangleF(x, y, s, s), U(2))) g.DrawPath(p, q);
                    else
                    {
                        float o = U(2.5f);
                        using (GraphicsPath q = Sui.Round(new RectangleF(x, y + o, s - o, s - o), U(2))) g.DrawPath(p, q);
                        g.DrawLines(p, new[] { new PointF(x + o + 1, y), new PointF(x + s, y), new PointF(x + s, y + s - o - 1) });
                    }
                }
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    }

    // Give every window message to Handle(); it returns true when the message is dealt with
    sealed class WindowChrome
    {
        readonly Form f;
        Rectangle before;      // position when a drag began
        Size free;             // size to go back to when a snapped window is dragged away
        Rectangle snapped;

        public WindowChrome(Form form) { f = form; }

        // the window's own styles: minimize from the taskbar, maximize, a shadow
        public static void Style(CreateParams cp) { cp.Style |= 0x20000 | 0x10000; cp.ClassStyle |= 0x20000; }

        public static void ToggleMax(Form f)
        {
            if (f.WindowState == FormWindowState.Maximized) { f.WindowState = FormWindowState.Normal; return; }
            f.WindowState = FormWindowState.Maximized;
        }

        // After the base has handled the message. drag: is this point part of the top bar?
        public bool Hit(ref Message m, Func<Point, bool> drag)
        {
            if (m.Msg == 0x84)   // WM_NCHITTEST, after the base has answered
            {
                if ((int)m.Result != 1) return true;
                long lp = m.LParam.ToInt64();
                Point p = f.PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                int e = Theme.D(6);
                if (f.WindowState != FormWindowState.Maximized)
                {
                    bool l = p.X < e, r = p.X >= f.ClientSize.Width - e, t = p.Y < e, b = p.Y >= f.ClientSize.Height - e;
                    int h = t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;
                    if (h != 0) { m.Result = (IntPtr)h; return true; }
                }
                if (drag(p)) m.Result = (IntPtr)2;
                return true;
            }
            if (m.Msg == 0x24 && f.IsHandleCreated)   // WM_GETMINMAXINFO: "maximized" stays inside the working area, so the taskbar is never covered
            {
                Screen sc = Screen.FromHandle(f.Handle);
                Rectangle wa = sc.WorkingArea;
                int[] v = { wa.Width, wa.Height, wa.X - sc.Bounds.X, wa.Y - sc.Bounds.Y };
                for (int i = 0; i < 4; i++) Marshal.WriteInt32(m.LParam, 8 + i * 4, v[i]);
                return true;
            }
            return false;
        }

        // Before the base sees the message
        public bool Before(ref Message m)
        {
            if (m.Msg == 0xA3 && (int)m.WParam == 2) { ToggleMax(f); return true; }   // double-click on the top bar
            if (m.Msg == 0x231) before = f.Bounds;                                     // a drag starts
            if (m.Msg == 0x232) f.BeginInvoke((MethodInvoker)Dropped);                 // and ends
            return false;
        }

        // Let go at the top edge of the screen: maximize. At the left or right edge: fill that half.
        void Dropped()
        {
            if (f.IsDisposed || f.WindowState != FormWindowState.Normal || f.Bounds.Location == before.Location || f.Size != before.Size) return;
            Point c = Cursor.Position;
            Rectangle wa = Screen.FromPoint(c).WorkingArea, all = Screen.FromPoint(c).Bounds;
            int e = Theme.D(6);
            if (c.Y <= all.Top + e) { f.Location = new Point(Math.Max(wa.X, f.Left), Math.Max(wa.Y, before.Y)); ToggleMax(f); return; }
            bool l = c.X <= all.Left + e, r = c.X >= all.Right - 1 - e;
            if (l || r)
            {
                if (before != snapped) free = before.Size;
                int w = Math.Max(f.MinimumSize.Width, wa.Width / 2);
                snapped = new Rectangle(l ? wa.X : wa.Right - w, wa.Y, w, wa.Height);
                f.Bounds = snapped;
            }
            else if (before == snapped && !free.IsEmpty)
            {
                float k = (c.X - f.Left) / (float)Math.Max(1, f.Width);
                f.Bounds = new Rectangle(new Point((int)(c.X - free.Width * k), f.Top), free);
                snapped = Rectangle.Empty;
            }
        }
    }
}
