// Hallow Display 1.2 - colour temperature per monitor (warm / neutral / cool or your own kelvin) on the same gamma ramp as night mode:
// the ramp is the monitor's own ramp x the colour temperature x the night tint, so both work together and the calibration curve stays.
// And the brightness OSD: a small indicator near the tray on the main monitor when brightness changes by hotkey, scroll or preset -
// never over a full-screen game, never takes focus, clicks go through it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace HallowDisplay
{
    public static class ColourTemp
    {
        public const int Warm = 5000, Neutral = 6500, Cool = 7500, Min = 3000, Max = 9300;
        public static readonly string[] Names = { "warm", "neutral", "cool" };
        public static int Clamp(int k) { return k <= 0 ? Neutral : Math.Max(Min, Math.Min(Max, (int)Math.Round(k / 50.0) * 50)); }
        // "warm" / "neutral" / "cool" / "5600" / "5600k" -> kelvin; 0 = not understood
        public static int Parse(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant().TrimEnd('k').Trim();
            if (s == "warm") return Warm; if (s == "neutral" || s == "normal" || s == "off") return Neutral; if (s == "cool" || s == "cold") return Cool;
            int k; return int.TryParse(s, out k) && k >= Min && k <= Max ? Clamp(k) : 0;
        }
        public static string Name(int k) { return k == Warm ? "Warm" : k == Neutral || k <= 0 ? "Neutral" : k == Cool ? "Cool" : "Custom"; }
        public static string Text(int k) { k = k <= 0 ? Neutral : k; var n = Name(k); return n == "Custom" ? k + " K" : n + " (" + k + " K)"; }

        // R, G, B multipliers: the colour temperature (6500 K = 1, 1, 1; warmer cuts blue, cooler cuts red) times the night tint
        public static double[] Mult(int kelvin, int nightKelvin, double nightStrength)
        {
            var t = NightMath.Rgb(kelvin <= 0 ? Neutral : kelvin);
            var n = nightStrength > 0 ? NightMath.Rgb(NightMath.Effective(nightKelvin, nightStrength)) : new[] { 1.0, 1.0, 1.0 };
            return new[] { t[0] * n[0], t[1] * n[1], t[2] * n[2] };
        }
        public static bool IsNeutral(double[] m) { return m.All(x => Math.Abs(1 - x) < 0.002); }
        // the ramp at a strength (1 = all of it, 0.25 = a quarter of the way from normal) on top of the monitor's own ramp
        public static ushort[] Ramp(double[] mult, double strength, ushort[] based)
        {
            var b = based != null && based.Length == 768 ? based : NightMath.Identity();
            var r = new ushort[768];
            for (int c = 0; c < 3; c++)
            {
                var k = 1 - (1 - mult[c]) * Math.Max(0, Math.Min(1, strength));
                for (int i = 0; i < 256; i++) r[c * 256 + i] = (ushort)Math.Max(0, Math.Min(65535, Math.Round(b[c * 256 + i] * k)));
                for (int i = 1; i < 256; i++) if (r[c * 256 + i] < r[c * 256 + i - 1]) r[c * 256 + i] = r[c * 256 + i - 1];
            }
            return r;
        }
        // like NightMath.Apply: the full ramp, then weaker ones until Windows takes it; the strength that worked, 0 = none
        public static double Apply(Func<ushort[], bool> set, double[] mult, ushort[] based)
        {
            foreach (var s in NightMath.Steps) { try { if (set(Ramp(mult, s, based))) return s; } catch { } }
            return 0;
        }
    }

    // ---- what the OSD shows: one bar for all monitors when they're at the same level, else a row per monitor (at most four)
    public class OsdLine { public string Name; public int Level; }
    public static class OsdModel
    {
        public static List<OsdLine> Lines(IEnumerable<Monitor> mons, Func<Monitor, int> level)
        {
            var l = mons.Where(m => m.CanBrightness).Select(m => new OsdLine { Name = m.Short, Level = Math.Max(0, Math.Min(100, level(m))) }).ToList();
            if (l.Count == 0) return l;
            if (l.Count == 1 || l.All(x => x.Level == l[0].Level)) return new List<OsdLine> { new OsdLine { Name = l.Count == 1 ? l[0].Name : "All monitors", Level = l[0].Level } };
            return l.Take(4).ToList();
        }
        // where it goes: bottom-right of the main monitor's work area (next to the tray), in WPF units
        public static Point Place(Rect workArea, Size size, double margin) { return new Point(workArea.Right - size.Width - margin, workArea.Bottom - size.Height - margin); }
    }

    public class BrightnessOsd : Window
    {
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock title = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly DispatcherTimer hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        public const double W = 260;
        public BrightnessOsd()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = W; FontFamily = new FontFamily("Segoe UI"); FontSize = 12; Title = "Hallow Display - brightness";
            Foreground = Ui.Res("Text"); WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; Focusable = false; IsHitTestVisible = false;
            WinFlags.NoActivate(this, true);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var ic = Icons.Make("sun", 14, Accent.Brush); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ic);
            head.Children.Add(title);
            var sp = new StackPanel(); sp.Children.Add(head); sp.Children.Add(rows);
            Content = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12), Child = sp, Margin = new Thickness(6),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.35 } };
            hide.Tick += (s, e) => { hide.Stop(); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)); a.Completed += (o, x) => { if (Opacity == 0) Hide(); }; BeginAnimation(OpacityProperty, a); };
        }
        public void Set(string heading, List<OsdLine> lines)
        {
            title.Text = heading; rows.Children.Clear();
            foreach (var l in lines)
            {
                var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = lines.Count > 1 ? new GridLength(92) : new GridLength(0) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                if (lines.Count > 1) { var n = new TextBlock { Text = l.Name, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; g.Children.Add(n); }
                var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.Res("Line"), VerticalAlignment = VerticalAlignment.Center };
                var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Accent.FillBrush, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                var bar = new Grid(); bar.Children.Add(track); bar.Children.Add(fill);
                bar.SizeChanged += (s, e) => fill.Width = Math.Max(0, bar.ActualWidth * l.Level / 100.0);
                fill.Width = (W - 28 - 12 - 42 - (lines.Count > 1 ? 92 : 0)) * l.Level / 100.0;
                Grid.SetColumn(bar, 1); g.Children.Add(bar);
                var v = new TextBlock { Text = l.Level + "%", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(v, 2); g.Children.Add(v);
                rows.Children.Add(g);
            }
        }
        public void Pop(string heading, List<OsdLine> lines)
        {
            Set(heading, lines);
            BeginAnimation(OpacityProperty, null); Opacity = 1;
            if (!IsVisible) Show();
            UpdateLayout();
            var p = OsdModel.Place(SystemParameters.WorkArea, new Size(ActualWidth, ActualHeight), 8);
            Left = p.X; Top = p.Y;
            var work = Dpi.TrayWork(); Dpi.Place(this, work, (w, h, k) => Dpi.Corner(work, w, h, Dpi.Px(8, k)));   // 1.7: real pixels, that monitor's DPI
            hide.Stop(); hide.Start();
        }
    }
}
