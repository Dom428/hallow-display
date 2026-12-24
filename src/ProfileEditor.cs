// Hallow Display - one game's display profile: per monitor a resolution, refresh rate (only modes that monitor reports), HDR and
// brightness, and (1.8) the monitor's picture mode and sharpness where it lists them - each "Don't change" unless you pick something. Saved settings for a monitor that isn't connected are kept.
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
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) }); g.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 170 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) }); g.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 194 });   // 1.8: these two shrink in a narrow window, nothing is cut off
            for (int i = 0; i < 4; i++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Action<UIElement, int, int> put = (e, row, col) => { Grid.SetRow(e, row); Grid.SetColumn(e, col); g.Children.Add(e); };

            var sizes = new List<string> { Keep }; sizes.AddRange(modes.Select(x => x.Size).Distinct());
            var res = new ComboBox { Style = Ui.St("Combo"), ItemsSource = sizes, Margin = new Thickness(0, 3, 14, 3) };
            res.SelectedItem = s.Width > 0 && sizes.Contains(s.Width + " x " + s.Height) ? s.Width + " x " + s.Height : Keep;
            var hz = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(0, 3, 0, 3) };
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

            var bon = new SwitchBox { Content = new TextBlock { Text = "Brightness" }, Style = Ui.St("Switch"), IsChecked = s.Brightness >= 0 && m.CanBrightness, IsEnabled = m.CanBrightness, Margin = new Thickness(0, 3, 0, 3) };
            var bsl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = s.Brightness >= 0 ? s.Brightness : Math.Max(0, m.Brightness), Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center, IsEnabled = bon.IsChecked == true };
            System.Windows.Automation.AutomationProperties.SetName(bon, m.Short + " brightness on for this game");
            System.Windows.Automation.AutomationProperties.SetName(bsl, m.Short + " brightness for this game");
            var bval = new TextBlock { Text = m.CanBrightness ? (int)bsl.Value + "%" : "-", Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
            bsl.ValueChanged += (o, e) => bval.Text = (int)Math.Round(bsl.Value) + "%";
            bon.Click += (o, e) => bsl.IsEnabled = bon.IsChecked == true;
            var bp = new DockPanel(); DockPanel.SetDock(bval, Dock.Right); bp.Children.Add(bval); bp.Children.Add(bsl);
            put(bon, 1, 2); Grid.SetColumnSpan(bon, 1); put(bp, 1, 3);
            // 1.2: colour temperature while the game runs (gamma ramp - nothing in HDR)
            var temps = new List<int> { 0, ColourTemp.Warm, ColourTemp.Neutral, ColourTemp.Cool, 4000, 5500, 8500 };
            if (s.Kelvin > 0 && !temps.Contains(s.Kelvin)) temps.Add(s.Kelvin);
            var tc = new ComboBox { Style = Ui.St("Combo"), ItemsSource = temps.Select(k => k == 0 ? Keep : ColourTemp.Text(k)).ToList(), SelectedIndex = Math.Max(0, temps.IndexOf(s.Kelvin)), Margin = new Thickness(0, 3, 14, 3),
                ToolTip = "The monitor's colour temperature while the game runs (its own setting and night mode come back after). No effect while HDR is on." };
            put(new TextBlock { Text = "Colour", VerticalAlignment = VerticalAlignment.Center }, 2, 0); put(tc, 2, 1);
            // 1.8: sharpness and picture mode - only for a monitor that reports them, only the modes it lists
            SwitchBox son = null; Slider ssl = null; ComboBox pm = null; List<int> pmVals = null;
            if (m.CanSharpness)
            {
                son = new SwitchBox { Content = new TextBlock { Text = "Sharpness" }, Style = Ui.St("Switch"), IsChecked = s.Sharpness >= 0, Margin = new Thickness(0, 3, 0, 3), ToolTip = "The monitor's own sharpness (VCP 0x87) while the game runs" };
                ssl = new Slider { Style = Ui.St("HFader"), Minimum = 0, Maximum = 100, Value = s.Sharpness >= 0 ? s.Sharpness : Math.Max(0, m.Sharpness), Foreground = Accent.FillBrush, VerticalAlignment = VerticalAlignment.Center, IsEnabled = s.Sharpness >= 0 };
                System.Windows.Automation.AutomationProperties.SetName(son, m.Short + " sharpness on for this game");
                System.Windows.Automation.AutomationProperties.SetName(ssl, m.Short + " sharpness for this game");
                var on = son; var sl = ssl; var val = new TextBlock { Text = (int)Math.Round(sl.Value) + "%", Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
                sl.ValueChanged += (o, e) => val.Text = (int)Math.Round(sl.Value) + "%";
                on.Click += (o, e) => sl.IsEnabled = on.IsChecked == true;
                var row = new DockPanel(); DockPanel.SetDock(val, Dock.Right); row.Children.Add(val); row.Children.Add(sl);
                put(on, 2, 2); put(row, 2, 3);
            }
            if (m.CanPictureMode)
            {
                var modesHere = Vcp.PictureModes(m.Vcp);
                pmVals = new List<int> { -1 }; pmVals.AddRange(modesHere.Select(x => x.Key));
                pm = new ComboBox { Style = Ui.St("Combo"), ItemsSource = new[] { Keep }.Concat(modesHere.Select(x => x.Value)).ToList(), SelectedIndex = Math.Max(0, pmVals.IndexOf(s.PictureMode)), Margin = new Thickness(0, 3, 14, 3),
                    ToolTip = "The monitor's own picture mode while the game runs - only the ones it lists. The mode it's in now comes back after." };
                System.Windows.Automation.AutomationProperties.SetName(pm, m.Short + " picture mode for this game");
                put(new TextBlock { Text = "Picture mode", VerticalAlignment = VerticalAlignment.Center }, 3, 0); put(pm, 3, 1);
            }
            sp.Children.Add(g);
            if (m.CanPictureMode) { var pn = Ui.Small("A picture mode can bring its own brightness and contrast. Brightness and sharpness set here are applied after it, and everything goes back when the game closes."); pn.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(pn); }
            // saved earlier, but the monitor doesn't report the control right now (DDC/CI off, still being asked): kept, and said
            var kept = new MonitorSetting { PictureMode = m.CanPictureMode ? -1 : s.PictureMode, Sharpness = m.CanSharpness ? -1 : s.Sharpness };
            if (kept.ChangesSomething) sp.Children.Add(Ui.Small("Kept from before: " + PictureStep.Text(kept) + ". This monitor doesn't report that control right now, so it's used only when it does."));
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
                r.PictureMode = pm == null ? s.PictureMode : pm.SelectedIndex > 0 ? pmVals[pm.SelectedIndex] : -1;
                r.Sharpness = son == null ? s.Sharpness : son.IsChecked == true ? (int)Math.Round(ssl.Value) : -1;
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
