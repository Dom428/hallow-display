// Hallow Display - the real top-level windows (for layouts). Titles are read only to hash them (SHA-1, 12 hex digits) so two
// windows of one program can be told apart next time; the title itself is dropped right away.
// Placement uses SetWindowPlacement with WPF_ASYNCWINDOWPLACEMENT, so a hung program can't hang Hallow Display.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace HallowDisplay
{
    public class RealWindows : IWindowSystem
    {
        public bool Real { get { return true; } }
        readonly bool elevated;
        readonly int self = Process.GetCurrentProcess().Id;
        public Func<int, bool> IsGamePid = pid => false;
        readonly Dictionary<int, string> names = new Dictionary<int, string>();
        public RealWindows() { try { elevated = Native.IsElevated(Native.GetCurrentProcess()); } catch { } }
        public bool WeAreElevated { get { return elevated; } }
        static readonly HashSet<string> ShellClasses = new HashSet<string>(StringComparer.Ordinal) { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow" };

        public List<WinRec> List()
        {
            var list = new List<WinRec>();
            var mons = new List<PxRect>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) => { mons.Add(r.Px); return true; }, IntPtr.Zero);
            var primaryWork = PrimaryWorkOffset();
            Native.EnumWindows((h, l) =>
            {
                try
                {
                    if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return true;   // GW_OWNER: dialogs move with their owner
                    var cls = new StringBuilder(256); Native.GetClassName(h, cls, cls.Capacity);
                    if (ShellClasses.Contains(cls.ToString())) return true;
                    var title = new StringBuilder(512); Native.GetWindowText(h, title, title.Capacity);
                    if (title.Length == 0) return true;
                    int ex = Native.GetWindowLong(h, -20), style = Native.GetWindowLong(h, -16);
                    uint pid; Native.GetWindowThreadProcessId(h, out pid);
                    Native.RECT rr; Native.GetWindowRect(h, out rr);
                    var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT)) };
                    Native.GetWindowPlacement(h, ref wp);
                    var normal = wp.rcNormalPosition.Px;
                    if ((ex & 0x80) == 0) normal = new PxRect(normal.X + primaryWork.X, normal.Y + primaryWork.Y, normal.W, normal.H);   // workspace -> screen
                    int cloaked = 0; Native.DwmGetWindowAttribute(h, 14, out cloaked, 4);
                    var rect = rr.Px;
                    bool caption = (style & 0x00C00000) == 0x00C00000;
                    bool full = !caption && mons.Any(m => rect.X <= m.X && rect.Y <= m.Y && rect.Right >= m.Right && rect.Bottom >= m.Bottom);
                    var el = (int)pid == self ? false : Native.ProcessElevated((int)pid);
                    list.Add(new WinRec
                    {
                        Handle = h, Pid = (int)pid, Process = Name((int)pid), Class = cls.ToString(), TitleHash = Layouts.TitleHash(title.ToString()),
                        Rect = rect, Normal = normal, Minimized = Native.IsIconic(h), Maximized = Native.IsZoomed(h), Fullscreen = full,
                        Elevated = !elevated && el != false, Cloaked = cloaked != 0, Own = (int)pid == self,
                        Tool = (ex & 0x80) != 0 && (ex & 0x40000) == 0, Game = IsGamePid((int)pid),
                    });
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }
        string Name(int pid)
        {
            string n; if (names.TryGetValue(pid, out n)) return n;
            var p = Native.ExePath(pid);
            n = p != null ? Path.GetFileNameWithoutExtension(p).ToLowerInvariant() : "pid" + pid;
            if (names.Count > 400) names.Clear();
            names[pid] = n; return n;
        }
        static PxRect PrimaryWorkOffset()
        {
            PxRect off = new PxRect();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) =>
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (Native.GetMonitorInfo(h, ref mi) && (mi.dwFlags & 1) != 0) off = new PxRect(mi.rcWork.Left - mi.rcMonitor.Left, mi.rcWork.Top - mi.rcMonitor.Top, 0, 0);
                return true;
            }, IntPtr.Zero);
            return off;
        }

        public bool Place(WinRec w, PxRect normal, bool maximize, out string error)
        {
            error = null;
            if (!Native.IsWindow(w.Handle)) { error = "gone"; return false; }
            var off = PrimaryWorkOffset();
            var ex = Native.GetWindowLong(w.Handle, -20);
            var r = (ex & 0x80) == 0 ? new PxRect(normal.X - off.X, normal.Y - off.Y, normal.W, normal.H) : normal;
            var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT)), flags = 4,   // WPF_ASYNCWINDOWPLACEMENT
                showCmd = maximize ? 3 : 4, rcNormalPosition = Native.RECT.From(r) };                                   // SW_SHOWMAXIMIZED / SW_SHOWNOACTIVATE
            if (Native.SetWindowPlacement(w.Handle, ref wp)) return true;
            var code = Marshal.GetLastWin32Error();
            error = code == 5 ? "access denied" : "error " + code;
            return false;
        }
    }
}
