// Sozin - X · Snippet Tool — word picker shared by both text extractors (the ribbon's and the editor's Extract tab).
// Holds the words Windows OCR found, which of them are highlighted, and the selection gestures:
//   drag from a word = select in reading order · drag from empty space = box · Ctrl+click = add/remove · Shift+click = extend
using System;
using System.Collections.Generic;
using System.Drawing;

namespace Sozin
{
    sealed class TextPick
    {
        public readonly List<Ocr.Word> Words;
        readonly Func<RectangleF, Rectangle> map;      // word box (picture pixels) -> where it is drawn on screen
        bool[] chosen, chosenAtStart;
        int anchor = -1;
        string dragKind;                               // "range", "box" or null
        Point boxStart;
        Rectangle boxRect;
        bool moved;

        public TextPick(List<Ocr.Word> words, Func<RectangleF, Rectangle> map)
        {
            Words = words ?? new List<Ocr.Word>();
            this.map = map;
            chosen = new bool[Words.Count];
            SelectAll(true);                           // everything starts highlighted
        }

        public bool Any { get { return Words.Count > 0; } }
        public bool Dragging { get { return dragKind != null; } }
        public int Count { get { return Words.Count; } }

        public Rectangle WordRect(int i)
        {
            Rectangle r = map(Words[i].R);
            r.Inflate(2, 2);
            return r;
        }

        public bool IsSelected(int i) { return i >= 0 && i < chosen.Length && chosen[i]; }
        public int ChosenCount { get { int n = 0; foreach (bool c in chosen) if (c) n++; return n; } }
        public void SelectAll(bool on) { for (int k = 0; k < chosen.Length; k++) chosen[k] = on; }

        void SelectRange(int a, int b)
        {
            SelectAll(false);
            if (a < 0 || b < 0) return;
            for (int k = Math.Min(a, b); k <= Math.Max(a, b); k++) chosen[k] = true;
        }

        // Nearest word to a point: first the closest line, then the closest word on it (like a text cursor)
        public int NearestWord(Point p)
        {
            if (!Any) return -1;
            int bestLine = -1; float bestDy = float.MaxValue;
            for (int i = 0; i < Words.Count; i++)
            {
                Rectangle r = WordRect(i);
                float dy = p.Y < r.Top ? r.Top - p.Y : p.Y > r.Bottom ? p.Y - r.Bottom : 0;
                if (dy < bestDy) { bestDy = dy; bestLine = Words[i].Line; }
            }
            int best = -1; float bestDx = float.MaxValue;
            for (int i = 0; i < Words.Count; i++)
            {
                if (Words[i].Line != bestLine) continue;
                Rectangle r = WordRect(i);
                float dx = p.X < r.Left ? r.Left - p.X : p.X > r.Right ? p.X - r.Right : 0;
                if (dx < bestDx) { bestDx = dx; best = i; }
            }
            return best;
        }

        public int WordAt(Point p)
        {
            for (int i = 0; i < Words.Count; i++) if (Rectangle.Inflate(WordRect(i), 2, 2).Contains(p)) return i;
            return -1;
        }

        // Text of the highlighted words (or everything when asked, or when nothing is highlighted)
        public string Text(bool all)
        {
            if (!Any) return "";
            if (all || ChosenCount == 0) return Ocr.Join(Words);
            List<Ocr.Word> pick = new List<Ocr.Word>();
            for (int k = 0; k < Words.Count; k++) if (chosen[k]) pick.Add(Words[k]);
            return Ocr.Join(pick);
        }

        public void Down(Point p, bool ctrl, bool shift)
        {
            if (!Any) return;
            int i = WordAt(p);
            moved = false;
            if (i >= 0 && ctrl) { chosen[i] = !chosen[i]; anchor = i; return; }           // Ctrl+click: add or remove one word
            if (i >= 0 && shift && anchor >= 0) { SelectRange(anchor, i); return; }     // Shift+click: extend from the last word
            if (i >= 0)
            {
                dragKind = "range";                                                    // starts on a word: select like text
                anchor = i;
                SelectRange(i, i);
            }
            else
            {
                dragKind = "box";                                                      // starts on empty space: draw a box
                boxStart = p;
                boxRect = Rectangle.Empty;
                chosenAtStart = ctrl ? (bool[])chosen.Clone() : null;
                if (!ctrl) SelectAll(false);
            }
        }

        // Returns true when the selection changed
        public bool Move(Point p)
        {
            if (dragKind == "range")
            {
                int i = NearestWord(p);
                if (i < 0) return false;
                SelectRange(anchor, i);
                moved = true;
                return true;
            }
            if (dragKind == "box")
            {
                boxRect = Rectangle.FromLTRB(Math.Min(boxStart.X, p.X), Math.Min(boxStart.Y, p.Y), Math.Max(boxStart.X, p.X), Math.Max(boxStart.Y, p.Y));
                moved = moved || boxRect.Width > 3 || boxRect.Height > 3;
                for (int k = 0; k < Words.Count; k++)
                    chosen[k] = (chosenAtStart != null && chosenAtStart[k]) || (moved && WordRect(k).IntersectsWith(boxRect));
                return true;
            }
            return false;
        }

        public void Up()
        {
            dragKind = null;
            boxRect = Rectangle.Empty;
            chosenAtStart = null;
        }

        public void Paint(Graphics g)
        {
            Theme.Hq(g);
            Color selFill = Color.FromArgb(105, 122, 116, 255), selEdge = Color.FromArgb(210, 122, 116, 255);
            for (int i = 0; i < Words.Count; i++)
            {
                Rectangle r = WordRect(i);
                if (chosen[i]) Theme.FillRound(g, r, Theme.D(3), selFill, selEdge);
                else Theme.FillRound(g, r, Theme.D(3), Color.FromArgb(28, 255, 255, 255), Color.FromArgb(90, 255, 255, 255));
            }
            if (dragKind == "box" && !boxRect.IsEmpty)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 122, 116, 255))) g.FillRectangle(b, boxRect);
                using (Pen p = new Pen(Theme.Accent, 1.5f)) { p.DashPattern = new[] { 4f, 3f }; g.DrawRectangle(p, boxRect); }
            }
        }

        public string Status(int widthHint)
        {
            int n = ChosenCount;
            return n == Words.Count ? "All " + n + " words selected" : n + " of " + Words.Count + " words selected";
        }
    }
}
