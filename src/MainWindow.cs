// Hallow Display - the main window: Monitors (brightness, contrast, resolution / refresh / HDR with the 15-second test),
// Game profiles, Layouts, Night mode (and Only this screen), Settings (hotkeys, look, about).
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
        static readonly string[] Pages = { "monitors", "games", "layouts", "night", "settings" };
        static readonly string[] PageNames = { "Monitors", "Game profiles", "Layouts", "Night mode", "Settings" };
        readonly Dictionary<string, Slider> bright = new Dictionary<string, Slider>();
        readonly Dictionary<string, TextBlock> brightVal = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, TextBox> keyBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, TextBlock> keyNotes = new Dictionary<string, TextBlock>();
        ContentControl body; StackPanel nav; TextBlock updateLine;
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

        FrameworkElement Build()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 1, 0) };
            nav = new StackPanel { Margin = new Thickness(14, 18, 14, 14) };
            var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 2) };
            title.Children.Add(new TextBlock { Text = "HALLOW", FontSize = 19, FontWeight = FontWeights.Bold, Foreground = Accent.Brush });
            title.Children.Add(new TextBlock { Text = " Display", FontSize = 19, FontWeight = FontWeights.SemiBold });
            nav.Children.Add(title);
            nav.Children.Add(new TextBlock { Text = "v" + Program.Version, FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(5, 0, 0, 18) });
            for (int i = 0; i < Pages.Length; i++)
            {
                var id = Pages[i];
                var b = new ToggleButton { Content = PageNames[i], Style = Ui.St("Chip"), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(12, 8, 12, 8), Tag = id };
                b.Click += (s, e) => { Page = id; Refresh(); };
                nav.Children.Add(b);
            }
            left.Child = nav; g.Children.Add(left);
            body = new ContentControl();
            var sv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetColumn(sv, 1); g.Children.Add(sv);
            return g;
        }

        public void Refresh()
        {
            if (body == null) return;
            // don't pull the page out from under a drag or someone typing
            if (IsVisible && (Mouse.LeftButton == MouseButtonState.Pressed || Keyboard.FocusedElement is TextBox)) { RefreshValues(); return; }
            foreach (var b in nav.Children.OfType<ToggleButton>()) b.IsChecked = (string)b.Tag == Page;
            bright.Clear(); brightVal.Clear(); keyBoxes.Clear(); keyNotes.Clear();
            var sp = new StackPanel { Margin = new Thickness(26, 20, 26, 26) };
            switch (Page)
            {
                case "games": GamesPage(sp); break;
                case "layouts": LayoutsPage(sp); break;
                case "night": NightPage(sp); break;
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
                foreach (var m in c.Mons)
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
            into.Children.Add(new TextBlock { Text = text, FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
            var s = Ui.Small(sub ?? ""); s.Margin = new Thickness(0, 0, 0, 14); s.FontSize = 12; into.Children.Add(s); return s;
        }
        static Border Chip(string text, bool accent)
        {
            return new Border { Background = accent ? Accent.FillBrush : Pal.B("#2E2639"), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = accent ? Accent.FillTextBrush : Ui.Res("Muted") } };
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
            var b = new Border { Background = Pal.B("#1A1522"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 8, 0, 0) };
            var d = new DockPanel();
            var ic = Icons.Make(icon, 13, warn ? Pal.B("#FFB060") : Accent.Brush); ic.Margin = new Thickness(0, 1, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); d.Children.Add(ic);
            d.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Foreground = warn ? Pal.B("#FFB060") : Ui.Res("Muted") });
            b.Child = d; return b;
        }

        // ================================================================ monitors
        void MonitorsPage(StackPanel sp)
        {
            H1("Monitors", c.Mons.Count + (c.Mons.Count == 1 ? " monitor" : " monitors") + " connected. Brightness goes over DDC/CI (or Windows' own control on a laptop panel); a new resolution, refresh rate or HDR setting is tried for 15 seconds first.", sp);
            if (c.Engine.TrialRunning) { var nb = Note(c.Engine.TrialText + " - waiting for Keep changes or Go back.", "stopwatch", true); nb.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(nb); }
            if (c.Engine.ActiveGame != null) { var nb = Note(c.Engine.ActiveName + "'s display profile is on - your normal settings come back when it closes.", "gamepad", false); nb.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(nb); }
            foreach (var m in c.Mons) sp.Children.Add(MonitorCard(m));
            if (c.Mons.Count == 0) sp.Children.Add(Ui.Small("Windows reports no active monitors."));
        }
        FrameworkElement MonitorCard(Monitor m)
        {
            var sp = new StackPanel();
            var top = new DockPanel();
            var ren = Ui.Btn("Rename...", "Give this monitor your own name", () => { var n = Prompt.Ask(this, "Rename monitor", "A name for " + (m.Name ?? "this monitor") + " (empty = its own name):", m.Short); if (n != null) c.Rename(m, n); });
            DockPanel.SetDock(ren, Dock.Right); top.Children.Add(ren);
            var t = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = Icons.Make("display", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; t.Children.Add(ic);
            t.Children.Add(new TextBlock { Text = m.Short, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (m.Primary) t.Children.Add(Chip("MAIN", false));
            if (m.HdrOn) t.Children.Add(Chip("HDR", true));
            if (c.OnlyKeep != null && c.OnlyKeep != m.Id) t.Children.Add(Chip("BLACKED OUT", false));
            top.Children.Add(t); sp.Children.Add(top);
            sp.Children.Add(Ui.Small(m.Mode + "  ·  " + m.Connection + "  ·  #" + m.Index + "  ·  " + m.Id));

            // brightness / contrast
            if (m.CanBrightness)
            {
                sp.Children.Add(SliderRow("Brightness", m.Brightness, v => c.SetBrightness(m, v), m.Id, m.Via == "wmi" ? "Windows' brightness control for this built-in panel" : "DDC/CI (VCP 0x10)"));
                if (m.CanContrast) sp.Children.Add(SliderRow("Contrast", m.Contrast, v => c.SetContrast(m, v), null, "DDC/CI (VCP 0x12)"));
            }
            else
            {
                var r = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
                var again = Ui.Btn("Check again", "Ask the monitor again (after turning DDC/CI on in its menu, or changing the cable)", () => c.CheckAgain(m));
                again.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(again, Dock.Right); if (!m.Internal) r.Children.Add(again);
                r.Children.Add(new TextBlock { Text = "No brightness control.  " + (m.Probed ? m.NoBrightnessReason : "Asking the monitor..."), TextWrapping = TextWrapping.Wrap, Foreground = Pal.B("#FFB060"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(r);
            }

            // resolution / refresh
            List<DisplayMode> modes; try { modes = c.Hw.Modes(m); } catch { modes = new List<DisplayMode>(); }
            var mr = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            mr.Children.Add(new TextBlock { Text = "Resolution", Width = 100, VerticalAlignment = VerticalAlignment.Center });
            var sizes = modes.Select(x => x.Size).Distinct().ToList();
            var res = new ComboBox { Style = Ui.St("Combo"), Width = 150, ItemsSource = sizes, SelectedItem = m.Mode.Size, Margin = new Thickness(0, 0, 14, 0) };
            mr.Children.Add(res);
            mr.Children.Add(new TextBlock { Text = "Refresh rate", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var hz = new ComboBox { Style = Ui.St("Combo"), Width = 100, Margin = new Thickness(0, 0, 14, 0) };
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
            test.Click += (s, e) => { var p = picked(); if (p == null) return; var err = c.TryChange(m, p, null, this); if (err != null) MessageBox.Show(this, err, "Hallow Display"); Refresh(); };
            sp.Children.Add(mr);
            if (modes.Count == 0) sp.Children.Add(Ui.Small("Windows reports no other modes for this monitor."));

            // HDR
            if (m.HdrSupported)
            {
                var hd = Ui.Switch("HDR (tried for 15 seconds first)", m.HdrOn, on => { var err = c.TryChange(m, null, on, this); if (err != null) MessageBox.Show(this, err, "Hallow Display"); Refresh(); });
                hd.Margin = new Thickness(0, 10, 0, 0); hd.IsEnabled = !c.Engine.TrialRunning; sp.Children.Add(hd);
            }
            else sp.Children.Add(Ui.Small("No HDR on this monitor (or Windows doesn't report it)."));
            return Ui.Card(sp);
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

        // ================================================================ game profiles
        void GamesPage(StackPanel sp)
        {
            H1("Game profiles", "When a game starts, its profile sets resolution, refresh rate, HDR and brightness; when it closes - or if Hallow Display stops - everything goes back.", sp);
            var top = new StackPanel();
            top.Children.Add(Ui.Switch("Use display profiles for games", c.S.ProfilesOn, v => { c.S.ProfilesOn = v; c.S.Save(); if (!v) c.RestoreProfileNow(); Refresh(); }));
            var run = c.Games.Current;
            top.Children.Add(Ui.Small(run != null ? "Running now: " + c.Games.CurrentName + " (" + run + ".exe)" : "No game running. Games are found the way Hallow Mixer finds them: anything started from a Steam, Xbox, Epic, Riot, EA or Ubisoft library, or a game you add here."));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var addRun = Ui.Btn("Add the running game", "Make a profile for the game that's running now", () => { var k = c.Games.Current; if (k == null) return; Edit(NewProfile(k, c.Games.CurrentName), true); });
            addRun.IsEnabled = run != null && !c.S.Profiles.ContainsKey(run); addRun.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(addRun);
            var addExe = Ui.Btn("Add a game...", "Pick a game's .exe", () =>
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
            var on = new CheckBox { IsChecked = p.On, Style = Ui.St("Switch"), Margin = new Thickness(0, 0, 10, 0), ToolTip = "On / off for this game", VerticalAlignment = VerticalAlignment.Center };
            on.Click += (s, e) => { p.On = on.IsChecked == true; c.SaveProfile(p); };
            System.Windows.Automation.AutomationProperties.SetName(on, p.Name + " profile on");
            btns.Children.Add(on);
            var ed = Ui.Btn("Edit...", "Change " + p.Name + "'s display settings", () => Edit(p, false)); ed.Margin = new Thickness(0, 0, 6, 0); btns.Children.Add(ed);
            btns.Children.Add(Ui.IconBtn("Delete", "Delete " + p.Name + "'s profile", () => { if (MessageBox.Show(this, "Delete the display profile for " + p.Name + "?", "Hallow Display", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) { c.DeleteProfile(p.Key); Refresh(); } }));
            top.Children.Add(btns);
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var gi = Icons.Make("gamepad", 15, Accent.Brush); gi.Margin = new Thickness(0, 0, 10, 0); gi.VerticalAlignment = VerticalAlignment.Center; title.Children.Add(gi);
            title.Children.Add(new TextBlock { Text = p.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (c.Engine.ActiveGame == p.Key) title.Children.Add(Chip("ON NOW", true));
            else if (c.Games.Current == p.Key) title.Children.Add(Chip("PLAYING NOW", false));
            top.Children.Add(title);
            sp.Children.Add(top);
            sp.Children.Add(Ui.Small(p.Key + ".exe"));
            var any = false;
            foreach (var s in p.Monitors.Where(x => x.ChangesSomething))
            {
                any = true;
                var m = c.Mons.FirstOrDefault(x => x.Id == s.MonitorId);
                var parts = new List<string>();
                if (s.Width > 0) parts.Add(s.Width + " x " + s.Height); if (s.Hz > 0) parts.Add(s.Hz + " Hz");
                if (s.Hdr.HasValue) parts.Add("HDR " + (s.Hdr.Value ? "on" : "off")); if (s.Brightness >= 0) parts.Add("brightness " + s.Brightness + "%");
                sp.Children.Add(new TextBlock { Text = (m != null ? m.Short : (s.MonitorName ?? "A monitor") + " (not connected)") + ":  " + string.Join(",  ", parts), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = m != null ? Ui.Res("Text") : Ui.Res("Muted") });
            }
            if (!any) sp.Children.Add(new TextBlock { Text = "Changes nothing yet - click Edit... to pick settings.", Margin = new Thickness(0, 6, 0, 0), Foreground = Ui.Res("Muted") });
            return Ui.Card(sp);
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
            var save = Ui.Btn("Save layout now", "Remember where every window is, for this setup", () => { c.SaveLayout(null); Refresh(); }); save.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(save);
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
            sp.Children.Add(Note("Never moved: full-screen windows and games, minimized windows, windows on another virtual desktop, and programs running as administrator (Windows doesn't let a normal app move them). A window that was maximized is maximized on its old monitor again. Windows are recognised by program and window class (and a hash of the title - titles are never stored).", "circle-info", false));
        }
        FrameworkElement LayoutRow(string title, string sub, Action restore, Action forget)
        {
            var d = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(btns, Dock.Right);
            var r = Ui.Btn("Restore", "Put windows back like this", restore); r.Margin = new Thickness(6, 0, 6, 0); btns.Children.Add(r);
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
            H1("Night mode", "A warm tint on your monitors through their colour ramps - by hand or on a schedule. Your colour calibration stays underneath.", sp);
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

            var o2 = new StackPanel();
            o2.Children.Add(Ui.Label("ONLY THIS SCREEN"));
            o2.Children.Add(new TextBlock { Text = "Keeps one screen on and turns the others black - for a film, a game, or the middle of the night.", TextWrapping = TextWrapping.Wrap });
            o2.Children.Add(Ui.Small("How: a black window covers each other screen (it never takes focus; double-click it, the tray menu or the hotkey brings the screens back). This is the reliable way: every monitor and TV supports it, and Windows keeps the screens connected, so no window moves."));
            var ddc = Ui.Switch("Use monitor standby (DDC/CI) instead, when every other monitor says it can - saves power, but many monitors then look unplugged to Windows, which moves your windows", s.OnlyUsesDdc, v => { s.OnlyUsesDdc = v; s.Save(); });
            ddc.Margin = new Thickness(0, 10, 0, 0); o2.Children.Add(ddc);
            var br = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            if (c.OnlyOn) { var all = Ui.Btn("Show all screens", "Bring every screen back", () => { c.OnlyOff(); Refresh(); }); br.Children.Add(all); }
            else foreach (var m in c.Mons) { var mm = m; var b = Ui.Btn("Only this screen", "Keep " + m.Short + " on, black out the others", () => { var e = c.OnlyThis(mm); if (e != null) MessageBox.Show(this, e, "Hallow Display"); Refresh(); }); b.Content = "Only " + m.Short; b.Margin = new Thickness(0, 0, 8, 8); br.Children.Add(b); }
            o2.Children.Add(br);
            sp.Children.Add(Ui.Card(o2));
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
            row.Children.Add(Ui.Btn("Quit", "Close Hallow Display - display changes it made are put back first", () => c.Quit()));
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
                var k = keys[kv.Key]; kv.Value.Text = string.IsNullOrEmpty(k) ? "(none)" : k;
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
                if (key == Key.Back || key == Key.Delete) { c.S.Keys[action] = ""; c.S.Save(); box.Text = "(none)"; return; }
                var hk = Hotkey.FromKey(key, Keyboard.Modifiers);
                if (hk.IsNone) return;
                var why = Hotkey.ReservedReason(hk) ?? (Hotkeys.TypesSomething(hk) ? hk + " types a character on your keyboard" : null) ?? Hotkeys.FamilyClash(hk.ToString());
                var other = Hotkeys.Actions.FirstOrDefault(x => x != action && Hotkeys.Effective(c.S, x) == hk.ToString());
                if (other != null) why = hk + " is already used for \"" + Hotkeys.Label(other).ToLowerInvariant() + "\"";
                if (why != null) { keyNotes[action].Text = why; keyNotes[action].Foreground = Pal.B("#FFB060"); return; }
                c.S.Keys[action] = hk.ToString(); c.S.Save(); box.Text = hk.ToString(); keyNotes[action].Text = "";
            };
        }
    }
}
