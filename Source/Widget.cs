// Sozin - X · Snippet Tool — WidgetForm: the shared Game Bar–style window (header with grip, title, pin, close)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Sozin
{
    class Hit
    {
        public string Id; public Rectangle R; public string Tip; public bool Enabled = true;
        public Hit(string id, Rectangle r, string tip) { Id = id; R = r; Tip = tip; }
    }

    class WidgetForm : AnimForm
    {
        protected readonly LiveGlass glass;
        protected override void BeforeShow() { glass.BeforeShow(); }
        protected override void OnPaintBackground(PaintEventArgs e) { glass.Paint(e.Graphics, e.ClipRectangle); }
        protected override void Dispose(bool disposing) { if (disposing) glass.Dispose(); base.Dispose(disposing); }

        protected readonly int HeaderH = Theme.D(46);
        protected string Title = "", TitleIcon = "camera";
        protected bool ShowPin, ShowClose = true;
        protected bool Compact;   // thin-bar layout: no header, the body draws everything
        public bool Pinned;
        protected readonly List<Hit> Hits = new List<Hit>();
        protected string HoverId, PressId;
        readonly ToolTip tip = new ToolTip();
        string tipShown;

        public WidgetForm()
        {
            glass = new LiveGlass(this, 70);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Body;
            ForeColor = Theme.Text;
            Font = Theme.Ui(10f);
            DoubleBuffered = true;
            KeyPreview = true;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = Theme.AppName;
            try { Icon = Program.AppIcon; } catch { }
            tip.InitialDelay = 500;
            tip.ReshowDelay = 100;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80;          // WS_EX_TOOLWINDOW: no Alt+Tab entry
                cp.ClassStyle |= 0x20000;    // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
            Native.ExcludeFromCapture(Handle);
            glass.Start(Handle);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { OnHit("close"); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); RebuildHits(); Invalidate(); }

        protected void RebuildHits()
        {
            Hits.Clear();
            if (Compact) { LayoutBody(); return; }
            int s = Theme.D(36), y = (HeaderH - s) / 2, x = ClientSize.Width - Theme.D(8) - s;
            if (ShowClose) { Hits.Add(new Hit("close", new Rectangle(x, y, s, s), "Close")); x -= s + Theme.D(4); }
            if (ShowPin) Hits.Add(new Hit("pin", new Rectangle(x, y, s, s), "Pin (keep open)"));
            LayoutBody();
        }

        protected virtual void LayoutBody() { }
        protected virtual void PaintBody(Graphics g) { }
        protected virtual void OnHit(string id)
        {
            if (id == "close") Close();
            else if (id == "pin") { Pinned = !Pinned; Invalidate(); }
        }

        protected Hit Find(string id) { foreach (Hit h in Hits) if (h.Id == id) return h; return null; }
        protected Hit At(Point p) { for (int i = Hits.Count - 1; i >= 0; i--) if (Hits[i].R.Contains(p)) return Hits[i]; return null; }
        protected bool IsHover(string id) { return HoverId == id; }
        protected bool IsDown(string id) { return PressId == id && HoverId == id; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Hq(g);
            if (Compact) { PaintBody(g); return; }
            int w = ClientSize.Width;
            using (Pen p = new Pen(Sui.LineHi)) g.DrawRectangle(p, 0, 0, w - 1, ClientSize.Height - 1);
            // grip
            using (Pen p = new Pen(Color.FromArgb(90, 255, 255, 255), Theme.D(2)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, w / 2 - Theme.D(14), Theme.D(6), w / 2 + Theme.D(14), Theme.D(6));
            }
            int ic = Theme.D(20);
            Theme.Icon(g, TitleIcon, new RectangleF(Theme.D(14), (HeaderH - ic) / 2f, ic, ic), Theme.Text, 1.8f);
            Theme.Text_(g, Title, Sui.Semi(11f), Theme.Text, new RectangleF(Theme.D(42), 0, w - Theme.D(140), HeaderH), StringAlignment.Near);
            foreach (string id in new[] { "pin", "close" })
            {
                Hit h = Find(id);
                if (h == null) continue;
                if (IsHover(id)) Theme.FillRound(g, h.R, Theme.D(8), id == "close" ? (IsDown(id) ? Sui.CoralLo : Sui.CoralFill) : IsDown(id) ? Theme.CirclePress : Theme.Hover, Color.Empty);
                float s = Theme.D(20);
                RectangleF r = new RectangleF(h.R.X + (h.R.Width - s) / 2f, h.R.Y + (h.R.Height - s) / 2f, s, s);
                string icon = id == "pin" ? (Pinned ? "pin-on" : "pin") : "x";
                Theme.Icon(g, icon, r, id == "pin" && Pinned ? Theme.Accent : Theme.Text, 1.6f);
            }
            PaintBody(g);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit h = At(e.Location);
            string id = h != null && h.Enabled ? h.Id : null;
            if (id != HoverId) { HoverId = id; Invalidate(); }
            string t = h != null ? h.Tip : null;
            if (t != tipShown) { tipShown = t; tip.SetToolTip(this, t ?? ""); }
            Cursor = id != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (HoverId != null) { HoverId = null; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Hit h = At(e.Location);
            if (h != null && h.Enabled) { PressId = h.Id; Invalidate(); return; }
            if (Compact || e.Y < HeaderH) Native.DragWindow(Handle);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string id = PressId;
            PressId = null;
            Invalidate();
            if (id != null && id == HoverId) OnHit(id);
        }

        // Shared painted button: rounded rect with optional icon and label
        protected void PaintButton(Graphics g, Hit h, string icon, string label, bool accent)
        {
            if (h == null) return;
            Color fill = accent ? (IsDown(h.Id) ? Theme.AccentDown : IsHover(h.Id) ? Theme.AccentHover : Theme.AccentFill)
                                : (IsDown(h.Id) ? Theme.CirclePress : IsHover(h.Id) ? Theme.CircleHover : Theme.Circle);
            Theme.FillRound(g, h.R, Theme.D(9), fill, accent ? Color.FromArgb(80, 255, 255, 255) : Theme.Line);
            Color fg = accent ? Color.White : Theme.Text;
            Font f = Theme.UiSemi(9.5f);
            float iconS = icon != null ? Theme.D(18) : 0, gap = icon != null && label != null ? Theme.D(8) : 0;
            float tw = label != null ? g.MeasureString(label, f).Width : 0;
            float x = h.R.X + (h.R.Width - iconS - gap - tw) / 2f;
            if (icon != null) Theme.Icon(g, icon, new RectangleF(x, h.R.Y + (h.R.Height - iconS) / 2f, iconS, iconS), fg, 1.7f);
            if (label != null) Theme.Text_(g, label, f, fg, new RectangleF(x + iconS + gap - Theme.D(2), h.R.Y, tw + Theme.D(6), h.R.Height), StringAlignment.Near);
        }

        // Show near the top centre of the screen the mouse is on
        public void PlaceTopCenter(int top)
        {
            FinishAnim();
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + top);
        }

        public void ShowFront()
        {
            EnsureShown();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            BringToFront();
            Native.ForceForeground(Handle);
            Activate();
        }
    }
}
