// Sozin - X · Snippet Tool — pasting a copied image (from Chrome / Google Images, Paint, Explorer…)
using System;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Sozin
{
    static class ClipImage
    {
        static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp" };

        // The copied image as a fresh 32-bit bitmap, or null if the clipboard holds no image.
        // Order: PNG (keeps transparency — Chrome puts this on the clipboard), a copied picture file,
        // the plain bitmap, then an embedded data: image in copied web content.
        public static Bitmap Get()
        {
            try
            {
                IDataObject d = Clipboard.GetDataObject();
                if (d == null) return null;

                if (d.GetDataPresent("PNG"))
                {
                    MemoryStream ms = d.GetData("PNG") as MemoryStream;
                    Bitmap b = FromStream(ms);
                    if (b != null) return b;
                }
                if (d.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = d.GetData(DataFormats.FileDrop) as string[];
                    if (files != null)
                        foreach (string f in files)
                            if (Array.IndexOf(Exts, Path.GetExtension(f).ToLowerInvariant()) >= 0 && File.Exists(f))
                                using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                                {
                                    Bitmap b = FromStream(fs);
                                    if (b != null) return b;
                                }
                }
                if (Clipboard.ContainsImage())
                {
                    using (Image im = Clipboard.GetImage())
                        if (im != null) return Copy32(im);
                }
                if (d.GetDataPresent(DataFormats.Html))
                {
                    string html = d.GetData(DataFormats.Html) as string;
                    if (html != null)
                    {
                        Match m = Regex.Match(html, @"src\s*=\s*[""']data:image/[a-zA-Z+]+;base64,([A-Za-z0-9+/=\s]+)[""']");
                        if (m.Success)
                            using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(m.Groups[1].Value)))
                                return FromStream(ms);
                    }
                }
            }
            catch { }
            return null;
        }

        static Bitmap FromStream(Stream s)
        {
            if (s == null) return null;
            try
            {
                using (Image im = Image.FromStream(s)) return Copy32(im);
            }
            catch { return null; }
        }

        static Bitmap Copy32(Image im)
        {
            if (im.Width < 1 || im.Height < 1) return null;
            Bitmap b = new Bitmap(im.Width, im.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.DrawImage(im, 0, 0, im.Width, im.Height);
            }
            return b;
        }
    }

    // "What should the copied image do?" — Add on top / Open as new picture (close = cancel)
    sealed class PastePrompt : WidgetForm
    {
        readonly Image thumb;
        readonly string size;
        public string Choice;   // "add", "open" or null (cancelled)

        public PastePrompt(Bitmap img)
        {
            thumb = Toast.MakeThumb(img, Theme.D(120), Theme.D(84));
            size = img.Width + " × " + img.Height;
            Title = "Paste image";
            TitleIcon = "logo";
            ShowPin = false;
            TopMost = true;
            ClientSize = new Size(Theme.D(470), HeaderH + Theme.D(176));
            KeyPreview = true;
            RebuildHits();
        }

        protected override void LayoutBody()
        {
            int bw = Theme.D(196), bh = Theme.D(40), y = ClientSize.Height - Theme.D(18) - bh;
            Hits.Add(new Hit("add", new Rectangle(ClientSize.Width - Theme.D(18) - bw, y, bw, bh), "Put it on the screenshot as a picture you can move and resize (A)"));
            Hits.Add(new Hit("open", new Rectangle(ClientSize.Width - Theme.D(28) - bw * 2, y, bw, bh), "Replace the screenshot with it (B)"));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.A || e.KeyCode == Keys.Enter) { Pick("add"); e.Handled = true; }
            else if (e.KeyCode == Keys.B) { Pick("open"); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { Pick(null); e.Handled = true; }
            else base.OnKeyDown(e);
        }

        void Pick(string c) { Choice = c; DialogResult = c == null ? DialogResult.Cancel : DialogResult.OK; Close(); }

        protected override void OnHit(string id)
        {
            if (id == "add" || id == "open") Pick(id);
            else if (id == "close") Pick(null);
            else base.OnHit(id);
        }

        protected override void PaintBody(Graphics g)
        {
            int pad = Theme.D(22), y = HeaderH + Theme.D(16);
            Theme.Hq(g);
            Rectangle tr = new Rectangle(pad, y, Theme.D(120), Theme.D(84));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(40, 40, 40))) g.FillRectangle(b, tr);
            if (thumb != null) g.DrawImage(thumb, tr.X + (tr.Width - thumb.Width) / 2, tr.Y + (tr.Height - thumb.Height) / 2, thumb.Width, thumb.Height);
            int tx = tr.Right + Theme.D(16), w = ClientSize.Width - tx - pad;
            using (SolidBrush b = new SolidBrush(Theme.Text)) g.DrawString("Paste the copied image", Theme.UiSemi(12.5f), b, new RectangleF(tx, y, w, Theme.D(28)));
            using (SolidBrush b = new SolidBrush(Theme.Muted))
                g.DrawString(size + "\nA — add it on top of the screenshot\nB — open it as the picture to edit", Theme.Ui(9.5f), b, new RectangleF(tx, y + Theme.D(30), w, Theme.D(60)));
            PaintButton(g, Find("open"), null, "B   Open as new picture", false);
            PaintButton(g, Find("add"), null, "A   Add on top", true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && thumb != null) thumb.Dispose();
            base.Dispose(disposing);
        }
    }
}
