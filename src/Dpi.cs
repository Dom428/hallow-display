// Hallow Display 1.7 - per-monitor DPI. The exe carries an app manifest (src\app.manifest: PerMonitorV2) and WPF is told to scale
// each window to the DPI of the monitor it is on (Switch.System.Windows.DoNotScaleForDpiChanges = false), so text and icons are
// drawn sharp at 100 %, 125 %, 150 %, 200 % ... instead of being stretched by Windows. Windows that go to a particular place - the
// tray flyout, the brightness OSD, the notice, the input-switch question and the 15-second test - are placed in real pixels on
// the right monitor (WPF's Left / Top are in units of the monitor the window happens to be on, so they can't say "the middle of
// that other screen"), and placed again if moving there changed their DPI. The maths is pure (tested with made-up mixed-DPI setups).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HallowDisplay
{
    public struct PxPoint { public int X, Y; public PxPoint(int x, int y) { X = x; Y = y; } public override string ToString() { return X + "," + Y; } }

    public static class Dpi
    {
        public const string SwitchName = "Switch.System.Windows.DoNotScaleForDpiChanges";

        // first thing in Main (before any WPF window): per-monitor v2 for the process (the manifest already does it - this is the
        // fallback for a copy without it) and WPF's own per-monitor scaling on
        public static void Setup()
        {
            try { AppContext.SetSwitch(SwitchName, false); } catch { }
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // fails harmlessly when the manifest set it
        }

        // ---------------- pure placement maths (pixels in, pixels out)
        public static int Px(double dip, double scale) { return (int)Math.Round(dip * scale); }
        public static double ScaleOf(uint dpi) { return dpi < 48 ? 1.0 : dpi / 96.0; }

        // bottom-right of a work area (next to the tray), margin in pixels, never past the top-left of the work area
        public static PxPoint Corner(PxRect work, int wPx, int hPx, int marginPx)
        {
            var x = work.Right - wPx - marginPx; var y = work.Bottom - hPx - marginPx;
            return new PxPoint(Math.Max(work.X, x), Math.Max(work.Y, y));
        }
        // centred on a monitor; a window bigger than the monitor starts at its top-left (its title / buttons stay reachable)
        public static PxPoint Centre(PxRect b, int wPx, int hPx)
        {
            var x = b.X + (b.W - wPx) / 2; var y = b.Y + (b.H - hPx) / 2;
            x = Math.Max(b.X, Math.Min(x, b.X + Math.Max(0, b.W - wPx))); y = Math.Max(b.Y, Math.Min(y, b.Y + Math.Max(0, b.H - hPx)));
            return new PxPoint(x, y);
        }
        // the 15-second test: centred across, a little above the middle (120 units at that monitor's scale above it, as before)
        public static PxPoint AboveCentre(PxRect b, int wPx, int hPx, double scale)
        {
            var p = Centre(b, wPx, hPx);
            var y = b.Y + b.H / 2 - Px(120, scale);
            p.Y = Math.Max(b.Y, Math.Min(y, b.Y + Math.Max(0, b.H - hPx)));
            return p;
        }
        // the monitor (of a list of made-up or real ones) a point is on, else the nearest one - like MonitorFromPoint(DEFAULTTONEAREST)
        public static int MonitorAt(PxRect[] mons, int x, int y)
        {
            if (mons == null || mons.Length == 0) return -1;
            long best = long.MaxValue; int at = 0;
            for (int i = 0; i < mons.Length; i++)
            {
                if (mons[i].Contains(x, y)) return i;
                long dx = x < mons[i].X ? mons[i].X - x : x >= mons[i].Right ? x - mons[i].Right + 1 : 0;
                long dy = y < mons[i].Y ? mons[i].Y - y : y >= mons[i].Bottom ? y - mons[i].Bottom + 1 : 0;
                if (dx * dx + dy * dy < best) { best = dx * dx + dy * dy; at = i; }
            }
            return at;
        }

        // ---------------- a made-up mixed-DPI desk (the --snap map and the tests): a 100 % monitor on the left, a 4K main monitor at
        // 150 %, a 1440p monitor at 125 % on the right, a little higher. Where the windows land, in pixels.
        public class DeskMonitor { public string Name; public PxRect Bounds, Work; public double Scale; }
        public class Landing { public string What; public int Monitor; public PxRect Rect; }
        public static List<DeskMonitor> Desk(int tray)
        {
            var l = new List<DeskMonitor> {
                new DeskMonitor { Name = "Left - 1920 x 1080 at 100 %", Bounds = new PxRect(-1920, 240, 1920, 1080), Scale = 1.0 },
                new DeskMonitor { Name = "Main - 3840 x 2160 at 150 %", Bounds = new PxRect(0, 0, 3840, 2160), Scale = 1.5 },
                new DeskMonitor { Name = "Right - 2560 x 1440 at 125 %", Bounds = new PxRect(3840, -200, 2560, 1440), Scale = 1.25 } };
            for (int i = 0; i < l.Count; i++)   // the taskbar (48 units at that monitor's scale) on the tray's monitor
                l[i].Work = i == tray ? new PxRect(l[i].Bounds.X, l[i].Bounds.Y, l[i].Bounds.W, l[i].Bounds.H - Px(48, l[i].Scale)) : l[i].Bounds;
            return l;
        }        // the tray flyout (384 x 420 units) by the tray and the input question (492 x 300) centred on each other monitor - sizes in
        // units, turned into pixels at the scale of the monitor each one lands on
        public static List<Landing> Landings(List<DeskMonitor> desk, int trayMonitor)
        {
            var l = new List<Landing>();
            var t = desk[trayMonitor];
            int fw = Px(384, t.Scale), fh = Px(420, t.Scale); var fp = Corner(t.Work, fw, fh, Px(12, t.Scale));
            l.Add(new Landing { What = "Tray flyout", Monitor = trayMonitor, Rect = new PxRect(fp.X, fp.Y, fw, fh) });
            for (int i = 0; i < desk.Count; i++)
            {
                if (i == trayMonitor) continue;
                var d = desk[i];
                int qw = Px(492, d.Scale), qh = Px(300, d.Scale); var qp = Centre(d.Bounds, qw, qh);
                l.Add(new Landing { What = "Input question", Monitor = i, Rect = new PxRect(qp.X, qp.Y, qw, qh) });
            }
            return l;
        }
        // ---------------- the real thing (never in --snap or the tests' fake mode)
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Native.POINT p, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hMon, int type, out uint x, out uint y);
        [DllImport("user32.dll")] public static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] public static extern int GetAwarenessFromDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
        const uint NoSize = 0x0001, NoZOrder = 0x0004, NoActivate = 0x0010;

        // the work area of the monitor with the taskbar (and so the tray) on it
        public static PxRect TrayWork()
        {
            try
            {
                var bar = FindWindow("Shell_TrayWnd", null);
                var hm = Native.MonitorFromWindow(bar, 1);   // MONITOR_DEFAULTTOPRIMARY
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (hm != IntPtr.Zero && Native.GetMonitorInfo(hm, ref mi)) return mi.rcWork.Px;
            }
            catch { }
            var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; return new PxRect(wa.X, wa.Y, wa.Width, wa.Height);
        }
        public static double ScaleAt(int x, int y)
        {
            try { uint dx, dy; var hm = MonitorFromPoint(new Native.POINT { X = x, Y = y }, 2); if (hm != IntPtr.Zero && GetDpiForMonitor(hm, 0, out dx, out dy) == 0) return ScaleOf(dx); } catch { }
            return ScaleOf(Native.GetDpiForSystem());
        }

        // put a window at a place computed from its real pixel size and the scale of the monitor it lands on:
        // move it onto that monitor first (WPF rescales it there if the DPI differs), then place it from its new size. Again after a
        // later DPI change (dragging is the user's business - only the first one after we place it counts).
        public static void Place(Window w, PxRect monitor, Func<int, int, double, PxPoint> where)
        {
            if (w == null || Snap.On) return;
            var h = new WindowInteropHelper(w).EnsureHandle(); if (h == IntPtr.Zero) return;
            try
            {
                Native.RECT r; if (!GetWindowRect(h, out r)) return;
                if (!monitor.Contains((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2))   // not on that monitor yet: go there first (no flicker when it already is)
                {
                    SetWindowPos(h, IntPtr.Zero, monitor.X + monitor.W / 4, monitor.Y + monitor.H / 4, 0, 0, NoSize | NoZOrder | NoActivate);
                    w.UpdateLayout();
                    if (!GetWindowRect(h, out r)) return;
                }
                var dpi = GetDpiForWindow(h); var scale = ScaleOf(dpi == 0 ? Native.GetDpiForSystem() : dpi);
                var p = where(r.Right - r.Left, r.Bottom - r.Top, scale);
                SetWindowPos(h, IntPtr.Zero, p.X, p.Y, 0, 0, NoSize | NoZOrder | NoActivate);
            }
            catch { }
        }
        // the same, and once more after the window's size settles (SizeToContent) or its DPI changes - for the first few seconds
        // after it opens, so a window you drag to another monitor yourself stays there. always = for as long as it's open (the
        // flyout: it can't be dragged, and it grows from the tray corner when its content changes).
        public static void Keep(Window w, Func<PxRect> monitor, Func<int, int, double, PxPoint> where) { Keep(w, monitor, where, false); }
        public static void Keep(Window w, Func<PxRect> monitor, Func<int, int, double, PxPoint> where, bool always)
        {
            if (w == null || Snap.On) return;
            var until = DateTime.UtcNow.AddSeconds(4); w.Loaded += (s, e) => until = DateTime.UtcNow.AddSeconds(3);
            Action again = () => { if (always || DateTime.UtcNow < until) Place(w, monitor(), where); };
            w.DpiChanged += (s, e) => w.Dispatcher.BeginInvoke(again);
            w.SizeChanged += (s, e) => again();
        }
    }
}
