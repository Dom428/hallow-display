// Hallow Display - the tray flyout (1.6: and each monitor's listed inputs - picking one asks first, see InputSwitch.cs): one brightness slider per monitor (named from its EDID, "(left)" etc. when names repeat),
// an "All monitors" slider, and quick buttons. Monitors without DDC/CI are greyed with the reason. Sliders only ask for a value -
// the throttle in Ddc.cs decides when it goes over the cable (never more than one write per 150 ms per monitor).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowDisplay
{
    public class Flyout : Window
    {
        readonly Controller c;
        readonly Dictionary<string, Slider> sliders = new Dictionary<string, Slider>();
        readonly Dictionary<string, TextBlock> values = new Dictionary<string, TextBlock>();
        Slider all; TextBlock allValue; bool updating, closing;
        public const double W = 384;

        public Flyout(Controller controller)
        {
            c = controller;
            Title = "Hallow Display"; Width = W; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Topmost = true; ShowInTaskbar = false; Background = Brushes.Transparent; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5; Foreground = Ui.Res("Text");
            Content = Build();
            Deactivated += (s, e) => CloseQuietly();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) CloseQuietly(); };
        }
        public void CloseQuietly() { if (closing || Snap.On) return; closing = true; try { Close(); } catch { } }
        public void Rebuild() { Content = Build(); }

        public void ShowNearTray()
        {
            Show(); UpdateLayout();
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 12; Top = wa.Bottom - ActualHeight - 12;
            // 1.7: in real pixels next to the tray, at the DPI of the monitor the taskbar is on (and again when it grows or changes DPI)
            var work = Dpi.TrayWork(); Func<int, int, double, PxPoint> at = (w, h, k) => Dpi.Corner(work, w, h, Dpi.Px(12, k));
            Dpi.Place(this, work, at); Dpi.Keep(this, () => work, at, true);
            Activate();
        }

        FrameworkElement Build()
        {
            sliders.Clear(); values.Clear();
            var sp = new StackPanel();
            // header
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var open = Ui.IconBtn("Open", "Open Hallow Display (modes, game profiles, layouts, night mode)", () => { CloseQuietly(); c.OpenMain(null); });
            DockPanel.SetDock(open, Dock.Right); head.Children.Add(open);
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new TextBlock { Text = "HALLOW", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Accent.Brush });
            title.Children.Add(new TextBlock { Text = " DISPLAY", FontSize = 15 });
            head.Children.Add(title);
            sp.Children.Add(head);
            if (c.Engine.ActiveGame != null)
                sp.Children.Add(Chip("gamepad", c.Engine.ActiveName + " profile is on - everything goes back when it closes"));
            if (c.Engine.TrialRunning)
                sp.Children.Add(Chip("stopwatch", "Waiting for Keep or Go back"));

            foreach (var m in c.Physical) sp.Children.Add(Row(m));
            var can = c.Physical.Where(m => m.CanBrightness).ToList();
            if (can.Count >= 2)
            {
                sp.Children.Add(new Border { Height = 4 });   // 1.3: space, not a rule
                var top = new DockPanel();
                allValue = new TextBlock { FontWeight = FontWeights.SemiBold, Width = 40, TextAlignment = TextAlignment.Right };
                DockPanel.SetDock(allValue, Dock.Right); top.Children.Add(allValue);
                top.Children.Add(Icons.WithText("sun", "All monitors", 13, Ui.Res("Muted")));
                sp.Children.Add(top);
                all = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Foreground = Accent.FillBrush, Margin = new Thickness(0, 6, 0, 10), ToolTip = "Every monitor to the same level" };
                System.Windows.Automation.AutomationProperties.SetName(all, "All monitors brightness");
                all.ValueChanged += (s, e) => { if (updating) return; var v = (int)Math.Round(all.Value); c.SetAll(v); Refresh(); };
                Wheel(all);
                sp.Children.Add(all);
            }
            // 1.1: presets (every monitor at once, with a fade) and the sun schedule's state
            if (can.Count > 0)
            {
                var pre = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
                foreach (var p in c.S.Presets)
                {
                    var pp = p;
                    var b = new ToggleButton { Content = p.Name, Style = Ui.St("Pill"), IsChecked = p.Id == c.S.LastPreset, Margin = new Thickness(0, 0, 6, 6), ToolTip = p.Name + ": " + p.Summary() };
                    b.Click += (s, e) => { c.ApplyPreset(pp, null, null); Rebuild(); };
                    pre.Children.Add(b);
                }
                sp.Children.Add(pre);
                if (c.S.AutoBrightness)
                {
                    var at = Ui.Small("Follows the sun: " + c.AutoText().Replace("Now ", "now ")); at.Margin = new Thickness(0, 0, 0, 6); sp.Children.Add(at);
                }
            }
            // footer
            var foot = new WrapPanel { Margin = new Thickness(-4, 6, 0, 0) };
            var night = new ToggleButton { Content = "Night mode", Style = Ui.St("Pill"), IsChecked = c.NightWanted, Margin = new Thickness(0, 0, 6, 6), ToolTip = "A warm tint on your monitors (Night mode page: warmth and schedule)" };
            night.Click += (s, e) => { c.ToggleNight(); night.IsChecked = c.NightWanted; };
            foot.Children.Add(night);
            var save = Ui.Ghost("Save layout", "Remember where every window is for this monitor setup", () => { c.SaveLayout(null); Note(c.LastLayoutResult); });
            save.Margin = new Thickness(0, 0, 6, 6); foot.Children.Add(save);
            var rest = Ui.Ghost("Put windows back", "Move windows back to where they were saved for this setup", () => { c.RestoreAuto(false); Note(c.LastLayoutResult); });
            rest.Margin = new Thickness(0, 0, 6, 6); rest.IsEnabled = c.Layouts.Auto(c.SetupKey) != null; foot.Children.Add(rest);
            sp.Children.Add(foot);
            note = Ui.Small(""); note.Visibility = Visibility.Collapsed; sp.Children.Add(note);
            Refresh();
            return new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 16, 18, 12), Child = sp };
        }
        TextBlock note;
        void Note(string t) { note.Text = t ?? ""; note.Visibility = string.IsNullOrEmpty(t) ? Visibility.Collapsed : Visibility.Visible; }

        FrameworkElement Chip(string icon, string text)
        {
            var b = new Border { Background = Pal.Tint(40, Accent.Hex), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 10) };
            var w = Icons.WithText(icon, text, 12, Accent.Brush); var tb = (TextBlock)((StackPanel)w).Children[1]; tb.TextWrapping = TextWrapping.Wrap; tb.FontSize = 11.5; tb.MaxWidth = W - 80;
            b.Child = w; return b;
        }

        FrameworkElement Row(Monitor m)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var top = new DockPanel();
            var val = new TextBlock { FontWeight = FontWeights.SemiBold, Width = 40, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(val, Dock.Right); top.Children.Add(val); values[m.Id] = val;
            if (c.Mons.Count > 1 && m.CloneOf == null)
            {
                var only = Ui.IconBtn("Only this screen", "Only " + m.Short + " stays on - the others go black (double-click one to bring it back)", () => { CloseQuietly(); c.ToggleOnly(m); });
                only.Padding = new Thickness(6, 4, 6, 4); only.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(only, Dock.Right); top.Children.Add(only);
            }
            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = Icons.Make(m.CloneOf != null ? "layer-group" : m.Internal ? "display" : m.Connection == "HDMI" && !m.CanBrightness ? "tv" : "display", 13, Ui.Res("Muted"));   // 1.3: the accent stays for the sliders
            ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; name.Children.Add(ic);
            name.Children.Add(new TextBlock { Text = m.Short, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 220, VerticalAlignment = VerticalAlignment.Center });
            if (m.Primary) name.Children.Add(new TextBlock { Text = "  main", FontSize = 11, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            top.Children.Add(name);
            sp.Children.Add(top);
            var sl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Foreground = Accent.FillBrush, Margin = new Thickness(0, 6, 0, 0), IsEnabled = m.CanBrightness };
            System.Windows.Automation.AutomationProperties.SetName(sl, m.Short + " brightness");
            if (m.CanBrightness)
            {
                sl.ToolTip = m.Via == "wmi" ? "Brightness (Windows' own control for this panel)" : "Brightness over DDC/CI";
                sl.ValueChanged += (s, e) => { if (updating) return; c.SetBrightness(m, (int)Math.Round(sl.Value)); Refresh(); };
                Wheel(sl);
                sliders[m.Id] = sl;
                sp.Children.Add(sl);
            }
            else
            {
                sl.Opacity = 0.35; sl.Value = 0; sp.Children.Add(sl);
                var why = Ui.Small(!m.Probed ? "Asking the monitor..." : m.NoBrightnessReason ?? "No brightness control.");
                why.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(why);
            }
            var inputs = InputRow(m); if (inputs != null) sp.Children.Add(inputs);
            return sp;
        }
        // 1.6: the monitor's inputs (only the ones it lists) - picking another one asks first, on a screen that stays on
        FrameworkElement InputRow(Monitor m)
        {
            if (!m.CanInput) return null;
            var list = Vcp.Inputs(m.Vcp); if (list.Count < 2 && !(list.Count == 1 && list[0].Key != m.Input)) return null;
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var lab = new TextBlock { Text = "Input", FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(21, 5, 10, 0) };   // under the name (past the icon)
            DockPanel.SetDock(lab, Dock.Left); d.Children.Add(lab);
            var wp = new WrapPanel();
            foreach (var i in list)
            {
                var ii = i; var now = i.Key == m.Input;
                var b = new ToggleButton { Content = new TextBlock { Text = i.Value }, Style = Ui.St("Pill"), IsChecked = now, FontSize = 11.5, Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(0, 0, 6, 4),
                    ToolTip = now ? m.Short + " is on " + i.Value + " now" : "Switch " + m.Short + " to " + i.Value + " - asks first, because this screen goes away" };
                System.Windows.Automation.AutomationProperties.SetName(b, m.Short + " input " + i.Value);
                b.Click += (s, e) =>
                {
                    b.IsChecked = now;   // nothing changes until you say yes
                    if (now) return;
                    CloseQuietly();
                    var err = c.AskSwitchInput(null, m, ii.Key); if (err != null) c.Flash("triangle-exclamation", err, 3);
                };
                wp.Children.Add(b);
            }
            d.Children.Add(wp);
            return d;
        }
        void Wheel(Slider sl) { sl.PreviewMouseWheel += (s, e) => { sl.Value = Math.Max(0, Math.Min(100, Math.Round(sl.Value) + (e.Delta > 0 ? 2 : -2))); e.Handled = true; }; }

        // values only (after a hotkey, the wheel or the pipe)
        public void Refresh()
        {
            updating = true;
            try
            {
                foreach (var m in c.Physical)
                {
                    TextBlock v; if (values.TryGetValue(m.Id, out v)) v.Text = m.CanBrightness && m.Brightness >= 0 ? m.Brightness + "%" : "-";
                    Slider s; if (sliders.TryGetValue(m.Id, out s) && !s.IsMouseCaptureWithin && m.Brightness >= 0) s.Value = m.Brightness;
                }
                if (all != null) { var a = c.AllLevel; allValue.Text = a >= 0 ? a + "%" : "-"; if (!all.IsMouseCaptureWithin && a >= 0) all.Value = a; }
            }
            finally { updating = false; }
        }
    }
}
