// Hallow Display - one game's display profile: per monitor a resolution, refresh rate (only modes that monitor reports), HDR and
// brightness - each "Don't change" unless you pick something. Saved settings for a monitor that isn't connected are kept.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowDisplay
{
    public class ProfileEditor : Window
    {
        const string Keep = "Don't change";
        readonly Controller c; readonly GameProfile orig; readonly bool isNew;
        readonly TextBox name = new TextBox();
        readonly List<Func<MonitorSetting>> readers = new List<Func<MonitorSetting>>();
        readonly List<MonitorSetting> keptOffline = new List<MonitorSetting>();

        public ProfileEditor(Controller controller, GameProfile p, bool newOne)
        {
            c = controller; orig = p; isNew = newOne;
            Title = "Hallow Display - display profile"; Width = 720; Height = 720; MinWidth = 600; MinHeight = 420; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Ui.Prepare(this);
            Content = Build();
        }

        FrameworkElement Build()
        {
            var root = new DockPanel { Margin = new Thickness(24, 20, 24, 18) };
            var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var save = new Button { Content = "Save", Style = Ui.St("Accent"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(16, 8, 16, 8) };
            save.Click += (s, e) => Save();
            var cancel = new Button { Content = "Cancel", Style = Ui.St("Btn"), IsCancel = true, Padding = new Thickness(16, 8, 16, 8) };
            foot.Children.Add(save); foot.Children.Add(cancel);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            var head = new StackPanel(); DockPanel.SetDock(head, Dock.Top);
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            var gi = Icons.Make("gamepad", 18, Accent.Brush); gi.Margin = new Thickness(0, 0, 10, 0); gi.VerticalAlignment = VerticalAlignment.Center; t.Children.Add(gi);
            t.Children.Add(new TextBlock { Text = isNew ? "New display profile" : "Display profile", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(t);
            var nr = new DockPanel { Margin = new Thickness(0, 12, 0, 4) };
            var nl = new TextBlock { Text = "Game", Width = 100, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(nl, Dock.Left); nr.Children.Add(nl);
            name.Style = Ui.St("Field"); name.Text = orig.Name; nr.Children.Add(name);
            head.Children.Add(nr);
            head.Children.Add(Ui.Small("Turns on when " + orig.Key + ".exe starts; your normal settings come back when it closes - and on the next start if Hallow Display stops in between. Modes are never saved in Windows' settings, so a restart also undoes them."));
            root.Children.Add(head);

            var list = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var m in c.Mons) list.Children.Add(MonitorCard(m, orig.For(m.Id)));
            foreach (var s in orig.Monitors.Where(x => x.ChangesSomething && !c.Mons.Any(m => m.Id == x.MonitorId))) list.Children.Add(OfflineCard(s));
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            return root;
        }

        FrameworkElement MonitorCard(Monitor m, MonitorSetting s)
        {
            s = s ?? new MonitorSetting { MonitorId = m.Id };
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icons.Make("display", 14, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(ic);
            top.Children.Add(new TextBlock { Text = m.Short, FontSize = 14, FontWeight = FontWeights.SemiBold });
            top.Children.Add(new TextBlock { Text = "   now " + m.Mode + (m.HdrOn ? ", HDR on" : ""), Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(top);

            List<DisplayMode> modes; try { modes = c.Hw.Modes(m); } catch { modes = new List<DisplayMode>(); }
            var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 3; i++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Action<UIElement, int, int> put = (e, row, col) => { Grid.SetRow(e, row); Grid.SetColumn(e, col); g.Children.Add(e); };

            var sizes = new List<string> { Keep }; sizes.AddRange(modes.Select(x => x.Size).Distinct());
            var res = new ComboBox { Style = Ui.St("Combo"), ItemsSource = sizes, Margin = new Thickness(0, 3, 14, 3) };
            res.SelectedItem = s.Width > 0 && sizes.Contains(s.Width + " x " + s.Height) ? s.Width + " x " + s.Height : Keep;
            var hz = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(0, 3, 0, 3), Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
            Action fillHz = () =>
            {
                var size = res.SelectedItem as string; if (size == null || size == Keep) size = m.Mode.Size;
                var l = new List<string> { Keep }; l.AddRange(modes.Where(x => x.Size == size).OrderByDescending(x => x.Hz).Select(x => x.Hz + " Hz"));
                var was = hz.SelectedItem as string; hz.ItemsSource = l;
                hz.SelectedItem = was != null && l.Contains(was) ? was : s.Hz > 0 && l.Contains(s.Hz + " Hz") ? s.Hz + " Hz" : Keep;
            };
            fillHz(); res.SelectionChanged += (o, e) => fillHz();
            put(new TextBlock { Text = "Resolution", VerticalAlignment = VerticalAlignment.Center }, 0, 0); put(res, 0, 1);
            put(new TextBlock { Text = "Refresh rate", VerticalAlignment = VerticalAlignment.Center }, 0, 2); put(hz, 0, 3);

            var hdr = new ComboBox { Style = Ui.St("Combo"), ItemsSource = new[] { Keep, "On", "Off" }, Margin = new Thickness(0, 3, 14, 3), IsEnabled = m.HdrSupported,
                SelectedIndex = !s.Hdr.HasValue ? 0 : s.Hdr.Value ? 1 : 2, ToolTip = m.HdrSupported ? "HDR while the game runs" : "This monitor has no HDR (or Windows doesn't report it)" };
            put(new TextBlock { Text = "HDR", VerticalAlignment = VerticalAlignment.Center }, 1, 0); put(hdr, 1, 1);

            var bon = new CheckBox { Content = new TextBlock { Text = "Brightness" }, Style = Ui.St("Switch"), IsChecked = s.Brightness >= 0 && m.CanBrightness, IsEnabled = m.CanBrightness, Margin = new Thickness(0, 3, 0, 3) };
            var bsl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = s.Brightness >= 0 ? s.Brightness : Math.Max(0, m.Brightness), Foreground = Accent.FillBrush, Width = 150, VerticalAlignment = VerticalAlignment.Center, IsEnabled = bon.IsChecked == true };
            System.Windows.Automation.AutomationProperties.SetName(bsl, m.Short + " brightness for this game");
            var bval = new TextBlock { Text = m.CanBrightness ? (int)bsl.Value + "%" : "-", Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            bsl.ValueChanged += (o, e) => bval.Text = (int)Math.Round(bsl.Value) + "%";
            bon.Click += (o, e) => bsl.IsEnabled = bon.IsChecked == true;
            var bp = new StackPanel { Orientation = Orientation.Horizontal }; bp.Children.Add(bsl); bp.Children.Add(bval);
            put(bon, 1, 2); Grid.SetColumnSpan(bon, 1); put(bp, 1, 3);
            // 1.2: colour temperature while the game runs (gamma ramp - nothing in HDR)
            var temps = new List<int> { 0, ColourTemp.Warm, ColourTemp.Neutral, ColourTemp.Cool, 4000, 5500, 8500 };
            if (s.Kelvin > 0 && !temps.Contains(s.Kelvin)) temps.Add(s.Kelvin);
            var tc = new ComboBox { Style = Ui.St("Combo"), ItemsSource = temps.Select(k => k == 0 ? Keep : ColourTemp.Text(k)).ToList(), SelectedIndex = Math.Max(0, temps.IndexOf(s.Kelvin)), Margin = new Thickness(0, 3, 14, 3),
                ToolTip = "The monitor's colour temperature while the game runs (its own setting and night mode come back after). No effect while HDR is on." };
            put(new TextBlock { Text = "Colour", VerticalAlignment = VerticalAlignment.Center }, 2, 0); put(tc, 2, 1);
            sp.Children.Add(g);
            if (!m.CanBrightness) sp.Children.Add(Ui.Small("No brightness control: " + (m.NoBrightnessReason ?? "this monitor doesn't offer it.")));

            readers.Add(() =>
            {
                var r = new MonitorSetting { MonitorId = m.Id, MonitorName = m.Short };
                var size = res.SelectedItem as string;
                if (size != null && size != Keep) { var p = size.Split('x'); r.Width = int.Parse(p[0].Trim()); r.Height = int.Parse(p[1].Trim()); }
                var h = hz.SelectedItem as string; if (h != null && h != Keep) r.Hz = int.Parse(h.Replace(" Hz", ""));
                if (hdr.SelectedIndex == 1) r.Hdr = true; else if (hdr.SelectedIndex == 2) r.Hdr = false;
                r.Brightness = bon.IsChecked == true ? (int)Math.Round(bsl.Value) : -1;
                r.Kelvin = tc.SelectedIndex > 0 ? temps[tc.SelectedIndex] : 0;
                return r;
            });
            return Ui.Card(sp);
        }

        FrameworkElement OfflineCard(MonitorSetting s)
        {
            keptOffline.Add(s);
            var d = new DockPanel();
            var forget = Ui.IconBtn("Forget", "Forget this monitor's settings in this profile", null); DockPanel.SetDock(forget, Dock.Right); d.Children.Add(forget);
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = (s.MonitorName ?? "A monitor") + " (not connected)", FontWeight = FontWeights.SemiBold });
            t.Children.Add(Ui.Small("Its settings are kept and used whenever it's connected."));
            d.Children.Add(t);
            var card = Ui.Card(d);
            forget.Click += (o, e) => { keptOffline.Remove(s); card.Visibility = Visibility.Collapsed; };
            return card;
        }

        void Save()
        {
            var p = new GameProfile { Key = orig.Key, Name = string.IsNullOrWhiteSpace(name.Text) ? orig.Name : name.Text.Trim(), On = orig.On };
            foreach (var r in readers) { var s = r(); if (s.ChangesSomething) p.Monitors.Add(s); }
            p.Monitors.AddRange(keptOffline);
            c.SaveProfile(p);
            DialogResult = true;
        }
    }
}
