// Sozin - X · Snippet Tool — window animations with the CSS easing cubic-bezier(0, 1, 0, 1)
// Every window derives from AnimForm: it fades and slides in when shown, and out when hidden or closed.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Sozin
{
    static class Anim
    {
        public static bool Enabled { get { return Store.GetBool("Animations", true); } }

        // CSS cubic-bezier(x1, y1, x2, y2): find the curve parameter whose x is the time, return its y
        public static double Bezier(double x1, double y1, double x2, double y2, double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            double lo = 0, hi = 1, u = t;
            for (int i = 0; i < 40; i++)
            {
                u = (lo + hi) / 2;
                double x = Cubic(x1, x2, u);
                if (Math.Abs(x - t) < 1e-6) break;
                if (x < t) lo = u; else hi = u;
            }
            return Cubic(y1, y2, u);
        }

        static double Cubic(double a, double b, double u)
        {
            double v = 1 - u;
            return 3 * v * v * u * a + 3 * v * u * u * b + u * u * u;
        }

        public static double Ease(double t) { return Bezier(0, 1, 0, 1, t); }
    }

    class AnimForm : Form
    {
        // where the window starts, relative to its final spot. cubic-bezier(0,1,0,1) covers ~65% of the distance in the
        // very first frame and then settles slowly, so the distance has to be generous for the settle to be visible.
        protected Point SlideFrom = new Point(0, Theme.D(72));
        protected bool AnimateIn = true, AnimateOut = true;
        protected int InMs = 800, OutMs = 340;

        readonly Timer timer = new Timer();
        readonly Stopwatch clock = new Stopwatch();
        Point target;
        bool outgoing, animating, closingOk;
        Action after;

        public AnimForm()
        {
            timer.Interval = 10;
            timer.Tick += delegate { Step(); };
        }

        // Click-through windows (the snip overlay) set their own layered alpha instead of Opacity
        protected virtual void ApplyAlpha(double a) { Opacity = Math.Max(0, Math.Min(1, a)); }

        // Last chance to look at the screen without this window on it
        protected virtual void BeforeShow() { }

        protected override void SetVisibleCore(bool value)
        {
            if (value && !Visible && !outgoing) { if (!IsHandleCreated) CreateHandle(); BeforeShow(); }
            if (value && outgoing) { CancelOut(); base.SetVisibleCore(true); return; }
            if (value && !Visible && AnimateIn && Anim.Enabled)
            {
                FinishAnim();
                if (!IsHandleCreated) CreateHandle();
                ApplyAlpha(0);
                target = Location;
                Location = new Point(target.X + SlideFrom.X, target.Y + SlideFrom.Y);
                base.SetVisibleCore(true);
                Begin(false, null);
                return;
            }
            if (!value && Visible && !outgoing && AnimateOut && Anim.Enabled && IsHandleCreated)
            {
                FinishAnim();
                target = Location;
                Begin(true, delegate { base.SetVisibleCore(false); });
                return;
            }
            if (!value && outgoing) return;   // already on its way out
            base.SetVisibleCore(value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || closingOk || !AnimateOut || !Anim.Enabled || !Visible || outgoing) return;
            if (e.CloseReason != CloseReason.UserClosing && e.CloseReason != CloseReason.None) return;
            e.Cancel = true;
            DialogResult dr = DialogResult;
            FinishAnim();
            target = Location;
            Begin(true, delegate
            {
                closingOk = true;
                if (Modal && dr != DialogResult.None) DialogResult = dr; else Close();
            });
        }

        void Begin(bool goingOut, Action done)
        {
            outgoing = goingOut;
            after = done;
            animating = true;
            clock.Reset(); clock.Start();
            timer.Start();
            Step();
        }

        void Step()
        {
            if (!animating) return;
            int ms = outgoing ? OutMs : InMs;
            double t = Math.Min(1, clock.ElapsedMilliseconds / (double)ms);
            // opening follows the curve; closing plays the opening backwards (drifts away, then snaps out)
            double shown = outgoing ? Anim.Ease(1 - t) : Anim.Ease(t);   // 1 = fully in place
            try
            {
                ApplyAlpha(shown);
                Location = new Point(target.X + (int)Math.Round(SlideFrom.X * (1 - shown)), target.Y + (int)Math.Round(SlideFrom.Y * (1 - shown)));
            }
            catch { }
            if (t >= 1)
            {
                timer.Stop();
                animating = false;
                Action a = after;
                after = null;
                bool wasOut = outgoing;
                outgoing = false;
                if (wasOut)
                {
                    if (a != null) a();
                    try { Location = target; ApplyAlpha(1); } catch { }   // ready for the next show
                }
                else ApplyAlpha(1);
            }
        }

        void CancelOut()
        {
            timer.Stop();
            animating = false; outgoing = false; after = null;
            try { Location = target; ApplyAlpha(1); } catch { }
        }

        // Jump any running animation to its end (used before moving the window somewhere new)
        public void FinishAnim()
        {
            if (!animating) return;
            if (outgoing) { Action a = after; CancelOut(); if (a != null) a(); return; }
            timer.Stop();
            animating = false;
            try { Location = target; ApplyAlpha(1); } catch { }
        }

        public bool Leaving { get { return outgoing; } }

        // Hide at once, no animation (used when a capture starts, so nothing of ours is still on screen)
        public void HideNow()
        {
            FinishAnim();
            bool a = AnimateOut;
            AnimateOut = false;
            try { Hide(); } finally { AnimateOut = a; }
        }
        public bool Animating { get { return animating; } }

        // Show (again) even if it is in the middle of animating away
        public void EnsureShown()
        {
            if (outgoing) { CancelOut(); return; }
            if (!Visible) Show();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
