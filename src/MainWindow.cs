// Hallow Display - the main window: Monitors (brightness, contrast, resolution / refresh / HDR with the 15-second test),
// Game profiles, Layouts, Night mode (and Only this screen; 1.4: colour profiles), HDR (1.4), Settings (hotkeys, look, about).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowDisplay
{
    public class MainWindow : Window
    {
        readonly Controller c;
        public string Page = "monitors";
        static readonly string[] Pages = { "monitors", "brightness", "games", "layouts", "night", "hdr", "settings" };
        static readonly string[] PageNames = { "Monitors", "Brightness", "Game profiles", "Layouts", "Night & colour", "HDR", "Settings" };
        public static string[] PageIds { get { return Pages.ToArray(); } }
        readonly Dictionary<string, Slider> bright = new Dictionary<string, Slider>();
        readonly Dictionary<string, TextBlock> brightVal = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, TextBox> keyBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, TextBlock> keyNotes = new Dictionary<string, TextBlock>();
        ContentControl body; StackPanel tabs; ToggleButton gear; TextBlock updateLine, brandName; DockPanel statusBar; ScrollViewer scroller;
        readonly Dictionary<string, FrameworkElement> monCards = new Dictionary<string, FrameworkElement>();
        bool closingForReal, updating;

        public MainWindow(Controller controller)
        {
            c = controller;
            Title = "Hallow Display"; Width = 940; Height = 760; MinWidth = 760; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            Content = Build();
            Closing += (s, e) => { if (!closingForReal && !Snap.On) { e.Cancel = true; Hide(); } };
        }
        public void Rebuild() { Background = Ui.Res("Bg"); Foreground = Ui.Res("Text"); Content = Build(); Refresh(); }
        public void CloseForReal() { closingForReal = true; Close(); }
        public void Go(string page) { if (Pages.Contains(page)) Page = page; Refresh(); }

        // 1.3: the Hallow Hub shell - text tabs with the accent underline along the top, a More menu and Settings on the right,
        // the page under them and a slim status line at the bottom
        FrameworkElement Build()
        {
            var root = new DockPanel { LastChildFill = true };
            var bar = new Grid { Height = 52 };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bar.ColumnDefinitions.Add(new ColumnDefinition()); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Hallow Display " + Program.Version };
            var logo = Program.AppIcon(); if (logo != null) brand.Children.Add(new Image { Source = logo, Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            brandName = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 15.5 };
            brandName.Inlines.Add(new System.Windows.Documents.Run("HALLOW") { FontWeight = FontWeights.Bold, Foreground = Accent.Brush });
            brandName.Inlines.Add(new System.Windows.Documents.Run(" DISPLAY") { FontWeight = FontWeights.Normal });
            brand.Children.Add(brandName);
            Put(bar, brand, 0);
            tabs = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < Pages.Length; i++)
            {
                var id = Pages[i]; if (id == "settings") continue;
                var b = new SwitchToggle { Content = PageNames[i].ToUpperInvariant(), Style = Ui.St("Tab"), Tag = id };
                System.Windows.Automation.AutomationProperties.SetName(b, PageNames[i]);
                b.Click += (s, e) => { Page = id; Refresh(); };
                tabs.Children.Add(b);
            }
            Put(bar, tabs, 1);
            var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            var more = new Button { Content = "\u22EF", Style = Ui.St("Ghost"), FontSize = 15, Padding = new Thickness(10, 2, 10, 4), ToolTip = "More", Margin = new Thickness(0, 0, 2, 0) };
            System.Windows.Automation.AutomationProperties.SetName(more, "More");
            more.Click += (s, e) => { var m = MoreMenu(); m.PlacementTarget = more; m.Placement = PlacementMode.Bottom; m.IsOpen = true; };
            right.Children.Add(more);
            gear = new SwitchToggle { Content = "Settings", Tag = "icon", Style = Ui.St("Ghost"), Padding = new Thickness(9, 8, 9, 8), ToolTip = "Settings" };
            gear.Click += (s, e) => { Page = Page == "settings" ? "monitors" : "settings"; Refresh(); };
            right.Children.Add(gear);
            Put(bar, right, 2);
            var top = new Border { Background = Ui.Res("Bg"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Child = bar };
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

            statusBar = new DockPanel { Margin = new Thickness(20, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center };
            var foot = new Border { Background = Ui.Res("Panel"), Height = 30, Child = statusBar };
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            body = new ContentControl();
            scroller = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            root.Children.Add(scroller);
            // narrow windows: the name folds away first (the icon stays), so the tabs never clip
            root.SizeChanged += (s, e) => brandName.Visibility = e.NewSize.Width < 880 ? Visibility.Collapsed : Visibility.Visible;
            return root;
        }
        // rare actions: every one is also on its page
        ContextMenu MoreMenu()
        {
            var m = new ContextMenu();
            Action<string, string, Action> add = (text, icon, act) =>
            {
                var mi = new MenuItem { Header = text, Icon = Icons.Make(icon, 13, Ui.Res("Muted")) };
                mi.Click += (s, e) => act(); m.Items.Add(mi);
            };
            add("Save layout now", "floppy-disk", () => { c.SaveLayout(null); Refresh(); });
            add("Put windows back", "window-restore", () => { c.RestoreAuto(false); Refresh(); });
            add(c.NightWanted ? "Night mode off" : "Night mode on", "moon", () => { c.ToggleNight(); Refresh(); });
            if (c.Engine.ActiveGame != null) add("Stop the game profile now", "rotate-left", () => { c.RestoreProfileNow(); Refresh(); });
            m.Items.Add(new Separator { Margin = new Thickness(6, 4, 6, 4), Background = Ui.Res("Line") });
            add("Check for updates", "arrows-rotate", () => { if (c.HasUpdate) c.InstallUpdate(this); else { c.CheckForUpdate(true); Page = "settings"; Refresh(); } });
            add("Crash reports", "folder-open", () => { try { Directory.CreateDirectory(Crash.Dir); Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { } });
            add("Quit Hallow Display", "power-off", () => c.Quit());
            return m;
        }
        // the slim line at the bottom: what's going on in the background (a 15-second test, a game profile, night mode, the sun)
        void FillStatus()
        {
            if (statusBar == null) return;
            statusBar.Children.Clear();
            var n = c.Mons.Count; var phys = c.Physical.Count();
            var count = new TextBlock { Text = n + (n == 1 ? " monitor" : " monitors") + (phys > n ? " (" + phys + " screens)" : ""), FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            DockPanel.SetDock(count, Dock.Right); statusBar.Children.Add(count);
            var parts = new List<string>();
            if (c.Engine.TrialRunning) parts.Add(c.Engine.TrialText);
            if (c.Engine.ActiveGame != null) parts.Add(c.Engine.ActiveName + " profile on");
            if (c.NightWanted) parts.Add("Night mode on, " + c.S.NightKelvin + " K");
            if (c.S.AutoBrightness) parts.Add(c.AutoSource == "sensor" ? "Follows the room's light" : "Follows the sun");
            if (c.SunTempActive) parts.Add("Colour follows the sun");   // 1.5
            if (c.OnlyOn) parts.Add("Only one screen on");
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (parts.Count > 0)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = Accent.Brush, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                line.Children.Add(dot);
            }
            line.Children.Add(new TextBlock { Text = parts.Count > 0 ? string.Join("  ·  ", parts) : "Hallow Display " + Program.Version, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            statusBar.Children.Add(line);
        }

        public void Refresh()
        {
            if (body == null) return;
            // don't pull the page out from under a drag or someone typing
            if (IsVisible && (Mouse.LeftButton == MouseButtonState.Pressed || Keyboard.FocusedElement is TextBox)) { RefreshValues(); return; }
            foreach (var b in tabs.Children.OfType<ToggleButton>()) b.IsChecked = (string)b.Tag == Page;
            gear.IsChecked = Page == "settings";
            bright.Clear(); brightVal.Clear(); keyBoxes.Clear(); keyNotes.Clear(); monCards.Clear();
            FillStatus();
            var sp = new StackPanel { Margin = new Thickness(24, 22, 24, 24), MaxWidth = 980 };
            switch (Page)
            {
                case "brightness": BrightnessPage(sp); break;
                case "games": GamesPage(sp); break;
                case "layouts": LayoutsPage(sp); break;
                case "night": NightPage(sp); break;
                case "hdr": HdrPage(sp); break;
                case "settings": SettingsPage(sp); break;
                default: MonitorsPage(sp); break;
            }
            body.Content = sp;
        }
        public void RefreshValues()
        {
            updating = true;
            try
            {
                foreach (var m in c.Physical)
                {
                    Slider s; if (bright.TryGetValue(m.Id, out s) && !s.IsMouseCaptureWithin && m.Brightness >= 0) s.Value = m.Brightness;
                    TextBlock t; if (brightVal.TryGetValue(m.Id, out t)) t.Text = m.Brightness >= 0 ? m.Brightness + "%" : "-";
                }
            }
            finally { updating = false; }
        }
        public void RefreshLayouts() { if (Page == "layouts") Refresh(); }

        static TextBlock H1(string text, string sub, StackPanel into)
        {
            into.Children.Add(new TextBlock { Text = text, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            var s = Ui.Small(sub ?? ""); s.Margin = new Thickness(0, 0, 0, sub == null ? 10 : 18); s.FontSize = 12; s.MaxWidth = 720; s.HorizontalAlignment = HorizontalAlignment.Left;
            if (sub == null) s.Visibility = Visibility.Collapsed;
            into.Children.Add(s); return s;
        }
        // 1.3: small status tags - neutral, or a soft accent tint (never a solid accent block)
        static Border Chip(string text, bool accent)
        {
            return new Border { Background = accent ? Pal.Tint(48, Accent.Hex) : Pal.B("#2E2639"), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = accent ? Accent.Brush : Ui.Res("Muted") } };
        }
        static Grid Row2(double labelWidth)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            return g;
        }
        static void Put(Grid g, UIElement e, int col) { Grid.SetColumn(e, col); g.Children.Add(e); }
        static Border Note(string text, string icon, bool warn)
        {
            // 1.3: no outline - a soft surface a shade off the card
            var b = new Border { Background = Ui.Res("Bg"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 12, 0, 0) };
            var d = new DockPanel();
            var ic = Icons.Make(icon, 13, warn ? Pal.B("#FFB060") : Accent.Brush); ic.Margin = new Thickness(0, 1, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            d.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = warn ? Pal.B("#FFB060") : Ui.Res("Muted") });
            b.Child = d; return b;
        }

        // ================================================================ monitors
        void MonitorsPage(StackPanel sp)
        {
            H1("Monitors", c.Mons.Count + (c.Mons.Count == 1 ? " monitor" : " monitors") + " connected. Brightness goes over DDC/CI (or Windows' own control on a laptop panel); a new resolution, refresh rate or HDR setting is tried for 15 seconds first.", sp);
            if (c.Engine.TrialRunning) { var nb = Note(c.Engine.TrialText + " - waiting for Keep changes or Go back.", "stopwatch", true); nb.Background = Ui.Res("Panel"); nb.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(nb); }
            if (c.Engine.ActiveGame != null) { var nb = Note(c.Engine.ActiveName + "'s display profile is on - your normal settings come back when it closes.", "gamepad", false); nb.Background = Ui.Res("Panel"); nb.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(nb); }
            if (c.Mons.Count > 0) sp.Children.Add(Arrangement());
            foreach (var m in c.Mons) { var card = MonitorCard(m); monCards[m.Id] = card; sp.Children.Add(card); }
            if (c.Mons.Count == 0) sp.Children.Add(Ui.Small("Windows reports no active monitors."));
        }
        // 1.3: the monitors as Windows arranges them, to scale - click one to jump to its settings (read only: the arrangement
        // itself stays in Windows' Display settings)
        FrameworkElement Arrangement()
        {
            const double H = 168;
            var cv = new Canvas { Height = H, ClipToBounds = true };
            var mons = c.Mons.ToList();
            Action<double> draw = w =>
            {
                cv.Children.Clear(); if (w <= 0) return;
                int l = mons.Min(m => m.Bounds.X), t = mons.Min(m => m.Bounds.Y), r = mons.Max(m => m.Bounds.Right), b = mons.Max(m => m.Bounds.Bottom);
                double uw = Math.Max(1, r - l), uh = Math.Max(1, b - t), pad = 8;
                var k = Math.Min((w - 2 * pad) / uw, (H - 2 * pad) / uh);
                double ox = (w - uw * k) / 2, oy = (H - uh * k) / 2;
                foreach (var m in mons)
                {
                    var mm = m;
                    double x = ox + (m.Bounds.X - l) * k + 2, y = oy + (m.Bounds.Y - t) * k + 2, mw = Math.Max(10, m.Bounds.W * k - 4), mh = Math.Max(10, m.Bounds.H * k - 4);
                    var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 4, 8, 4) };
                    info.Children.Add(new TextBlock { Text = m.Index.ToString(), FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
                    info.Children.Add(new TextBlock { Text = m.Short, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = Math.Max(0, mw - 16) });
                    var sub = m.Mode.Size + (m.Clones.Count > 0 ? "  ·  +" + m.Clones.Count + " duplicate" : "") + (m.Primary ? "  ·  main" : "");
                    if (mh > 64) info.Children.Add(new TextBlock { Text = sub, FontSize = 10.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = Math.Max(0, mw - 16) });
                    var tile = new Border { Width = mw, Height = mh, CornerRadius = new CornerRadius(6), Background = Pal.B("#2E2639"), Cursor = Cursors.Hand, Child = info,
                        BorderThickness = new Thickness(0, 0, 0, m.Primary ? 3 : 0), BorderBrush = Ui.Res("Muted"), ToolTip = m.Short + " - " + m.Mode + " (" + m.Connection + "). Click for its settings." };
                    tile.MouseEnter += (s, e) => tile.Background = Pal.B("#3A3248");
                    tile.MouseLeave += (s, e) => tile.Background = Pal.B("#2E2639");
                    tile.MouseLeftButtonUp += (s, e) => { FrameworkElement card; if (monCards.TryGetValue(mm.Id, out card)) card.BringIntoView(); };
                    Canvas.SetLeft(tile, x); Canvas.SetTop(tile, y); cv.Children.Add(tile);
                }
            };
            cv.SizeChanged += (s, e) => { if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) > 0.5) draw(e.NewSize.Width); };
            var card0 = Ui.Card(cv); card0.Padding = new Thickness(12); return card0;
        }
        FrameworkElement MonitorCard(Monitor m)
        {
            var sp = new StackPanel();
            sp.Children.Add(MonitorHead(m, m.Primary ? "MAIN" : null, "Give this monitor your own name", false));

            Controls(sp, m);

            // resolution / refresh
            List<DisplayMode> modes; try { modes = c.Hw.Modes(m); } catch { modes = new List<DisplayMode>(); }
            var mr = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            mr.Children.Add(new TextBlock { Text = "Resolution", Width = 100, VerticalAlignment = VerticalAlignment.Center });
            var sizes = modes.Select(x => x.Size).Distinct().ToList();
            var res = new ComboBox { Style = Ui.St("Combo"), Width = 150, ItemsSource = sizes, SelectedItem = m.Mode.Size, Margin = new Thickness(0, 0, 14, 0) };
            mr.Children.Add(res);
            mr.Children.Add(new TextBlock { Text = "Refresh rate", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var hz = new ComboBox { Style = Ui.St("Combo"), Width = 100, Margin = new Thickness(0, 0, 10, 0) };
            mr.Children.Add(hz);
            var test = Ui.Btn("Test for 15 seconds", "Switch now - it goes back by itself unless you press Keep changes", null);
            test.IsEnabled = false; mr.Children.Add(test);
            Func<DisplayMode> picked = () =>
            {
                var size = res.SelectedItem as string; var h = hz.SelectedItem as string; if (size == null || h == null) return null;
                return modes.FirstOrDefault(x => x.Size == size && x.Hz + " Hz" == h);
            };
            Action fillHz = () =>
            {
                var size = res.SelectedItem as string;
                var list = modes.Where(x => x.Size == size).OrderByDescending(x => x.Hz).Select(x => x.Hz + " Hz").ToList();
                hz.ItemsSource = list;
                hz.SelectedItem = list.Contains(m.Mode.Hz + " Hz") ? m.Mode.Hz + " Hz" : list.FirstOrDefault();
            };
            fillHz();
            res.SelectionChanged += (s, e) => { fillHz(); var p = picked(); test.IsEnabled = p != null && !p.Same(m.Mode) && !c.Engine.TrialRunning; };
            hz.SelectionChanged += (s, e) => { var p = picked(); test.IsEnabled = p != null && !p.Same(m.Mode) && !c.Engine.TrialRunning; };
            test.Click += (s, e) => { var p = picked(); if (p == null) return; var err = c.TryChange(m, p, null, this); if (err != null) Ask.Fail(this, "Couldn't change the display", err); Refresh(); };
            sp.Children.Add(mr);
            if (modes.Count == 0) sp.Children.Add(Ui.Small("Windows reports no other modes for this monitor."));

            // HDR
            if (m.HdrSupported)
            {
                var hd = Ui.Switch("HDR (tried for 15 seconds first)", m.HdrOn, on => { var err = c.TryChange(m, null, on, this); if (err != null) Ask.Fail(this, "Couldn't change HDR", err); Refresh(); });
                hd.Margin = new Thickness(0, 10, 0, 0); hd.IsEnabled = !c.Engine.TrialRunning; sp.Children.Add(hd);
            }
            else sp.Children.Add(Ui.Small("No HDR on this monitor (or Windows doesn't report it)."));

            // 1.1: duplicate (clone) mode - the other physical screens showing this picture, each with its own brightness
            // (1.3: each in its own inset panel instead of under a rule)
            foreach (var cl in m.Clones)
            {
                var csp = new StackPanel();
                csp.Children.Add(MonitorHead(cl, "DUPLICATE", "Give this screen your own name", true));
                Controls(csp, cl);
                sp.Children.Add(new Border { Background = Ui.Res("Bg"), CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 16, 0, 0), Child = csp });
            }
            return Ui.Card(sp);
        }
        // a monitor's heading: an icon tile, the name with its tags, a muted line of facts, and a quiet Rename on the right
        FrameworkElement MonitorHead(Monitor m, string tag, string renameTip, bool clone)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var ren = Ui.Ghost("Rename...", renameTip, () => { var n = Prompt.Ask(this, "Rename monitor", "A name for " + (m.Name ?? "this monitor") + " (empty = its own name):", m.Short); if (n != null) c.Rename(m, n); });
            ren.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ren, Dock.Right); head.Children.Add(ren);
            var tileSize = clone ? 30 : 36;
            var tile = new Border { Width = tileSize, Height = tileSize, CornerRadius = new CornerRadius(8), Background = Pal.B(clone ? "#2A2333" : "#2E2639"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Child = Icons.Make(clone ? "layer-group" : m.Connection == "HDMI" && !m.CanBrightness ? "tv" : "display", clone ? 13 : 15, Ui.Res("Text")) };
            DockPanel.SetDock(tile, Dock.Left); head.Children.Add(tile);
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = new WrapPanel();
            t.Children.Add(new TextBlock { Text = m.Short, FontSize = clone ? 13.5 : 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var tags = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (tag != null) tags.Children.Add(Chip(tag, false));
            if (m.HdrOn && !clone) tags.Children.Add(Chip("HDR", true));
            if (c.OnlyKeep != null && c.OnlyKeep != m.Id) tags.Children.Add(Chip("BLACKED OUT", false));
            t.Children.Add(tags); txt.Children.Add(t);
            var facts = clone ? "Shows the same picture (duplicate mode) - a separate physical monitor, so it has its own brightness over DDC/CI.  ·  " + m.Connection + "  ·  #" + m.Index + "  ·  " + m.Id
                : m.Mode + "  ·  " + m.Connection + "  ·  #" + m.Index + "  ·  " + m.Id;
            var f = Ui.Small(facts); f.Margin = new Thickness(0, 2, 0, 0); txt.Children.Add(f);
            head.Children.Add(txt);
            return head;
        }
        // brightness, contrast and (1.1) the monitor's own menu - volume, colour preset, input - only where its capabilities list them
        void Controls(StackPanel sp, Monitor m)
        {
            if (m.CanBrightness)
            {
                sp.Children.Add(SliderRow("Brightness", m.Brightness, v => c.SetBrightness(m, v), m.Id, m.Via == "wmi" ? "Windows' brightness control for this built-in panel" : "DDC/CI (VCP 0x10)"));
                if (m.CanContrast) sp.Children.Add(SliderRow("Contrast", m.Contrast, v => c.SetContrast(m, v), null, "DDC/CI (VCP 0x12)"));
                if (m.CanVolume) sp.Children.Add(SliderRow("Volume", m.Volume, v => c.SetVolume(m, v), null, "The monitor's own speakers / headphone jack (VCP 0x62)"));
                // 1.7: only when the monitor lists sharpness and answers with its range
                if (m.CanSharpness) sp.Children.Add(SliderRow("Sharpness", m.Sharpness, v => c.SetSharpness(m, v), null, "The monitor's own sharpness (VCP 0x87, 0-" + m.SharpnessMax + " on the monitor) - its menu shows the same setting"));
            }
            else
            {
                var r = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
                var again = Ui.Ghost("Check again", "Ask the monitor again (after turning DDC/CI on in its menu, or changing the cable)", () => c.CheckAgain(m));
                again.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(again, Dock.Right); if (!m.Internal) r.Children.Add(again);
                r.Children.Add(new TextBlock { Text = "No brightness control.  " + (m.Probed ? m.NoBrightnessReason : "Asking the monitor..."), TextWrapping = TextWrapping.Wrap, Foreground = Pal.B("#FFB060"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(r);
                return;
            }
            if (m.Via != "ddc") return;
            var extras = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; var extrasBelow = new List<FrameworkElement>();
            if (m.CanColorPreset)
            {
                var presets = Vcp.ColorPresets(m.Vcp);
                extras.Children.Add(new TextBlock { Text = "Colour preset", Width = 100, VerticalAlignment = VerticalAlignment.Center });
                var cp = new ComboBox { Style = Ui.St("Combo"), Width = 150, Margin = new Thickness(0, 0, 18, 0), ItemsSource = presets.Select(x => x.Value).ToList(), ToolTip = "The monitor's own colour presets (VCP 0x14) - only the ones it lists" };
                var cur = presets.FindIndex(x => x.Key == m.ColorPreset); cp.SelectedIndex = cur;
                cp.SelectionChanged += (s, e) => { if (cp.SelectedIndex < 0 || presets[cp.SelectedIndex].Key == m.ColorPreset) return; var err = c.SetColorPreset(m, presets[cp.SelectedIndex].Key); if (err != null) Ask.Fail(this, "Couldn't change the colour preset", err); };
                extras.Children.Add(cp);
            }
            if (m.CanInput)
            {
                var inputs = Vcp.Inputs(m.Vcp);
                extras.Children.Add(new TextBlock { Text = "Input", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
                var ip = new ComboBox { Style = Ui.St("Combo"), Width = 150, Margin = new Thickness(0, 0, 8, 0), ItemsSource = inputs.Select(x => x.Value + (x.Key == m.Input ? "  (now)" : "")).ToList(), ToolTip = "Inputs the monitor lists (VCP 0x60)" };
                ip.SelectedIndex = inputs.FindIndex(x => x.Key == m.Input);
                var go = Ui.Btn("Switch...", "Switch this monitor to the picked input - asks first, because this screen goes away", null);
                go.IsEnabled = false;
                ip.SelectionChanged += (s, e) => go.IsEnabled = ip.SelectedIndex >= 0 && inputs[ip.SelectedIndex].Key != m.Input;
                go.Click += (s, e) =>
                {
                    if (ip.SelectedIndex < 0) return; var want = inputs[ip.SelectedIndex];
                    // 1.6: the question shows on a monitor that stays on (this window may be on the one that switches)
                    var err = c.AskSwitchInput(this, m, want.Key); if (err != null) Ask.Fail(this, "Couldn't switch the input", err); Refresh();
                };
                extras.Children.Add(ip); extras.Children.Add(go);
            }
            // 1.7: picture mode (VCP 0xDC) - the modes it lists
            if (m.CanPictureMode)
            {
                var modes = Vcp.PictureModes(m.Vcp);
                var pmRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                pmRow.Children.Add(new TextBlock { Text = "Picture mode", Width = 100, VerticalAlignment = VerticalAlignment.Center });
                var pm = new ComboBox { Style = Ui.St("Combo"), Width = 190, ItemsSource = modes.Select(x => x.Value).ToList(), ToolTip = "The monitor's own picture modes (VCP 0xDC) - only the ones it lists" };
                System.Windows.Automation.AutomationProperties.SetName(pm, m.Short + " picture mode");
                pm.SelectedIndex = modes.FindIndex(x => x.Key == m.PictureMode);
                pm.SelectionChanged += (s, e) => { if (pm.SelectedIndex < 0 || modes[pm.SelectedIndex].Key == m.PictureMode) return; var err = c.SetPictureMode(m, modes[pm.SelectedIndex].Key); if (err != null) Ask.Fail(this, "Couldn't change the picture mode", err); };
                pmRow.Children.Add(pm);
                extrasBelow.Add(pmRow);
            }
            if (extras.Children.Count > 0) sp.Children.Add(extras);
            foreach (var e2 in extrasBelow) sp.Children.Add(e2);
            if (extras.Children.Count == 0 && extrasBelow.Count == 0 && !m.CanSharpness && m.Vcp != null && m.Vcp.Known) sp.Children.Add(Ui.Small("Its menu over DDC/CI lists no input, volume, sharpness, picture mode or colour preset controls."));
            // 1.7: the maker's own codes - named so you know they're there, never changed (low blue light and the like live here on some monitors)
            var maker = Vcp.MakerCodes(m.Vcp);
            if (maker.Count > 0)
            {
                var mk = Ui.Small("Also lists the maker's own " + (maker.Count == 1 ? "code " : "codes ") + string.Join(" ", maker.Select(x => "0x" + x)) + " (low blue light and similar settings often live there) - they differ from maker to maker, so Hallow Display leaves them to the monitor's own menu.");
                mk.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(mk);
            }
        }
        FrameworkElement SliderRow(string label, int value, Action<int> set, string id, string tip)
        {
            var g = Row2(100); g.Margin = new Thickness(0, 10, 0, 0);
            Put(g, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, 0);
            var sl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = Math.Max(0, value), Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center, ToolTip = tip };
            System.Windows.Automation.AutomationProperties.SetName(sl, label);
            var val = new TextBlock { Text = value >= 0 ? value + "%" : "-", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            sl.ValueChanged += (s, e) => { if (updating) return; var v = (int)Math.Round(sl.Value); val.Text = v + "%"; set(v); };
            sl.PreviewMouseWheel += (s, e) => { sl.Value = Math.Max(0, Math.Min(100, Math.Round(sl.Value) + (e.Delta > 0 ? 2 : -2))); e.Handled = true; };
            Put(g, sl, 1); Put(g, val, 2);
            if (id != null) { bright[id] = sl; brightVal[id] = val; }
            return g;
        }

        // ================================================================ 1.1: brightness - presets, fades, follow the sun
        void BrightnessPage(StackPanel sp)
        {
            H1("Brightness", "Presets that set every monitor at once, smooth fades, and brightness that follows sunrise and sunset - worked out on this PC from the place you type in.", sp);
            var s = c.S;
            var pc = new StackPanel(); pc.Children.Add(Ui.Label("PRESETS"));
            pc.Children.Add(Ui.Small("One click sets every monitor - here, in the flyout, the tray menu, with a hotkey (Settings) or from Hub (preset <name>)."));
            foreach (var p in s.Presets) pc.Children.Add(PresetRow(p));
            var addp = Ui.Btn("Save current levels as a preset...", "Remember every monitor's brightness right now under a name", () => { var n = Prompt.Ask(this, "New brightness preset", "A name for the current brightness levels (an existing name is updated):", ""); if (!string.IsNullOrWhiteSpace(n)) { c.SavePresetFromCurrent(n); Refresh(); } });
            addp.Margin = new Thickness(0, 8, 0, 0); addp.HorizontalAlignment = HorizontalAlignment.Left; pc.Children.Add(addp);
            sp.Children.Add(Ui.Card(pc));

            var fc = new StackPanel(); fc.Children.Add(Ui.Label("FADES"));
            var fr = Row2(100);
            Put(fr, new TextBlock { Text = "Fade time", VerticalAlignment = VerticalAlignment.Center }, 0);
            var fv = new TextBlock { Text = FadeText(s.FadeMs), FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var fs = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = FadeMath.MaxMs, Value = s.FadeMs, TickFrequency = 100, IsSnapToTickEnabled = true, Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(fs, "Fade time");
            fs.ValueChanged += (o, e) => { s.FadeMs = (int)fs.Value; fv.Text = FadeText(s.FadeMs); s.Save(); c.WriteStatus(false); };
            Put(fr, fs, 1); Put(fr, fv, 2); fc.Children.Add(fr);
            fc.Children.Add(Ui.Small("Presets, hotkeys, Hub and the sun schedule glide to the new level. DDC/CI takes about one change every 0.2 s per monitor (the 150 ms gap is kept), so a 1-second fade is about 5 steps; a slider you drag, and scrolling over the icon, still move at once."));
            sp.Children.Add(Ui.Card(fc));

            var ac = new StackPanel(); ac.Children.Add(Ui.Label("FOLLOW THE SUN"));
            ac.Children.Add(Ui.Switch("Change brightness with sunrise and sunset", s.AutoBrightness, v => { c.SetAuto(v); Refresh(); }));
            var where = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            where.Children.Add(new TextBlock { Text = "Where", Width = 100, VerticalAlignment = VerticalAlignment.Center });
            var place = new TextBox { Style = Ui.St("Field"), Text = s.SunPlace, Width = 240, ToolTip = "A city (London, New York, Tokyo ...) or latitude, longitude (51.5, -0.12 or 40.7N 74.0W)" };
            var found = c.SunPlace;
            var res = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 330,
                Text = found != null ? found.Name + "  (" + found.Lat.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", " + found.Lon.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")" : s.SunPlace.Length == 0 ? "Type a city or lat, long" : "Not found - try a nearby big city, or lat, long",
                Foreground = found == null && s.SunPlace.Length > 0 ? Pal.B("#FFB060") : Ui.Res("Muted") };
            place.LostKeyboardFocus += (o, e) => { if (place.Text.Trim() == s.SunPlace) return; s.SunPlace = place.Text.Trim(); s.Save(); c.ResumeAuto(); Dispatcher.BeginInvoke(new Action(Refresh)); };
            place.KeyDown += (o, e) => { if (e.Key == Key.Enter) { Keyboard.ClearFocus(); FocusManager.SetFocusedElement(this, this); } };
            where.Children.Add(place); where.Children.Add(res); ac.Children.Add(where);
            var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            apply.Tick += (o, e) => { apply.Stop(); s.Save(); c.ResumeAuto(); };
            ac.Children.Add(LevelRow("Day level", s.DayLevel, v => { s.DayLevel = v; apply.Stop(); apply.Start(); }));
            ac.Children.Add(LevelRow("Night level", s.NightLevel, v => { s.NightLevel = v; apply.Stop(); apply.Start(); }));
            var tr = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            tr.Children.Add(new TextBlock { Text = "Glide", Width = 100, VerticalAlignment = VerticalAlignment.Center });
            var mins = new[] { 30, 60, 90, 120 };
            var tc = new ComboBox { Style = Ui.St("Combo"), Width = 230, ItemsSource = mins.Select(x => x + " minutes around sunrise / sunset").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(mins, s.SunTransition)) };
            tc.SelectionChanged += (o, e) => { s.SunTransition = mins[Math.Max(0, tc.SelectedIndex)]; s.Save(); c.ResumeAuto(); Refresh(); };
            tr.Children.Add(tc); ac.Children.Add(tr);
            var today = c.SunToday;
            if (today != null) ac.Children.Add(Curve(today));
            // 1.5: the light sensor, on PCs that have one
            var sensorRow = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (c.SensorHere)
            {
                sensorRow.Children.Add(Ui.Switch("Follow the room's light (this PC's light sensor) instead of the sun", s.AmbientOn, v => { s.AmbientOn = v; s.Save(); c.LuxNow = -1; c.AmbientTick(); c.ResumeAuto(); Refresh(); }));
                if (s.AmbientOn) sensorRow.Children.Add(Ui.Small(c.LuxNow >= 0 ? "Light sensor now: " + (int)Math.Round(c.LuxNow) + " lux (dark room 0, bright office 400 and more = the day level)" : "Reading the light sensor every 5 seconds while brightness follows the sun."));
            }
            else sensorRow.Children.Add(Ui.Small("No light sensor here (" + (c.Light == null ? "not used in test mode" : (c.Light.Why ?? "none found")) + ") - the sun times are used."));
            ac.Children.Add(sensorRow);
            var state = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            if (s.AutoBrightness && c.AutoHoldUntil.HasValue) { var rb = Ui.Btn("Follow the sun again now", "Stop holding the level you set by hand", () => { c.ResumeAuto(); Refresh(); }); rb.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(rb, Dock.Right); state.Children.Add(rb); }
            state.Children.Add(new TextBlock { Text = c.AutoText(), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
            ac.Children.Add(state);
            ac.Children.Add(Note("Each monitor follows its own curve (below). It pauses while a game runs (a game profile's brightness wins) and catches up slowly afterwards, 5 % a minute; a change by hand holds it until the next glide (half an hour with the light sensor). Sunrise and sunset are worked out on this PC from the built-in city list or your coordinates - nothing goes online - and shown in this PC's time zone.", "circle-info", false));
            sp.Children.Add(Ui.Card(ac));
            sp.Children.Add(CurvesCard());
        }

        // 1.5: per-monitor sun curves - an offset on the shared day / night levels, or a monitor's own pair
        FrameworkElement CurvesCard()
        {
            var s = c.S; var n = new StackPanel();
            n.Children.Add(Ui.Label("SUN CURVE PER MONITOR"));
            n.Children.Add(Ui.Small("A bright monitor can sit a little lower than the laptop panel, a TV its own way: move a monitor's curve up or down, or give it its own day and night levels."));
            var list = c.Physical.Where(m => m.CanBrightness).ToList();
            if (list.Count == 0) n.Children.Add(Ui.Small("No monitor here lets Hallow Display change its brightness."));
            foreach (var m in list)
            {
                var mm = m; var cur = c.CurveFor(m) ?? new SunCurve();
                var g = new Grid { Margin = new Thickness(0, 12, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                name.Children.Add(new TextBlock { Text = m.Short, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var lv = s.AutoBrightness ? c.LevelFor(m) : -1;
                name.Children.Add(new TextBlock { Text = "day " + MonitorCurves.Day(cur, s.DayLevel) + "%, night " + MonitorCurves.Night(cur, s.NightLevel) + "%", FontSize = 11, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = lv >= 0 ? "Now " + lv + "%" : null });
                Put(g, name, 0);
                var val = new TextBlock { Text = cur.Own ? "own" : OffsetText(cur.Offset), FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var sl = new Slider { Style = Ui.St("HFader"), Minimum = -40, Maximum = 40, Value = cur.Offset, TickFrequency = 5, IsSnapToTickEnabled = true, Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center,
                    Visibility = cur.Own ? Visibility.Hidden : Visibility.Visible, ToolTip = "Up or down from the shared day and night levels" };
                System.Windows.Automation.AutomationProperties.SetName(sl, m.Short + " sun curve offset");
                var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                apply.Tick += (o, e) => { apply.Stop(); c.SetCurve(mm, new SunCurve { Offset = (int)sl.Value }); Refresh(); };
                sl.ValueChanged += (o, e) => { val.Text = OffsetText((int)sl.Value); apply.Stop(); apply.Start(); };
                Put(g, sl, 1); Put(g, val, 2);
                var own = new SwitchToggle { Content = "Own levels", Style = Ui.St("Pill"), IsChecked = cur.Own, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Its own day and night levels instead of an offset" };
                own.Click += (o, e) => { c.SetCurve(mm, own.IsChecked == true ? new SunCurve { Day = MonitorCurves.Day(cur, s.DayLevel), Night = MonitorCurves.Night(cur, s.NightLevel) } : null); Refresh(); };
                Put(g, own, 3);
                n.Children.Add(g);
                if (cur.Own)
                {
                    var box = new StackPanel { Margin = new Thickness(180, 0, 0, 0) };
                    var oapply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    oapply.Tick += (o, e) => { oapply.Stop(); c.SetCurve(mm, cur); };
                    box.Children.Add(LevelRow("Day", cur.Day, v => { cur.Day = v; oapply.Stop(); oapply.Start(); }));
                    box.Children.Add(LevelRow("Night", cur.Night, v => { cur.Night = v; oapply.Stop(); oapply.Start(); }));
                    n.Children.Add(box);
                }
            }
            n.Children.Add(Note("The offset moves both ends (a monitor at -10 goes from 70 % by day to 20 % at night when the levels above are 80 / 30). Own levels replace them for that monitor. Duplicated screens have their own row; the light sensor uses the same curves.", "circle-info", false));
            return Ui.Card(n);
        }
        static string OffsetText(int v) { return v == 0 ? "same" : (v > 0 ? "+" : "") + v + "%"; }
        static string FadeText(int ms) { return ms <= 0 ? "off" : (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"; }
        FrameworkElement LevelRow(string label, int value, Action<int> changed)
        {
            var g = Row2(100); g.Margin = new Thickness(0, 8, 0, 0);
            Put(g, new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, 0);
            var sl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = value, Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(sl, label);
            var val = new TextBlock { Text = value + "%", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            sl.ValueChanged += (s, e) => { var v = (int)Math.Round(sl.Value); val.Text = v + "%"; changed(v); };
            Put(g, sl, 1); Put(g, val, 2); return g;
        }
        // today's curve: night level, glide up around sunrise, day level, glide down around sunset - and a mark for now
        FrameworkElement Curve(SunTimes t)
        {
            const double W = 560, H = 70;
            var cv = new Canvas { Width = W, Height = H + 16, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = false };
            var day = c.Now().Date; var pts = new PointCollection();
            for (int i = 0; i <= 24 * 6; i++)
            {
                var at = day.AddMinutes(i * 10); var lv = SunSchedule.LevelAt(at, t, c.S.DayLevel, c.S.NightLevel, c.S.SunTransition);
                pts.Add(new Point(i * W / (24 * 6), H - lv * (H - 4) / 100.0 - 2));
            }
            cv.Children.Add(new System.Windows.Shapes.Rectangle { Width = W, Height = H, Fill = Ui.Res("Bg"), RadiusX = 6, RadiusY = 6 });
            var fill = new PointCollection(pts) { new Point(W, H), new Point(0, H) };
            cv.Children.Add(new System.Windows.Shapes.Polygon { Points = fill, Fill = Pal.Tint(50, Accent.Hex) });
            cv.Children.Add(new System.Windows.Shapes.Polyline { Points = pts, Stroke = Accent.Brush, StrokeThickness = 2 });
            var nowX = (c.Now() - day).TotalMinutes * W / (24 * 60);
            cv.Children.Add(new System.Windows.Shapes.Line { X1 = nowX, X2 = nowX, Y1 = 0, Y2 = H, Stroke = Ui.Res("Text"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 2 } });
            foreach (var hh in new[] { 0, 6, 12, 18, 24 })
            {
                var lb = new TextBlock { Text = hh.ToString("00") + ":00", FontSize = 10, Foreground = Ui.Res("Muted") };
                Canvas.SetLeft(lb, Math.Min(W - 28, Math.Max(0, hh * W / 24 - 14))); Canvas.SetTop(lb, H + 2); cv.Children.Add(lb);
            }
            return cv;
        }
        FrameworkElement PresetRow(BrightnessPreset p)
        {
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(btns, Dock.Right);
            var ap = Ui.Btn("Apply", "Set every monitor to " + p.Name, () => { c.ApplyPreset(p, null, null); Refresh(); }); ap.Margin = new Thickness(8, 0, 0, 0); btns.Children.Add(ap);
            if (p.Monitors != null && p.Monitors.Count > 0) { var one = Ui.Ghost("One level", "Use one level for every monitor instead", () => { p.Monitors = null; if (p.Level < 0) p.Level = 50; c.S.Save(); Refresh(); }); one.Margin = new Thickness(6, 0, 0, 0); btns.Children.Add(one); }
            if (!p.BuiltIn) { var del = Ui.IconBtn("Delete", "Delete the " + p.Name + " preset", () => { c.DeletePreset(p); Refresh(); }); del.Margin = new Thickness(6, 0, 0, 0); btns.Children.Add(del); }
            d.Children.Add(btns);
            var name = new StackPanel { Width = 150, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            name.Children.Add(new TextBlock { Text = p.Id == c.S.LastPreset ? "used last" : p.BuiltIn ? "built in" : "your own", FontSize = 11, Foreground = Ui.Res("Muted") });
            DockPanel.SetDock(name, Dock.Left); d.Children.Add(name);
            if (p.Monitors == null || p.Monitors.Count == 0)
            {
                var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                var val = new TextBlock { Text = p.Level + "%", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var sl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = Math.Max(0, p.Level), Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center, ToolTip = "The level " + p.Name + " sets on every monitor" };
                System.Windows.Automation.AutomationProperties.SetName(sl, p.Name + " preset level");
                sl.ValueChanged += (o, e) => { p.Level = (int)Math.Round(sl.Value); val.Text = p.Level + "%"; c.S.Save(); };
                Put(g, sl, 0); Put(g, val, 1); d.Children.Add(g);
            }
            else
            {
                var parts = p.Monitors.Select(kv => { var m = c.Physical.FirstOrDefault(x => x.Id == kv.Key); return (m != null ? m.Short : "(not connected)") + " " + kv.Value + "%"; });
                d.Children.Add(new TextBlock { Text = string.Join(",  ", parts), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Foreground = Ui.Res("Muted") });
            }
            return d;
        }

        // ================================================================ game profiles
        void GamesPage(StackPanel sp)
        {
            H1("Game profiles", "When a game starts, its profile sets resolution, refresh rate, HDR, brightness, picture mode and sharpness; when it closes - or if Hallow Display stops - everything goes back.", sp);
            var top = new StackPanel();
            top.Children.Add(Ui.Switch("Use display profiles for games", c.S.ProfilesOn, v => { c.S.ProfilesOn = v; c.S.Save(); if (!v) c.RestoreProfileNow(); Refresh(); }));
            var run = c.Games.Current;
            top.Children.Add(Ui.Small(run != null ? "Running now: " + c.Games.CurrentName + " (" + run + ".exe)" : "No game running. Games are found the way Hallow Mixer finds them: anything started from a Steam, Xbox, Epic, Riot, EA or Ubisoft library, or a game you add here."));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var addRun = Ui.Btn("Add the running game", "Make a profile for the game that's running now", () => { var k = c.Games.Current; if (k == null) return; Edit(NewProfile(k, c.Games.CurrentName), true); });
            addRun.IsEnabled = run != null && !c.S.Profiles.ContainsKey(run); addRun.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(addRun);
            var addExe = Ui.Primary("Add a game...", "Pick a game's .exe", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Pick the game's .exe" };
                if (d.ShowDialog(this) != true) return;
                var k = GameWatcher.KeyOf(d.FileName); if (k == null) return;
                if (c.S.Profiles.ContainsKey(k)) { Edit(c.S.Profiles[k], false); return; }
                Edit(NewProfile(k, GameWatcher.Friendly(d.FileName, k)), true);
            });
            addExe.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(addExe);
            if (c.Engine.ActiveGame != null) { var stop = Ui.Btn("Stop the profile now", "Put your normal display settings back now", () => { c.RestoreProfileNow(); Refresh(); }); row.Children.Add(stop); }
            top.Children.Add(row);
            if (!string.IsNullOrEmpty(c.LastProfileResult)) { var lr = Ui.Small(c.LastProfileResult); lr.Margin = new Thickness(0, 8, 0, 0); top.Children.Add(lr); }
            sp.Children.Add(Ui.Card(top));

            var list = c.S.Profiles.Values.OrderByDescending(p => p.Key == c.Games.Current).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (list.Count == 0) sp.Children.Add(Ui.Small("No profiles yet. Start a game and click Add the running game, or pick its .exe."));
            foreach (var p in list) sp.Children.Add(ProfileCard(p));
        }
        GameProfile NewProfile(string key, string name) { return new GameProfile { Key = key, Name = name ?? GameWatcher.PrettyName(key), On = true }; }
        void Edit(GameProfile p, bool isNew)
        {
            var ed = new ProfileEditor(c, p, isNew); if (IsVisible) ed.Owner = this;
            if (ed.ShowDialog() == true) Refresh();
        }
        FrameworkElement ProfileCard(GameProfile p)
        {
            var sp = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
            var on = new SwitchBox { IsChecked = p.On, Style = Ui.St("Switch"), Margin = new Thickness(0, 0, 10, 0), ToolTip = "On / off for this game", VerticalAlignment = VerticalAlignment.Center };
            on.Click += (s, e) => { p.On = on.IsChecked == true; c.SaveProfile(p); };
            System.Windows.Automation.AutomationProperties.SetName(on, p.Name + " profile on");
            btns.Children.Add(on);
            var ed = Ui.Ghost("Edit...", "Change " + p.Name + "'s display settings", () => Edit(p, false)); ed.Margin = new Thickness(0, 0, 6, 0); btns.Children.Add(ed);
            btns.Children.Add(Ui.IconBtn("Delete", "Delete " + p.Name + "'s profile", () => { if (Ask.Confirm(this, "Delete " + p.Name + "'s profile?", "Delete the display profile for " + p.Name + "? Its display settings for this game can't be brought back. If the game is running now, its display changes are put back first.", "Delete profile", "Keep it", AskTone.Danger)) { c.DeleteProfile(p.Key); Refresh(); } }));
            top.Children.Add(btns);
            // 1.3: an icon tile, the name with its tag and the .exe under it (as on the monitor cards); the settings line up under the name
            var tile = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), Background = Pal.B("#2E2639"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = Icons.Make("gamepad", 15, Ui.Res("Text")) };
            DockPanel.SetDock(tile, Dock.Left); top.Children.Add(tile);
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = p.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            if (c.Engine.ActiveGame == p.Key) title.Children.Add(Chip("ON NOW", true));
            else if (c.Games.Current == p.Key) title.Children.Add(Chip("PLAYING NOW", false));
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; tt.Children.Add(title);
            var exe = Ui.Small(p.Key + ".exe"); exe.Margin = new Thickness(0, 1, 0, 0); tt.Children.Add(exe);
            top.Children.Add(tt);
            sp.Children.Add(top);
            var outer = sp; sp = new StackPanel { Margin = new Thickness(48, 4, 0, 0) }; outer.Children.Add(sp);
            var any = false;
            foreach (var s in p.Monitors.Where(x => x.ChangesSomething))
            {
                any = true;
                var m = c.Mons.FirstOrDefault(x => x.Id == s.MonitorId);
                var parts = new List<string>();
                if (s.Width > 0) parts.Add(s.Width + " x " + s.Height); if (s.Hz > 0) parts.Add(s.Hz + " Hz");
                if (s.Hdr.HasValue) parts.Add("HDR " + (s.Hdr.Value ? "on" : "off")); if (s.Brightness >= 0) parts.Add("brightness " + s.Brightness + "%");
                if (s.PictureMode >= 0 || s.Sharpness >= 0) parts.Add(PictureStep.Text(s));   // 1.8
                sp.Children.Add(new TextBlock { Text = (m != null ? m.Short : (s.MonitorName ?? "A monitor") + " (not connected)") + ":  " + string.Join(",  ", parts), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = m != null ? Ui.Res("Text") : Ui.Res("Muted") });
            }
            if (!any) sp.Children.Add(new TextBlock { Text = "Changes nothing yet - click Edit... to pick settings.", Margin = new Thickness(0, 6, 0, 0), Foreground = Ui.Res("Muted") });
            return Ui.Card(outer);
        }

        // ================================================================ layouts
        void LayoutsPage(StackPanel sp)
        {
            H1("Window layouts", "Where your windows are, remembered for each monitor setup - and put back when that setup returns (docking, a monitor waking up, plugging one back in).", sp);
            var top = new StackPanel();
            top.Children.Add(Ui.Switch("Put windows back by themselves when a monitor setup returns", c.S.AutoLayouts, v => { c.S.AutoLayouts = v; c.S.Save(); c.WriteStatus(false); }));
            top.Children.Add(new TextBlock { Text = "This setup: " + Layouts.Label(c.Mons), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            var auto = c.Layouts.Auto(c.SetupKey);
            top.Children.Add(Ui.Small(auto != null ? "Saved: " + auto.Windows.Count + (auto.Windows.Count == 1 ? " window" : " windows") + ", " + When(auto.Saved) + ". Updated by itself every 20 seconds while nothing changes (not during games)."
                : "Nothing saved for this setup yet - it's saved by itself after 20 quiet seconds, or click Save layout now."));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var save = Ui.Primary("Save layout now", "Remember where every window is, for this setup", () => { c.SaveLayout(null); Refresh(); }); save.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(save);
            var rest = Ui.Btn("Restore now", "Put windows back where they were saved for this setup", () => { c.RestoreAuto(false); Refresh(); }); rest.IsEnabled = auto != null; rest.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(rest);
            var named = Ui.Btn("Save as named layout...", "Keep this arrangement under a name (Work, Streaming...)", () => { var n = Prompt.Ask(this, "Save layout", "A name for this layout:", ""); if (!string.IsNullOrWhiteSpace(n)) { c.SaveLayout(n); Refresh(); } });
            row.Children.Add(named);
            top.Children.Add(row);
            if (!string.IsNullOrEmpty(c.LastLayoutResult)) { var lr = Ui.Small(c.LastLayoutResult); lr.Margin = new Thickness(0, 8, 0, 0); top.Children.Add(lr); }
            sp.Children.Add(Ui.Card(top));

            var nl = new StackPanel(); nl.Children.Add(Ui.Label("NAMED LAYOUTS"));
            if (c.Layouts.Data.Named.Count == 0) nl.Children.Add(Ui.Small("None yet."));
            foreach (var l in c.Layouts.Data.Named.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var ll = l;
                nl.Children.Add(LayoutRow(l.Name, l.Windows.Count + (l.Windows.Count == 1 ? " window" : " windows") + " · " + When(l.Saved) + (l.Setup == c.SetupKey ? " · this setup" : " · " + l.SetupLabel),
                    () => { c.RestoreLayout(ll, false); Refresh(); }, () => { c.Layouts.ForgetNamed(ll.Name); c.WriteStatus(false); Refresh(); }));
            }
            sp.Children.Add(Ui.Card(nl));

            var al = new StackPanel(); al.Children.Add(Ui.Label("MONITOR SETUPS SEEN"));
            if (c.Layouts.Data.Auto.Count == 0) al.Children.Add(Ui.Small("None yet."));
            foreach (var l in c.Layouts.Data.Auto)
            {
                var ll = l;
                al.Children.Add(LayoutRow((l.Setup == c.SetupKey ? "This setup - " : "") + l.SetupLabel, l.Windows.Count + (l.Windows.Count == 1 ? " window" : " windows") + " · " + When(l.Saved),
                    () => { c.RestoreLayout(ll, false); Refresh(); }, () => { c.Layouts.ForgetAuto(ll.Setup); c.WriteStatus(false); Refresh(); }));
            }
            sp.Children.Add(Ui.Card(al));
            sp.Children.Add(RulesCard());
            sp.Children.Add(Note("Never moved: full-screen windows and games, minimized windows, windows on another virtual desktop, and programs running as administrator (Windows doesn't let a normal app move them). A window that was maximized is maximized on its old monitor again. Windows are recognised by program and window class (and a hash of the title - titles are never stored).", "circle-info", false));
        }
        // 1.1: "always put Discord on the left monitor"
        FrameworkElement RulesCard()
        {
            var s = c.S; var rc = new StackPanel(); rc.Children.Add(Ui.Label("PER-APP RULES"));
            rc.Children.Add(Ui.Switch("Put an app's window on its monitor when it opens", s.AppRulesOn, v => { s.AppRulesOn = v; s.Save(); c.UpdateRulesTimer(); c.WriteStatus(false); }));
            rc.Children.Add(Ui.Small("Applied once, when a window of that program appears (after a moment, so the app's own placement doesn't undo it) - windows already open stay put. Games, full-screen and administrator windows are never moved, and nothing moves while a game runs: new windows wait until it ends."));
            if (s.AppRules.Count == 0) { var none = Ui.Small("No rules yet. Add one below - the program doesn't have to be open."); none.Margin = new Thickness(0, 8, 0, 0); rc.Children.Add(none); }
            var open = AppRules.OpenPrograms(c.SafeWindows());
            foreach (var r in s.AppRules.OrderBy(x => x.Process))
            {
                var rr = r; var d = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(btns, Dock.Right);
                var on = new SwitchBox { IsChecked = r.On, Style = Ui.St("Switch"), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "On / off" };
                System.Windows.Automation.AutomationProperties.SetName(on, r.Process + " rule on");
                on.Click += (o, e) => { rr.On = on.IsChecked == true; s.Save(); c.UpdateRulesTimer(); c.WriteStatus(false); };
                btns.Children.Add(on);
                btns.Children.Add(Ui.IconBtn("Delete", "Delete the rule for " + r.Process, () => { c.RemoveRule(rr); Refresh(); }));
                d.Children.Add(btns);
                var m = c.Mons.FirstOrDefault(x => x.Id == r.MonitorId);
                var t = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                t.Children.Add(new TextBlock { Text = r.Process, FontWeight = FontWeights.SemiBold, Width = 150, TextTrimming = TextTrimming.CharacterEllipsis });
                t.Children.Add(new TextBlock { Text = "->  " + (m != null ? m.Short : (r.MonitorName ?? "a monitor") + " (not connected)") + ",  " + AppRules.PlaceName(r.Place), Foreground = m != null ? Ui.Res("Text") : Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                // 1.7: a rule for a program that isn't open waits for it
                if (!open.Contains(r.Process)) t.Children.Add(new TextBlock { Text = "   ·  not open now - waits for it", FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
                d.Children.Add(t); rc.Children.Add(d);
            }
            rc.Children.Add(AddRuleBox(open));
            if (!string.IsNullOrEmpty(c.LastRuleResult)) rc.Children.Add(Ui.Small(c.LastRuleResult));
            return Ui.Card(rc);
        }
        // 1.7: add a rule - type the program's name or pick its .exe (it doesn't have to be running), or click one that's open now
        FrameworkElement AddRuleBox(List<string> open)
        {
            var s = c.S; var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            var row1 = new WrapPanel();
            var field = new Grid { Width = 280, Margin = new Thickness(0, 0, 8, 6) };
            var prog = new TextBox { Style = Ui.St("Field"), ToolTip = "The program's name or its .exe - like discord, Discord.exe or C:\\...\\Discord.exe. It doesn't have to be open." };
            System.Windows.Automation.AutomationProperties.SetName(prog, "Program for the new rule");
            var hint = new TextBlock { Text = "Program, e.g. discord.exe", Foreground = Ui.Res("Muted"), Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            field.Children.Add(prog); field.Children.Add(hint);
            prog.TextChanged += (o, e) => hint.Visibility = prog.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            row1.Children.Add(field);
            var browse = Ui.Ghost("Choose .exe...", "Pick the program's .exe file (only its name is kept - nothing is opened or started)", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Pick the program for this rule", Filter = "Programs (*.exe)|*.exe", CheckFileExists = true, DereferenceLinks = true };
                try { dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); } catch { }
                if (dlg.ShowDialog(this) == true) prog.Text = dlg.FileName;
            });
            browse.Margin = new Thickness(0, 0, 8, 6); row1.Children.Add(browse);
            box.Children.Add(row1);
            ruleError = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Pal.B(Look.IsLight ? "#B4232C" : "#FF8A80"), Margin = new Thickness(0, -2, 0, 6), Visibility = Visibility.Collapsed };
            box.Children.Add(ruleError);
            var free = open.Where(p => !s.AppRules.Any(r => r.Process == p) && p != "hallowdisplay").ToList();
            if (free.Count > 0)
            {
                var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                chips.Children.Add(new TextBlock { Text = "Open now", FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 4) });
                foreach (var p in free.Take(12))
                {
                    var pp = p;
                    var b = new Button { Content = p, Style = Ui.St("Ghost"), FontSize = 11.5, Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 4, 4), ToolTip = "Use " + p };
                    b.Click += (o, e) => { prog.Text = pp; prog.Focus(); prog.CaretIndex = prog.Text.Length; };
                    chips.Children.Add(b);
                }
                if (free.Count > 12) chips.Children.Add(new TextBlock { Text = "+" + (free.Count - 12) + " more - type the name", FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 4) });
                box.Children.Add(chips);
            }
            var add = new WrapPanel();
            var mc = new ComboBox { Style = Ui.St("Combo"), Width = 190, ItemsSource = c.Mons.Select(x => x.Short).ToList(), SelectedIndex = c.Mons.Count > 0 ? 0 : -1, Margin = new Thickness(0, 0, 8, 6) };
            System.Windows.Automation.AutomationProperties.SetName(mc, "Monitor for the new rule");
            var plc = new ComboBox { Style = Ui.St("Combo"), Width = 150, ItemsSource = AppRules.Places.Select(AppRules.PlaceName).ToList(), SelectedIndex = 0, Margin = new Thickness(0, 0, 8, 6) };
            System.Windows.Automation.AutomationProperties.SetName(plc, "Where on the monitor");
            Action addIt = () =>
            {
                if (mc.SelectedIndex < 0) { ShowRuleError("Pick a monitor"); return; }
                var err = c.AddRule(prog.Text, c.Mons[mc.SelectedIndex], AppRules.Places[Math.Max(0, plc.SelectedIndex)]);
                if (err != null) { ShowRuleError(err); prog.Focus(); return; }
                Refresh();
            };
            var ab = Ui.Btn("Add rule", "Put this program's new windows on that monitor (Enter in the name box)", () => addIt());
            ab.Margin = new Thickness(0, 0, 8, 6);
            prog.KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; addIt(); } };
            prog.TextChanged += (o, e) => ShowRuleError(null);
            add.Children.Add(mc); add.Children.Add(plc); add.Children.Add(ab);
            if (s.AppRules.Count > 0) { var now = Ui.Ghost("Apply rules now", "Move every open window that has a rule (not only new ones)", () => { c.ApplyRulesNow(); Refresh(); }); now.Margin = new Thickness(0, 0, 0, 6); add.Children.Add(now); }
            box.Children.Add(add);
            RuleProgramBox = prog;
            return box;
        }
        TextBlock ruleError;
        public TextBox RuleProgramBox;   // tests / snapshots: the program field of "add a rule"
        public void ShowRuleError(string text)
        {
            if (ruleError == null) return;
            ruleError.Text = text ?? ""; ruleError.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }
        FrameworkElement LayoutRow(string title, string sub, Action restore, Action forget)
        {
            var d = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(btns, Dock.Right);
            var r = Ui.Ghost("Restore", "Put windows back like this", restore); r.Margin = new Thickness(6, 0, 6, 0); btns.Children.Add(r);
            btns.Children.Add(Ui.IconBtn("Forget", "Forget this layout", forget));
            d.Children.Add(btns);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            t.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
            d.Children.Add(t);
            return d;
        }
        static string When(string iso)
        {
            DateTime t; if (!DateTime.TryParse(iso, out t)) return "some time ago";
            var d = DateTime.Now - t;
            if (Snap.On) return "today " + t.ToString("HH:mm");
            if (d.TotalMinutes < 1) return "just now"; if (d.TotalHours < 1) return (int)d.TotalMinutes + " min ago";
            if (t.Date == DateTime.Today) return "today " + t.ToString("HH:mm");
            return t.ToString("d MMM HH:mm");
        }

        // ================================================================ night mode + only this screen
        void NightPage(StackPanel sp)
        {
            H1("Night mode and colour", "A warm tint on your monitors through their colour ramps - by hand or on a schedule - and each monitor's colour temperature all day. Your colour calibration stays underneath.", sp);
            var s = c.S; var n = new StackPanel();
            n.Children.Add(Ui.Label("NIGHT MODE"));
            n.Children.Add(Ui.Switch("Night mode on now", c.NightWanted, v => { c.SetNight(v); Refresh(); }));
            var sched = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            var sw = Ui.Switch("On a schedule, from", s.NightScheduled, v => { s.NightScheduled = v; s.Save(); c.ApplyNight(false); Refresh(); });
            sw.Margin = new Thickness(0, 0, 10, 0); sched.Children.Add(sw);
            var from = new TextBox { Style = Ui.St("Field"), Text = s.NightFrom, Width = 70, ToolTip = "24-hour time, e.g. 21:00" };
            var to = new TextBox { Style = Ui.St("Field"), Text = s.NightTo, Width = 70, ToolTip = "24-hour time, e.g. 07:00" };
            Action saveTimes = () => { if (NightMath.Minutes(from.Text) >= 0) s.NightFrom = from.Text.Trim(); if (NightMath.Minutes(to.Text) >= 0) s.NightTo = to.Text.Trim(); from.Text = s.NightFrom; to.Text = s.NightTo; s.Save(); c.ApplyNight(false); };
            from.LostKeyboardFocus += (o, e) => saveTimes(); to.LostKeyboardFocus += (o, e) => saveTimes();
            sched.Children.Add(from); sched.Children.Add(new TextBlock { Text = "to", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) }); sched.Children.Add(to);
            n.Children.Add(sched);
            var wr = Row2(100); wr.Margin = new Thickness(0, 12, 0, 0);
            Put(wr, new TextBlock { Text = "Warmth", VerticalAlignment = VerticalAlignment.Center }, 0);
            var warm = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = (NightMath.Neutral - s.NightKelvin) * 100.0 / (NightMath.Neutral - NightMath.Warmest), Foreground = Pal.B("#FFB060"), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(warm, "Warmth");
            var kv = new TextBlock { Text = s.NightKelvin + " K", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            apply.Tick += (o, e) => { apply.Stop(); s.Save(); c.ApplyNight(true); };
            warm.ValueChanged += (o, e) => { s.NightKelvin = (int)Math.Round((NightMath.Neutral - warm.Value * (NightMath.Neutral - NightMath.Warmest) / 100.0) / 50.0) * 50; kv.Text = s.NightKelvin + " K"; apply.Stop(); apply.Start(); };
            Put(wr, warm, 1); Put(wr, kv, 2); n.Children.Add(wr);
            // 1.5: fade the tint and colour temperature instead of one step
            var fr = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            fr.Children.Add(new TextBlock { Text = "Fade", Width = 100, VerticalAlignment = VerticalAlignment.Center });
            var fcb = new ComboBox { Style = Ui.St("Combo"), Width = 170, ItemsSource = TintFade.Choices.Select(TintFade.Text).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(TintFade.Choices, s.TintFadeSec)), ToolTip = "How long night mode and colour changes take to glide in" };
            System.Windows.Automation.AutomationProperties.SetName(fcb, "Fade");
            fcb.SelectionChanged += (o, e) => { s.TintFadeSec = TintFade.Choices[Math.Max(0, fcb.SelectedIndex)]; s.Save(); c.WriteStatus(false); };
            fr.Children.Add(fcb);
            var fnote = new TextBlock { Text = "night mode and colour changes glide in" + (c.TintRefusals > 0 ? " - Windows stopped a fade " + c.TintRefusals + "x, so it ended in one step" : ""), FontSize = 11.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
            fr.Children.Add(fnote); n.Children.Add(fr);
            n.Children.Add(new TextBlock { Text = "Monitors", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 2) });
            foreach (var m in c.Mons)
            {
                var mm = m;
                var d = new DockPanel();
                double got; var state = c.NightStrength.TryGetValue(m.Id, out got) ? (got <= 0 ? "Windows refused a tint here" : got >= 0.999 ? "full tint" : "Windows allowed " + (int)Math.Round(got * 100) + "% of the tint") : "";
                if (m.HdrOn) state = "HDR is on - Windows ignores colour ramps in HDR";
                var st = new TextBlock { Text = state, FontSize = 11.5, Foreground = got <= 0 && state.Length > 0 || m.HdrOn ? Pal.B("#FFB060") : Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                DockPanel.SetDock(st, Dock.Right); d.Children.Add(st);
                d.Children.Add(Ui.Switch(m.Short, !s.NightSkip.Contains(m.Id), v => { if (v) s.NightSkip.Remove(mm.Id); else if (!s.NightSkip.Contains(mm.Id)) s.NightSkip.Add(mm.Id); s.Save(); c.ApplyNight(false); Refresh(); }));
                n.Children.Add(d);
            }
            n.Children.Add(Note("Windows limits how far a colour ramp may stray from normal (it depends on the PC). If the full tint is refused, a weaker one is used and shown above. HDR monitors and some graphics drivers ignore colour ramps, and Windows' own Night light or another tint app can fight with this one - use one of them. Ramps are put back when night mode ends, when Hallow Display quits, and after a crash on the next start.", "circle-info", false));
            sp.Children.Add(Ui.Card(n));
            sp.Children.Add(SunColourCard());
            sp.Children.Add(ColourCard());
            sp.Children.Add(IccCard());

            var o2 = new StackPanel();
            o2.Children.Add(Ui.Label("ONLY THIS SCREEN"));
            o2.Children.Add(new TextBlock { Text = "Keeps one screen on and turns the others black - for a film, a game, or the middle of the night.", TextWrapping = TextWrapping.Wrap });
            o2.Children.Add(Ui.Small("How: a black window covers each other screen (it never takes focus; double-click it, the tray menu or the hotkey brings the screens back). This is the reliable way: every monitor and TV supports it, and Windows keeps the screens connected, so no window moves."));
            var ddc = Ui.Switch("Use monitor standby (DDC/CI) instead, when every other monitor says it can - saves power, but many monitors then look unplugged to Windows, which moves your windows", s.OnlyUsesDdc, v => { s.OnlyUsesDdc = v; s.Save(); });
            ddc.Margin = new Thickness(0, 10, 0, 0); o2.Children.Add(ddc);
            var br = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (c.OnlyOn) { var all = Ui.Btn("Show all screens", "Bring every screen back", () => { c.OnlyOff(); Refresh(); }); br.Children.Add(all); }
            else foreach (var m in c.Mons) { var mm = m; var b = Ui.Btn("Only this screen", "Keep " + m.Short + " on, black out the others", () => { var e = c.OnlyThis(mm); if (e != null) Ask.Fail(this, "Couldn't switch to one screen", e); Refresh(); }); b.Content = "Only " + m.Short; b.Margin = new Thickness(0, 0, 8, 8); br.Children.Add(b); }
            o2.Children.Add(br);
            sp.Children.Add(Ui.Card(o2));
        }

        // 1.5: colour temperature that follows the sun - warm in the evening, each monitor's own colour by day
        FrameworkElement SunColourCard()
        {
            var s = c.S; var n = new StackPanel();
            n.Children.Add(Ui.Label("COLOUR FOLLOWS THE SUN"));
            n.Children.Add(Ui.Switch("Warm in the evening, each monitor's own colour by day", s.TempFollowsSun, v => { c.SetTempFollowsSun(v); Refresh(); }));
            var er = Row2(100); er.Margin = new Thickness(0, 10, 0, 0);
            Put(er, new TextBlock { Text = "Evening", VerticalAlignment = VerticalAlignment.Center }, 0);
            var ev = new TextBlock { Text = s.TempEvening + " K", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var es = new Slider { Style = Ui.St("HFader"), Minimum = ColourTemp.Min, Maximum = ColourTemp.Neutral, Value = s.TempEvening, SmallChange = 50, LargeChange = 500, Foreground = Pal.B("#FFB060"), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(es, "Evening colour temperature");
            var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            apply.Tick += (o, e) => { apply.Stop(); s.Save(); c.UpdateSunTemp(true); };
            var followShared = new List<Action>();   // 1.6: rows still on the shared evening move with it
            es.ValueChanged += (o, e) => { s.TempEvening = Math.Min(ColourTemp.Neutral, ColourTemp.Clamp((int)es.Value)); ev.Text = s.TempEvening + " K"; foreach (var f in followShared) f(); apply.Stop(); apply.Start(); };
            Put(er, es, 1); Put(er, ev, 2); n.Children.Add(er);
            // 1.6: each monitor can have its own evening colour (default: the shared one above)
            n.Children.Add(new TextBlock { Text = "Evening per monitor", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0) });
            n.Children.Add(Ui.Small("A warm TV can stop at 5000 K while the desk monitors go to 4000 K. Without its own, a monitor uses the evening above."));
            foreach (var m in c.Mons)
            {
                var mm = m; var own = c.OwnEvening(m); var k = c.EveningFor(m);
                var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                name.Children.Add(new TextBlock { Text = m.Short, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                name.Children.Add(new TextBlock { Text = own ? "its own evening" : "same as above", FontSize = 11, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                Put(g, name, 0);
                var val = new TextBlock { Text = k + " K", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = own ? Ui.Res("Text") : Ui.Res("Muted") };
                var sl = new Slider { Style = Ui.St("HFader"), Minimum = ColourTemp.Min, Maximum = ColourTemp.Neutral, Value = k, SmallChange = 50, LargeChange = 500, Foreground = Pal.B("#FFB060"), VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 4, 0), IsEnabled = own, Opacity = own ? 1 : 0.35, ToolTip = own ? "Its own evening colour" : "Uses the evening above - pick Own to set one for this monitor" };
                System.Windows.Automation.AutomationProperties.SetName(sl, m.Short + " evening colour temperature");
                var mapply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                mapply.Tick += (o, e) => { mapply.Stop(); c.SetEvening(mm, SunColour.Clamp((int)sl.Value)); };
                bool quiet = false;
                sl.ValueChanged += (o, e) => { val.Text = SunColour.Clamp((int)sl.Value) + " K"; if (!quiet && sl.IsEnabled) { mapply.Stop(); mapply.Start(); } };
                if (!own) followShared.Add(() => { quiet = true; sl.Value = s.TempEvening; quiet = false; });
                Put(g, sl, 1); Put(g, val, 2);
                var pill = new SwitchToggle { Content = "Own", Style = Ui.St("Pill"), IsChecked = own, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = own ? "Back to the evening above" : "Give " + m.Short + " its own evening colour" };
                System.Windows.Automation.AutomationProperties.SetName(pill, m.Short + " own evening colour");
                pill.Click += (o, e) => { mapply.Stop(); c.SetEvening(mm, pill.IsChecked == true ? c.EveningFor(mm) : 0); Refresh(); };
                Put(g, pill, 3);
                n.Children.Add(g);
            }
            var st = new TextBlock { Text = c.SunTempText(), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0) };
            if (s.TempFollowsSun && c.SunPlace == null) st.Foreground = Pal.B("#FFB060");
            n.Children.Add(st);
            n.Children.Add(Note("Uses the place and glide from Brightness > Follow the sun (" + (c.SunPlace != null ? c.SunPlace.Name : "not set yet") + "). By day each monitor keeps its own colour temperature (below); after sunset it glides to its evening colour (its own, or the one above) - never cooler than the monitor's own colour. While a game runs the colour stays where it is, and it catches up afterwards. Night mode's tint still goes on top. Off by default.", "circle-info", false));
            return Ui.Card(n);
        }

        // 1.2: colour temperature per monitor - warm / neutral / cool or your own kelvin, under the night tint
        FrameworkElement ColourCard()
        {
            var s = c.S; var n = new StackPanel();
            n.Children.Add(Ui.Label("COLOUR TEMPERATURE"));
            n.Children.Add(Ui.Small("All day, per monitor - match a warm TV to a cool monitor, or calm a blue panel down. It's the same colour ramp as night mode (night mode's tint goes on top), so your calibration stays underneath. A game profile can set its own while the game runs."));
            foreach (var m in c.Mons)
            {
                var mm = m; var own = c.OwnTemp(m); var prof = c.ProfileTemp(m);
                var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                Put(g, new TextBlock { Text = m.Short, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) }, 0);
                var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var val = new TextBlock { Text = own + " K", FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var sl = new Slider { Style = Ui.St("HFader"), Minimum = ColourTemp.Min, Maximum = ColourTemp.Max, Value = own, Foreground = Pal.B(own < ColourTemp.Neutral ? "#FFB060" : "#58A6FF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0), SmallChange = 50, LargeChange = 500 };
                System.Windows.Automation.AutomationProperties.SetName(sl, m.Short + " colour temperature");
                var apply = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                apply.Tick += (o, e) => { apply.Stop(); c.SetTemp(mm, (int)sl.Value); };
                bool quiet = false;
                foreach (var k in new[] { ColourTemp.Warm, ColourTemp.Neutral, ColourTemp.Cool })
                {
                    var kk = k; var tb = new SwitchToggle { Content = ColourTemp.Name(k), Style = Ui.St("Pill"), IsChecked = own == k, Margin = new Thickness(0, 0, 6, 0), ToolTip = ColourTemp.Text(k) };
                    tb.Click += (o, e) => { quiet = true; sl.Value = kk; quiet = false; apply.Stop(); c.SetTemp(mm, kk); Refresh(); };
                    chips.Children.Add(tb);
                }
                sl.ValueChanged += (o, e) => { var k = ColourTemp.Clamp((int)sl.Value); val.Text = k + " K"; sl.Foreground = Pal.B(k < ColourTemp.Neutral ? "#FFB060" : "#58A6FF"); if (!quiet) { apply.Stop(); apply.Start(); } };
                Put(g, chips, 1); Put(g, sl, 2); Put(g, val, 3);
                n.Children.Add(g);
                double got; string note = null;
                if (m.HdrOn) note = "HDR is on - Windows ignores colour ramps in HDR";
                else if (prof > 0) note = "The running game's profile sets " + ColourTemp.Text(prof) + " until it closes";
                else if (own != ColourTemp.Neutral && c.NightStrength.TryGetValue(m.Id, out got)) note = got <= 0 ? "Windows refused a colour ramp here" : got >= 0.999 ? null : "Windows allowed " + (int)Math.Round(got * 100) + "% of it";
                if (note != null) { var t = Ui.Small(note); t.Margin = new Thickness(170, 2, 0, 0); t.Foreground = Pal.B("#FFB060"); n.Children.Add(t); }
            }
            n.Children.Add(Note("Warm is 5000 K, neutral 6500 K (no change), cool 7500 K; the slider goes from 3000 to 9300 K. Cooler than neutral lowers red and green a little instead of raising blue (a ramp can't go above full). Same limits as night mode: HDR and some drivers ignore ramps, and Windows may only allow part of a strong change.", "circle-info", false));
            return Ui.Card(n);
        }

        // 1.4: colour profiles (ICC) per monitor - switch or reset, each a 15-second test
        FrameworkElement IccCard()
        {
            var n = new StackPanel();
            n.Children.Add(Ui.Label("COLOUR PROFILES (ICC)"));
            n.Children.Add(Ui.Small("The colour profile Windows uses for each monitor: what colour-managed apps (photo editors, browsers) read, and the calibration curve a calibrated profile brings. A switch or a reset changes only your own Windows account's setting and is tried for 15 seconds first - do nothing and it goes back."));
            if (c.Engine.TrialRunning) n.Children.Add(Note(c.Engine.TrialText + " - waiting for Keep changes or Go back.", "stopwatch", true));
            List<string> files; try { files = c.Colour.Installed(); } catch { files = new List<string>(); }
            foreach (var m in c.Mons)
            {
                var mm = m; ColourState st; try { st = c.Colour.Get(m); } catch { st = new ColourState(); }
                var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                var head = new WrapPanel();
                head.Children.Add(new TextBlock { Text = m.Short, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                head.Children.Add(Chip(st.PerUser ? "YOUR PROFILE" : "WINDOWS' DEFAULT", false));
                box.Children.Add(head);
                var inUse = Ui.Small("In use: " + ColourText.Pretty(st.InUse) + (m.HdrOn ? "  ·  HDR is on - Windows uses its HDR (advanced colour) profile while it is" : "")); box.Children.Add(inUse);
                var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var cb = new ComboBox { Style = Ui.St("Combo"), Width = 280, Margin = new Thickness(0, 0, 8, 6), ItemsSource = files.Select(ColourText.Pretty).ToList(), ToolTip = "Colour profiles installed in Windows" };
                var cur = files.FindIndex(f => ColourText.Same(f, st.InUse)); cb.SelectedIndex = cur;
                var tryIt = Ui.Btn("Try for 15 seconds", "Switch now - it goes back by itself unless you press Keep changes", null); tryIt.Margin = new Thickness(0, 0, 8, 6);
                Func<bool> differs = () => cb.SelectedIndex >= 0 && !ColourText.Same(files[cb.SelectedIndex], st.InUse);
                tryIt.IsEnabled = differs() && !c.Engine.TrialRunning;
                cb.SelectionChanged += (o, e) => tryIt.IsEnabled = differs() && !c.Engine.TrialRunning;
                tryIt.Click += (o, e) => { if (cb.SelectedIndex < 0) return; var err = c.TryColour(mm, files[cb.SelectedIndex], this); if (err != null) Ask.Fail(this, "Couldn't change the colour profile", err); Refresh(); };
                var reset = Ui.Ghost("Reset to default", "Stop using your own profile for this monitor - Windows' default comes back (tried for 15 seconds first)", () => { var err = c.TryColour(mm, null, this); if (err != null) Ask.Fail(this, "Couldn't change the colour profile", err); Refresh(); });
                reset.Margin = new Thickness(0, 0, 0, 6); reset.IsEnabled = st.PerUser && !c.Engine.TrialRunning;
                row.Children.Add(cb); row.Children.Add(tryIt); row.Children.Add(reset);
                box.Children.Add(row);
                n.Children.Add(box);
            }
            if (files.Count == 0) n.Children.Add(Ui.Small("Windows' colour folder has no profiles."));
            var more = new WrapPanel { Margin = new Thickness(-10, 8, 0, 0) };
            more.Children.Add(Ui.Ghost("Open Windows' Colour Management", "Add, remove or inspect profiles (Windows' own tool)", () => c.OpenColourThing("colour-management")));
            n.Children.Add(more);
            n.Children.Add(Note("New profiles come from the monitor maker's driver, a calibration tool, or Windows' Colour Management (above). With night mode or a colour temperature on, Hallow Display keeps laying its ramp on the curve it saved first - switch them off before changing to a calibrated profile, then on again.", "circle-info", false));
            return Ui.Card(n);
        }

        // ================================================================ 1.4: HDR - state, SDR content brightness, quick switches, calibration
        void HdrPage(StackPanel sp)
        {
            H1("HDR", "Each monitor's HDR state and how bright Windows makes ordinary (SDR) content in HDR, quick switches that are tried for 15 seconds first, and a short guide to calibrating HDR with Windows' own tool.", sp);
            if (c.Engine.TrialRunning) { var nb = Note(c.Engine.TrialText + " - waiting for Keep changes or Go back.", "stopwatch", true); nb.Background = Ui.Res("Panel"); nb.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(nb); }
            var n = new StackPanel(); n.Children.Add(Ui.Label("MONITORS"));
            foreach (var m in c.Mons)
            {
                var mm = m;
                var d = new DockPanel { Margin = new Thickness(0, 6, 0, 8) };
                if (m.HdrSupported)
                {
                    var sw = Ui.Switch("HDR", m.HdrOn, on => { var err = c.TryChange(mm, null, on, this); if (err != null) Ask.Fail(this, "Couldn't change HDR", err); Refresh(); });
                    sw.IsEnabled = !c.Engine.TrialRunning; sw.VerticalAlignment = VerticalAlignment.Center; sw.ToolTip = "Switch HDR " + (m.HdrOn ? "off" : "on") + " - tried for 15 seconds first";
                    DockPanel.SetDock(sw, Dock.Right); d.Children.Add(sw);
                }
                var tx = new StackPanel();
                var head = new WrapPanel();
                head.Children.Add(new TextBlock { Text = m.Short, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                head.Children.Add(Chip(!m.HdrSupported ? "NO HDR" : m.HdrOn ? "HDR ON" : "HDR OFF", m.HdrOn));
                tx.Children.Add(head);
                string line;
                if (!m.HdrSupported) line = "Windows doesn't offer HDR for this monitor (or over this cable / at this refresh rate).";
                else if (!m.HdrOn) line = "SDR content brightness applies while HDR is on.";
                else { var nits = c.SdrFor(m); line = nits < 0 ? "SDR content brightness: Windows didn't say." : "SDR content brightness: " + nits + " nits (Windows' slider at " + ColourText.SdrSliderPercent(nits) + ")"; }
                tx.Children.Add(Ui.Small(line + "  ·  " + m.Mode + "  ·  " + m.Connection));
                d.Children.Add(tx);
                n.Children.Add(d);
            }
            var qs = new WrapPanel { Margin = new Thickness(-10, 4, 0, 0) };
            qs.Children.Add(Ui.Ghost("Windows' HDR settings", "SDR content brightness, HDR video streaming, Auto HDR - Windows' own page", () => c.OpenColourThing("hdr-settings")));
            n.Children.Add(qs);
            n.Children.Add(Note("SDR content brightness is shown, not changed: Windows has no supported way for other apps to set it, so use Windows' HDR settings. Game profiles can switch HDR per game (Game profiles page).", "circle-info", false));
            sp.Children.Add(Ui.Card(n));

            var g = new StackPanel(); g.Children.Add(Ui.Label("CALIBRATE HDR"));
            g.Children.Add(new TextBlock { Text = "Windows HDR Calibration teaches Windows what your monitor can really show, so HDR games aren't washed out or clipped. It takes about five minutes per monitor.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            int i = 1;
            foreach (var step in ColourText.CalibrationSteps)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var num = new TextBlock { Text = (i++) + ".", Width = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted") }; DockPanel.SetDock(num, Dock.Left); row.Children.Add(num);
                row.Children.Add(new TextBlock { Text = step, TextWrapping = TextWrapping.Wrap });
                g.Children.Add(row);
            }
            bool have; try { have = c.Colour.CalibrationAppInstalled(); } catch { have = false; }
            var br = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            if (have)
            {
                var open = new Button { Content = "Open Windows HDR Calibration", Style = Ui.St("Accent"), Padding = new Thickness(16, 8, 16, 8), ToolTip = "Windows' own calibration app" };
                open.IsEnabled = c.Mons.Any(x => x.HdrOn);
                open.Click += (o, e) => c.OpenColourThing("calibration");
                br.Children.Add(open);
                if (!c.Mons.Any(x => x.HdrOn)) br.Children.Add(new TextBlock { Text = "Turn HDR on for a monitor first.", Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            }
            else
            {
                br.Children.Add(Ui.Btn("Get Windows HDR Calibration", "Opens its page in the Microsoft Store - a free app from Microsoft", () => c.OpenColourThing("store")));
                br.Children.Add(new TextBlock { Text = "Not installed - it's a free Microsoft app. Hallow Display only opens its Store page.", Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
            }
            g.Children.Add(br);
            sp.Children.Add(Ui.Card(g));
        }

        // ================================================================ settings
        void SettingsPage(StackPanel sp)
        {
            H1("Settings", null, sp);
            var s = c.S;
            var b = new StackPanel(); b.Children.Add(Ui.Label("BRIGHTNESS"));
            var sr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            sr.Children.Add(new TextBlock { Text = "Hotkey step", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var steps = new[] { 5, 10, 15, 20 };
            var st = new ComboBox { Style = Ui.St("Combo"), Width = 110, ItemsSource = steps.Select(x => x + "%").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(steps, s.Step)) };
            st.SelectionChanged += (o, e) => { s.Step = steps[st.SelectedIndex]; s.Save(); };
            sr.Children.Add(st); b.Children.Add(sr);
            b.Children.Add(Ui.Switch("Scroll over the tray icon to dim or brighten every monitor (half a step per notch)", s.WheelOnIcon, v => { s.WheelOnIcon = v; s.Save(); }));
            b.Children.Add(Ui.Switch("Show a small brightness indicator near the tray when a hotkey, the wheel or a preset changes it (never over a full-screen game)", s.Osd, v => { s.Osd = v; s.Save(); c.WriteStatus(false); }));
            b.Children.Add(Ui.Small("Brightness changes are sent at most once every 150 ms per monitor - DDC/CI is slow, and many monitors drop commands that come faster."));
            sp.Children.Add(Ui.Card(b));

            var hk = new StackPanel(); hk.Children.Add(Ui.Label("HOTKEYS"));
            hk.Children.Add(Ui.Small("None are set at first - the obvious keys belong to Hallow Mixer (Ctrl+Alt+PageUp / PageDown / Up / Down), Hallow Capture and Hallow Clips. Click a box and press the keys you want (Ctrl+Alt+Shift+Up / Down work well); Backspace clears it."));
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
            int r = 0;
            foreach (var a in Hotkeys.Actions)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lab = new TextBlock { Text = Hotkeys.Label(a), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(lab, r); grid.Children.Add(lab);
                var box = new TextBox { Style = Ui.St("Field"), IsReadOnly = true, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 8, 4), ToolTip = "Click, then press the keys" };
                Recorder(box, a);
                Grid.SetRow(box, r); Grid.SetColumn(box, 1); grid.Children.Add(box); keyBoxes[a] = box;
                var note = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted") };
                Grid.SetRow(note, r); Grid.SetColumn(note, 2); grid.Children.Add(note); keyNotes[a] = note;
                r++;
            }
            hk.Children.Add(grid);
            // 1.6: input switching per monitor and input - none set at first; every press asks first, on a screen that stays on
            var inMons = c.Physical.Where(m => m.CanInput && Vcp.Inputs(m.Vcp).Count > 0).ToList();
            if (inMons.Count > 0)
            {
                hk.Children.Add(new TextBlock { Text = "Switch a monitor's input", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0) });
                hk.Children.Add(Ui.Small("Off until you give one a key. Every press asks first - on a monitor that stays on the PC - and says how to come back (the monitor's own input button). Not while a game runs."));
                var ig = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                ig.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) }); ig.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); ig.ColumnDefinitions.Add(new ColumnDefinition());
                int ir = 0;
                foreach (var m in inMons)
                {
                    // the monitor's name once (long names don't push the input off the row), then a row per input it lists
                    ig.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var mh = new TextBlock { Text = m.Short, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, ir == 0 ? 2 : 10, 0, 0) };
                    Grid.SetRow(mh, ir); Grid.SetColumnSpan(mh, 3); ig.Children.Add(mh); ir++;
                    foreach (var inp in Vcp.Inputs(m.Vcp))
                    {
                        var a = InputSwitch.Action(m.Id, inp.Key);
                        ig.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        var lab = new TextBlock { Text = "To " + inp.Value + (inp.Key == m.Input ? "  (now)" : ""), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = c.KeyLabel(a) };
                        Grid.SetRow(lab, ir); ig.Children.Add(lab);
                        var box = new TextBox { Style = Ui.St("Field"), IsReadOnly = true, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 8, 4), ToolTip = "Click, then press the keys" };
                        System.Windows.Automation.AutomationProperties.SetName(box, c.KeyLabel(a) + " hotkey");
                        Recorder(box, a);
                        Grid.SetRow(box, ir); Grid.SetColumn(box, 1); ig.Children.Add(box); keyBoxes[a] = box;
                        var note = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted") };
                        Grid.SetRow(note, ir); Grid.SetColumn(note, 2); ig.Children.Add(note); keyNotes[a] = note;
                        ir++;
                    }
                }
                hk.Children.Add(ig);
            }
            var sug = Ui.Btn("Suggest free keys", "Fills the empty boxes for brighter / dimmer, only this screen, all screens back and put windows back with Ctrl+Alt+Shift keys no Hallow app uses", () =>
            {
                var add = Hotkeys.Suggest(c.Keys, k => { var h = Hotkey.Parse(k); return Hotkeys.TypesSomething(h) || c.TakenKeys.Any(t => t.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase)); });
                foreach (var kv in add) s.Keys[kv.Key] = kv.Value;
                s.Save(); c.ApplyHotkeys(); FillKeys();
                Ask.Tell(this, "Suggest free keys", add.Count == 0 ? "Nothing to suggest - those actions already have keys (or the suggested keys are taken)." : "Set: " + string.Join(", ", add.Select(kv => Hotkeys.Label(kv.Key) + " = " + kv.Value)) + ".");
            });
            sug.HorizontalAlignment = HorizontalAlignment.Left; sug.Margin = new Thickness(0, 8, 0, 0); hk.Children.Add(sug);
            sp.Children.Add(Ui.Card(hk));
            FillKeys();

            var lk = new StackPanel(); lk.Children.Add(Ui.Label("LOOK AND HALLOW FAMILY"));
            var lr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            lr.Children.Add(new TextBlock { Text = "Light or dark", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var looks = new[] { Look.Follow, Look.Light, Look.Dark };
            var lc = new ComboBox { Style = Ui.St("Combo"), Width = 230, ItemsSource = new[] { "Same as Hallow (theme.json)", "Light", "Dark" }, SelectedIndex = Math.Max(0, Array.IndexOf(looks, s.Look)) };
            lc.SelectionChanged += (o, e) => { s.Look = looks[lc.SelectedIndex]; s.Save(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); };
            lr.Children.Add(lc); lk.Children.Add(lr);
            lk.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", s.UseHallowAccent, v => { s.UseHallowAccent = v; s.Save(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); }));
            lk.Children.Add(Ui.Switch("Use the Hallow icon (when Hallow Hub runs, Display is in its tray menu instead of having its own icon)", s.UseHallowIcon, v => { s.UseHallowIcon = v; s.Save(); }));
            sp.Children.Add(Ui.Card(lk));

            var ab = new StackPanel(); ab.Children.Add(Ui.Label("ABOUT"));
            updateLine = Ui.Small("Hallow Display " + Program.Version + ".  " + (c.UpdateText ?? "Checks GitHub for updates once a day and always asks before installing.")); ab.Children.Add(updateLine);
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var up = Ui.Btn("Check for updates", "Looks for a newer version on GitHub (asks before installing)", () => { if (c.HasUpdate) c.InstallUpdate(this); else { c.CheckForUpdate(true); Refresh(); } }); up.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(up);
            var cr = Ui.Btn("Crash reports", "Reports stay on this PC", () => { try { Directory.CreateDirectory(Crash.Dir); Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { } }); cr.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(cr);
            row.Children.Add(Ui.Ghost("Quit", "Close Hallow Display - display changes it made are put back first", () => c.Quit()));
            ab.Children.Add(row);
            ab.Children.Add(Ui.Small("Everything stays on this PC. Other Hallow apps see monitor names and settings, never your window titles. \"HallowDisplay.exe --probe\" prints a read-only report of your monitors (for bug reports). Icons: Font Awesome Free (CC BY 4.0)."));
            sp.Children.Add(Ui.Card(ab));
        }
        void FillKeys()
        {
            var keys = c.Keys; var taken = c.TakenKeys;
            foreach (var kv in keyBoxes)
            {
                if (kv.Value.IsKeyboardFocused) continue;
                string k; if (!keys.TryGetValue(kv.Key, out k)) k = ""; kv.Value.Text = string.IsNullOrEmpty(k) ? "(none)" : k;   // 1.6: input keys are only listed when set
                var hit = !string.IsNullOrEmpty(k) && taken.Any(t => t.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase));
                keyNotes[kv.Key].Text = hit ? "taken by another app" : ""; keyNotes[kv.Key].Foreground = hit ? Pal.B("#FFB060") : Ui.Res("Muted");
            }
        }
        void Recorder(TextBox box, string action)
        {
            box.GotKeyboardFocus += (s, e) => { c.SuspendHotkeys(); box.Text = "Press the keys..."; };
            box.LostKeyboardFocus += (s, e) => { c.ApplyHotkeys(); FillKeys(); };
            box.PreviewKeyDown += (s, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                if (key == Key.Escape) { Keyboard.ClearFocus(); FocusManager.SetFocusedElement(this, this); return; }
                if (key == Key.Back || key == Key.Delete) { if (InputSwitch.IsAction(action)) c.S.Keys.Remove(action); else c.S.Keys[action] = ""; c.S.Save(); box.Text = "(none)"; return; }
                var hk = Hotkey.FromKey(key, Keyboard.Modifiers);
                if (hk.IsNone) return;
                var why = Hotkey.ReservedReason(hk) ?? (Hotkeys.TypesSomething(hk) ? hk + " types a character on your keyboard" : null) ?? Hotkeys.FamilyClash(hk.ToString());
                var other = c.Keys.Where(kv => kv.Key != action && kv.Value == hk.ToString()).Select(kv => kv.Key).FirstOrDefault();   // 1.6: input keys too
                if (other != null) why = hk + " is already used for \"" + (InputSwitch.IsAction(other) ? c.KeyLabel(other) : Hotkeys.Label(other).ToLowerInvariant()) + "\"";
                if (why != null) { keyNotes[action].Text = why; keyNotes[action].Foreground = Pal.B("#FFB060"); return; }
                c.S.Keys[action] = hk.ToString(); c.S.Save(); box.Text = hk.ToString(); keyNotes[action].Text = "";
            };
        }
    }
}
