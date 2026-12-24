// Hallow Display - "--snap <folder>": every window drawn to PNGs in dark and light, from made-up data only: three fake monitors
// (a laptop panel on WMI, a DisplayPort monitor with DDC/CI and HDR - duplicated onto a second physical screen since 1.1 - and an HDMI TV
// without DDC/CI), fake windows and fake games.
// Nothing is saved, no hotkey, tray, pipe or hardware is touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowDisplay
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = Seeded();

                var fl = new Flyout(c);
                Snap.Save(fl, Path.Combine(dir, "flyout-" + look + ".png"), Flyout.W, 0); fl.Close();

                var mw = new MainWindow(c);
                var dellMon = c.Mons.First(m => m.Id == "DEL-41A8-93be");
                foreach (var page in MainWindow.PageIds)
                {
                    dellMon.HdrOn = page == "hdr";   // 1.4: the DELL in HDR on the HDR page (its SDR content brightness shows)
                    mw.Go(page);
                    Snap.Save(mw, Path.Combine(dir, "main-" + page + "-" + look + ".png"), 940, 0);
                }
                // 1.3: the narrowest the window goes (the name folds away, the tabs must not clip)
                mw.Go("monitors"); Snap.Save(mw, Path.Combine(dir, "main-narrow-" + look + ".png"), 760, 0);
                mw.Go("games"); Snap.Save(mw, Path.Combine(dir, "main-games-narrow-" + look + ".png"), 760, 0);
                // 1.4: colour profiles (Night & colour) and the HDR page, narrow too; HDR Calibration not installed
                mw.Go("night"); Snap.Save(mw, Path.Combine(dir, "main-night-narrow-" + look + ".png"), 760, 0);
                // 1.5: per-monitor sun curves and the light sensor (Brightness), colour follows the sun and the fade (Night & colour), narrow too
                mw.Go("brightness"); Snap.Save(mw, Path.Combine(dir, "main-brightness-narrow-" + look + ".png"), 760, 0);
                dellMon.HdrOn = true; mw.Go("hdr"); Snap.Save(mw, Path.Combine(dir, "main-hdr-narrow-" + look + ".png"), 760, 0);
                ((FakeColour)c.Colour).CalibrationApp = false; mw.Go("hdr"); Snap.Save(mw, Path.Combine(dir, "main-hdr-no-calibration-" + look + ".png"), 940, 0); ((FakeColour)c.Colour).CalibrationApp = true; dellMon.HdrOn = false;
                // 1.5.1: the app's own dialogs over the window (normal and narrow) - deleting a profile (red, Keep it focused), an error, the update prompt
                foreach (var wide in new[] { 940, 760 })
                {
                    var tag = look + (wide == 760 ? "-narrow" : "");
                    mw.Go("games");
                    Ask.SnapOver(mw, new AskSpec { Title = "Delete Counter-Strike 2's profile?", Text = "Delete the display profile for Counter-Strike 2? Its display settings for this game can't be brought back. If the game is running now, its display changes are put back first.", Go = "Delete profile", Stay = "Keep it", Tone = AskTone.Danger });
                    Snap.Save(mw, Path.Combine(dir, "dialog-delete-" + tag + ".png"), wide, 760); Ask.SnapOff(mw);
                    mw.Go("monitors");
                    Ask.SnapOver(mw, new AskSpec { Title = "Couldn't change HDR", Text = "Windows didn't accept that change (the monitor may not support it at this refresh rate). Nothing was changed.", Go = "Close", Icon = "triangle-exclamation" });
                    Snap.Save(mw, Path.Combine(dir, "dialog-error-" + tag + ".png"), wide, 760); Ask.SnapOff(mw);
                    mw.Go("settings");
                    Ask.SnapOver(mw, new AskSpec { Title = "Update Hallow Display", Text = "Install Hallow Display v1.5.2 now?\n\nIt downloads from GitHub, checks the file, and reopens by itself. Your settings, profiles and layouts are kept, and any display change it made is put back first.", Go = "Install now", Stay = "Not now" });
                    Snap.Save(mw, Path.Combine(dir, "dialog-update-" + tag + ".png"), wide, 760); Ask.SnapOff(mw);
                }
                // 1.7: per-app rules for programs that aren't open (a rule waiting for OBS), the "Open now" chips, a refused .lnk - normal and narrow
                mw.Go("layouts"); Snap.Save(mw, Path.Combine(dir, "main-layouts-narrow-" + look + ".png"), 760, 0);
                mw.Go("layouts"); mw.RuleProgramBox.Text = "C:\\Users\\Public\\Desktop\\OBS Studio.lnk"; mw.ShowRuleError(c.AddRule(mw.RuleProgramBox.Text, c.Mons[0], "keep"));
                Snap.Save(mw, Path.Combine(dir, "main-rules-error-" + look + ".png"), 940, 0);
                // 1.7: the monitors page and the flyout drawn at 125 / 150 / 200 % (what a per-monitor-DPI window shows on such a monitor)
                foreach (var sc in new[] { 1.25, 1.5, 2.0 })
                {
                    var tag = (int)Math.Round(sc * 100) + "-" + look;
                    mw.Go("monitors"); Snap.SaveScaled(mw, Path.Combine(dir, "dpi", "main-monitors-" + tag + ".png"), 940, 0, sc);
                    var fs = new Flyout(c); Snap.SaveScaled(fs, Path.Combine(dir, "dpi", "flyout-" + tag + ".png"), Flyout.W, 0, sc); fs.Close();
                }
                mw.CloseForReal();
                // 1.7: where the windows land on a made-up mixed-DPI desk (100 % / 150 % / 125 %), the taskbar on the main monitor and on the left one
                foreach (var tray in new[] { 1, 0 })
                {
                    var map = new Window { Background = Ui.Res("Bg"), FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 12.5, Foreground = Ui.Res("Text"), Content = DpiMap(tray) };
                    Snap.Save(map, Path.Combine(dir, "dpi", "placement-tray-" + (tray == 1 ? "main" : "left") + "-" + look + ".png"), 900, 0); map.Close();
                }

                var ed = new ProfileEditor(c, c.S.Profiles["eldenring"], false);
                Snap.Save(ed, Path.Combine(dir, "profile-editor-" + look + ".png"), 720, 0);
                Snap.Save(ed, Path.Combine(dir, "profile-editor-narrow-" + look + ".png"), 600, 0); ed.Close();   // 1.8: the narrowest it goes

                var dlg = new ConfirmDialog("DELL S2721DGF: 2560 x 1440 @ 165 Hz  ->  1920 x 1080 @ 144 Hz", 12);
                Snap.Save(dlg, Path.Combine(dir, "confirm-15s-" + look + ".png"), dlg.Width, 0); dlg.Close();

                var dlg2 = new ConfirmDialog("DELL S2721DGF: colour profile S2721DGF calibrated D65 120cd  ->  " + ColourText.DefaultName, 15);
                Snap.Save(dlg2, Path.Combine(dir, "confirm-icc-" + look + ".png"), dlg2.Width, 0); dlg2.Close();

                // 1.6: the input-switch question - on a monitor that stays on (a card of its own), and the only-screen version (red)
                string qwhy;
                var q = c.InputQuestion(dellMon, 0x11, out qwhy);
                var qw = new Window { Background = Ui.Res("Bg"), FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 12.5, Foreground = Ui.Res("Text"), Content = Ask.Build(q, false).Root };
                Snap.Save(qw, Path.Combine(dir, "input-confirm-" + look + ".png"), 492, 0); qw.Close();
                var q1 = InputSwitch.Question(dellMon, "DisplayPort 1", "HDMI 1", null, "Ctrl+Alt+Shift+D");
                var qw1 = new Window { Background = Ui.Res("Bg"), FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), FontSize = 12.5, Foreground = Ui.Res("Text"), Content = Ask.Build(q1, false).Root };
                Snap.Save(qw1, Path.Combine(dir, "input-confirm-only-screen-" + look + ".png"), 492, 0); qw1.Close();

                // 1.2: the brightness OSD - every monitor at one level, and monitors at different levels
                var o1 = new BrightnessOsd(); o1.Set("Brightness", OsdModel.Lines(c.Physical.Take(2), m => 60));
                Snap.Save(o1, Path.Combine(dir, "osd-" + look + ".png"), BrightnessOsd.W, 0); o1.Close();
                var o2 = new BrightnessOsd(); o2.Set("Night", OsdModel.Lines(c.Physical, m => m.Internal ? 25 : m.CloneOf != null ? 30 : 20));
                Snap.Save(o2, Path.Combine(dir, "osd-monitors-" + look + ".png"), BrightnessOsd.W, 0); o2.Close();

                var n = new Notice(); n.SetMessage("gamepad", "ELDEN RING display profile: DELL S2721DGF 1920 x 1080 @ 144 Hz; DELL S2721DGF HDR on; Built-in display brightness 40%");
                Snap.Save(n, Path.Combine(dir, "notice-" + look + ".png"), 440, 0); n.Close();
            }
            Console.WriteLine("Snapshots in " + dir);
        }

        // 1.7: the mixed-DPI desk drawn small (1 : 9), every window where Dpi.Landings puts it, in pixels
        static FrameworkElement DpiMap(int tray)
        {
            var desk = Dpi.Desk(tray); var lands = Dpi.Landings(desk, tray);
            const double k = 1.0 / 9; int minX = desk.Min(d => d.Bounds.X), minY = desk.Min(d => d.Bounds.Y);
            var cv = new System.Windows.Controls.Canvas { Width = (desk.Max(d => d.Bounds.Right) - minX) * k, Height = (desk.Max(d => d.Bounds.Bottom) - minY) * k };
            foreach (var d in desk)
            {
                var b = new System.Windows.Controls.Border { Width = d.Bounds.W * k, Height = d.Bounds.H * k, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(6), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1) };
                var t = new System.Windows.Controls.TextBlock { Text = d.Name, FontSize = 11, Foreground = Ui.Res("Muted"), Margin = new Thickness(8, 6, 8, 0), TextWrapping = TextWrapping.Wrap };
                b.Child = t;
                System.Windows.Controls.Canvas.SetLeft(b, (d.Bounds.X - minX) * k); System.Windows.Controls.Canvas.SetTop(b, (d.Bounds.Y - minY) * k); cv.Children.Add(b);
                if (!d.Work.Same(d.Bounds))
                {
                    var bar = new System.Windows.Controls.Border { Width = d.Bounds.W * k - 2, Height = (d.Bounds.Bottom - d.Work.Bottom) * k, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(0, 0, 6, 6) };
                    System.Windows.Controls.Canvas.SetLeft(bar, (d.Bounds.X - minX) * k + 1); System.Windows.Controls.Canvas.SetTop(bar, (d.Work.Bottom - minY) * k - 1); cv.Children.Add(bar);
                }
            }
            foreach (var l in lands)
            {
                var r = new System.Windows.Controls.Border { Width = l.Rect.W * k, Height = l.Rect.H * k, Background = Pal.Tint(70, Accent.Hex), BorderBrush = Accent.Brush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) };
                r.Child = new System.Windows.Controls.TextBlock { Text = l.What == "Tray flyout" ? "Flyout" : "Question", FontSize = 9.5, Foreground = Ui.Res("Text"), Margin = new Thickness(4, 2, 2, 0) };
                System.Windows.Controls.Canvas.SetLeft(r, (l.Rect.X - minX) * k); System.Windows.Controls.Canvas.SetTop(r, (l.Rect.Y - minY) * k); cv.Children.Add(r);
            }
            var sp = new System.Windows.Controls.StackPanel { Margin = new Thickness(24, 20, 24, 24) };
            sp.Children.Add(new System.Windows.Controls.TextBlock { Text = "Per-monitor DPI - where the windows land", FontSize = 16, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(Ui.Small("Made-up desk, taskbar on the " + (tray == 1 ? "main" : "left") + " monitor. Each window is sized at the scale of the monitor it lands on and placed in real pixels: the flyout next to the tray, the input question centred on each other monitor."));
            var holder = new System.Windows.Controls.Border { Margin = new Thickness(0, 16, 0, 0), Child = cv, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(holder);
            var legend = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            foreach (var l in lands)
                legend.Children.Add(new System.Windows.Controls.TextBlock { Text = l.What + " on " + desk[l.Monitor].Name.Split('-')[0].Trim() + " (" + (int)Math.Round(desk[l.Monitor].Scale * 100) + " %): " + l.Rect.W + " x " + l.Rect.H + " px at " + l.Rect.X + ", " + l.Rect.Y, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            sp.Children.Add(legend);
            return sp;
        }

        // a controller on fake hardware with made-up profiles, layouts and a game running (memory only - never saved)
        public static Controller Seeded()
        {
            var c = new Controller(true);
            c.PrepareSnap();
            var t = new DateTime(2026, 11, 27, 22, 15, 0);
            c.Now = () => t;
            var dell = "DEL-41A8-93be"; var lap = "BOE-0A1F-7c21"; var tv = "GSM-7726-0d4f";
            c.S.Profiles["eldenring"] = new GameProfile { Key = "eldenring", Name = "ELDEN RING", On = true, Monitors = new List<MonitorSetting> {
                new MonitorSetting { MonitorId = dell, MonitorName = "DELL S2721DGF", Width = 1920, Height = 1080, Hz = 144, Hdr = true, Brightness = 80, Kelvin = 5500, PictureMode = 0x03, Sharpness = 70 },
                new MonitorSetting { MonitorId = lap, MonitorName = "Built-in display", Brightness = 40 } } };
            c.S.Profiles["cs2"] = new GameProfile { Key = "cs2", Name = "Counter-Strike 2", On = true, Monitors = new List<MonitorSetting> {
                new MonitorSetting { MonitorId = dell, MonitorName = "DELL S2721DGF", Width = 1280, Height = 720, Hz = 165, Hdr = false },
                new MonitorSetting { MonitorId = "BNQ-7F81-08c5", MonitorName = "ZOWIE XL LCD", Hz = 240, Brightness = 100 } } };
            c.S.Profiles["forzahorizon5"] = new GameProfile { Key = "forzahorizon5", Name = "Forza Horizon 5", On = false, Monitors = new List<MonitorSetting> {
                new MonitorSetting { MonitorId = tv, MonitorName = "LG TV SSCR2", Hdr = true } } };
            c.Games.Current = "eldenring"; c.Games.CurrentName = "ELDEN RING";
            c.Journal.Current.Game = "eldenring"; c.Journal.Current.GameName = "ELDEN RING";
            c.Journal.Current.Profile = new List<SavedState> { new SavedState { MonitorId = dell, Name = "DELL S2721DGF", Width = 2560, Height = 1440, Hz = 165, Hdr = false } };
            c.LastProfileResult = "ELDEN RING display profile: DELL S2721DGF 1920 x 1080 @ 144 Hz; DELL S2721DGF HDR on; Built-in display brightness 40%";

            var here = Layouts.Capture(c.Wins.List(), c.Mons, null, t.AddMinutes(-2));
            c.Layouts.Data.Auto.Add(here);
            var lapOnly = c.Mons.Where(m => m.Internal).ToList();
            c.Layouts.Data.Auto.Add(new SavedLayout { Setup = Layouts.Key(lapOnly), SetupLabel = Layouts.Label(lapOnly), Saved = t.AddHours(-3).ToString("s"),
                Windows = Enumerable.Range(0, 5).Select(i => new WinPlace { MonitorId = lap, X = 40 * i, Y = 30 * i, W = 1400, H = 900, Process = "app" + i, Class = "X" }).ToList() });
            var work = Layouts.Capture(c.Wins.List(), c.Mons, "Work", t.AddDays(-1)); c.Layouts.Data.Named.Add(work);
            var stream = Layouts.Capture(c.Wins.List(), c.Mons, "Streaming", t.AddDays(-2)); stream.Windows.RemoveAt(0); c.Layouts.Data.Named.Add(stream);
            c.LastLayoutResult = "3 windows put back, 1 already in place, 1 left alone (1 run as administrator).";

            c.S.NightScheduled = true; c.S.NightKelvin = 3400;
            c.S.ColourTemp[tv] = ColourTemp.Warm; c.S.ColourTemp[lap] = 7000;   // 1.2: colour temperature per monitor
            c.NightStrength[lap] = 1.0; c.NightStrength[dell] = 0.7; c.NightStrength[tv] = 0;
            c.S.Keys["up"] = "Ctrl+Alt+Shift+Up"; c.S.Keys["down"] = "Ctrl+Alt+Shift+Down";
            // 1.1: presets, follow the sun (Amsterdam, CET - fixed so every PC draws the same), per-app rules
            c.Zone = TimeZoneInfo.CreateCustomTimeZone("Snap CET", TimeSpan.FromHours(1), "Snap CET", "Snap CET");
            c.S.Presets.Add(new BrightnessPreset { Id = "custom1", Name = "Streaming", Level = 70, Monitors = new Dictionary<string, int> { { dell, 75 }, { lap, 60 } } });
            c.S.LastPreset = "night"; c.S.Keys["preset-next"] = "Ctrl+Alt+Shift+P";
            c.S.AutoBrightness = true; c.S.SunPlace = "Amsterdam"; c.S.DayLevel = 80; c.S.NightLevel = 30; c.S.SunTransition = 60;
            // 1.5: a made-up light sensor (not used - the sun is), per-monitor curves, colour follows the sun, a 3-second fade
            c.Light = new FakeLightSensor { Value = 180 };
            c.S.SunCurves[lap] = new SunCurve { Offset = -10 }; c.S.SunCurves["BNQ-7F8F-21aa"] = new SunCurve { Day = 90, Night = 45 };
            c.S.TempFollowsSun = true; c.S.TempEvening = 4500; c.S.TintFadeSec = 3;
            c.S.TempEveningOwn[tv] = 5200;   // 1.6: the TV has its own evening colour
            c.S.Keys[InputSwitch.Action(dell, 0x11)] = "Ctrl+Alt+Shift+H";   // 1.6: one input hotkey (DELL to HDMI 1)
            c.AutoTick(true);
            c.S.AppRules.Add(new AppRule { Process = "discord", MonitorId = dell, MonitorName = "DELL S2721DGF", Place = "left" });
            c.S.AppRules.Add(new AppRule { Process = "spotify", MonitorId = tv, MonitorName = "LG TV SSCR2", Place = "keep", On = false });
            c.S.AppRules.Add(new AppRule { Process = "obs64", MonitorId = lap, MonitorName = "Built-in display", Place = "max" });   // 1.7: a program that isn't open - the rule waits for it
            c.LastRuleResult = "Per-app rules: 1 window moved.";
            return c;
        }
    }
}
