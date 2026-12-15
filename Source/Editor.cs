// Sozin - X · Snippet Tool — screenshot editor, modelled on Android's screenshot markup (dark theme)
//   Top:    ✕ close · undo · redo · copy · Save
//   Middle: the picture, with crop handles
//   Bottom: a settings tab for the selected tool, then the tool row (the tabs):
//           Crop · Pen · Highlighter · Arrow · Box · Text · Blur · Eraser
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Sozin
{
    sealed class Shape
    {
        public string Kind;                 // pen, hl, arrow, box, text, blur
        public Color Color;
        public float Width;                 // stroke width / blur strength, in image pixels
        public float Opacity = 1;           // highlighter
        public string ArrowStyle = "straight";   // one of ArrowArt.All
        public string Fill = "outline";     // box: outline, filled, tint
        public bool Round = true;           // box corners
        public string BlurStyle = "pixel";  // blur: pixel, smooth
        public List<PointF> Pts = new List<PointF>();
        public PointF A, B;
        public string Text, FontName = "Segoe UI";
        public FontStyle Style = FontStyle.Bold;
        public bool Shadow;                 // text drop shadow
        public bool MirrorX, MirrorY;       // arrow flips (horizontal, vertical)
        public int Rotation;                // arrow turned clockwise: 0, 90, 180 or 270 degrees

        // Where an arrow is really drawn, after flipping; hand = -1 when mirrored once (curves bend the other way)
        public void ArrowEnds(out PointF a, out PointF b, out float hand)
        {
            float cx = (A.X + B.X) / 2, cy = (A.Y + B.Y) / 2;
            a = A; b = B;
            if (MirrorX) { a.X = 2 * cx - a.X; b.X = 2 * cx - b.X; }
            if (MirrorY) { a.Y = 2 * cy - a.Y; b.Y = 2 * cy - b.Y; }
            hand = MirrorX ^ MirrorY ? -1 : 1;
            if (Rotation % 360 != 0)                                          // turn around the centre (screen y points down, so this is clockwise)
            {
                double t = Rotation * Math.PI / 180;
                float c = (float)Math.Round(Math.Cos(t)), sn = (float)Math.Round(Math.Sin(t));
                a = new PointF(cx + (a.X - cx) * c - (a.Y - cy) * sn, cy + (a.X - cx) * sn + (a.Y - cy) * c);
                b = new PointF(cx + (b.X - cx) * c - (b.Y - cy) * sn, cy + (b.X - cx) * sn + (b.Y - cy) * c);
            }
        }
        public float FontPx;
        public Bitmap Cache;                // blur pixels
        public Bitmap Img;                  // pasted picture (Kind "image"), shared between undo copies
        public float Angle;                 // pasted picture turned clockwise, degrees, around its centre

        // Pasted pictures: A/B is the picture's own (unturned) box; it's drawn turned by Angle around the centre
        public PointF Centre { get { RectangleF r = Bounds; return new PointF(r.X + r.Width / 2, r.Y + r.Height / 2); } }
        public PointF ToWorld(PointF local)   // a point of the unturned box → where it really is
        {
            if (Angle == 0) return local;
            PointF c = Centre; double t = Angle * Math.PI / 180, cs = Math.Cos(t), sn = Math.Sin(t);
            float dx = local.X - c.X, dy = local.Y - c.Y;
            return new PointF(c.X + (float)(dx * cs - dy * sn), c.Y + (float)(dx * sn + dy * cs));
        }
        public PointF ToLocal(PointF world)   // the reverse
        {
            if (Angle == 0) return world;
            PointF c = Centre; double t = -Angle * Math.PI / 180, cs = Math.Cos(t), sn = Math.Sin(t);
            float dx = world.X - c.X, dy = world.Y - c.Y;
            return new PointF(c.X + (float)(dx * cs - dy * sn), c.Y + (float)(dx * sn + dy * cs));
        }
        public bool PictureContains(PointF world) { return Bounds.Contains(ToLocal(world)); }

        public Shape Copy() { Shape c = (Shape)MemberwiseClone(); c.Cache = null; c.Pts = new List<PointF>(Pts); return c; }

        public RectangleF Bounds
        {
            get
            {
                if (Kind == "pen" || Kind == "hl")
                {
                    float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                    foreach (PointF p in Pts) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
                    return RectangleF.FromLTRB(x0 - Width, y0 - Width, x1 + Width, y1 + Width);
                }
                return RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
            }
        }
    }

    sealed class Editor : AnimForm, IBackdropHost, IGlass
    {
        // ---- look (Android dark) ----
        // glass over whatever was on the screen when the editor opened, smokier than the small windows so the picture stands out
        readonly LiveGlass glass;
        public LiveGlass Back { get { return glass; } }
        public void PaintGlass(Graphics g, RectangleF r) { Sui.TopBar(g, new RectangleF(r.X, r.Y, r.Width, TopH)); }
        readonly WindowChrome chrome;
        readonly WindowButtons winBtns;
        static readonly Color Bg = Sui.Ink;
        static readonly Color Bar = Sui.Solid;
        static readonly Color BarGlass = Color.FromArgb(86, 8, 11, 22);
        static readonly Color Chip = Sui.AccentSoft;       // selected pill
        static readonly Color[] Palette =
        {
            Color.FromArgb(244, 67, 54), Color.FromArgb(255, 153, 0), Color.FromArgb(255, 235, 59), Color.FromArgb(76, 175, 80),
            Color.FromArgb(33, 150, 243), Color.FromArgb(156, 39, 176), Color.White, Color.Black
        };
        static readonly string[] Tools = { "crop", "pen", "hl", "arrow", "box", "text", "blur", "eraser", "extract" };
        static readonly string[] ToolNames = { "Crop", "Pen", "Highlighter", "Arrow", "Box", "Text", "Blur", "Eraser", "Extract" };
        static readonly string[] ToolIcons = { "crop", "pen", "marker", "arrow", "box", "text", "blur", "eraser", "textscan" };

        readonly App app;
        Bitmap img;
        string srcPath;
        Rectangle crop;
        List<Shape> shapes = new List<Shape>();
        readonly List<State> undo = new List<State>(), redo = new List<State>();   // used as stacks
        bool dirty;

        // ---- per-tab settings (remembered between sessions) ----
        string tool = "pen";
        readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        readonly Dictionary<string, float> sizes = new Dictionary<string, float>();   // on-screen pixels
        float hlOpacity = 0.4f;
        string arrowStyle = "straight", boxFill = "outline", blurStyle = "pixel", aspect = "Free", fontName = "Segoe UI";
        bool boxRound = true, textShadow;
        FontStyle fontStyle = FontStyle.Bold;

        // view
        float s = 1; PointF o;
        float fitS = 1, zoom = 1f;        // zoom: 1 = 100% = the whole picture fits the window (range 10%–1000%)
        PointF pan;                        // how far the zoomed picture is scrolled from centre (screen px)
        bool panning, spaceDown; Point panFrom; PointF panStart;
        // view animation: smooth-damped wheel zoom / scrolling, and a cubic-bezier(0,1,0,1) tween for "back to 100%"
        Timer viewTimer; bool viewAnim; DateTime viewLast;
        bool dampZoom; float zoomTarget = 1f, zoomVel; Point anchorScr; PointF anchorImg;
        bool dampPan; PointF panTarget; float panVelX, panVelY;
        bool tween; DateTime tweenStart; float tweenZ0, tweenZ1; PointF tweenPan0; bool tweenCentre;
        const int TweenMs = 750;
        static readonly int[] ZoomSteps = { 10, 15, 20, 25, 33, 50, 67, 75, 100, 125, 150, 200, 250, 300, 400, 500, 600, 800, 1000 };
        Rectangle canvas;
        Bitmap view; float viewScale = -1;
        int optTop, optH;

        // interaction
        Shape drawing;
        string cropDrag; Rectangle cropStart; PointF downImg; State cropBefore;
        bool erasePushed;
        SpellBox tb; PointF tbAt; Font tbFont;   // spell-checked typing box
        int textDrag = -1; bool textMoved; PointF textDragStart; Shape textOrig;   // moving placed text
        int selArrow = -1;                 // arrow the flip buttons act on (-1 = the last one drawn)
        int sel = -1;                      // selected mark (any kind): every setting in its tab changes it live
        string handleDrag; int handleIdx; Shape handleOrig; RectangleF handleRect0; PointF handleDown; bool handleMoved;   // dragging a control point (or "move")
        bool selLive;                      // a slider drag or the colour picker already saved an undo step for this change

        // Extract tab: draw a box on the picture, read its text, highlight and copy (same picker as the ribbon's extractor)
        RectangleF exBox = RectangleF.Empty;
        bool exDrawing, exBusy;
        PointF exStart;
        TextPick exPick;
        string exError;
        int exGen, exTick;
        readonly Timer exSpin = new Timer();
        readonly List<Hit> hits = new List<Hit>();
        readonly List<Item> items = new List<Item>();
        string hoverId, pressId, sliderDrag, flash, hoverHandle;
        readonly Timer flashTimer = new Timer();
        readonly ToolTip tip = new ToolTip();
        string tipShown;

        sealed class State { public List<Shape> Shapes; public Rectangle Crop; }
        sealed class Item { public string Id, Kind, Text, Icon, Tip = ""; public int W; public Rectangle R; }

        int TopH { get { return Theme.D(58); } }
        int ToolH { get { return Theme.D(78); } }
        int RowH { get { return Theme.D(46); } }

        public Editor(App app, Bitmap image, string path)
        {
            this.app = app;
            img = image;
            srcPath = path;
            crop = new Rectangle(0, 0, img.Width, img.Height);
            LoadSettings();

            Text = "Edit — " + Theme.AppName;
            try { Icon = Program.AppIcon; } catch { }
            BackColor = Bg;
            FormBorderStyle = FormBorderStyle.None;   // the top bar is ours
            glass = new LiveGlass(this, 128).Still();
            chrome = new WindowChrome(this);
            winBtns = new WindowButtons(this, false);
            Controls.Add(winBtns);
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Theme.D(820), Theme.D(560));
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int w = (int)(wa.Width * 0.82), h = (int)(wa.Height * 0.88);
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
            SlideFrom = new Point(0, Theme.D(96));
            InMs = 850;
            exSpin.Interval = 300;
            exSpin.Tick += delegate { exTick++; if (exBusy) Invalidate(); else exSpin.Stop(); };
            flashTimer.Interval = 1600;
            flashTimer.Tick += delegate { flashTimer.Stop(); flash = null; Invalidate(); };
            AllowDrop = true;
            DragEnter += delegate(object o2, DragEventArgs de) { de.Effect = DroppedPicture(de) != null ? DragDropEffects.Copy : DragDropEffects.None; };
            DragDrop += delegate(object o2, DragEventArgs de) { string f = DroppedPicture(de); if (f != null) BeginInvoke((MethodInvoker)delegate { OpenPicture(f); }); };
            Relayout();
        }

        // ---------------- open a screenshot from a file ----------------
        static readonly string[] PicExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        static string DroppedPicture(DragEventArgs de)
        {
            if (!de.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            string[] files = de.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return null;
            return Array.IndexOf(PicExts, Path.GetExtension(files[0]).ToLowerInvariant()) >= 0 ? files[0] : null;
        }

        void OpenFile()
        {
            CommitText();
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Open a screenshot";
                d.Filter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files (*.*)|*.*";
                string dir = Store.Get("Ed.openDir", "");
                if (dir.Length == 0 || !Directory.Exists(dir)) dir = Store.ShotsDir;
                if (Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Store.Set("Ed.openDir", Path.GetDirectoryName(d.FileName));
                OpenPicture(d.FileName);
            }
        }

        // Swap the picture in the editor for one from disk (asks first if there are unsaved edits)
        void OpenPicture(string file)
        {
            CommitText();
            Bitmap loaded;
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image im = Image.FromStream(fs))
                {
                    loaded = new Bitmap(im.Width, im.Height, PixelFormat.Format32bppArgb);   // a copy, so the file isn't kept locked
                    using (Graphics g = Graphics.FromImage(loaded)) { g.Clear(Color.Transparent); g.DrawImage(im, 0, 0, im.Width, im.Height); }
                }
            }
            catch (Exception ex) { Flash("Couldn't open that picture — " + ex.Message); return; }
            if (!LoadPicture(loaded, file, "Opened " + Path.GetFileName(file))) loaded.Dispose();
        }

        // Swap the picture being edited (asks first if there are unsaved edits). path: where it came from, or null
        bool LoadPicture(Bitmap loaded, string path, string message)
        {
            if (dirty)
            {
                using (ConfirmBox c = new ConfirmBox("Open another picture?", "Your edits to this screenshot have not been saved.", "Open", "Keep editing"))
                {
                    c.Location = new Point(Left + (Width - c.Width) / 2, Top + (Height - c.Height) / 2);
                    if (c.ShowDialog(this) != DialogResult.Yes) return false;
                }
            }
            ClearExtract();
            foreach (Shape sh in shapes) if (sh.Cache != null) sh.Cache.Dispose();
            shapes = new List<Shape>();
            undo.Clear(); redo.Clear();
            sel = -1; selArrow = -1; handleDrag = null; drawing = null;
            if (viewAnim) StopView();
            zoom = 1f; zoomTarget = 1f; pan = PointF.Empty;
            if (view != null) { view.Dispose(); view = null; }
            viewScale = -1;
            Bitmap old = img;
            img = loaded;
            srcPath = path;
            crop = new Rectangle(0, 0, img.Width, img.Height);
            dirty = false;
            if (old != null) old.Dispose();
            Relayout();
            Invalidate();
            Flash(message);
            return true;
        }

        // ---------------- settings ----------------
        static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        void LoadSettings()
        {
            string[] colored = { "pen", "hl", "arrow", "box", "text" };
            Color[] defC = { Palette[0], Palette[2], Palette[0], Palette[0], Color.White };
            for (int i = 0; i < colored.Length; i++)
            {
                Color c;
                colors[colored[i]] = ColorPopup.TryHex(Store.Get("Ed.color." + colored[i], ""), out c) ? c : defC[i];
            }
            string[] sized = { "pen", "hl", "arrow", "box", "text", "blur" };
            float[] defS = { 6, 24, 5, 5, 32, 12 };
            for (int i = 0; i < sized.Length; i++)
            {
                float v;
                sizes[sized[i]] = float.TryParse(Store.Get("Ed.size." + sized[i], ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : defS[i];
            }
            hlOpacity = Store.GetInt("Ed.hlop", 40) / 100f;
            arrowStyle = ArrowArt.Get(Store.Get("Ed.arrow", "straight")).Id;
            boxFill = Store.Get("Ed.fill", "outline");
            boxRound = Store.GetBool("Ed.round", true);
            blurStyle = Store.Get("Ed.blur", "pixel");
            fontName = Store.Get("Ed.font", "Segoe UI");
            fontStyle = (FontStyle)Store.GetInt("Ed.fstyle", (int)FontStyle.Bold);
            textShadow = Store.GetBool("Ed.shadow", false);
            string t = Store.Get("Ed.tool", "pen");
            tool = Array.IndexOf(Tools, t) >= 0 ? t : "pen";
        }

        void SaveSize(string t) { Store.Set("Ed.size." + t, sizes[t].ToString(System.Globalization.CultureInfo.InvariantCulture)); }

        Color CurColor
        {
            get { Color c; return colors.TryGetValue(tool, out c) ? c : Palette[0]; }
            set
            {
                if (!colors.ContainsKey(tool)) return;
                colors[tool] = value; Store.Set("Ed.color." + tool, Hex(value)); ApplyTextBox();
                Color v = value;
                ApplySel(delegate(Shape sh) { sh.Color = v; });
                Invalidate();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
        }

        protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; WindowChrome.Style(cp); return cp; } }

        protected override void WndProc(ref Message m)
        {
            if (chrome != null && chrome.Before(ref m)) return;
            base.WndProc(ref m);
            if (chrome != null) chrome.Hit(ref m, delegate(Point p) { if (p.Y >= TopH) return false; foreach (Hit h in hits) if (h.R.Contains(p)) return false; return true; });
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); BringUp(); }

        // Make sure the editor lands in front of whatever app was active (the capture prompt never takes focus)
        public void BringUp()
        {
            if (!IsHandleCreated) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            TopMost = true;
            BringToFront();
            Native.ForceForeground(Handle);
            Activate();
            Timer t = new Timer();
            t.Interval = 600;
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                if (IsDisposed) return;
                TopMost = false;   // back to a normal window once it's up front
                Native.ForceForeground(Handle);
                Activate();
            };
            t.Start();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); CommitText(); Relayout(); Invalidate(); }

        // ---------------- the tab for each tool ----------------
        Item It(string id, string kind, int w, string text)
        {
            Item i = new Item();
            i.Id = id; i.Kind = kind; i.W = w; i.Text = text;
            return i;
        }

        Item ChipItem(string group, string value, string label, string tipText)
        {
            Item i = It("chip:" + group + ":" + value, "chip", Theme.TextSize(label, Theme.Ui(9.5f)).Width + Theme.D(28), label);
            i.Tip = tipText;
            return i;
        }

        Item ButtonItem(string id, string label, string icon, string tipText)
        {
            Item i = It(id, "btn", Theme.TextSize(label, Theme.Ui(9.5f)).Width + Theme.D(icon != null ? 52 : 30), label);
            i.Icon = icon; i.Tip = tipText;
            return i;
        }

        List<Item> ColorGroup()
        {
            List<Item> g = new List<Item>();
            for (int i = 0; i < Palette.Length; i++) g.Add(It("color:" + i, "color", Theme.D(30), Hex(Palette[i])));
            Item c = It("custom", "custom", Theme.D(30), null); c.Tip = "Pick any colour"; g.Add(c);
            Item h = It("hex", "hex", Theme.D(58), null); h.Tip = "Colour hex code — click to open the colour picker"; g.Add(h);
            return g;
        }

        Item SliderItem(string key, string tipText) { Item i = It("slider:" + key, "slider", Theme.D(236), null); i.Tip = tipText; return i; }

        List<List<Item>> BuildGroups()
        {
            List<List<Item>> gs = new List<List<Item>>();
            switch (tool)
            {
                case "crop":
                    {
                        List<Item> a = new List<Item>();
                        foreach (string r in new[] { "Free", "Original", "1:1", "4:3", "16:9", "9:16" }) a.Add(ChipItem("aspect", r, r, r == "Free" ? "Any shape" : "Keep the crop at " + r));
                        gs.Add(a);
                        gs.Add(new List<Item> { ButtonItem("btn:reset", "Reset", "crop", "Undo the crop"), It("cropsize", "label", Theme.D(110), null) });
                        break;
                    }
                case "pen":
                    gs.Add(new List<Item> { SliderItem("size", "Pen thickness") });
                    break;
                case "hl":
                    gs.Add(new List<Item> { SliderItem("size", "Highlighter thickness"), SliderItem("opacity", "How see-through the highlight is") });
                    break;
                case "arrow":
                    gs.Add(new List<Item> { SliderItem("size", "Line thickness") });
                    {
                        Item st = It("arrowstyle", "arrowstyle", Theme.D(214), null);
                        st.Tip = "Arrow style — choose from 20 straight, curved, wavy and special arrows";
                        gs.Add(new List<Item> { st });

                    }
                    break;
                case "box":
                    gs.Add(new List<Item> { SliderItem("size", "Line thickness") });
                    gs.Add(new List<Item> { ChipItem("fill", "outline", "Outline", "Just the border"), ChipItem("fill", "tint", "Tint", "Border with a see-through fill"), ChipItem("fill", "filled", "Filled", "Solid box") });
                    gs.Add(new List<Item> { ChipItem("corner", "square", "Square", "Sharp corners"), ChipItem("corner", "round", "Round", "Rounded corners") });
                    break;
                case "text":
                    {
                        Item f = It("font", "font", Theme.D(210), null); f.Tip = "Font — click to choose";
                        Item z = It("fsize", "fsize", Theme.D(122), null);
                        List<Item> st = new List<Item> { f, z };
                        foreach (string k in new[] { "B", "I", "U", "S" })
                        {
                            Item b = It("style:" + k, "style", Theme.D(34), k);
                            b.Tip = k == "B" ? "Bold" : k == "I" ? "Italic" : k == "U" ? "Underline" : "Strikethrough";
                            st.Add(b);
                        }
                        gs.Add(st);
                        gs.Add(new List<Item> { ChipItem("shadow", "off", "No shadow", "Plain text"), ChipItem("shadow", "on", "Shadow", "Soft drop shadow behind the text") });
                        gs.Add(new List<Item> { ButtonItem("btn:import", "Import Font", "folder", "Add a .ttf or .otf font file") });
                        break;
                    }
                case "blur":
                    gs.Add(new List<Item> { ChipItem("blur", "pixel", "Pixelate", "Big square pixels"), ChipItem("blur", "smooth", "Blur", "Soft blur") });
                    gs.Add(new List<Item> { SliderItem("size", "How strong the blur is") });
                    gs.Add(new List<Item> { It("hint", "label", Theme.TextSize("Drag over anything private", Theme.Ui(9f)).Width + Theme.D(6), "Drag over anything private") });
                    break;
                case "extract":
                    gs.Add(new List<Item> { It("exstatus", "label", Theme.D(300), null) });
                    gs.Add(new List<Item> {
                        ButtonItem("btn:excopyall", "Copy all text", "copy", "Copy every word in the box (Ctrl+C with nothing selected)"),
                        ButtonItem("btn:excopysel", "Copy selected", null, "Copy the highlighted words (Ctrl+C)"),
                        ButtonItem("btn:exclear", "Clear", "x", "Remove the box") });
                    break;
                case "eraser":
                    gs.Add(new List<Item> { It("hint", "label", Theme.TextSize("Tap or drag over a mark to erase it", Theme.Ui(9f)).Width + Theme.D(6), "Tap or drag over a mark to erase it") });
                    gs.Add(new List<Item> { ButtonItem("btn:clear", "Clear all", "eraser", "Remove every mark") });
                    break;
            }
            return gs;
        }

        // ---------------- layout ----------------
        void Relayout()
        {
            int W = ClientSize.Width, H = ClientSize.Height;

            // tab content: groups flow into as many rows as the window width needs
            List<List<Item>> groups = BuildGroups();
            int gap = Theme.D(8), sep = Theme.D(28), avail = W - Theme.D(40);
            List<List<List<Item>>> rows = new List<List<List<Item>>>();
            List<int> rowW = new List<int>();
            foreach (List<Item> g in groups)
            {
                int gw = 0;
                for (int i = 0; i < g.Count; i++) gw += g[i].W + (i > 0 ? gap : 0);
                if (rows.Count == 0 || rowW[rows.Count - 1] + sep + gw > avail)
                {
                    rows.Add(new List<List<Item>>());
                    rowW.Add(-sep);
                }
                rows[rows.Count - 1].Add(g);
                rowW[rows.Count - 1] += sep + gw;
            }
            optH = Math.Max(1, rows.Count) * RowH + Theme.D(14);
            optTop = H - ToolH - optH;
            items.Clear();
            for (int r = 0; r < rows.Count; r++)
            {
                int x = (W - rowW[r]) / 2, y = optTop + Theme.D(7) + r * RowH + (RowH - Theme.D(32)) / 2;
                for (int gi = 0; gi < rows[r].Count; gi++)
                {
                    if (gi > 0)
                    {
                        Item sp = It("sep", "sep", sep, null);
                        sp.R = new Rectangle(x, y, sep, Theme.D(32));
                        items.Add(sp);
                        x += sep;
                    }
                    List<Item> g = rows[r][gi];
                    for (int i = 0; i < g.Count; i++)
                    {
                        if (i > 0) x += gap;
                        g[i].R = new Rectangle(x, y, g[i].W, Theme.D(32));
                        if (g[i].Kind == "color" || g[i].Kind == "custom") g[i].R = new Rectangle(x, y + Theme.D(1), g[i].W, g[i].W);
                        items.Add(g[i]);
                        x += g[i].W;
                    }
                }
            }

            int side = SideBar || ColorBar ? Theme.D(78) : 0;   // equal margins keep the picture centred
            canvas = new Rectangle(side, TopH, Math.Max(10, W - side * 2), Math.Max(10, optTop - TopH));
            int pad = Theme.D(28);
            float sx = (canvas.Width - pad * 2) / (float)img.Width, sy = (canvas.Height - pad * 2) / (float)img.Height;
            fitS = Math.Max(0.02f, Math.Min(Math.Min(sx, sy), 3f));
            ApplyView();

            hits.Clear();
            int b = Theme.D(42), yy = (TopH - b) / 2;
            if (winBtns != null) winBtns.Location = new Point(W - Theme.D(12) - winBtns.Width, (TopH - winBtns.Height) / 2);
            int sw = Theme.D(96), R = W - Theme.D(12) - (winBtns != null ? winBtns.Width : 0) - Theme.D(2);   // the picture buttons end here
            hits.Add(new Hit("save", new Rectangle(R - Theme.D(14) - sw, yy + Theme.D(4), sw, b - Theme.D(8)), "Save as… — choose where to save it (Ctrl+S). It is also copied to the clipboard."));
            hits.Add(new Hit("open", new Rectangle(R - Theme.D(22) - sw - b, yy, b, b), "Open a screenshot from a file (Ctrl+O) — or drop a picture onto the editor"));
            hits.Add(new Hit("copy", new Rectangle(R - Theme.D(26) - sw - b * 2, yy, b, b), "Copy to clipboard (Ctrl+C)"));
            {
                int zb = Theme.D(36), pw = Theme.D(74), ugap = Theme.D(12), sepW = Theme.D(25);
                int total = b * 2 + ugap + sepW + zb * 3 + pw + Theme.D(4) * 3;
                int x = Math.Min(W / 2 - total / 2, R - Theme.D(26) - sw - b * 2 - Theme.D(16) - total);   // centred, unless the window is narrow
                hits.Add(new Hit("undo", new Rectangle(x, yy, b, b), "Undo (Ctrl+Z)")); x += b + ugap;
                hits.Add(new Hit("redo", new Rectangle(x, yy, b, b), "Redo (Ctrl+Y)")); x += b;
                zoomSepX = x + sepW / 2; x += sepW;
                int zy = (TopH - zb) / 2;
                hits.Add(new Hit("zoom:out", new Rectangle(x, zy, zb, zb), "Zoom out (Ctrl+−)")); x += zb + Theme.D(4);
                hits.Add(new Hit("zoom:menu", new Rectangle(x, zy, pw, zb), "Zoom (10%–1000%) — the mouse wheel zooms at the mouse, Ctrl+0 resets to 100%. When zoomed in, middle-drag or Space+drag to move around (Shift+wheel sideways, Ctrl+wheel up/down).")); x += pw + Theme.D(4);
                hits.Add(new Hit("zoom:in", new Rectangle(x, zy, zb, zb), "Zoom in (Ctrl++)")); x += zb + Theme.D(4);
                hits.Add(new Hit("zoom:reset", new Rectangle(x, zy, zb, zb), "Back to 100% (Ctrl+0)"));
            }
            if (SideBar)
            {
                // vertical icon toolbar on the left: rotate 90 / 180 / 270 / 360, then flip horizontal / vertical
                int bs = Theme.D(44), sg = Theme.D(6), sepH = Theme.D(17);
                int total = bs * 6 + sg * 4 + sepH, x = Theme.D(17), y0 = TopH + (optTop - TopH - total) / 2;
                const string ft = "  (works on the selected arrow, or the last one drawn — click an arrow to choose it)";
                string[] ids = { "side:rot:90", "side:rot:180", "side:rot:270", "side:rot:360", "side:fliph", "side:flipv" };
                string[] tips = { "Rotate 90° clockwise", "Rotate 180°", "Rotate 270° clockwise", "Rotate 360° — back the way you drew it", "Flip horizontal", "Flip vertical" };
                int y = y0;
                for (int i = 0; i < ids.Length; i++)
                {
                    if (i == 4) y += sepH - sg;
                    hits.Add(new Hit(ids[i], new Rectangle(x, y, bs, bs), tips[i] + ft));
                    y += bs + sg;
                }
            }
            int tw = Theme.D(84), tx = (W - tw * Tools.Length) / 2, ty = H - ToolH;
            for (int i = 0; i < Tools.Length; i++)
                hits.Add(new Hit("tool:" + Tools[i], new Rectangle(tx + i * tw, ty + Theme.D(6), tw, ToolH - Theme.D(14)), ToolNames[i]));
            colorPanel = Rectangle.Empty; colorSepY = 0;
            if (ColorBar) LayoutColorBar(W);
            foreach (Item it in items)
            {
                if (it.Kind == "sep" || it.Kind == "label") continue;
                if (it.Kind == "fsize")
                {
                    int bw = Theme.D(32);
                    hits.Add(new Hit("fsize-", new Rectangle(it.R.X, it.R.Y, bw, it.R.Height), "Smaller"));
                    hits.Add(new Hit("fsizeval", new Rectangle(it.R.X + bw, it.R.Y, it.R.Width - bw * 2, it.R.Height), "Font size — scroll to change"));
                    hits.Add(new Hit("fsize+", new Rectangle(it.R.Right - bw, it.R.Y, bw, it.R.Height), "Bigger"));
                    continue;
                }
                hits.Add(new Hit(it.Id, it.R, it.Tip));
            }
            view = null;
        }

        Hit Find(string id) { foreach (Hit h in hits) if (h.Id == id) return h; return null; }
        Hit HitAt(Point p) { foreach (Hit h in hits) if (h.R.Contains(p)) return h; return null; }
        Item FindItem(string id) { foreach (Item i in items) if (i.Id == id) return i; return null; }

        PointF ToImg(Point p) { return new PointF((p.X - o.X) / s, (p.Y - o.Y) / s); }
        RectangleF ToScreen(RectangleF r) { return new RectangleF(o.X + r.X * s, o.Y + r.Y * s, r.Width * s, r.Height * s); }

        // ---------------- zoom ----------------
        int zoomSepX;

        // Place the picture for the current zoom; a picture bigger than the canvas can be scrolled but never past its edges
        void ApplyView()
        {
            s = fitS * zoom;
            float w = img.Width * s, h = img.Height * s;
            float cx = canvas.X + (canvas.Width - w) / 2f, cy = canvas.Y + (canvas.Height - h) / 2f;
            float ox = cx, oy = cy;
            // At 100% or less the picture is centred. Zoomed in, it can sit anywhere as long as it still covers the
            // middle of the canvas, so the spot under the mouse holds still while zooming and you can't lose the picture.
            if (zoom > 1.0001f)
            {
                float mx = canvas.X + canvas.Width / 2f, my = canvas.Y + canvas.Height / 2f;
                ox = Math.Max(mx - w, Math.Min(mx, cx + pan.X));
                oy = Math.Max(my - h, Math.Min(my, cy + pan.Y));
            }
            pan = new PointF(ox - cx, oy - cy);
            o = new PointF(ox, oy);
        }

        // Zoom to z (1 = 100%) keeping the picture point under 'at' (screen) still
        void SetZoom(float z, Point at)
        {
            z = Math.Max(0.1f, Math.Min(10f, z));
            if (Math.Abs(z - zoom) < 0.0001f) return;
            CommitText();
            PointF ip = ToImg(at);
            zoom = z;
            float ns = fitS * zoom, w = img.Width * ns, h = img.Height * ns;
            float cx = canvas.X + (canvas.Width - w) / 2f, cy = canvas.Y + (canvas.Height - h) / 2f;
            pan = new PointF(at.X - ip.X * ns - cx, at.Y - ip.Y * ns - cy);
            ApplyView();
            Invalidate();
        }

        // Wheel zoom: about 15% per notch, centred on the mouse, eased in with smooth damping; passing 100% stops there first
        void WheelZoom(int delta, Point at)
        {
            float from = dampZoom ? zoomTarget : zoom;
            float z = from * (float)Math.Pow(1.15, delta / 120.0);
            if ((from < 0.999f && z > 1f) || (from > 1.001f && z < 1f)) z = 1f;
            ZoomSmooth(z, at);
        }

        void ZoomSmooth(float z, Point at)
        {
            z = Math.Max(0.1f, Math.Min(10f, z));
            if (!Anim.Enabled) { SetZoom(z, at); return; }
            CommitText();
            tween = false; dampPan = false; panVelX = panVelY = 0;
            if (!dampZoom || anchorScr != at) { anchorScr = at; anchorImg = ToImg(at); }   // the picture point that stays under the mouse
            zoomTarget = z; dampZoom = true;
            StartView();
        }

        // Tween zoom (cubic-bezier(0,1,0,1)): to 100% (or less) it glides back to centre; above 100% it zooms on the canvas centre
        void ZoomTween(float z)
        {
            z = Math.Max(0.1f, Math.Min(10f, z));
            if (!Anim.Enabled) { if (z <= 1f) pan = PointF.Empty; SetZoom(z, CanvasCentre); return; }
            CommitText();
            dampZoom = false; dampPan = false; panVelX = panVelY = zoomVel = 0;
            tweenZ0 = zoom; tweenZ1 = z; tweenPan0 = pan; tweenCentre = z <= 1.0001f;
            anchorScr = CanvasCentre; anchorImg = ToImg(anchorScr);
            tween = true; tweenStart = DateTime.Now;
            StartView();
        }

        void StartView()
        {
            if (viewTimer == null)
            {
                viewTimer = new Timer();
                viewTimer.Interval = 15;
                viewTimer.Tick += delegate { ViewTick(); };
            }
            if (!viewAnim) { viewAnim = true; viewLast = DateTime.Now; viewTimer.Start(); }
        }

        void StopView()
        {
            viewAnim = false; dampZoom = false; dampPan = false; tween = false; zoomVel = panVelX = panVelY = 0;
            if (viewTimer != null) viewTimer.Stop();
            Invalidate();   // redraw at full quality
        }

        // Unity-style SmoothDamp: a critically damped spring that glides in without overshooting
        static float SmoothDamp(float cur, float target, ref float vel, float smoothTime, float dt)
        {
            float omega = 2f / Math.Max(0.0001f, smoothTime), x = omega * dt;
            float ex = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float change = cur - target, temp = (vel + omega * change) * dt;
            vel = (vel - omega * temp) * ex;
            float output = target + (change + temp) * ex;
            if ((target - cur > 0) == (output > target)) { output = target; vel = 0; }
            return output;
        }

        void PanForAnchor()
        {
            float ns = fitS * zoom, w = img.Width * ns, h = img.Height * ns;
            float cx = canvas.X + (canvas.Width - w) / 2f, cy = canvas.Y + (canvas.Height - h) / 2f;
            pan = new PointF(anchorScr.X - anchorImg.X * ns - cx, anchorScr.Y - anchorImg.Y * ns - cy);
        }

        void ViewTick()
        {
            DateTime now = DateTime.Now;
            float dt = (float)Math.Min(0.05, Math.Max(0.001, (now - viewLast).TotalSeconds));
            viewLast = now;
            bool done = true;
            if (tween)
            {
                double t = Math.Min(1.0, (now - tweenStart).TotalMilliseconds / TweenMs);
                float e = (float)Anim.Ease(t);
                zoom = (float)Math.Exp(Math.Log(tweenZ0) + (Math.Log(tweenZ1) - Math.Log(tweenZ0)) * e);
                if (tweenCentre) pan = new PointF(tweenPan0.X * (1 - e), tweenPan0.Y * (1 - e));
                else PanForAnchor();
                ApplyView();
                if (t < 1) done = false; else { zoom = tweenZ1; if (tweenCentre) pan = PointF.Empty; ApplyView(); tween = false; }
            }
            if (dampZoom)
            {
                float lz = (float)Math.Log(zoom), lt = (float)Math.Log(zoomTarget);
                lz = SmoothDamp(lz, lt, ref zoomVel, 0.11f, dt);
                zoom = (float)Math.Exp(lz);
                if (Math.Abs(lz - lt) < 0.0015f && Math.Abs(zoomVel) < 0.02f) { zoom = zoomTarget; dampZoom = false; }
                else done = false;
                PanForAnchor();
                ApplyView();
            }
            if (dampPan)
            {
                PointF want = new PointF(SmoothDamp(pan.X, panTarget.X, ref panVelX, 0.1f, dt), SmoothDamp(pan.Y, panTarget.Y, ref panVelY, 0.1f, dt));
                pan = want;
                ApplyView();
                bool stuck = Math.Abs(pan.X - want.X) > 0.01f || Math.Abs(pan.Y - want.Y) > 0.01f;   // hit the scroll limit
                if (stuck) panTarget = pan;
                if (Math.Abs(pan.X - panTarget.X) < 0.4f && Math.Abs(pan.Y - panTarget.Y) < 0.4f) { pan = panTarget; ApplyView(); dampPan = false; }
                else done = false;
            }
            if (done) StopView(); else Invalidate();
        }

        Point CanvasCentre { get { return new Point(canvas.X + canvas.Width / 2, canvas.Y + canvas.Height / 2); } }

        void StepZoom(int dir, Point at)
        {
            int cur = (int)Math.Round((dampZoom ? zoomTarget : zoom) * 100);
            int next = cur;
            if (dir > 0) { foreach (int z in ZoomSteps) if (z > cur) { next = z; break; } }
            else for (int i = ZoomSteps.Length - 1; i >= 0; i--) if (ZoomSteps[i] < cur) { next = ZoomSteps[i]; break; }
            ZoomSmooth(next / 100f, at);
        }

        void ScrollView(float dx, float dy)
        {
            if (zoom <= 1.0001f) return;
            if (tb != null) CommitText();
            if (!Anim.Enabled) { pan = new PointF(pan.X + dx, pan.Y + dy); ApplyView(); Invalidate(); return; }
            if (dampZoom || tween) { dampZoom = false; tween = false; zoomTarget = zoom; zoomVel = 0; }   // scrolling takes over from a zoom in progress
            PointF from = dampPan ? panTarget : pan;
            panTarget = new PointF(from.X + dx, from.Y + dy);
            dampPan = true;
            StartView();
        }

        void ShowZoomMenu()
        {
            ContextMenuStrip m = DarkMenu.Create();
            m.ShowCheckMargin = true; m.ShowImageMargin = false;
            int cur = (int)Math.Round(zoom * 100);
            foreach (int z in new[] { 10, 25, 50, 75, 100, 125, 150, 200, 300, 400, 500, 800, 1000 })
            {
                int zz = z;
                ToolStripMenuItem it = DarkMenu.Item(m, z + "%" + (z == 100 ? "  (fit)" : ""), null, delegate { ZoomTween(zz / 100f); });
                it.Checked = z == cur;
            }
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            Hit h = Find("zoom:menu");
            m.Show(this, new Point(h.R.X + h.R.Width / 2 - m.PreferredSize.Width / 2, h.R.Bottom + Theme.D(6)));
        }

        // ---------------- sliders ----------------
        void SliderRange(string key, out float min, out float max, out string label)
        {
            if (key == "opacity") { min = 10; max = 90; label = "Opacity"; return; }
            switch (tool)
            {
                case "pen": min = 1; max = 40; label = "Size"; return;
                case "hl": min = 6; max = 80; label = "Size"; return;
                case "blur": min = 2; max = 60; label = "Strength"; return;
                default: min = 1; max = 30; label = "Thickness"; return;
            }
        }

        float SliderValue(string key) { return key == "opacity" ? hlOpacity * 100 : sizes[tool]; }

        void SetSlider(string key, float v)
        {
            float min, max; string label;
            SliderRange(key, out min, out max, out label);
            v = (float)Math.Round(Math.Max(min, Math.Min(max, v)));
            if (key == "opacity") hlOpacity = v / 100f; else sizes[tool] = v;
            if (key == "opacity") { float op = hlOpacity; ApplySel(delegate(Shape sh) { sh.Opacity = op; }); }
            else { float w = Math.Max(tool == "blur" ? 2f : 0.5f, v / fitS); ApplySel(delegate(Shape sh) { sh.Width = w; }); }
            Invalidate();
        }

        void SaveSlider(string key)
        {
            if (key == "opacity") Store.Set("Ed.hlop", (int)Math.Round(hlOpacity * 100)); else SaveSize(tool);
        }

        Rectangle Track(Rectangle r) { return new Rectangle(r.X + Theme.D(78), r.Y, r.Width - Theme.D(78) - Theme.D(50), r.Height); }

        void SliderFromX(string key, int x)
        {
            Item it = FindItem("slider:" + key);
            if (it == null) return;
            Rectangle t = Track(it.R);
            float min, max; string label;
            SliderRange(key, out min, out max, out label);
            SetSlider(key, min + (max - min) * Math.Max(0, Math.Min(1, (x - t.X) / (float)t.Width)));
        }

        // ---------------- state / undo ----------------
        State Snapshot() { State st = new State(); st.Shapes = new List<Shape>(shapes); st.Crop = crop; return st; }
        static State Pop(List<State> l) { State st = l[l.Count - 1]; l.RemoveAt(l.Count - 1); return st; }
        void Push(State before) { undo.Add(before); redo.Clear(); dirty = true; }
        void Restore(State st) { shapes = st.Shapes; crop = st.Crop; if (sel >= shapes.Count) sel = -1; Invalidate(); }
        void Undo() { CommitText(); if (undo.Count == 0) return; redo.Add(Snapshot()); Restore(Pop(undo)); dirty = true; }
        void Redo() { CommitText(); if (redo.Count == 0) return; undo.Add(Snapshot()); Restore(Pop(redo)); dirty = true; }

        // ---------------- commands ----------------
        void OnHit(string id)
        {
            if (id.StartsWith("tool:")) { CommitText(); ClearExtract(); selArrow = -1; sel = -1; tool = id.Substring(5); Store.Set("Ed.tool", tool); Relayout(); Invalidate(); return; }
            if (id.StartsWith("color:")) { CurColor = Palette[int.Parse(id.Substring(6))]; FocusText(); return; }
            if (id.StartsWith("chip:")) { Chip_(id); return; }
            if (id.StartsWith("side:rot:")) { RotateArrow(int.Parse(id.Substring(9))); return; }
            if (id == "side:fliph") { MirrorArrow(true); return; }
            if (id == "side:flipv") { MirrorArrow(false); return; }
            if (id.StartsWith("style:"))
            {
                FontStyle f = id.EndsWith("B") ? FontStyle.Bold : id.EndsWith("I") ? FontStyle.Italic : id.EndsWith("U") ? FontStyle.Underline : FontStyle.Strikeout;
                fontStyle ^= f;
                Store.Set("Ed.fstyle", (int)fontStyle);
                { FontStyle fs = fontStyle; ApplySel(delegate(Shape sh) { sh.Style = fs; }); }
                ApplyTextBox(); FocusText(); Invalidate();
                return;
            }
            switch (id)
            {
                case "close": Close(); break;
                case "undo": Undo(); break;
                case "zoom:in": StepZoom(1, CanvasCentre); break;
                case "zoom:out": StepZoom(-1, CanvasCentre); break;
                case "zoom:menu": ShowZoomMenu(); break;
                case "zoom:reset": ZoomTween(1f); break;
                case "redo": Redo(); break;
                case "copy": CopyOut(); break;
                case "open": OpenFile(); break;
                case "save": SaveOut(); break;
                case "custom":
                case "hex": OpenColorPicker(); break;
                case "font": OpenFontList(); break;
                case "arrowstyle": OpenArrowList(); break;
                case "fsize-": StepFont(-1); break;
                case "fsize+": StepFont(1); break;
                case "btn:import": ImportFonts(); break;
                case "btn:reset":
                    if (crop != new Rectangle(0, 0, img.Width, img.Height)) { Push(Snapshot()); crop = new Rectangle(0, 0, img.Width, img.Height); }
                    aspect = "Free";
                    Invalidate();
                    break;
                case "btn:fliph": MirrorArrow(true); break;
                case "btn:flipv": MirrorArrow(false); break;
                case "btn:excopyall": CopyExtract(true); break;
                case "btn:excopysel": if (exPick != null && exPick.ChosenCount > 0) CopyExtract(false); break;
                case "btn:exclear": ClearExtract(); Invalidate(); break;
                case "btn:clear":
                    if (shapes.Count > 0) { Push(Snapshot()); shapes = new List<Shape>(); Invalidate(); }
                    break;
            }
        }

        void Chip_(string id)
        {
            string[] p = id.Split(':');
            string group = p[1], v = p[2];
            switch (group)
            {
                case "aspect":
                    aspect = v;
                    float a = AspectRatio();
                    if (a > 0)
                    {
                        Rectangle n = FitAspect(a);
                        if (n != crop) { Push(Snapshot()); crop = n; }
                    }
                    break;
                case "fill": boxFill = v; Store.Set("Ed.fill", v); ApplySel(delegate(Shape sh) { sh.Fill = v; }); break;
                case "corner": boxRound = v == "round"; Store.Set("Ed.round", boxRound); { bool rnd = boxRound; ApplySel(delegate(Shape sh) { sh.Round = rnd; }); } break;
                case "blur": blurStyle = v; Store.Set("Ed.blur", v); ApplySel(delegate(Shape sh) { sh.BlurStyle = v; }); break;
                case "shadow": textShadow = v == "on"; Store.Set("Ed.shadow", textShadow); { bool sd = textShadow; ApplySel(delegate(Shape sh) { sh.Shadow = sd; }); } FocusText(); break;
                case "flip": FlipArrow(v); break;
                case "rot": RotateArrow(int.Parse(v)); break;
            }
            Invalidate();
        }

        bool ChipOn(string id)
        {
            string[] p = id.Split(':');
            switch (p[1])
            {
                case "aspect": return aspect == p[2];
                case "fill": return boxFill == p[2];
                case "corner": return boxRound == (p[2] == "round");
                case "blur": return blurStyle == p[2];
                case "shadow": return textShadow == (p[2] == "on");
                case "flip": return ArrowPoints(p[2]);
                case "rot":
                    {
                        int ta = TargetArrow();
                        return ta >= 0 && shapes[ta].Rotation % 360 == int.Parse(p[2]) % 360;
                    }
            }
            return false;
        }

        float AspectRatio()
        {
            switch (aspect)
            {
                case "Original": return img.Width / (float)img.Height;
                case "1:1": return 1f;
                case "4:3": return 4f / 3f;
                case "16:9": return 16f / 9f;
                case "9:16": return 9f / 16f;
            }
            return 0;
        }

        // Largest rectangle of ratio a that fits in the picture, centred on the current crop
        Rectangle FitAspect(float a)
        {
            int w = img.Width, h = (int)Math.Round(w / a);
            if (h > img.Height) { h = img.Height; w = (int)Math.Round(h * a); }
            int cx = crop.X + crop.Width / 2, cy = crop.Y + crop.Height / 2;
            int x = Math.Max(0, Math.Min(img.Width - w, cx - w / 2)), y = Math.Max(0, Math.Min(img.Height - h, cy - h / 2));
            return new Rectangle(x, y, w, h);
        }

        void StepFont(int dir)
        {
            float v = sizes["text"];
            float step = v < 24 ? 1 : v < 60 ? 2 : 4;
            sizes["text"] = Math.Max(8, Math.Min(200, v + dir * step));
            SaveSize("text");
            { float px = sizes["text"] / fitS; ApplySel(delegate(Shape sh) { sh.FontPx = px; }); }
            ApplyTextBox(); FocusText(); Invalidate();
        }

        Point Above(Rectangle anchor, Size popup)
        {
            Point p = PointToScreen(new Point(anchor.X, optTop - popup.Height - Theme.D(8)));
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            p.X = Math.Max(wa.X + 4, Math.Min(p.X, wa.Right - popup.Width - 4));
            p.Y = Math.Max(wa.Y + 4, p.Y);
            return p;
        }

        void OpenColorPicker()
        {
            if (!colors.ContainsKey(tool)) return;
            string forTool = tool;
            ColorPopup cp = new ColorPopup(CurColor);
            Item anchor = FindItem("hex") ?? FindItem("custom");
            cp.Location = ColorBar ? LeftOf(anchor.R, cp.Size) : Above(anchor.R, cp.Size);
            selLive = false;
            cp.Changed += delegate(Color c)
            {
                if (tool != forTool) return;
                colors[forTool] = c; ApplyTextBox();
                if (SelShape() >= 0) { ApplySel(delegate(Shape sh) { sh.Color = c; }); selLive = true; }
                Invalidate();
            };
            cp.Done += delegate(Color c) { if (tool == forTool) { CurColor = c; FocusText(); } selLive = false; };
            cp.FormClosed += delegate { selLive = false; };
            cp.Show(this);
        }

        void OpenFontList()
        {
            FontPopup fp = new FontPopup(fontName);
            fp.Location = Above(FindItem("font").R, fp.Size);
            fp.Picked += delegate(string name) { SetFont(name); };
            fp.ImportClicked += delegate { BeginInvoke((MethodInvoker)ImportFonts); };
            fp.Show(this);
        }

        void OpenArrowList()
        {
            ArrowPopup ap = new ArrowPopup(arrowStyle, colors["arrow"]);
            ap.Location = Above(FindItem("arrowstyle").R, ap.Size);
            ap.Picked += delegate(string id) { arrowStyle = id; Store.Set("Ed.arrow", id); ApplySel(delegate(Shape sh) { sh.ArrowStyle = id; }); Invalidate(); };
            ap.Show(this);
        }

        void SetFont(string name)
        {
            fontName = name;
            Store.Set("Ed.font", name);
            ApplySel(delegate(Shape sh) { sh.FontName = name; });
            ApplyTextBox(); FocusText(); Invalidate();
        }

        void ImportFonts()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Import font";
                d.Filter = "Font files (*.ttf; *.otf; *.ttc)|*.ttf;*.otf;*.ttc|All files|*.*";
                d.Multiselect = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string last = null, error = null;
                int ok = 0;
                foreach (string f in d.FileNames)
                {
                    try { last = EditorFonts.Import(f); ok++; }
                    catch (Exception ex) { error = Path.GetFileName(f) + ": " + ex.Message; }
                }
                if (last != null) SetFont(last);
                if (error != null) Flash(ok > 0 ? "Imported " + ok + " — " + error : error);
                else if (last != null) Flash("Imported " + last + (ok > 1 ? " (+" + (ok - 1) + " more)" : ""));
            }
        }

        Bitmap Render()
        {
            CommitText();
            Bitmap outp = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(outp))
            {
                g.DrawImage(img, new Rectangle(0, 0, crop.Width, crop.Height), crop, GraphicsUnit.Pixel);
                g.TranslateTransform(-crop.X, -crop.Y);
                Theme.Hq(g);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                foreach (Shape sh in shapes) DrawShape(g, sh);
            }
            return outp;
        }

        void CopyOut()
        {
            using (Bitmap b = Render()) { try { Clipboard.SetImage(b); } catch { } }
            Flash("Copied to clipboard");
        }

        // Save opens the Windows "Save As" window: choose the folder, file name and format
        void SaveOut()
        {
            CommitText();
            string dir = Store.Get("Ed.saveDir", "");
            if (dir.Length == 0 || !Directory.Exists(dir))
                dir = srcPath != null && File.Exists(srcPath) ? Path.GetDirectoryName(srcPath) : Store.ShotsDir;
            string baseName = srcPath != null ? Path.GetFileNameWithoutExtension(srcPath) + " (edited)" : "Snip " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
            string path;
            int fmt;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Save snip";
                d.Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg;*.jpeg|Bitmap image (*.bmp)|*.bmp";
                d.FilterIndex = Math.Max(1, Math.Min(3, Store.GetInt("Ed.saveFmt", 1)));
                d.InitialDirectory = dir;
                d.FileName = baseName;
                d.AddExtension = true;
                d.OverwritePrompt = true;
                d.RestoreDirectory = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;   // cancelled: stay in the editor
                path = d.FileName;
                fmt = d.FilterIndex;
            }
            Bitmap b = Render();
            try
            {
                if (fmt == 2)
                {
                    // JPEG has no transparency: flatten onto white and save at high quality
                    using (Bitmap flat = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImageUnscaled(b, 0, 0); }
                        ImageCodecInfo jpg = null;
                        foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders()) if (c.FormatID == ImageFormat.Jpeg.Guid) jpg = c;
                        using (EncoderParameters ps = new EncoderParameters(1))
                        {
                            ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                            if (jpg != null) flat.Save(path, jpg, ps); else flat.Save(path, ImageFormat.Jpeg);
                        }
                    }
                }
                else b.Save(path, fmt == 3 ? ImageFormat.Bmp : ImageFormat.Png);
            }
            catch (Exception ex) { b.Dispose(); Flash("Could not save: " + ex.Message); return; }
            Store.Set("Ed.saveDir", Path.GetDirectoryName(path));
            Store.Set("Ed.saveFmt", fmt);
            try { Clipboard.SetImage(b); } catch { }
            dirty = false;
            app.EditorSaved(path, b);
            Close();
        }

        void Flash(string text) { flash = text; flashTimer.Stop(); flashTimer.Start(); Invalidate(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CommitText();
            if (dirty && e.CloseReason == CloseReason.UserClosing)
            {
                using (ConfirmBox c = new ConfirmBox("Discard your edits?", "Your changes to this screenshot have not been saved.", "Discard", "Keep editing"))
                {
                    c.Location = new Point(Left + (Width - c.Width) / 2, Top + (Height - c.Height) / 2);
                    if (c.ShowDialog(this) != DialogResult.Yes) { e.Cancel = true; return; }
                    dirty = false;   // discarding: don't ask again when the close animation finishes
                }
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (viewTimer != null) { viewTimer.Stop(); viewTimer.Dispose(); viewTimer = null; }
            base.OnFormClosed(e);
            foreach (Shape sh in shapes) if (sh.Cache != null) sh.Cache.Dispose();
            if (view != null) view.Dispose();
            img.Dispose();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { spaceDown = false; if (!panning) Cursor = Cursors.Default; }
            base.OnKeyUp(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (tb != null) return;
            if (tool == "extract" && exPick != null && exPick.Any)
            {
                if (e.Control && e.KeyCode == Keys.C) { CopyExtract(exPick.ChosenCount == 0); e.Handled = true; return; }
                if (e.Control && e.KeyCode == Keys.A) { exPick.SelectAll(true); Invalidate(); e.Handled = true; return; }
            }
            if (tool == "extract" && e.KeyCode == Keys.Escape && !exBox.IsEmpty) { ClearExtract(); Invalidate(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Space) { spaceDown = true; e.Handled = true; return; }
            if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) { StepZoom(1, CanvasCentre); e.Handled = true; return; }
            if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) { StepZoom(-1, CanvasCentre); e.Handled = true; return; }
            if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0)) { ZoomTween(1f); e.Handled = true; return; }
            if (e.Control && e.KeyCode == Keys.Z) { Undo(); e.Handled = true; }
            else if (e.Control && (e.KeyCode == Keys.Y || (e.Shift && e.KeyCode == Keys.Z))) { Redo(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.S) { SaveOut(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.O) { OpenFile(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.V) { PasteFromClipboard(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.C) { CopyOut(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete && SelShape() >= 0) { DeleteSel(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && SelShape() >= 0) { sel = -1; Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // ---------------- mouse ----------------
        string CropHandleAt(Point p)
        {
            RectangleF r = ToScreen(crop);
            float c = Theme.D(22), ed = Theme.D(12);
            bool l = Math.Abs(p.X - r.Left) < c, rt = Math.Abs(p.X - r.Right) < c, t = Math.Abs(p.Y - r.Top) < c, bm = Math.Abs(p.Y - r.Bottom) < c;
            if (l && t) return "tl"; if (rt && t) return "tr"; if (l && bm) return "bl"; if (rt && bm) return "br";
            bool inY = p.Y > r.Top && p.Y < r.Bottom, inX = p.X > r.Left && p.X < r.Right;
            if (Math.Abs(p.X - r.Left) < ed && inY) return "l";
            if (Math.Abs(p.X - r.Right) < ed && inY) return "r";
            if (Math.Abs(p.Y - r.Top) < ed && inX) return "t";
            if (Math.Abs(p.Y - r.Bottom) < ed && inX) return "b";
            if (r.Contains(p)) return "move";
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool canPan = zoom > 1.0001f;
            if (canPan && canvas.Contains(e.Location) && (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && spaceDown)) && HitAt(e.Location) == null)
            {
                CommitText();
                if (viewAnim) StopView();
                panning = true; panFrom = e.Location; panStart = pan; Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            Hit h = HitAt(e.Location);
            if (h != null)
            {
                if (h.Id.StartsWith("slider:")) { sliderDrag = h.Id.Substring(7); selLive = false; SliderFromX(sliderDrag, e.X); selLive = SelShape() >= 0; return; }
                pressId = h.Id; Invalidate(); return;
            }
            if (!canvas.Contains(e.Location)) { if (sel >= 0) { sel = -1; Invalidate(); } return; }   // click outside the picture area: deselect
            CommitText();
            PointF ip = ToImg(e.Location);
            downImg = ip;
            {
                string hd = HandleAt(e.Location);
                int si = SelShape();
                if (hd == null && si >= 0 && shapes[si].Kind != "text" && OnMark(shapes[si], ip)) hd = "move";   // drag a selected mark to move it
                if (hd != null)
                {
                    handleDrag = hd; handleIdx = si; handleOrig = shapes[si]; handleRect0 = HandleRect(handleOrig);
                    handleDown = ip; handleMoved = false;
                    return;
                }
            }
            switch (tool)
            {
                case "crop":
                    cropDrag = CropHandleAt(e.Location);
                    cropStart = crop; cropBefore = Snapshot();
                    break;
                case "pen":
                case "hl":
                    drawing = NewShape(tool);
                    drawing.Pts.Add(ip);
                    break;
                case "arrow":
                case "box":
                case "blur":
                    drawing = NewShape(tool);
                    drawing.A = drawing.B = ip;
                    break;
                case "text":
                    {
                        // pressing on placed text: drag moves it, a plain click opens it for editing
                        int hit = TextAt(ip);
                        if (hit >= 0)
                        {
                            textDrag = hit; textMoved = false; textDragStart = ip; textOrig = shapes[hit];
                            return;
                        }
                        float px = sizes["text"];
                        OpenText(new PointF(ip.X, ip.Y - px * 0.7f / fitS), "");
                        break;
                    }
                case "eraser":
                    erasePushed = false;
                    EraseAt(ip);
                    break;
                case "extract":
                    ExtractDown(e.Location, ip);
                    break;
            }
            Invalidate();
        }

        // ---------------- control points of the selected mark ----------------
        // Rectangle the handles sit on (image pixels): a stroke's points, otherwise its own box
        static RectangleF HandleRect(Shape sh)
        {
            if (sh.Kind == "pen" || sh.Kind == "hl")
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (PointF p in sh.Pts) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
                return RectangleF.FromLTRB(x0, y0, x1, y1);
            }
            return sh.Bounds;
        }

        // Handles in screen pixels: arrow = its two ends; text = 4 corners (resize); others = corners + edge middles
        List<KeyValuePair<string, PointF>> Handles(Shape sh)
        {
            List<KeyValuePair<string, PointF>> l = new List<KeyValuePair<string, PointF>>();
            if (sh.Kind == "arrow")
            {
                PointF a, b; float hand;
                sh.ArrowEnds(out a, out b, out hand);
                l.Add(new KeyValuePair<string, PointF>("a", new PointF(o.X + a.X * s, o.Y + a.Y * s)));
                l.Add(new KeyValuePair<string, PointF>("b", new PointF(o.X + b.X * s, o.Y + b.Y * s)));
                return l;
            }
            if (sh.Kind == "image")
            {
                RectangleF b = sh.Bounds;
                float mx = b.X + b.Width / 2, my = b.Y + b.Height / 2;
                string[] ids = { "nw", "ne", "se", "sw", "n", "s", "e", "w" };
                PointF[] pts = { new PointF(b.Left, b.Top), new PointF(b.Right, b.Top), new PointF(b.Right, b.Bottom), new PointF(b.Left, b.Bottom),
                                 new PointF(mx, b.Top), new PointF(mx, b.Bottom), new PointF(b.Right, my), new PointF(b.Left, my) };
                for (int k = 0; k < ids.Length; k++)
                {
                    PointF w = sh.ToWorld(pts[k]);
                    l.Add(new KeyValuePair<string, PointF>(ids[k], new PointF(o.X + w.X * s, o.Y + w.Y * s)));
                }
                // rotate handle: on a stem above the top edge (screen distance stays the same at any zoom)
                PointF top = sh.ToWorld(new PointF(mx, b.Top));
                double t = sh.Angle * Math.PI / 180;
                float stem = Theme.D(34);
                PointF ts = new PointF(o.X + top.X * s, o.Y + top.Y * s);
                l.Add(new KeyValuePair<string, PointF>("rot", new PointF(ts.X + (float)Math.Sin(t) * stem, ts.Y - (float)Math.Cos(t) * stem)));
                return l;
            }
            RectangleF r = ToScreen(HandleRect(sh));
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            l.Add(new KeyValuePair<string, PointF>("nw", new PointF(r.Left, r.Top)));
            l.Add(new KeyValuePair<string, PointF>("ne", new PointF(r.Right, r.Top)));
            l.Add(new KeyValuePair<string, PointF>("se", new PointF(r.Right, r.Bottom)));
            l.Add(new KeyValuePair<string, PointF>("sw", new PointF(r.Left, r.Bottom)));
            if (sh.Kind != "text")
            {
                if (r.Width >= Theme.D(26)) { l.Add(new KeyValuePair<string, PointF>("n", new PointF(cx, r.Top))); l.Add(new KeyValuePair<string, PointF>("s", new PointF(cx, r.Bottom))); }
                if (r.Height >= Theme.D(26)) { l.Add(new KeyValuePair<string, PointF>("e", new PointF(r.Right, cy))); l.Add(new KeyValuePair<string, PointF>("w", new PointF(r.Left, cy))); }
            }
            return l;
        }

        string HandleAt(Point p)
        {
            if (drawing != null || tb != null) return null;
            int i = SelShape();
            if (i < 0) return null;
            float best = Theme.D(10); string id = null;
            foreach (KeyValuePair<string, PointF> h in Handles(shapes[i]))
            {
                float d = (float)Math.Sqrt((h.Value.X - p.X) * (h.Value.X - p.X) + (h.Value.Y - p.Y) * (h.Value.Y - p.Y));
                if (d <= best) { best = d; id = h.Key; }
            }
            return id;
        }

        bool OnMark(Shape sh, PointF ip)
        {
            float tol = Theme.D(8) / s;
            if (sh.Kind == "image") return sh.PictureContains(ip);
            if (sh.Kind == "box" || sh.Kind == "blur") return RectangleF.Inflate(sh.Bounds, sh.Width / 2 + tol, sh.Width / 2 + tol).Contains(ip);
            return HitShape(sh, ip, tol);
        }

        Cursor HandleCursor(Point p, PointF ip)
        {
            string h = handleDrag ?? HandleAt(p);
            if (h == null)
            {
                int i = SelShape();
                return i >= 0 && shapes[i].Kind != "text" && OnMark(shapes[i], ip) ? Cursors.SizeAll : null;
            }
            switch (h)
            {
                case "nw": case "se": return Cursors.SizeNWSE;
                case "ne": case "sw": return Cursors.SizeNESW;
                case "n": case "s": return Cursors.SizeNS;
                case "e": case "w": return Cursors.SizeWE;
                case "move": return Cursors.SizeAll;
                case "rot": return Cursors.Hand;
                default: return Cursors.Hand;
            }
        }

        // Put an arrow's drawn ends exactly at a and b, keeping which way its curve bends
        static void SetArrowEnds(Shape c, PointF a, PointF b, float hand)
        {
            c.Rotation = 0; c.MirrorY = false;
            if (hand < 0) { c.MirrorX = true; c.A = new PointF(b.X, a.Y); c.B = new PointF(a.X, b.Y); }
            else { c.MirrorX = false; c.A = a; c.B = b; }
        }

        void DragHandle(PointF ip)
        {
            if (handleIdx >= shapes.Count) return;
            float dx = ip.X - handleDown.X, dy = ip.Y - handleDown.Y;
            Shape c = handleOrig.Copy();
            string h = handleDrag;
            if (h == "rot")
            {
                // turn around the centre by how far the handle has swung
                PointF cc = handleOrig.Centre;
                double a0 = Math.Atan2(handleDown.Y - cc.Y, handleDown.X - cc.X), a1 = Math.Atan2(ip.Y - cc.Y, ip.X - cc.X);
                double ang = handleOrig.Angle + (a1 - a0) * 180 / Math.PI;
                ang = ((ang % 360) + 540) % 360 - 180;                                         // -180 … 180
                if ((ModifierKeys & Keys.Shift) != 0) ang = Math.Round(ang / 15) * 15;         // Shift: 15° steps
                else { double q = Math.Round(ang / 90) * 90; if (Math.Abs(ang - q) < 3) ang = q; }   // gentle snap to straight
                c.Angle = (float)(ang == -180 ? 180 : ang);
                shapes[handleIdx] = c;
                Flash("Rotated " + Math.Round(c.Angle) + "°   (hold Shift for 15° steps)");
                return;
            }
            bool turned = c.Kind == "image" && c.Angle != 0 && h != "move";
            if (turned)
            {
                // resize a turned picture in its own (unturned) frame
                PointF lp = handleOrig.ToLocal(ip), ld = handleOrig.ToLocal(handleDown);
                dx = lp.X - ld.X; dy = lp.Y - ld.Y;
            }
            if (h == "move")
            {
                c.A = new PointF(c.A.X + dx, c.A.Y + dy); c.B = new PointF(c.B.X + dx, c.B.Y + dy);
                for (int k = 0; k < c.Pts.Count; k++) c.Pts[k] = new PointF(c.Pts[k].X + dx, c.Pts[k].Y + dy);
            }
            else if (h == "a" || h == "b")
            {
                PointF a, b; float hand;
                handleOrig.ArrowEnds(out a, out b, out hand);
                if (h == "a") a = new PointF(a.X + dx, a.Y + dy); else b = new PointF(b.X + dx, b.Y + dy);
                SetArrowEnds(c, a, b, hand);
            }
            else
            {
                RectangleF r0 = handleRect0;
                float L = r0.Left, T = r0.Top, R = r0.Right, B = r0.Bottom;
                if (h.Contains("w")) L += dx;
                if (h.Contains("e")) R += dx;
                if (h.Contains("n")) T += dy;
                if (h.Contains("s")) B += dy;
                if (c.Kind == "text")
                {
                    // corners scale the text evenly, the opposite corner stays put
                    float ax = h.Contains("w") ? r0.Right : r0.Left, ay = h.Contains("n") ? r0.Bottom : r0.Top;
                    float fw = Math.Abs((h.Contains("w") ? L : R) - ax) / Math.Max(1f, r0.Width);
                    float fh = Math.Abs((h.Contains("n") ? T : B) - ay) / Math.Max(1f, r0.Height);
                    float f = Math.Max(fw, fh);
                    f = Math.Max(6f / s / Math.Max(0.01f, handleOrig.FontPx), Math.Min(f, 400f / s / Math.Max(0.01f, handleOrig.FontPx)));
                    float w = r0.Width * f, hh = r0.Height * f;
                    c.FontPx = handleOrig.FontPx * f;
                    c.A = new PointF(h.Contains("w") ? ax - w : ax, h.Contains("n") ? ay - hh : ay);
                    Remeasure(c);
                }
                else if (c.Kind == "pen" || c.Kind == "hl")
                {
                    // stretch every point of the stroke from the old box into the new one (dragging past the edge flips it)
                    for (int k = 0; k < c.Pts.Count; k++)
                    {
                        PointF p = c.Pts[k];
                        float x = r0.Width < 0.5f ? p.X + (L - r0.Left + R - r0.Right) / 2 : L + (p.X - r0.Left) / r0.Width * (R - L);
                        float y = r0.Height < 0.5f ? p.Y + (T - r0.Top + B - r0.Bottom) / 2 : T + (p.Y - r0.Top) / r0.Height * (B - T);
                        c.Pts[k] = new PointF(x, y);
                    }
                }
                else if (c.Kind == "image" && h.Length == 2)
                {
                    // pictures keep their proportions when a corner is dragged; the opposite corner stays put
                    float ax = h.Contains("w") ? r0.Right : r0.Left, ay = h.Contains("n") ? r0.Bottom : r0.Top;
                    float fw = Math.Abs((h.Contains("w") ? L : R) - ax) / Math.Max(1f, r0.Width);
                    float fh = Math.Abs((h.Contains("n") ? T : B) - ay) / Math.Max(1f, r0.Height);
                    float f = Math.Max(Math.Max(fw, fh), 8f / s / Math.Max(1f, Math.Min(r0.Width, r0.Height)));
                    float w = r0.Width * f, hh = r0.Height * f;
                    c.A = new PointF(h.Contains("w") ? ax - w : ax, h.Contains("n") ? ay - hh : ay);
                    c.B = new PointF(c.A.X + w, c.A.Y + hh);
                }
                else { c.A = new PointF(L, T); c.B = new PointF(R, B); }   // box / blur / picture edges: Bounds sorts the corners
            }
            if (turned)
            {
                // the new box was worked out unturned around the old centre; move it so it turns around its own centre
                // without the fixed corner/edge sliding
                RectangleF nb = c.Bounds;
                PointF c1 = new PointF(nb.X + nb.Width / 2, nb.Y + nb.Height / 2), c1w = handleOrig.ToWorld(c1);
                float sx = c1w.X - c1.X, sy = c1w.Y - c1.Y;
                c.A = new PointF(c.A.X + sx, c.A.Y + sy); c.B = new PointF(c.B.X + sx, c.B.Y + sy);
            }
            shapes[handleIdx] = c;
            Invalidate();
        }

        void PaintHandles(Graphics g, Shape sh)
        {
            Theme.Hq(g);
            float hs = Theme.D(10);
            List<KeyValuePair<string, PointF>> hl = Handles(sh);
            if (sh.Kind == "image")
            {
                // thin outline of the turned picture, and the stem up to the rotate handle
                PointF[] q = new PointF[4];
                for (int k = 0; k < 4; k++) q[k] = hl[k].Value;
                using (Pen p = new Pen(Theme.Accent, 1.4f)) { p.DashPattern = new[] { 4f, 3f }; g.DrawPolygon(p, q); }
                PointF topMid = hl[4].Value, rot = hl[8].Value;
                using (Pen p = new Pen(Theme.Accent, 2f)) g.DrawLine(p, topMid, rot);
            }
            foreach (KeyValuePair<string, PointF> h in hl)
            {
                bool hot = h.Key == (handleDrag ?? hoverHandle);
                if (h.Key == "rot")
                {
                    float rz = Theme.D(hot ? 24 : 22);
                    RectangleF rr = new RectangleF(h.Value.X - rz / 2, h.Value.Y - rz / 2, rz, rz);
                    using (SolidBrush b = new SolidBrush(hot ? Theme.AccentFill : Color.White)) g.FillEllipse(b, rr);
                    using (Pen p = new Pen(hot ? Color.White : Theme.Accent, 1.6f)) g.DrawEllipse(p, rr);
                    // little circular arrow inside
                    RectangleF ar = RectangleF.Inflate(rr, -rz * 0.26f, -rz * 0.26f);
                    Color ic = hot ? Color.White : Theme.Accent;
                    using (Pen p = new Pen(ic, 1.5f)) g.DrawArc(p, ar, -60, 270);
                    double ea = 210 * Math.PI / 180;   // arrow tip at the end of the arc
                    PointF tip = new PointF(ar.X + ar.Width / 2 + (float)Math.Cos(ea) * ar.Width / 2, ar.Y + ar.Height / 2 + (float)Math.Sin(ea) * ar.Height / 2);
                    using (SolidBrush b = new SolidBrush(ic))
                        g.FillPolygon(b, new[] { new PointF(tip.X - Theme.D(3), tip.Y - Theme.D(1)), new PointF(tip.X + Theme.D(2), tip.Y - Theme.D(3)), new PointF(tip.X + Theme.D(1), tip.Y + Theme.D(2.5f)) });
                    continue;
                }
                float z = hot ? hs + Theme.D(3) : hs;
                RectangleF hr = new RectangleF(h.Value.X - z / 2, h.Value.Y - z / 2, z, z);
                using (SolidBrush b = new SolidBrush(hot ? Theme.Accent : Color.White)) { if (sh.Kind == "arrow") g.FillEllipse(b, hr); else g.FillRectangle(b, hr); }
                using (Pen p = new Pen(hot ? Color.White : Theme.Accent, 1.6f)) { if (sh.Kind == "arrow") g.DrawEllipse(p, hr); else g.DrawRectangle(p, hr.X, hr.Y, hr.Width, hr.Height); }
            }
        }

        bool IsTap(Shape d)
        {
            if (d.Pts.Count == 0) return false;
            float x0 = d.Pts[0].X, y0 = d.Pts[0].Y, m = 0;
            foreach (PointF p in d.Pts) m = Math.Max(m, Math.Abs(p.X - x0) + Math.Abs(p.Y - y0));
            return m * s < 4;   // barely moved: a tap, not a stroke
        }

        int TextAt(PointF ip)
        {
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].Kind == "text" && RectangleF.Inflate(shapes[i].Bounds, 4 / s, 4 / s).Contains(ip)) return i;
            return -1;
        }

        void EditPlacedText(int i)
        {
            Shape sh = shapes[i];
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            shapes.RemoveAt(i);
            colors["text"] = sh.Color; fontName = sh.FontName; fontStyle = sh.Style; textShadow = sh.Shadow;
            sizes["text"] = (float)Math.Round(sh.FontPx * fitS);
            OpenText(sh.A, sh.Text);
            Invalidate();
        }

        // ---- arrow flipping ----
        int TargetArrow()
        {
            if (selArrow >= 0 && selArrow < shapes.Count && shapes[selArrow].Kind == "arrow") return selArrow;
            for (int i = shapes.Count - 1; i >= 0; i--) if (shapes[i].Kind == "arrow") return i;
            return -1;
        }

        // Is the target arrow currently pointing that way?
        bool ArrowPoints(string dir)
        {
            int i = TargetArrow();
            if (i < 0) return false;
            PointF a, b; float hand;
            shapes[i].ArrowEnds(out a, out b, out hand);
            float dx = b.X - a.X, dy = b.Y - a.Y;
            switch (dir)
            {
                case "left": return dx < -0.5f;
                case "right": return dx > 0.5f;
                case "up": return dy < -0.5f;
                default: return dy > 0.5f;
            }
        }

        void FlipArrow(string dir)
        {
            int i = TargetArrow();
            if (i < 0) { Flash("Draw an arrow first, then flip it"); return; }
            if (ArrowPoints(dir)) return;                        // already pointing that way
            PointF a, b; float hand;
            shapes[i].ArrowEnds(out a, out b, out hand);
            bool horizontal = dir == "left" || dir == "right";
            if (horizontal && Math.Abs(b.X - a.X) < 0.5f) { Flash("This arrow is straight up and down — use Up or Down"); return; }
            if (!horizontal && Math.Abs(b.Y - a.Y) < 0.5f) { Flash("This arrow is flat — use Left or Right"); return; }
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            Shape c = shapes[i].Copy();
            if (horizontal) c.MirrorX = !c.MirrorX; else c.MirrorY = !c.MirrorY;
            shapes[i] = c;
            selArrow = i;
            Invalidate();
        }

        // ---- side toolbar (Arrow tab) ----
        bool SideBar { get { return tool == "arrow"; } }

        // ---- colour toolbar (right side, every tab that has a colour) ----
        bool ColorBar { get { return colors.ContainsKey(tool); } }
        Rectangle colorPanel = Rectangle.Empty;
        int colorSepY;

        int ColorBarHeight(int n, int sw, int gap, int sepH, int hexH) { return n * sw + (n - 1) * gap + sepH + hexH; }

        void LayoutColorBar(int W)
        {
            List<Item> g = ColorGroup();
            Item hex = g[g.Count - 1];
            g.RemoveAt(g.Count - 1);
            int sw = Theme.D(30), sepH = Theme.D(17), hexH = Theme.D(28);
            int avail = optTop - TopH - Theme.D(24);
            int gap = Theme.D(10), cols = 1, rowsN = g.Count;
            while (ColorBarHeight(rowsN, sw, gap, sepH, hexH) > avail && gap > Theme.D(4)) gap--;
            if (ColorBarHeight(rowsN, sw, gap, sepH, hexH) > avail) { cols = 2; rowsN = (g.Count + 1) / 2; gap = Theme.D(8); }   // short window: two columns
            int cg = Theme.D(4), colW = cols == 1 ? sw : sw * 2 + cg;
            int cx = W - Theme.D(42);   // centred in the right margin
            int total = ColorBarHeight(rowsN, sw, gap, sepH, hexH);
            int y0 = TopH + (optTop - TopH - total) / 2;
            for (int i = 0; i < g.Count; i++)
            {
                int c = cols == 1 ? 0 : i % 2, r = cols == 1 ? i : i / 2;
                g[i].R = new Rectangle(cx - colW / 2 + c * (sw + cg), y0 + r * (sw + gap), sw, sw);
                items.Add(g[i]);
            }
            int yb = y0 + rowsN * sw + (rowsN - 1) * gap;
            colorSepY = yb + sepH / 2;
            hex.R = new Rectangle(cx - hex.W / 2, yb + sepH, hex.W, hexH);
            items.Add(hex);
            colorPanel = Rectangle.FromLTRB(Math.Min(cx - colW / 2, hex.R.X) - Theme.D(7), y0 - Theme.D(9), Math.Max(cx + colW / 2, hex.R.Right) + Theme.D(7), hex.R.Bottom + Theme.D(9));
        }

        // colour picker opens just left of the colour toolbar
        Point LeftOf(Rectangle anchor, Size popup)
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            Point p = PointToScreen(new Point(colorPanel.X - popup.Width - Theme.D(10), anchor.Bottom - popup.Height));
            p.X = Math.Max(wa.X + 4, Math.Min(p.X, wa.Right - popup.Width - 4));
            p.Y = Math.Max(wa.Y + 4, Math.Min(p.Y, wa.Bottom - popup.Height - 4));
            return p;
        }

        void PaintSideBar(Graphics g)
        {
            Hit first = Find("side:rot:90"), last = Find("side:flipv");
            if (first == null || last == null) return;
            Theme.Hq(g);
            Rectangle panel = Rectangle.FromLTRB(first.R.X - Theme.D(7), first.R.Y - Theme.D(7), first.R.Right + Theme.D(7), last.R.Bottom + Theme.D(7));
            Sui.Glass(g, panel, Theme.D(14));
            Hit f4 = Find("side:fliph");
            int sy = (Find("side:rot:360").R.Bottom + f4.R.Y) / 2;
            using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, panel.X + Theme.D(12), sy, panel.Right - Theme.D(12), sy);
            int ta = TargetArrow();
            bool have = ta >= 0;
            foreach (string id in new[] { "side:rot:90", "side:rot:180", "side:rot:270", "side:rot:360", "side:fliph", "side:flipv" })
            {
                Hit h = Find(id);
                bool on = have && id.StartsWith("side:rot:") && shapes[ta].Rotation % 360 == int.Parse(id.Substring(9)) % 360;
                Color fill = on ? Chip : !have ? Color.Empty : pressId == id ? Theme.CirclePress : hoverId == id ? Theme.CircleHover : Color.Empty;
                if (fill.A > 0) Theme.FillRound(g, h.R, Theme.D(10), fill, Color.Empty);
                string icon = id.StartsWith("side:rot:") ? "rot" + id.Substring(9) : id.Substring(5);
                float sz = Theme.D(24);
                Color ink = !have ? Theme.Off : on ? Theme.Accent : Theme.Text;
                Theme.Icon(g, icon, new RectangleF(h.R.X + (h.R.Width - sz) / 2f, h.R.Y + (h.R.Height - sz) / 2f, sz, sz), ink, 1.7f);
            }
        }

        // 90 / 180 / 270 / 360: turn the arrow clockwise from how it was drawn (360 = back to the original)
        void RotateArrow(int deg)
        {
            int i = TargetArrow();
            if (i < 0) { Flash("Draw an arrow first, then rotate it"); return; }
            int want = deg % 360;
            if (shapes[i].Rotation % 360 == want) return;
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            Shape c = shapes[i].Copy();
            c.Rotation = want;
            shapes[i] = c;
            selArrow = i;
            Invalidate();
        }

        // Flip horizontal / vertical, like MS Paint: always mirrors, whichever way the arrow points
        void MirrorArrow(bool horizontal)
        {
            int i = TargetArrow();
            if (i < 0) { Flash("Draw an arrow first, then flip it"); return; }
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            Shape c = shapes[i].Copy();
            if (horizontal) c.MirrorX = !c.MirrorX; else c.MirrorY = !c.MirrorY;
            shapes[i] = c;
            selArrow = i;
            Invalidate();
        }

        // ---- selected box / arrow ----
        int SelShape()
        {
            if (tb != null) return -1;   // typing: the settings go to the typing box
            if (sel < 0 || sel >= shapes.Count) return -1;
            string k = shapes[sel].Kind;
            return k == tool || (k == "image" && tool != "crop" && tool != "extract") ? sel : -1;   // pasted pictures can be picked in any drawing tab
        }

        // Change the selected mark (one undo step; a slider drag or colour pick counts as one change)
        void ApplySel(Action<Shape> change)
        {
            int i = SelShape();
            if (i < 0 || shapes[i].Kind == "image") return;   // colours, sizes and styles don't apply to a pasted picture
            if (!selLive) Push(Snapshot());
            shapes = new List<Shape>(shapes);
            Shape c = shapes[i].Copy();
            change(c);
            Remeasure(c);
            shapes[i] = c;
            Invalidate();
        }

        // Show the selected mark's own settings in the tab
        void SyncFrom(Shape sh)
        {
            if (sh.Kind == "image") { Invalidate(); return; }
            if (colors.ContainsKey(sh.Kind)) colors[sh.Kind] = sh.Color;
            if (sh.Kind == "text")
            {
                sizes["text"] = (float)Math.Round(sh.FontPx * fitS);
                fontName = sh.FontName; fontStyle = sh.Style; textShadow = sh.Shadow;
            }
            else sizes[sh.Kind] = (float)Math.Round(sh.Width * fitS);
            if (sh.Kind == "hl") hlOpacity = sh.Opacity;
            if (sh.Kind == "box") { boxFill = sh.Fill; boxRound = sh.Round; }
            if (sh.Kind == "arrow") arrowStyle = sh.ArrowStyle;
            if (sh.Kind == "blur") blurStyle = sh.BlurStyle;
            Invalidate();
        }

        // Select a mark and show its settings in the tab
        void Select(int i, bool quiet)
        {
            sel = i;
            if (i < 0) { Invalidate(); return; }
            if (shapes[i].Kind == "arrow") selArrow = i;
            SyncFrom(shapes[i]);
            if (!quiet) Flash(shapes[i].Kind == "image" ? "Picture selected — drag to move, corners resize, round handle rotates  ·  Delete removes it"
                                                  : "Selected — any setting you change updates it  ·  Delete removes it  ·  Esc deselects");
        }

        // The top-most pasted picture under the cursor
        int ImageAt(PointF ip)
        {
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].Kind == "image" && shapes[i].PictureContains(ip)) return i;
            return -1;
        }

        // ---------------- paste a copied image (Ctrl+V) ----------------
        void PasteFromClipboard()
        {
            CommitText();
            Bitmap pic = ClipImage.Get();
            if (pic == null) { Flash("Nothing to paste — copy an image first (in Chrome: right-click › Copy image)"); return; }
            string choice;
            using (PastePrompt pp = new PastePrompt(pic))
            {
                pp.StartPosition = FormStartPosition.Manual;
                pp.Location = new Point(Left + (Width - pp.Width) / 2, Top + (Height - pp.Height) / 2);
                pp.ShowDialog(this);
                choice = pp.Choice;
            }
            if (choice == "add") AddPicture(pic);
            else if (choice == "open") { if (!LoadPicture(pic, null, "Pasted image")) pic.Dispose(); }
            else pic.Dispose();
        }

        // A: the picture goes on top of the screenshot, centred in view, no bigger than ~60% of the visible area
        void AddPicture(Bitmap pic)
        {
            RectangleF view = RectangleF.Intersect(new RectangleF(ToImg(canvas.Location), new SizeF(canvas.Width / s, canvas.Height / s)), new RectangleF(crop.X, crop.Y, crop.Width, crop.Height));
            if (view.Width < 4 || view.Height < 4) view = new RectangleF(crop.X, crop.Y, crop.Width, crop.Height);
            float f = Math.Min(1f / fitS, Math.Min(view.Width * 0.6f / pic.Width, view.Height * 0.6f / pic.Height));   // never bigger than it looks at 100%
            float w = pic.Width * f, h = pic.Height * f;
            Shape sh = new Shape();
            sh.Kind = "image";
            sh.Img = pic;
            sh.A = new PointF(view.X + (view.Width - w) / 2, view.Y + (view.Height - h) / 2);
            sh.B = new PointF(sh.A.X + w, sh.A.Y + h);
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            shapes.Add(sh);
            sel = shapes.Count - 1;
            if (tool == "crop" || tool == "extract") { tool = "box"; Relayout(); }   // a tab where it can be moved and resized
            Flash("Pasted — drag to move, corners resize, the round handle on top rotates");
            Invalidate();
        }

        // The mark of this kind under the cursor (top-most first)
        int MarkAt(string kind, PointF ip)
        {
            if (kind == "box") return BoxAt(ip);
            float tol = Theme.D(8) / s;
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].Kind == kind && HitShape(shapes[i], ip, tol)) return i;
            return -1;
        }

        // Text size changes with font, size or style: keep its box matching the words
        static void Remeasure(Shape sh)
        {
            if (sh.Kind != "text") return;
            using (Font f = EditorFonts.Make(sh.FontName, sh.FontPx, sh.Style))
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(tmp))
            {
                SizeF m = g.MeasureString(sh.Text, f);
                sh.B = new PointF(sh.A.X + m.Width, sh.A.Y + m.Height);
            }
        }

        int BoxAt(PointF ip)
        {
            float tol = Theme.D(8) / s;
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].Kind == "box" && RectangleF.Inflate(shapes[i].Bounds, shapes[i].Width / 2 + tol, shapes[i].Width / 2 + tol).Contains(ip)) return i;
            return -1;
        }

        void DeleteSel()
        {
            int i = SelShape();
            if (i < 0) return;
            Push(Snapshot());
            shapes = new List<Shape>(shapes);
            shapes.RemoveAt(i);
            sel = -1; selArrow = -1;
            Invalidate();
        }

        int ArrowAt(PointF ip)
        {
            float tol = Theme.D(10) / s;
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].Kind == "arrow" && HitShape(shapes[i], ip, tol)) return i;
            return -1;
        }

        RectangleF ArrowBounds(Shape sh)
        {
            PointF a, b; float hand;
            sh.ArrowEnds(out a, out b, out hand);
            List<PointF> pts = ArrowArt.Path(sh.ArrowStyle, a, b, sh.Width, hand);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (PointF p in pts) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
            float pad = sh.Width * 3 + 4 / s;
            return RectangleF.FromLTRB(x0 - pad, y0 - pad, x1 + pad, y1 + pad);
        }

        Shape NewShape(string kind)
        {
            Shape sh = new Shape();
            sh.Kind = kind;
            Color c;
            sh.Color = colors.TryGetValue(kind, out c) ? c : Color.Black;
            sh.Width = Math.Max(kind == "blur" ? 2f : 0.5f, sizes[kind] / fitS);
            sh.Opacity = hlOpacity;
            sh.ArrowStyle = arrowStyle; sh.Fill = boxFill; sh.Round = boxRound; sh.BlurStyle = blurStyle;
            return sh;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Hit h = HitAt(e.Location);
            if (h == null && canvas.Contains(e.Location))
            {
                if ((ModifierKeys & Keys.Shift) != 0) ScrollView(e.Delta * 0.6f, 0);        // Shift+wheel: move sideways
                else if ((ModifierKeys & Keys.Control) != 0) ScrollView(0, e.Delta * 0.6f);  // Ctrl+wheel: move up / down
                else WheelZoom(e.Delta, e.Location);                                          // wheel: zoom at the mouse
                return;
            }
            if (h == null) return;
            int dir = e.Delta > 0 ? 1 : -1;
            if (h.Id.StartsWith("slider:")) { string k = h.Id.Substring(7); SetSlider(k, SliderValue(k) + dir); SaveSlider(k); }
            else if (h.Id.StartsWith("fsize")) StepFont(dir);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (panning) { pan = new PointF(panStart.X + e.X - panFrom.X, panStart.Y + e.Y - panFrom.Y); ApplyView(); Invalidate(); return; }
            if (spaceDown && e.Button == MouseButtons.None && canvas.Contains(e.Location) && zoom > 1.0001f) { Cursor = Cursors.SizeAll; return; }
            if (sliderDrag != null) { SliderFromX(sliderDrag, e.X); return; }
            Hit h = HitAt(e.Location);
            string id = h != null ? h.Id : null;
            if (id != hoverId) { hoverId = id; Invalidate(); }
            { string hh = id == null ? HandleAt(e.Location) : null; if (hh != hoverHandle) { hoverHandle = hh; Invalidate(); } }
            string t = h != null && h.Tip.Length > 0 ? h.Tip : null;
            if (t != tipShown) { tipShown = t; tip.SetToolTip(this, t ?? ""); }

            PointF ip = ToImg(e.Location);
            if (handleDrag != null && e.Button == MouseButtons.Left)
            {
                if (!handleMoved)
                {
                    if ((Math.Abs(ip.X - handleDown.X) + Math.Abs(ip.Y - handleDown.Y)) * s < 3) return;
                    Push(Snapshot());                       // one undo step for the whole drag
                    shapes = new List<Shape>(shapes);
                    handleMoved = true;
                }
                DragHandle(ip);
                return;
            }
            if (e.Button == MouseButtons.Left && pressId == null && textDrag >= 0)
            {
                float dx = ip.X - textDragStart.X, dy = ip.Y - textDragStart.Y;
                if (!textMoved && Math.Abs(dx) * s + Math.Abs(dy) * s < 4) return;
                if (!textMoved)
                {
                    Push(Snapshot());                       // one undo step for the whole move
                    shapes = new List<Shape>(shapes);
                    shapes[textDrag] = textOrig.Copy();
                    textMoved = true;
                }
                Shape m = shapes[textDrag];
                m.A = new PointF(textOrig.A.X + dx, textOrig.A.Y + dy);
                m.B = new PointF(textOrig.B.X + dx, textOrig.B.Y + dy);
                Cursor = Cursors.SizeAll;
                Invalidate();
                return;
            }
            if (tool == "extract" && ExtractMove(e, ip)) return;
            if (e.Button == MouseButtons.Left && pressId == null)
            {
                if (tool == "crop" && cropDrag != null) { DragCrop(ip); Invalidate(); }
                else if (drawing != null)
                {
                    if (drawing.Kind == "pen" || drawing.Kind == "hl")
                    {
                        PointF last = drawing.Pts[drawing.Pts.Count - 1];
                        if (Math.Abs(last.X - ip.X) + Math.Abs(last.Y - ip.Y) > 0.8f / s) drawing.Pts.Add(ip);
                    }
                    else drawing.B = ip;
                    Invalidate();
                }
                else if (tool == "eraser") EraseAt(ip);
            }

            if (h != null) Cursor = h.Id.StartsWith("slider:") ? Cursors.SizeWE : Cursors.Hand;
            else if (!canvas.Contains(e.Location)) Cursor = Cursors.Default;
            else if (HandleCursor(e.Location, ip) != null) Cursor = HandleCursor(e.Location, ip);
            else if (tool == "crop")
            {
                string hd = cropDrag ?? CropHandleAt(e.Location);
                Cursor = hd == "tl" || hd == "br" ? Cursors.SizeNWSE : hd == "tr" || hd == "bl" ? Cursors.SizeNESW
                       : hd == "l" || hd == "r" ? Cursors.SizeWE : hd == "t" || hd == "b" ? Cursors.SizeNS : hd == "move" ? Cursors.SizeAll : Cursors.Default;
            }
            else if (tool == "text") Cursor = TextAt(ip) >= 0 ? Cursors.SizeAll : Cursors.IBeam;
            else if (tool == "extract") Cursor = exPick != null && exPick.Any && ExBoxScreen().Contains(e.Location) ? Cursors.IBeam : Cursors.Cross;
            else if (tool == "eraser") Cursor = Cursors.Hand;
            else Cursor = Cursors.Cross;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (panning) { panning = false; Cursor = spaceDown ? Cursors.SizeAll : Cursors.Default; return; }
            if (sliderDrag != null) { SaveSlider(sliderDrag); sliderDrag = null; selLive = false; return; }
            if (pressId != null)
            {
                string id = pressId;
                pressId = null;
                Invalidate();
                Hit h = HitAt(e.Location);
                if (h != null && h.Id == id) OnHit(id);
                return;
            }
            if (handleDrag != null)
            {
                handleDrag = null;
                if (handleMoved && handleIdx < shapes.Count) SyncFrom(shapes[handleIdx]);   // text size etc. follow the resize
                handleOrig = null;
                Invalidate();
                return;
            }
            if (textDrag >= 0)
            {
                int i = textDrag;
                textDrag = -1;
                if (!textMoved && i < shapes.Count) EditPlacedText(i);
                else if (i < shapes.Count) Select(i, true);
                textOrig = null;
                Invalidate();
                return;
            }
            if (tool == "extract" && ExtractUp()) return;
            if (tool == "crop" && cropDrag != null)
            {
                cropDrag = null;
                if (crop != cropStart) Push(cropBefore);
                Invalidate();
                return;
            }
            if (drawing != null)
            {
                Shape d = drawing;
                drawing = null;
                bool keep = true;
                if (d.Kind == "arrow" || d.Kind == "box" || d.Kind == "blur")
                {
                    float dx = Math.Abs(d.A.X - d.B.X) * s, dy = Math.Abs(d.A.Y - d.B.Y) * s;
                    keep = d.Kind == "arrow" ? dx + dy > 6 : dx > 4 && dy > 4;
                }
                if ((d.Kind == "pen" || d.Kind == "hl") && IsTap(d))
                {
                    int hit = MarkAt(d.Kind, d.Pts[0]);             // a tap on a stroke selects it instead of leaving a dot
                    if (hit < 0) hit = ImageAt(d.Pts[0]);           // …or a pasted picture
                    if (hit >= 0) { keep = false; Select(hit, false); }
                }
                if (keep)
                {
                    Push(Snapshot()); shapes.Add(d);
                    if (d.Kind == "pen" || d.Kind == "hl") sel = -1;   // strokes are selected by tapping them
                    else Select(shapes.Count - 1, true);            // a new arrow, box or blur stays selected, so its settings still change it
                }
                else if (d.Kind == "arrow" || d.Kind == "box" || d.Kind == "blur")
                {
                    int hit = MarkAt(d.Kind, d.A);                  // a click (no drag) on a mark selects it
                    if (hit < 0) hit = ImageAt(d.A);                // …or a pasted picture
                    Select(hit, hit < 0);
                }
                Invalidate();
            }
        }

        void DragCrop(PointF ip)
        {
            int dx = (int)Math.Round(ip.X - downImg.X), dy = (int)Math.Round(ip.Y - downImg.Y);
            int L = cropStart.Left, T = cropStart.Top, R = cropStart.Right, B = cropStart.Bottom, min = Math.Max(8, (int)(24 / s));
            if (cropDrag == "move")
            {
                int nx = Math.Max(0, Math.Min(img.Width - cropStart.Width, L + dx)), ny = Math.Max(0, Math.Min(img.Height - cropStart.Height, T + dy));
                crop = new Rectangle(nx, ny, cropStart.Width, cropStart.Height);
                return;
            }
            if (cropDrag.Contains("l")) L = Math.Max(0, Math.Min(R - min, L + dx));
            if (cropDrag.Contains("r")) R = Math.Min(img.Width, Math.Max(L + min, R + dx));
            if (cropDrag.Contains("t")) T = Math.Max(0, Math.Min(B - min, T + dy));
            if (cropDrag.Contains("b")) B = Math.Min(img.Height, Math.Max(T + min, B + dy));

            float a = AspectRatio();
            if (a > 0)
            {
                int w = R - L, h = B - T;
                bool corner = cropDrag.Length == 2;
                if (cropDrag == "t" || cropDrag == "b")
                {
                    w = (int)Math.Round(h * a);
                    int cx = (cropStart.Left + cropStart.Right) / 2;
                    L = cx - w / 2; R = L + w;
                }
                else
                {
                    h = (int)Math.Round(w / a);
                    if (corner) { if (cropDrag.Contains("t")) T = B - h; else B = T + h; }
                    else { int cy = (cropStart.Top + cropStart.Bottom) / 2; T = cy - h / 2; B = T + h; }
                }
                if (L < 0 || T < 0 || R > img.Width || B > img.Height || R - L < min || B - T < min) return;   // would not fit: keep the last good crop
            }
            crop = Rectangle.FromLTRB(L, T, R, B);
        }

        void EraseAt(PointF ip)
        {
            float tol = Theme.D(8) / s;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                if (!HitShape(shapes[i], ip, tol)) continue;
                if (!erasePushed) { Push(Snapshot()); erasePushed = true; }
                shapes = new List<Shape>(shapes);
                shapes.RemoveAt(i);
                sel = -1;
                Invalidate();
                return;
            }
        }

        static float SegDist(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, len = dx * dx + dy * dy;
            float t = len == 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len));
            float x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
            return (float)Math.Sqrt(x * x + y * y);
        }

        static bool HitShape(Shape sh, PointF p, float tol)
        {
            switch (sh.Kind)
            {
                case "image": return sh.PictureContains(p);
                case "pen":
                case "hl":
                    for (int i = 0; i < sh.Pts.Count; i++)
                        if (SegDist(p, sh.Pts[i], sh.Pts[Math.Min(i + 1, sh.Pts.Count - 1)]) < sh.Width / 2 + tol) return true;
                    return false;
                case "arrow":
                    {
                        PointF a, b; float hand;
                        sh.ArrowEnds(out a, out b, out hand);
                        return ArrowArt.DistanceTo(sh.ArrowStyle, a, b, sh.Width, p, hand) < sh.Width / 2 + tol;
                    }
                case "box":
                    {
                        if (sh.Fill != "outline") return RectangleF.Inflate(sh.Bounds, tol, tol).Contains(p);
                        RectangleF r = sh.Bounds, outer = RectangleF.Inflate(r, sh.Width / 2 + tol, sh.Width / 2 + tol), inner = RectangleF.Inflate(r, -(sh.Width / 2 + tol), -(sh.Width / 2 + tol));
                        return outer.Contains(p) && !(inner.Width > 0 && inner.Height > 0 && inner.Contains(p));
                    }
                default: return RectangleF.Inflate(sh.Bounds, tol, tol).Contains(p);
            }
        }

        // ---------------- Extract tab ----------------
        Rectangle ExBoxScreen() { return Rectangle.Round(ToScreen(exBox)); }

        Rectangle MapWord(RectangleF r)
        {
            return Rectangle.Round(new RectangleF(o.X + (exBox.X + r.X) * s, o.Y + (exBox.Y + r.Y) * s, r.Width * s, r.Height * s));
        }

        void ExtractDown(Point screen, PointF ip)
        {
            if (exPick != null && exPick.Any && Rectangle.Inflate(ExBoxScreen(), Theme.D(24), Theme.D(24)).Contains(screen))
            {
                exPick.Down(screen, (ModifierKeys & Keys.Control) != 0, (ModifierKeys & Keys.Shift) != 0);
                return;
            }
            ClearExtract();                      // start a new box
            exDrawing = true;
            exStart = new PointF(Math.Max(0, Math.Min(img.Width, ip.X)), Math.Max(0, Math.Min(img.Height, ip.Y)));
        }

        bool ExtractMove(MouseEventArgs e, PointF ip)
        {
            if (exDrawing && e.Button == MouseButtons.Left)
            {
                float x = Math.Max(0, Math.Min(img.Width, ip.X)), y = Math.Max(0, Math.Min(img.Height, ip.Y));
                exBox = RectangleF.FromLTRB(Math.Min(exStart.X, x), Math.Min(exStart.Y, y), Math.Max(exStart.X, x), Math.Max(exStart.Y, y));
                Invalidate();
                return true;
            }
            if (exPick != null && exPick.Dragging) { if (exPick.Move(e.Location)) Invalidate(); return true; }
            return false;
        }

        bool ExtractUp()
        {
            if (exDrawing)
            {
                exDrawing = false;
                if (exBox.Width * s < 6 || exBox.Height * s < 6) { exBox = RectangleF.Empty; Invalidate(); return true; }
                StartExtract();
                return true;
            }
            if (exPick != null && exPick.Dragging) { exPick.Up(); Invalidate(); return true; }
            return false;
        }

        void ClearExtract()
        {
            exGen++;
            exBox = RectangleF.Empty;
            exPick = null; exError = null; exBusy = false; exDrawing = false;
        }

        // Reads the text inside the box from the picture as it looks now (including your marks)
        void StartExtract()
        {
            CommitText();
            Rectangle r = Rectangle.Round(exBox);
            r.Intersect(new Rectangle(0, 0, img.Width, img.Height));
            if (r.Width < 2 || r.Height < 2) { ClearExtract(); return; }
            exBox = r;
            Bitmap part = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(part))
            {
                g.DrawImage(img, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
                g.TranslateTransform(-r.X, -r.Y);
                Theme.Hq(g);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                foreach (Shape sh in shapes) DrawShape(g, sh);
            }
            exBusy = true; exPick = null; exError = null;
            int gen = ++exGen;
            exSpin.Start();
            Relayout();
            System.Threading.Thread t = new System.Threading.Thread(delegate()
            {
                List<Ocr.Word> found = null; string err = null;
                try { found = Ocr.ReadWords(part); }
                catch (Exception ex) { err = ex.Message; }
                finally { part.Dispose(); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (gen != exGen || IsDisposed) return;   // a newer box replaced this one
                        exBusy = false;
                        exError = err;
                        exPick = new TextPick(found, MapWord);
                        Relayout();
                        Invalidate();
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
            Invalidate();
        }

        string ExtractStatus()
        {
            if (exBusy) return "Reading text" + new string('.', 1 + exTick % 3);
            if (exError != null) return "Could not read text: " + exError;
            if (exBox.IsEmpty || exDrawing) return "Draw a box around the text you want";
            if (exPick == null || !exPick.Any) return "No text found — draw another box";
            return exPick.Status(0) + "  ·  drag to choose";
        }

        void CopyExtract(bool all)
        {
            if (exPick == null || !exPick.Any) return;
            string text = exPick.Text(all);
            if (text.Length == 0) return;
            try { Clipboard.SetText(text); } catch { }
            int n = text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
            Flash("Copied " + n + (n == 1 ? " word" : " words") + " — paste with Ctrl+V");
        }

        bool BtnEnabled(string id)
        {
            switch (id)
            {
                case "btn:clear": return shapes.Count > 0;
                case "btn:fliph":
                case "btn:flipv": return TargetArrow() >= 0;
                case "btn:excopyall": return exPick != null && exPick.Any;
                case "btn:excopysel": return exPick != null && exPick.ChosenCount > 0;
                case "btn:exclear": return !exBox.IsEmpty;
            }
            return true;
        }

        void PaintExtract(Graphics g)
        {
            if (exBox.IsEmpty) return;
            Rectangle r = ExBoxScreen();
            Theme.Hq(g);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            {
                RectangleF ir = new RectangleF(o.X, o.Y, img.Width * s, img.Height * s);
                g.FillRectangle(dim, ir.X, ir.Y, ir.Width, r.Top - ir.Y);
                g.FillRectangle(dim, ir.X, r.Bottom, ir.Width, ir.Bottom - r.Bottom);
                g.FillRectangle(dim, ir.X, r.Top, r.Left - ir.X, r.Height);
                g.FillRectangle(dim, r.Right, r.Top, ir.Right - r.Right, r.Height);
            }
            using (Pen p = new Pen(Theme.Accent, 1.6f)) { p.DashPattern = new[] { 4f, 3f }; g.DrawRectangle(p, r); }
            if (exBusy)
            {
                int bandH = Math.Max(6, r.Height / 6), y = r.Y + (exTick * Math.Max(4, r.Height / 8)) % Math.Max(1, r.Height);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(45, 122, 116, 255))) g.FillRectangle(b, r.X, Math.Min(y, r.Bottom - bandH), r.Width, bandH);
            }
            if (exPick != null && exPick.Any) exPick.Paint(g);
        }

        // Red wavy underline under misspelled words of text already placed on the picture
        void Squiggles(Graphics g, Shape sh)
        {
            List<SpellCheck.Mistake> ms = SpellCheck.Mistakes(sh.Text);
            if (ms.Count == 0) return;
            using (Font f = EditorFonts.Make(sh.FontName, sh.FontPx, sh.Style))
            using (StringFormat sf = new StringFormat(StringFormat.GenericDefault))
            using (Pen p = new Pen(Color.FromArgb(235, 255, 59, 48), Math.Max(1.2f / s, sh.FontPx / 22f)))
            {
                RectangleF layout = new RectangleF(sh.A.X, sh.A.Y, 100000, 100000);
                for (int k = 0; k < ms.Count; k += 30)   // the API measures up to 32 ranges at a time
                {
                    int n = Math.Min(30, ms.Count - k);
                    CharacterRange[] rs = new CharacterRange[n];
                    for (int i = 0; i < n; i++) rs[i] = new CharacterRange(ms[k + i].Start, ms[k + i].Length);
                    sf.SetMeasurableCharacterRanges(rs);
                    Region[] regs = g.MeasureCharacterRanges(sh.Text, f, layout, sf);
                    foreach (Region rg in regs)
                    {
                        RectangleF b = rg.GetBounds(g);
                        rg.Dispose();
                        if (b.Width <= 0) continue;
                        float y = b.Bottom - sh.FontPx * 0.12f, amp = Math.Max(1.2f / s, sh.FontPx / 16f), step = amp * 2.2f;
                        List<PointF> wave = new List<PointF>();
                        int i2 = 0;
                        for (float x = b.Left + sh.FontPx * 0.05f; x <= b.Right - sh.FontPx * 0.05f; x += step, i2++) wave.Add(new PointF(x, y + (i2 % 2 == 0 ? 0 : amp)));
                        if (wave.Count >= 2) g.DrawLines(p, wave.ToArray());
                    }
                }
            }
        }

        // ---------------- text ----------------
        void OpenText(PointF topLeftImg, string text)
        {
            sel = -1;
            tbAt = topLeftImg;
            tb = new SpellBox();
            tb.Multiline = true;
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = Sui.SolidHi;
            tb.Location = new Point((int)Math.Round(o.X + topLeftImg.X * s), (int)Math.Round(o.Y + topLeftImg.Y * s));
            tb.Text = text;
            ApplyTextBox();
            tb.TextChanged += delegate { FitText(); };
            tb.KeyDown += delegate(object s2, KeyEventArgs k)
            {
                if (k.KeyCode == Keys.Enter && !k.Shift) { k.SuppressKeyPress = true; CommitText(); }
                else if (k.KeyCode == Keys.Escape) { k.SuppressKeyPress = true; tb.Text = ""; CommitText(); }
            };
            Controls.Add(tb);
            tb.Focus();
            tb.SelectionStart = tb.Text.Length;
        }

        // Live-update the box being typed in when the Text tab settings change
        void ApplyTextBox()
        {
            if (tb == null) return;
            Font made = null;
            try { made = EditorFonts.Make(fontName, sizes["text"] * zoom, fontStyle); } catch { }
            if (made != null) { tb.Font = made; if (tbFont != null) tbFont.Dispose(); tbFont = made; }
            tb.ForeColor = colors["text"];
            FitText();
        }

        void FocusText() { if (tb != null) tb.Focus(); }

        void FitText()
        {
            if (tb == null) return;
            Size sz = TextRenderer.MeasureText(tb.Text.Length == 0 ? "W" : tb.Text + "W", tb.Font);
            tb.Size = new Size(Math.Max(Theme.D(60), sz.Width + Theme.D(8)), Math.Max((int)(sizes["text"] * zoom * 1.45f), sz.Height + Theme.D(4)));
        }

        void CommitText()
        {
            if (tb == null) return;
            SpellBox t = tb;
            tb = null;
            string text = t.Text.TrimEnd(new[] { ' ', '\r', '\n', '\t' });
            Controls.Remove(t);
            t.Dispose();
            if (tbFont != null) { tbFont.Dispose(); tbFont = null; }
            if (text.Length == 0) { Invalidate(); return; }
            Shape sh = new Shape();
            sh.Kind = "text"; sh.Color = colors["text"]; sh.Text = text;
            sh.FontName = fontName; sh.Style = fontStyle; sh.FontPx = sizes["text"] / fitS; sh.Shadow = textShadow;
            sh.A = tbAt;
            using (Font f = EditorFonts.Make(sh.FontName, sh.FontPx, sh.Style))
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(tmp))
            {
                SizeF m = g.MeasureString(text, f);
                sh.B = new PointF(sh.A.X + m.Width, sh.A.Y + m.Height);
            }
            Push(Snapshot());
            shapes.Add(sh);
            sel = shapes.Count - 1;                 // stays selected: font, size, colour and shadow still change it
            Invalidate();
        }

        // ---------------- drawing the marks ----------------
        void DrawShape(Graphics g, Shape sh)
        {
            switch (sh.Kind)
            {
                case "image":
                    {
                        if (sh.Img == null) break;
                        RectangleF r = sh.Bounds;
                        GraphicsState gs = g.Save();
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        if (sh.Angle != 0)
                        {
                            PointF c = sh.Centre;
                            g.TranslateTransform(c.X, c.Y);
                            g.RotateTransform(sh.Angle);
                            g.TranslateTransform(-c.X, -c.Y);
                        }
                        g.DrawImage(sh.Img, r);
                        g.Restore(gs);
                        break;
                    }
                case "pen":
                case "hl":
                    {
                        Color c = sh.Kind == "hl" ? Color.FromArgb((int)Math.Round(sh.Opacity * 255), sh.Color) : sh.Color;
                        if (sh.Pts.Count == 1)
                        {
                            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, sh.Pts[0].X - sh.Width / 2, sh.Pts[0].Y - sh.Width / 2, sh.Width, sh.Width);
                            break;
                        }
                        using (Pen p = new Pen(c, sh.Width))
                        {
                            p.StartCap = p.EndCap = sh.Kind == "hl" ? LineCap.Square : LineCap.Round;
                            p.LineJoin = LineJoin.Round;
                            if (sh.Pts.Count > 2) g.DrawCurve(p, sh.Pts.ToArray(), 0.4f); else g.DrawLines(p, sh.Pts.ToArray());
                        }
                        break;
                    }
                case "arrow":
                    {
                        PointF a, b; float hand;
                        sh.ArrowEnds(out a, out b, out hand);
                        ArrowArt.Draw(g, sh.ArrowStyle, a, b, sh.Color, sh.Width, hand);
                        break;
                    }
                case "box":
                    {
                        RectangleF r = sh.Bounds;
                        float rad = sh.Round ? Math.Min(Math.Max(sh.Width * 2.2f, 6), Math.Min(r.Width, r.Height) / 4) : 0;
                        using (GraphicsPath gp = Theme.Round(r, rad))
                        {
                            if (sh.Fill == "filled") using (SolidBrush b = new SolidBrush(sh.Color)) g.FillPath(b, gp);
                            else if (sh.Fill == "tint") using (SolidBrush b = new SolidBrush(Color.FromArgb(70, sh.Color))) g.FillPath(b, gp);
                            if (sh.Fill != "filled")
                                using (Pen p = new Pen(sh.Color, sh.Width)) { p.LineJoin = sh.Round ? LineJoin.Round : LineJoin.Miter; g.DrawPath(p, gp); }
                        }
                        break;
                    }
                case "text":
                    using (Font f = EditorFonts.Make(sh.FontName, sh.FontPx, sh.Style))
                    {
                        if (sh.Shadow)
                        {
                            float d = Math.Max(1f, sh.FontPx / 18f);
                            Color shadow = sh.Color.GetBrightness() < 0.35f ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(170, 0, 0, 0);
                            using (SolidBrush sb = new SolidBrush(shadow)) g.DrawString(sh.Text, f, sb, sh.A.X + d, sh.A.Y + d);
                        }
                        using (SolidBrush b = new SolidBrush(sh.Color)) g.DrawString(sh.Text, f, b, sh.A);
                    }
                    break;
                case "blur":
                    {
                        Rectangle r = Rectangle.Round(sh.Bounds);
                        r.Intersect(new Rectangle(0, 0, img.Width, img.Height));
                        if (r.Width < 2 || r.Height < 2) break;
                        if (sh.Cache == null || sh.Cache.Size != r.Size)
                        {
                            if (sh.Cache != null) sh.Cache.Dispose();
                            int blk = Math.Max(2, (int)sh.Width);
                            using (Bitmap small = new Bitmap(Math.Max(1, r.Width / blk), Math.Max(1, r.Height / blk)))
                            {
                                using (Graphics sg = Graphics.FromImage(small))
                                {
                                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                    sg.PixelOffsetMode = PixelOffsetMode.Half;
                                    sg.DrawImage(img, new Rectangle(0, 0, small.Width, small.Height), r, GraphicsUnit.Pixel);
                                }
                                sh.Cache = new Bitmap(r.Width, r.Height);
                                using (Graphics cg = Graphics.FromImage(sh.Cache))
                                {
                                    cg.InterpolationMode = sh.BlurStyle == "smooth" ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                                    cg.PixelOffsetMode = PixelOffsetMode.Half;
                                    using (ImageAttributes ia = new ImageAttributes())
                                    {
                                        ia.SetWrapMode(WrapMode.TileFlipXY);   // keeps smooth blur from fading at the edges
                                        cg.DrawImage(small, new Rectangle(0, 0, r.Width, r.Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, ia);
                                    }
                                }
                            }
                        }
                        GraphicsState st = g.Save();
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(sh.Cache, r);
                        g.Restore(st);
                        break;
                    }
            }
        }

        // ---------------- painting ----------------
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int W = ClientSize.Width, H = ClientSize.Height;
            glass.Paint(g, new Rectangle(0, 0, W, H));
            PaintGlass(g, new RectangleF(0, 0, W, H));
            g.SmoothingMode = SmoothingMode.AntiAlias;

            RectangleF ir = new RectangleF(o.X, o.Y, img.Width * s, img.Height * s);
            g.SetClip(canvas);
            bool direct = viewAnim || (double)ir.Width * ir.Height > 16e6;   // very zoomed in: draw only the visible part instead of caching a huge bitmap
            if (direct)
            {
                RectangleF vis = RectangleF.Intersect(ir, canvas);
                RectangleF src = new RectangleF((vis.X - o.X) / s, (vis.Y - o.Y) / s, vis.Width / s, vis.Height / s);
                g.InterpolationMode = s < 1 ? (viewAnim ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic) : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (!vis.IsEmpty) g.DrawImage(img, vis, src, GraphicsUnit.Pixel);
                g.PixelOffsetMode = PixelOffsetMode.Default;
            }
            else if (view == null || viewScale != s)
            {
                if (view != null) view.Dispose();
                view = new Bitmap(Math.Max(1, (int)Math.Round(ir.Width)), Math.Max(1, (int)Math.Round(ir.Height)), PixelFormat.Format32bppPArgb);
                using (Graphics vg = Graphics.FromImage(view))
                {
                    vg.InterpolationMode = s < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                    vg.PixelOffsetMode = PixelOffsetMode.Half;
                    vg.DrawImage(img, new Rectangle(0, 0, view.Width, view.Height));
                }
                viewScale = s;
            }
            if (!direct) g.DrawImageUnscaled(view, (int)Math.Round(o.X), (int)Math.Round(o.Y));

            GraphicsState gs = g.Save();
            g.SetClip(ir, CombineMode.Intersect);
            Theme.Hq(g);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.TranslateTransform(o.X, o.Y);
            g.ScaleTransform(s, s);
            foreach (Shape sh in shapes) DrawShape(g, sh);
            foreach (Shape sh in shapes) if (sh.Kind == "text") Squiggles(g, sh);   // editor view only, never in the saved picture
            if (drawing != null)
            {
                if (drawing.Kind == "blur")
                    using (Pen p = new Pen(Color.FromArgb(200, 255, 255, 255), 1.5f / s)) { p.DashPattern = new[] { 4f, 3f }; RectangleF r = drawing.Bounds; g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
                else DrawShape(g, drawing);
            }
            g.Restore(gs);

            // crop: dim what is cut away, frame with Android-style corner handles
            RectangleF cr = ToScreen(crop);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
            {
                g.FillRectangle(dim, ir.X, ir.Y, ir.Width, cr.Top - ir.Y);
                g.FillRectangle(dim, ir.X, cr.Bottom, ir.Width, ir.Bottom - cr.Bottom);
                g.FillRectangle(dim, ir.X, cr.Top, cr.Left - ir.X, cr.Height);
                g.FillRectangle(dim, cr.Right, cr.Top, ir.Right - cr.Right, cr.Height);
            }
            Theme.Hq(g);
            bool cropTool = tool == "crop";
            using (Pen frame = new Pen(Color.FromArgb(cropTool ? 230 : 110, 255, 255, 255), 1.2f)) g.DrawRectangle(frame, cr.X, cr.Y, cr.Width, cr.Height);
            if (cropTool)
            {
                using (Pen thirds = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                    for (int i = 1; i < 3; i++)
                    {
                        g.DrawLine(thirds, cr.X + cr.Width * i / 3, cr.Y, cr.X + cr.Width * i / 3, cr.Bottom);
                        g.DrawLine(thirds, cr.X, cr.Y + cr.Height * i / 3, cr.Right, cr.Y + cr.Height * i / 3);
                    }
                float L = Math.Min(Theme.D(22), Math.Min(cr.Width, cr.Height) / 2.5f), w = Theme.D(4);
                using (Pen hp = new Pen(Color.White, w))
                {
                    hp.StartCap = hp.EndCap = LineCap.Round;
                    float x0 = cr.X, y0 = cr.Y, x1 = cr.Right, y1 = cr.Bottom;
                    g.DrawLines(hp, new[] { new PointF(x0, y0 + L), new PointF(x0, y0), new PointF(x0 + L, y0) });
                    g.DrawLines(hp, new[] { new PointF(x1 - L, y0), new PointF(x1, y0), new PointF(x1, y0 + L) });
                    g.DrawLines(hp, new[] { new PointF(x1, y1 - L), new PointF(x1, y1), new PointF(x1 - L, y1) });
                    g.DrawLines(hp, new[] { new PointF(x0 + L, y1), new PointF(x0, y1), new PointF(x0, y1 - L) });
                    if (AspectRatio() <= 0)
                    {
                        float mx = cr.X + cr.Width / 2, my = cr.Y + cr.Height / 2, m = Math.Min(Theme.D(12), cr.Width / 5), mv = Math.Min(Theme.D(12), cr.Height / 5);
                        g.DrawLine(hp, mx - m, y0, mx + m, y0); g.DrawLine(hp, mx - m, y1, mx + m, y1);
                        g.DrawLine(hp, x0, my - mv, x0, my + mv); g.DrawLine(hp, x1, my - mv, x1, my + mv);
                    }
                }
            }

            if (tool == "extract") PaintExtract(g);
            if (drawing == null && SelShape() >= 0) PaintHandles(g, shapes[SelShape()]);
            g.ResetClip();
            if (SideBar) PaintSideBar(g);
            PaintTop(g, W);
            PaintBottom(g, W, H);
        }

        void IconButton(Graphics g, string id, string icon, bool enabled)
        {
            Hit h = Find(id);
            if (h == null) return;
            if (enabled && hoverId == id) using (SolidBrush b = new SolidBrush(pressId == id ? Theme.CirclePress : Theme.Hover)) g.FillEllipse(b, h.R);
            float sz = Theme.D(22);
            Theme.Icon(g, icon, new RectangleF(h.R.X + (h.R.Width - sz) / 2f, h.R.Y + (h.R.Height - sz) / 2f, sz, sz), enabled ? Theme.Text : Theme.Off, 1.7f);
        }

        void PaintTop(Graphics g, int W)
        {
            float ms = Theme.D(30);
            SideNav.Mark(g, new RectangleF(Theme.D(14), (TopH - ms) / 2f, ms, ms), "logo");
            if (Find("undo").R.X > Theme.D(170))
            {
                Sui.Draw(g, "Snippet Tool", Sui.Semi(10.5f), Theme.Text, new RectangleF(Theme.D(54), TopH / 2f - Theme.D(18), Theme.D(110), Theme.D(20)));
                Sui.Caption(g, "Sozin - X", Theme.Faint, new RectangleF(Theme.D(54), TopH / 2f + Theme.D(1), Theme.D(110), Theme.D(16)));
            }
            IconButton(g, "undo", "undo", undo.Count > 0);
            IconButton(g, "redo", "redo", redo.Count > 0);
            {
                Hit zo = Find("zoom:out"), zm = Find("zoom:menu"), zi = Find("zoom:in");
                using (Pen sp = new Pen(Theme.Line)) g.DrawLine(sp, zoomSepX, zm.R.Y + Theme.D(6), zoomSepX, zm.R.Bottom - Theme.D(6));
                Theme.Hq(g);
                int pct = (int)Math.Round(zoom * 100);
                foreach (Hit zh in new[] { zo, zi })
                {
                    bool on = zh == zo ? pct > 10 : pct < 1000;
                    if (on && hoverId == zh.Id) using (SolidBrush b = new SolidBrush(pressId == zh.Id ? Theme.CirclePress : Theme.Hover)) g.FillEllipse(b, zh.R);
                    float cx = zh.R.X + zh.R.Width / 2f, cy = zh.R.Y + zh.R.Height / 2f, a = Theme.D(6.5f);
                    using (Pen p = new Pen(on ? Theme.Text : Theme.Off, 1.8f))
                    {
                        p.StartCap = p.EndCap = LineCap.Round;
                        g.DrawLine(p, cx - a, cy, cx + a, cy);
                        if (zh == zi) g.DrawLine(p, cx, cy - a, cx, cy + a);
                    }
                }
                {
                    // "back to 100%": four corner brackets around a dot (fit the whole picture)
                    Hit zr = Find("zoom:reset");
                    bool on = Math.Abs(zoom - 1f) > 0.001f || viewAnim;
                    if (on && hoverId == zr.Id) using (SolidBrush b = new SolidBrush(pressId == zr.Id ? Theme.CirclePress : Theme.Hover)) g.FillEllipse(b, zr.R);
                    float cx = zr.R.X + zr.R.Width / 2f, cy = zr.R.Y + zr.R.Height / 2f, a = Theme.D(7.5f), l = Theme.D(3.5f);
                    using (Pen p = new Pen(on ? Theme.Text : Theme.Off, 1.7f))
                    {
                        p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                        g.DrawLines(p, new[] { new PointF(cx - a, cy - a + l), new PointF(cx - a, cy - a), new PointF(cx - a + l, cy - a) });
                        g.DrawLines(p, new[] { new PointF(cx + a - l, cy - a), new PointF(cx + a, cy - a), new PointF(cx + a, cy - a + l) });
                        g.DrawLines(p, new[] { new PointF(cx + a, cy + a - l), new PointF(cx + a, cy + a), new PointF(cx + a - l, cy + a) });
                        g.DrawLines(p, new[] { new PointF(cx - a + l, cy + a), new PointF(cx - a, cy + a), new PointF(cx - a, cy + a - l) });
                    }
                    using (SolidBrush b = new SolidBrush(on ? Theme.Text : Theme.Off)) g.FillEllipse(b, cx - Theme.D(2), cy - Theme.D(2), Theme.D(4), Theme.D(4));
                }
                Theme.FillRound(g, zm.R, Theme.D(9), PillFill("zoom:menu", false), Color.Empty);
                Theme.Text_(g, pct + "%", Theme.UiSemi(9.5f), pct == 100 ? Theme.Text : Theme.Accent, zm.R, StringAlignment.Center);
            }
            IconButton(g, "copy", "copy", true);
            IconButton(g, "open", "folder", true);
            Hit sv = Find("save");
            Color fill = pressId == "save" ? Theme.AccentDown : hoverId == "save" ? Theme.AccentHover : Theme.AccentFill;
            Theme.FillRound(g, sv.R, Theme.D(9), fill, Color.FromArgb(80, 255, 255, 255));
            Theme.Text_(g, "Save", Theme.UiSemi(10.5f), Color.White, sv.R, StringAlignment.Center);
            if (flash != null)
            {
                Size ts = Theme.TextSize(flash, Theme.Ui(9.5f));
                Rectangle fr = new Rectangle((W - ts.Width) / 2 - Theme.D(16), TopH + Theme.D(10), ts.Width + Theme.D(32), Theme.D(32));
                Theme.FillRound(g, fr, fr.Height / 2f, Color.FromArgb(240, 28, 34, 58), Color.Empty);
                Theme.Text_(g, flash, Theme.Ui(9.5f), Theme.Text, fr, StringAlignment.Center);
            }
        }

        Color PillFill(string id, bool on)
        {
            if (on) return Chip;
            return pressId == id ? Theme.CirclePress : hoverId == id ? Theme.CircleHover : Theme.Circle;
        }

        void PaintBottom(Graphics g, int W, int H)
        {
            using (SolidBrush b = new SolidBrush(BarGlass)) g.FillRectangle(b, 0, optTop, W, H - optTop);
            if (!colorPanel.IsEmpty)
            {
                Theme.Hq(g);
                Sui.Glass(g, colorPanel, Theme.D(14));
                if (colorSepY > 0) using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, colorPanel.X + Theme.D(12), colorSepY, colorPanel.Right - Theme.D(12), colorSepY);
            }
            using (Pen p = new Pen(Theme.Line)) { g.DrawLine(p, 0, optTop, W, optTop); g.DrawLine(p, 0, H - ToolH, W, H - ToolH); }

            foreach (Item it in items)
            {
                Rectangle r = it.R;
                switch (it.Kind)
                {
                    case "sep":
                        using (Pen p = new Pen(Theme.Line)) g.DrawLine(p, r.X + r.Width / 2, r.Y + Theme.D(4), r.X + r.Width / 2, r.Bottom - Theme.D(4));
                        break;
                    case "label":
                        {
                            string text = it.Id == "cropsize" ? crop.Width + " × " + crop.Height + " px" : it.Id == "exstatus" ? ExtractStatus() : it.Text;
                            Theme.Text_(g, text, Theme.Ui(9f), Theme.Muted, r, StringAlignment.Near);
                            break;
                        }
                    case "color":
                        {
                            int i = int.Parse(it.Id.Substring(6));
                            bool sel = Palette[i].ToArgb() == CurColor.ToArgb();
                            if (sel) using (Pen ring = new Pen(Color.White, Theme.D(2))) g.DrawEllipse(ring, RectangleF.Inflate(r, Theme.D(1), Theme.D(1)));
                            else if (hoverId == it.Id) using (Pen ring = new Pen(Color.FromArgb(90, 255, 255, 255), Theme.D(2))) g.DrawEllipse(ring, RectangleF.Inflate(r, Theme.D(1), Theme.D(1)));
                            RectangleF dot = RectangleF.Inflate(r, -Theme.D(sel ? 5 : 3), -Theme.D(sel ? 5 : 3));
                            using (SolidBrush b = new SolidBrush(Palette[i])) g.FillEllipse(b, dot);
                            if (Palette[i].GetBrightness() < 0.1f) using (Pen edge = new Pen(Theme.Line)) g.DrawEllipse(edge, dot);
                            break;
                        }
                    case "custom":
                        {
                            bool custom = Array.FindIndex(Palette, c => c.ToArgb() == CurColor.ToArgb()) < 0;
                            RectangleF ring = RectangleF.Inflate(r, -Theme.D(2), -Theme.D(2));
                            for (int k = 0; k < 24; k++)
                                using (SolidBrush b = new SolidBrush(ColorPopup.FromHsv(k * 15, 0.85, 1))) g.FillPie(b, ring.X, ring.Y, ring.Width, ring.Height, k * 15 - 90, 16);
                            RectangleF inner = RectangleF.Inflate(ring, -Theme.D(5), -Theme.D(5));
                            using (SolidBrush b = new SolidBrush(custom ? CurColor : Bar)) g.FillEllipse(b, inner);
                            if (!custom)
                                using (Pen p = new Pen(Theme.Text, 1.6f))
                                {
                                    float cx = inner.X + inner.Width / 2, cy = inner.Y + inner.Height / 2, m = inner.Width / 3.2f;
                                    g.DrawLine(p, cx - m, cy, cx + m, cy); g.DrawLine(p, cx, cy - m, cx, cy + m);
                                }
                            if (custom || hoverId == it.Id) using (Pen p = new Pen(custom ? Color.White : Color.FromArgb(90, 255, 255, 255), Theme.D(2))) g.DrawEllipse(p, RectangleF.Inflate(r, Theme.D(1), Theme.D(1)));
                            break;
                        }
                    case "hex":
                        {
                            Theme.FillRound(g, r, Theme.D(9), PillFill(it.Id, false), Color.Empty);
                            if (r.Width < Theme.D(90))
                            {
                                Theme.Text_(g, Hex(CurColor), Theme.Mono(8f), Theme.Text, r, StringAlignment.Center);
                                break;
                            }
                            float d = Theme.D(16);
                            using (SolidBrush b = new SolidBrush(CurColor)) g.FillEllipse(b, r.X + Theme.D(10), r.Y + (r.Height - d) / 2f, d, d);
                            using (Pen p = new Pen(Color.FromArgb(90, 255, 255, 255))) g.DrawEllipse(p, r.X + Theme.D(10), r.Y + (r.Height - d) / 2f, d, d);
                            Theme.Text_(g, Hex(CurColor), Theme.Mono(9.5f), Theme.Text, new RectangleF(r.X + Theme.D(32), r.Y, r.Width - Theme.D(36), r.Height), StringAlignment.Near);
                            break;
                        }
                    case "slider":
                        {
                            string key = it.Id.Substring(7);
                            float min, max; string label;
                            SliderRange(key, out min, out max, out label);
                            float v = SliderValue(key);
                            Theme.Text_(g, label, Theme.Ui(9f), Theme.Muted, new RectangleF(r.X, r.Y, Theme.D(74), r.Height), StringAlignment.Near);
                            Rectangle t = Track(r);
                            float cy = t.Y + t.Height / 2f, frac = (v - min) / (max - min), kx = t.X + frac * t.Width;
                            using (GraphicsPath bg = Theme.Round(new RectangleF(t.X, cy - Theme.D(2), t.Width, Theme.D(4)), Theme.D(2)))
                            using (SolidBrush b = new SolidBrush(Theme.CircleHover)) g.FillPath(b, bg);
                            if (kx > t.X)
                                using (GraphicsPath fg = Theme.Round(new RectangleF(t.X, cy - Theme.D(2), kx - t.X, Theme.D(4)), Theme.D(2)))
                                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, fg);
                            float kr = Theme.D(sliderDrag == key || hoverId == it.Id ? 9 : 8);
                            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - kr, cy - kr, kr * 2, kr * 2);
                            string vt = key == "opacity" ? Math.Round(v) + "%" : Math.Round(v) + " px";
                            Theme.Text_(g, vt, Theme.Ui(9f), Theme.Text, new RectangleF(t.Right + Theme.D(10), r.Y, Theme.D(48), r.Height), StringAlignment.Near);
                            break;
                        }
                    case "chip":
                        {
                            bool on = ChipOn(it.Id);
                            bool off = (it.Id.StartsWith("chip:flip:") || it.Id.StartsWith("chip:rot:")) && TargetArrow() < 0;
                            Theme.FillRound(g, r, Theme.D(9), off ? Theme.CircleOff : PillFill(it.Id, on), Color.Empty);
                            Theme.Text_(g, it.Text, on ? Theme.UiSemi(9.5f) : Theme.Ui(9.5f), off ? Theme.Faint : on ? Theme.Accent : Theme.Text, r, StringAlignment.Center);
                            break;
                        }
                    case "btn":
                        {
                            bool enabled = BtnEnabled(it.Id);
                            bool accent = (it.Id == "btn:import" || it.Id == "btn:excopyall") && enabled;
                            Color fill = !enabled ? Theme.CircleOff : PillFill(it.Id, false);
                            if (accent) fill = pressId == it.Id ? Theme.AccentDown : hoverId == it.Id ? Theme.AccentHover : Theme.AccentFill;
                            Color fg = accent ? Color.White : enabled ? Theme.Text : Theme.Faint;
                            Theme.FillRound(g, r, Theme.D(9), fill, Color.Empty);
                            float iz = Theme.D(17), tx = r.X + Theme.D(14);
                            if (it.Icon != null) { Theme.Icon(g, it.Icon, new RectangleF(tx, r.Y + (r.Height - iz) / 2f, iz, iz), fg, 1.7f); tx += iz + Theme.D(7); }
                            Theme.Text_(g, it.Text, accent ? Theme.UiSemi(9.5f) : Theme.Ui(9.5f), fg, new RectangleF(tx, r.Y, r.Right - tx - Theme.D(8), r.Height), StringAlignment.Near);
                            break;
                        }
                    case "arrowstyle":
                        {
                            Theme.FillRound(g, r, Theme.D(8), PillFill(it.Id, false), Color.Empty);
                            Theme.Text_(g, "Style", Theme.Ui(9f), Theme.Muted, new RectangleF(r.X + Theme.D(12), r.Y, Theme.D(44), r.Height), StringAlignment.Near);
                            RectangleF pv = new RectangleF(r.X + Theme.D(52), r.Y + Theme.D(1), r.Width - Theme.D(52) - Theme.D(34), r.Height - Theme.D(2));
                            Color ink = colors["arrow"].GetBrightness() < 0.25f ? Color.White : colors["arrow"];
                            ArrowPopup.Preview(g, arrowStyle, pv, ink);
                            float cz = Theme.D(16);
                            Theme.Icon(g, "chevron", new RectangleF(r.Right - Theme.D(26), r.Y + (r.Height - cz) / 2f, cz, cz), Theme.Muted, 1.8f);
                            break;
                        }
                    case "font":
                        {
                            Theme.FillRound(g, r, Theme.D(8), PillFill(it.Id, false), Color.Empty);
                            using (Font f = EditorFonts.Make(fontName, Theme.D(15), FontStyle.Regular))
                                Theme.Text_(g, fontName, f, Theme.Text, new RectangleF(r.X + Theme.D(12), r.Y, r.Width - Theme.D(40), r.Height), StringAlignment.Near);
                            float cz = Theme.D(16);
                            Theme.Icon(g, "chevron", new RectangleF(r.Right - Theme.D(26), r.Y + (r.Height - cz) / 2f, cz, cz), Theme.Muted, 1.8f);
                            break;
                        }
                    case "fsize":
                        {
                            Theme.FillRound(g, r, Theme.D(8), Theme.Circle, Color.Empty);
                            int bw = Theme.D(32);
                            foreach (string side in new[] { "fsize-", "fsize+" })
                            {
                                Rectangle br = side == "fsize-" ? new Rectangle(r.X, r.Y, bw, r.Height) : new Rectangle(r.Right - bw, r.Y, bw, r.Height);
                                if (hoverId == side) Theme.FillRound(g, br, Theme.D(8), pressId == side ? Theme.CirclePress : Theme.CircleHover, Color.Empty);
                                using (Pen p = new Pen(Theme.Text, 1.7f))
                                {
                                    float cx = br.X + br.Width / 2f, cy = br.Y + br.Height / 2f, m = Theme.D(5);
                                    g.DrawLine(p, cx - m, cy, cx + m, cy);
                                    if (side == "fsize+") g.DrawLine(p, cx, cy - m, cx, cy + m);
                                }
                            }
                            Theme.Text_(g, Math.Round(sizes["text"]) + " px", Theme.Ui(9.5f), Theme.Text, new RectangleF(r.X + bw, r.Y, r.Width - bw * 2, r.Height), StringAlignment.Center);
                            break;
                        }
                    case "style":
                        {
                            FontStyle f = it.Text == "B" ? FontStyle.Bold : it.Text == "I" ? FontStyle.Italic : it.Text == "U" ? FontStyle.Underline : FontStyle.Strikeout;
                            bool on = (fontStyle & f) != 0;
                            Theme.FillRound(g, r, Theme.D(8), PillFill(it.Id, on), Color.Empty);
                            using (Font lf = new Font("Segoe UI", 11f, f, GraphicsUnit.Point))
                                Theme.Text_(g, it.Text, lf, on ? Theme.Accent : Theme.Text, r, StringAlignment.Center);
                            break;
                        }
                }
            }

            // tool row (the tabs)
            for (int i = 0; i < Tools.Length; i++)
            {
                Hit h = Find("tool:" + Tools[i]);
                bool sel = tool == Tools[i];
                Rectangle pill = new Rectangle(h.R.X + (h.R.Width - Theme.D(58)) / 2, h.R.Y + Theme.D(4), Theme.D(58), Theme.D(32));
                if (sel) Theme.FillRound(g, pill, Theme.D(10), Chip, Color.Empty);
                else if (hoverId == h.Id) Theme.FillRound(g, pill, Theme.D(10), Theme.Hover, Color.Empty);
                float sz = Theme.D(22);
                Theme.Icon(g, ToolIcons[i], new RectangleF(pill.X + (pill.Width - sz) / 2f, pill.Y + (pill.Height - sz) / 2f, sz, sz), sel ? Theme.Accent : Theme.Text, 1.6f);
                Theme.Text_(g, ToolNames[i], Theme.Ui(8.5f), sel ? Theme.Text : Theme.Muted, new RectangleF(h.R.X, pill.Bottom + Theme.D(4), h.R.Width, Theme.D(18)), StringAlignment.Center);
                if (sel)   // tab marker joining the tool to its settings above
                    using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, pill.X + Theme.D(14), H - ToolH - Theme.D(1), pill.Width - Theme.D(28), Theme.D(3));
            }
        }
    }
}
