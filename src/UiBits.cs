// Hallow Display - small windows and helpers: the 15-second "Keep these display settings?" dialog, the black overlay for
// "Only this screen", a one-line text prompt, and the mouse-wheel-over-the-tray-icon helper.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace HallowDisplay
{
    // Like Windows' own: the change is already on screen; Keep saves it, Go back (or no answer in 15 seconds, or closing) undoes it.
    public class ConfirmDialog : Window
    {
        public Action<bool> Decided;
        int left; bool done;
        readonly TextBlock countdown = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        public ConfirmDialog(string what, int seconds)
        {
            left = seconds;
            Title = "Hallow Display - keep these display settings?"; Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual; ShowInTaskbar = true;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var ic = Icons.Make("display", 18, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); head.Children.Add(ic);
            head.Children.Add(new TextBlock { Text = "Keep these display settings?", FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(head);
            sp.Children.Add(new TextBlock { Text = what ?? "", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Text") });
            countdown.Foreground = Ui.Res("Muted"); sp.Children.Add(countdown);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var keep = new Button { Content = "Keep changes", Style = Ui.St("Accent"), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 0) };
            keep.Click += (s, e) => Finish(true);
            var back = new Button { Content = "Go back", Style = Ui.St("Btn"), Padding = new Thickness(16, 8, 16, 8), IsDefault = true, IsCancel = true };
            back.Click += (s, e) => Finish(false);
            row.Children.Add(keep); row.Children.Add(back); sp.Children.Add(row);
            Content = sp;
            ShowLeft(left);
            tick.Tick += (s, e) => { left--; ShowLeft(left); if (left <= 0) Finish(false); };
            if (!Snap.On) { Loaded += (s, e) => tick.Start(); back.Loaded += (s, e) => back.Focus(); }
            Closing += (s, e) => { if (!done && !Snap.On) Finish(false); };
        }
        void ShowLeft(int s) { countdown.Text = "If you can't see this properly, do nothing: the previous settings come back in " + s + (s == 1 ? " second." : " seconds."); }
        void Finish(bool keep)
        {
            if (done) return; done = true; tick.Stop();
            var d = Decided; Decided = null;
            if (d != null) d(keep);
            try { Close(); } catch { }
        }
        // centred on the monitor that changed (pixels -> WPF units at the system DPI)
        public void PlaceOn(Monitor m)
        {
            double k = 96.0 / Math.Max(96, Native.GetDpiForSystem());
            var b = m.Bounds; Left = (b.X + b.W / 2) * k - Width / 2; Top = (b.Y + b.H / 2) * k - 120;
        }
    }

    // 1.1: "Switch to HDMI 2?" - asked before every input switch, because the screen goes away (Cancel is the default)
    public class InputConfirm : Window
    {
        public InputConfirm(string monitor, string from, string to)
        {
            Title = "Hallow Display - switch input?"; Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            var ic = Icons.Make("triangle-exclamation", 18, Pal.B("#FFB060")); ic.Margin = new Thickness(0, 0, 10, 0); head.Children.Add(ic);
            head.Children.Add(new TextBlock { Text = "Switch " + monitor + " to " + to + "?", FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 390 });
            sp.Children.Add(head);
            sp.Children.Add(new TextBlock { Text = "This screen goes away" + (from != null ? " (it's on " + from + " now)" : "") + ": it shows " + to + " - or \"no signal\" if nothing is plugged in there. Hallow Display can't switch it back, because the PC no longer reaches it: use the monitor's own buttons. Windows may move your windows to the other screens.", TextWrapping = TextWrapping.Wrap });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var yes = new Button { Content = "Switch to " + to, Style = Ui.St("Accent"), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 0) };
            yes.Click += (s, e) => { DialogResult = true; };
            var no = new Button { Content = "Cancel", Style = Ui.St("Btn"), Padding = new Thickness(16, 8, 16, 8), IsDefault = true, IsCancel = true };
            row.Children.Add(yes); row.Children.Add(no); sp.Children.Add(row);
            Content = sp;
            if (!Snap.On) no.Loaded += (s, e) => no.Focus();
        }
        public static bool Ask(Window owner, string monitor, string from, string to)
        {
            var d = new InputConfirm(monitor, from, to); if (owner != null && owner.IsVisible) d.Owner = owner; else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return d.ShowDialog() == true;
        }
    }

    // a black window over one monitor; never takes focus; double-click it to bring the screens back
    public class Blackout : Window
    {
        readonly PxRect px;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        public Blackout(Monitor m, Action off)
        {
            px = m.Bounds;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false; Background = Brushes.Black;
            Title = "Hallow Display - only one screen";
            Content = new TextBlock { Text = "Only one screen is on.  Double-click here to bring this one back.", Foreground = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x30)), FontFamily = new FontFamily("Segoe UI"), FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 40) };
            WinFlags.NoActivate(this, false);
            SourceInitialized += (s, e) => Place();
            Loaded += (s, e) => Place();
            MouseDoubleClick += (s, e) => { if (off != null) off(); };
        }
        void Place() { var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero) SetWindowPos(h, new IntPtr(-1), px.X, px.Y, px.W, px.H, 0x0010 | 0x0040); }   // HWND_TOPMOST, SWP_NOACTIVATE | SWP_SHOWWINDOW
    }

    // "Name this layout" / "Rename this monitor"
    public class Prompt : Window
    {
        public string Value;
        public Prompt(string title, string label, string start)
        {
            Title = title; Width = 420; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Ui.Prepare(this);
            var sp = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            sp.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            var box = new TextBox { Style = Ui.St("Field"), Text = start ?? "" }; sp.Children.Add(box);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = "Save", Style = Ui.St("Accent"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            ok.Click += (s, e) => { Value = box.Text; DialogResult = true; };
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), IsCancel = true };
            row.Children.Add(ok); row.Children.Add(cancel); sp.Children.Add(row);
            Content = sp;
            Loaded += (s, e) => { box.Focus(); box.SelectAll(); };
        }
        public static string Ask(Window owner, string title, string label, string start)
        {
            var p = new Prompt(title, label, start); if (owner != null && owner.IsVisible) p.Owner = owner;
            return p.ShowDialog() == true ? p.Value : null;
        }
    }

    // Scrolling over the tray icon: Windows doesn't send wheel messages to tray icons, so while (and only while) the pointer is
    // over our icon a low-level mouse hook watches the wheel. Off over a full-screen game, when Hub hosts the icon, or when switched off.
    public class TrayWheel : IDisposable
    {
        readonly Action<int> wheel; readonly Func<bool> allowed;
        readonly IntPtr iconWnd; readonly uint iconId;
        readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        readonly Native.HookProc proc;
        IntPtr hook; Native.RECT rect; DateTime rectAt = DateTime.MinValue; bool haveRect;
        public TrayWheel(WF.NotifyIcon icon, Action<int> onWheel, Func<bool> isAllowed)
        {
            wheel = onWheel; allowed = isAllowed; proc = Hook;
            try
            {
                var wf = typeof(WF.NotifyIcon).GetField("window", BindingFlags.NonPublic | BindingFlags.Instance);
                var idf = typeof(WF.NotifyIcon).GetField("id", BindingFlags.NonPublic | BindingFlags.Instance);
                var nw = wf == null ? null : wf.GetValue(icon) as WF.NativeWindow;
                if (nw != null && idf != null) { iconWnd = nw.Handle; iconId = (uint)(int)idf.GetValue(icon); }
            }
            catch { }
            if (iconWnd == IntPtr.Zero) return;   // couldn't find the icon: no wheel, nothing else changes
            poll.Tick += (s, e) => Check(); poll.Start();
        }
        void Check()
        {
            if (!allowed()) { Unhook(); return; }
            if ((DateTime.UtcNow - rectAt).TotalSeconds > 2)
            {
                var id = new Native.NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONIDENTIFIER)), hWnd = iconWnd, uID = iconId };
                haveRect = Native.Shell_NotifyIconGetRect(ref id, out rect) == 0; rectAt = DateTime.UtcNow;
            }
            Native.POINT p; Native.GetCursorPos(out p);
            if (haveRect && Inside(p)) { if (hook == IntPtr.Zero) hook = Native.SetWindowsHookEx(14, proc, Native.GetModuleHandle(null), 0); }   // WH_MOUSE_LL
            else Unhook();
        }
        bool Inside(Native.POINT p) { return p.X >= rect.Left && p.X < rect.Right && p.Y >= rect.Top && p.Y < rect.Bottom; }
        IntPtr Hook(int code, IntPtr wp, IntPtr lp)
        {
            if (code >= 0 && wp.ToInt32() == 0x020A)
            {
                var m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lp, typeof(Native.MSLLHOOKSTRUCT));
                if (Inside(m.pt)) { int delta = (short)((m.mouseData >> 16) & 0xFFFF); Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => wheel(delta))); return new IntPtr(1); }
            }
            return Native.CallNextHookEx(hook, code, wp, lp);
        }
        void Unhook() { if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
        public void Dispose() { poll.Stop(); Unhook(); }
    }
}
