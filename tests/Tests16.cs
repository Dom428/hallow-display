// Hallow Display 1.6 tests: input switching from the tray flyout and from hotkeys (the hotkey ids, none by default, the question on a
// monitor that stays on - never the one that switches, red when it's the only screen - and how to come back; nothing switches
// without a yes; not during a game), and the evening colour per monitor (default: the shared one, older settings files unchanged,
// a duplicated screen follows its picture, pipe / status / page). Same rules as DisplayTests.cs: FAKE monitors only - no DDC/CI
// write, gamma ramp, input switch or global hotkey ever reaches real hardware; the question is answered by Ask.Answer, never shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace HallowDisplay.Tests
{
    public static class More16
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f", ZowieId = "BNQ-7F8F-21aa";
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Ids(); HostPick(); Question(); Placement(); SwitchOnController(); Hotkey(); FlyoutInputs(); SettingsRows();
            EveningMaths(); EveningSettings(); EveningOnController(); EveningPipeStatus(); EveningPage(); Source();
            Ok(HallowDisplay.Program.Version == "1.6" && typeof(HallowDisplay.Program).Assembly.GetName().Version.ToString() == "1.6.0.0", "version 1.6 (1.6.0.0)");
            Del();
        }
        static void Del()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" })
                foreach (var p in new[] { Path.Combine(Paths.Dir, n), Path.Combine(Paths.Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static Controller Make(out FakeDisplay f, bool clone)
        {
            f = clone ? FakeDisplay.WithClone() : FakeDisplay.Three(); Del();
            var c = new Controller(false, f, new FakeWindows(), new FakeProcesses());
            c.S.NightOn = false; c.S.NightScheduled = false; c.S.ColourTemp.Clear();
            c.PrepareSnap(); c.Zone = TimeZoneInfo.Utc; c.S.SunPlace = "London"; c.S.FadeMs = 0;
            return c;
        }
        static Monitor P(Controller c, string id) { return c.Physical.First(m => m.Id == id); }
        static DateTime June(int h, int min) { return new DateTime(2026, 6, 21, h, min, 0); }
        static Monitor Mon(string id, int index, bool primary, PxRect b) { return new Monitor { Id = id, Name = id, Index = index, Primary = primary, Bounds = b }; }

        // ---------------- hotkey ids
        static void Ids()
        {
            var a = InputSwitch.Action(DellId, 0x11); string id; int v;
            Ok(a == "input:DEL-41A8-93be:11" && InputSwitch.Parse(a, out id, out v) && id == DellId && v == 0x11, "input hotkey id: input:<monitor>:<input in hex>, read back");
            Ok(!InputSwitch.Parse("up", out id, out v) && !InputSwitch.Parse("input:", out id, out v) && !InputSwitch.Parse("input:DEL:", out id, out v) && !InputSwitch.Parse("input:DEL:zz", out id, out v) && !InputSwitch.Parse("input:DEL:00", out id, out v) && !InputSwitch.Parse("input::11", out id, out v),
                "odd input hotkey ids are refused");
            var s = new DisplaySettings(); s.Fix();
            Ok(Hotkeys.All(s).Values.All(x => x == "") && !Hotkeys.All(s).Keys.Any(InputSwitch.IsAction), "no input hotkey by default (and every other key still empty)");
            s.Keys[a] = "Ctrl+Alt+Shift+H"; s.Keys[InputSwitch.Action(DellId, 0x12)] = "";
            var all = Hotkeys.All(s);
            Ok(all[a] == "Ctrl+Alt+Shift+H" && !all.ContainsKey(InputSwitch.Action(DellId, 0x12)) && all.Count == Hotkeys.Actions.Length + 1, "an input hotkey with a key is registered with the others; an empty one isn't");
            Ok(Hotkeys.Label(a) == "Switch input to HDMI 1" && Hotkeys.Suggest(all, null).Keys.All(k => !InputSwitch.IsAction(k)), "its label; Suggest free keys never fills input keys");
        }

        // ---------------- where the question goes
        static void HostPick()
        {
            var lap = Mon("lap", 1, true, new PxRect(0, 0, 2560, 1600)); var dell = Mon("dell", 2, false, new PxRect(2560, 0, 2560, 1440)); var tv = Mon("tv", 3, false, new PxRect(-1920, 0, 1920, 1080));
            var zowie = Mon("zowie", 2, false, dell.Bounds); zowie.CloneOf = dell; zowie.PhysIndex = 1;
            var all = new List<Monitor> { lap, dell, zowie, tv };
            Ok(InputSwitch.Host(all, dell, null) == lap, "switching the DELL: the question goes on the main screen");
            Ok(InputSwitch.Host(all, lap, null) == dell, "switching the main screen: on another screen of its own (not the one switching)");
            Ok(InputSwitch.Host(new List<Monitor> { dell, zowie }, dell, null) == zowie, "only a duplicate left: the duplicate (it still shows the PC)");
            Ok(InputSwitch.Host(all, zowie, null) == lap && InputSwitch.Host(new List<Monitor> { dell, zowie }, zowie, null) == dell, "switching a duplicate: a separate screen first, else the picture it duplicates");
            Ok(InputSwitch.Host(new List<Monitor> { dell }, dell, null) == null && InputSwitch.Host(new List<Monitor>(), dell, null) == null, "the only screen: no other host");
            Ok(InputSwitch.Host(all, dell, new HashSet<string> { "lap", "zowie" }) == tv && InputSwitch.Host(new List<Monitor> { lap, dell }, dell, new HashSet<string> { "lap" }) == lap,
                "screens blacked out by Only this screen come last (used only when nothing else is left)");
            Ok(InputSwitch.SeparateScreen(lap, dell) && !InputSwitch.SeparateScreen(zowie, dell), "a duplicate isn't a separate screen");
        }
        static void Question()
        {
            var lap = Mon("lap", 1, true, new PxRect(0, 0, 2560, 1600)); lap.Label = "Built-in display";
            var dell = Mon("dell", 2, false, new PxRect(2560, 0, 2560, 1440)); dell.Label = "DELL S2721DGF";
            var q = InputSwitch.Question(dell, "DisplayPort 1", "HDMI 1", lap, null);
            Ok(q.Title == "Switch DELL S2721DGF to HDMI 1?" && q.Go == "Switch to HDMI 1" && q.Stay == "Cancel" && q.Tone == AskTone.Careful && q.SafeFirst && q.On == lap,
                "the question: verb button, Cancel focused (safe first), shown on the screen that stays on");
            Ok(q.Text.Contains("Built-in display keeps showing the PC") && q.Text.Contains("To come back: press the input (or source) button on DELL S2721DGF itself and pick DisplayPort 1") && q.Text.Contains("no signal"),
                "it says where you'll see the PC, and how to switch back (the monitor's own button, the input it's on now)");
            var only = InputSwitch.Question(dell, null, "HDMI 1", null, "Ctrl+Alt+Shift+D");
            Ok(only.Tone == AskTone.Danger && only.On == dell && only.Text.Contains("only screen") && only.Text.Contains("the input this PC is on") && only.Text.Contains("Ctrl+Alt+Shift+D may work too"),
                "the only screen: red, on that screen, says you won't see the PC until you switch it back (and the hotkey back, when there is one)");
            var v = Ask.Build(q, false);
            Ok(v.Focused == v.StayButton && v.Root == v.Card && ((TextBlock)v.GoButton.Content).Text == "Switch to HDMI 1", "drawn as the app's own card (a window of its own), Cancel focused");
        }
        static void Placement()
        {
            var p = InputSwitch.CentreOn(new PxRect(2560, -160, 2560, 1440), 1.0, 460, 300);
            Ok(Math.Abs(p.X - (2560 + 1050)) < 1e-9 && Math.Abs(p.Y - (-160 + 570)) < 1e-9, "the card is centred on its monitor (" + p + ")");
            var q = InputSwitch.CentreOn(new PxRect(3840, 0, 3840, 2160), 0.5, 460, 300);
            Ok(Math.Abs(q.X - (1920 + 960 - 230)) < 1e-9 && Math.Abs(q.Y - (540 - 150)) < 1e-9, "...in WPF units at 200 % scaling");
            var r = InputSwitch.CentreOn(new PxRect(100, 100, 300, 200), 1.0, 460, 300);
            Ok(r.X == 100 && r.Y == 100, "a card bigger than the screen starts at its corner (never on the next monitor)");
        }

        // ---------------- the controller: nothing switches without a yes
        static void SwitchOnController()
        {
            FakeDisplay f; var c = Make(out f, true);
            var dell = P(c, DellId); var asked = new List<AskSpec>();
            Ask.Answer = s => { asked.Add(s); return false; };
            var err = c.AskSwitchInput(null, dell, 0x11); c.FlushControls(1000);
            Ok(err == null && asked.Count == 1 && f.State[DellId].Vcp[0x60] == 0x0F && dell.Input == 0x0F && !f.Log.Any(x => x.StartsWith("vcp")), "Cancel: nothing is sent, the DELL stays on DisplayPort 1");
            Ok(asked[0].On != null && asked[0].On.Id != DellId && !asked[0].On.Bounds.Same(dell.Bounds), "the question is on another screen (" + asked[0].On.Short + "), not the DELL or its duplicate");
            Ask.Answer = s => { asked.Add(s); return true; };
            err = c.AskSwitchInput(null, dell, 0x11); c.FlushControls(1000);
            Ok(err == null && dell.Input == 0x11, "yes: switched (through the same SwitchInput as the pipe - its write to the FAKE is checked in DisplayTests)");
            asked.Clear();
            Ok(c.AskSwitchInput(null, dell, 0x11).Contains("already on HDMI 1") && asked.Count == 0, "already on that input: no question, says so");
            Ok(c.AskSwitchInput(null, dell, 0x13) != null && asked.Count == 0 && dell.Input == 0x11, "an input the monitor doesn't list: refused without asking");
            Ok(c.AskSwitchInput(null, P(c, TvId), 0x11) != null && asked.Count == 0, "a monitor that lists no inputs: refused");
            var z = P(c, ZowieId);
            Ask.Answer = s => { asked.Add(s); return false; }; c.AskSwitchInput(null, z, 0x12);
            Ok(asked.Count == 1 && asked[0].On.Id != ZowieId && asked[0].Text.Contains("ZOWIE"), "the duplicated ZOWIE has its own inputs; its question is elsewhere too");
            // Only this screen (black overlays): the question avoids the blacked-out screens when it can
            asked.Clear(); c.OnlyKeep = LapId; Ask.Answer = s => { asked.Add(s); return false; };
            c.AskSwitchInput(null, dell, 0x12);
            Ok(asked.Count == 1 && asked[0].On.Id == LapId, "with Only this screen on: the question is on the screen that's kept on");
            c.OnlyKeep = null;
            Ask.Answer = null; c.NightOff(); Del();
        }
        static void Hotkey()
        {
            FakeDisplay f; var c = Make(out f, false);
            var dell = P(c, DellId); var asked = new List<AskSpec>();
            Ask.Answer = s => { asked.Add(s); return true; };
            c.InputHotkey(InputSwitch.Action(DellId, 0x12)); c.FlushControls(1000);
            Ok(asked.Count == 1 && asked[0].SafeFirst && dell.Input == 0x12, "an input hotkey asks first, then switches (fake DELL to HDMI 2)");
            c.S.Keys[InputSwitch.Action(DellId, 0x0F)] = "Ctrl+Alt+Shift+D";
            asked.Clear(); Ask.Answer = s => { asked.Add(s); return false; };
            c.InputHotkey(InputSwitch.Action(DellId, 0x11));
            Ok(asked.Count == 1 && asked[0].Text.Contains("pick HDMI 2") && !asked[0].Text.Contains("Ctrl+Alt+Shift+D"), "the way back names the input it's on now");
            asked.Clear(); c.AskSwitchInput(null, dell, 0x0F);   // back to DisplayPort 1 - but No
            c.Games.Current = "eldenring"; asked.Clear(); var before = f.Log.Count;
            c.InputHotkey(InputSwitch.Action(DellId, 0x11)); c.FlushControls(500);
            Ok(asked.Count == 0 && f.Log.Count == before && dell.Input == 0x12, "during a game an input hotkey does nothing (no question over the game, nothing sent)");
            c.Games.Current = null;
            c.InputHotkey(InputSwitch.Action("XYZ-0000-0000", 0x11)); c.InputHotkey("input:nonsense");
            Ok(asked.Count == 0 && f.Log.Count == before, "a hotkey for a monitor that isn't connected (or a broken id) asks nothing");
            Ok(c.StatusJson().Contains("\"input:DEL-41A8-93be:0F\":\"Ctrl+Alt+Shift+D\""), "status: input hotkeys are listed with the others");
            Ask.Answer = null; c.NightOff(); Del();
        }
        static void FlyoutInputs()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var mode = light ? " (light)" : " (dark)";
                var c = Snaps.Seeded(); var fl = new Flyout(c);
                var pills = Tree(fl.Content as DependencyObject).OfType<ToggleButton>().Where(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "").Contains(" input ")).ToList();
                var dell = c.Physical.First(m => m.Id == DellId);
                var dp = pills.FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == dell.Short + " input DisplayPort 1");
                var h1 = pills.FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == dell.Short + " input HDMI 1");
                Ok(pills.Count == 3 + 4 && dp != null && dp.IsChecked == true && h1 != null && h1.IsChecked == false, "the flyout: each monitor's listed inputs (DELL 3, ZOWIE 4; the laptop and TV list none), the one in use marked" + mode);
                var asked = new List<AskSpec>(); Ask.Answer = s => { asked.Add(s); return false; };
                h1.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Ok(asked.Count == 1 && asked[0].Title.Contains("HDMI 1") && dell.Input == 0x0F && h1.IsChecked == false, "picking HDMI 1 asks first; Cancel changes nothing" + mode);
                dp.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Ok(asked.Count == 1 && dp.IsChecked == true, "picking the input in use asks nothing" + mode);
                Ask.Answer = s => { asked.Add(s); return true; };
                h1.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Ok(asked.Count == 2 && dell.Input == 0x11, "yes: switched (the fake DELL)" + mode);
                Ask.Answer = null; fl.Close();
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        static void SettingsRows()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("settings");
            var t = Texts(mw.Content as DependencyObject);
            var dell = c.Physical.First(m => m.Id == DellId);
            Ok(t.Contains("Switch a monitor's input") && t.Contains(dell.Short) && t.Contains("To HDMI 1") && t.Contains("To DisplayPort 1  (now)") && t.Contains("To Input 0x13"), "Settings > Hotkeys: each monitor's name, then a row per input it lists (the one in use marked)");
            var boxes = Tree(mw.Content as DependencyObject).OfType<TextBox>().ToList();
            var hb = boxes.FirstOrDefault(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "") == "Switch " + dell.Short + " to HDMI 1 hotkey");
            var other = boxes.FirstOrDefault(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "") == "Switch " + dell.Short + " to HDMI 2 hotkey");
            Ok(hb != null && hb.Text == "Ctrl+Alt+Shift+H" && other != null && other.Text == "(none)", "the seeded input key shows; the others say (none)");
            mw.CloseForReal();
            Snap.On = false; DisplaySettings.Frozen = false;
        }

        // ---------------- evening colour per monitor
        static void EveningMaths()
        {
            var own = new Dictionary<string, int> { { "tv", 5200 } };
            Ok(SunColour.Evening(own, "tv", 4500) == 5200 && SunColour.Evening(own, "dell", 4500) == 4500 && SunColour.Evening(null, "tv", 4000) == 4000 && SunColour.Evening(own, null, 4500) == 4500, "evening colour: its own, else the shared one");
            Ok(SunColour.Evening(new Dictionary<string, int> { { "a", 9000 } }, "a", 4500) == 6500 && SunColour.Evening(new Dictionary<string, int> { { "a", 1000 } }, "a", 4500) == 3000 && SunColour.Evening(null, "a", 0) == 4500, "evening colour: kept within 3000-6500 K");
            var fx = SunColour.FixEvenings(new Dictionary<string, int> { { "a", 9000 }, { "b", 0 }, { " ", 4000 }, { "c", 5000 } });
            Ok(fx.Count == 2 && fx["a"] == 6500 && fx["c"] == 5000, "older or odd per-monitor evenings are fixed");
            Ok(SunColour.Kelvin(0, 6500, SunColour.Evening(own, "tv", 4500)) == 5200 && SunColour.Kelvin(0, 5000, SunColour.Evening(own, "tv", 4500)) == 5000, "at night: the TV's own evening, never cooler than its own colour");
        }
        static void EveningSettings()
        {
            Del(); Directory.CreateDirectory(Paths.Dir);
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"TempFollowsSun\":true,\"TempEvening\":4000,\"SunPlace\":\"London\"}");
            var s = DisplaySettings.Load();
            Ok(s.TempFollowsSun && s.TempEvening == 4000 && s.TempEveningOwn != null && s.TempEveningOwn.Count == 0, "a 1.5 settings.json loads: the shared evening kept, no monitor has its own");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"TempEvening\":4000,\"TempEveningOwn\":{\"x\":9000,\"y\":5000,\"z\":-1}}");
            s = DisplaySettings.Load();
            Ok(s.TempEveningOwn.Count == 2 && s.TempEveningOwn["x"] == 6500 && s.TempEveningOwn["y"] == 5000, "1.6 per-monitor evenings load (odd values fixed)");
            var d = new DisplaySettings(); d.Fix();
            Ok(d.TempEveningOwn != null && d.TempEveningOwn.Count == 0 && d.TempEvening == 4500, "new settings: one shared evening (4500 K), none per monitor");
            Del();
        }
        static void EveningOnController()
        {
            FakeDisplay f; var c = Make(out f, true);
            var t = June(23, 30); c.Now = () => t;
            var dell = c.Mons.First(m => m.Id == DellId); var lap = c.Mons.First(m => m.Id == LapId); var tv = c.Mons.First(m => m.Id == TvId);
            c.SetTempFollowsSun(true);
            Ok(c.TempFor(dell) == 4500 && c.TempFor(lap) == 4500 && c.TempFor(tv) == 4500 && !c.OwnEvening(tv), "nothing set: every monitor at the shared evening (as in 1.5)");
            c.SetEvening(tv, 5200); c.SetEvening(P(c, ZowieId), 4000);
            Ok(c.TempFor(tv) == 5200 && c.TempFor(dell) == 4000 && c.TempFor(lap) == 4500 && c.S.TempEveningOwn.ContainsKey(DellId) && !c.S.TempEveningOwn.ContainsKey(ZowieId),
                "the TV at its own 5200 K; the duplicated ZOWIE's evening is its picture's (the DELL, 4000 K); the laptop still shared");
            Ok(c.EveningFor(P(c, ZowieId)) == 4000 && c.OwnEvening(P(c, ZowieId)), "a duplicate reads its picture's evening");
            c.S.TempEvening = 3500; c.UpdateSunTemp(true);
            Ok(c.TempFor(lap) == 3500 && c.TempFor(tv) == 5200, "moving the shared evening moves only the monitors without their own");
            t = June(12, 0); c.AutoTick(false);
            Ok(c.TempFor(tv) == 6500 && c.TempFor(dell) == 6500, "by day each monitor's own colour, as before");
            t = June(23, 30); c.Games.Current = "eldenring"; c.SetEvening(lap, 0); c.Games.Current = null;
            Ok(!c.OwnEvening(lap) && c.EveningFor(lap) == 3500, "back to shared (0)");
            c.SetEvening(tv, 0); c.UpdateSunTemp(true);
            Ok(c.TempFor(tv) == 3500 && c.S.TempEveningOwn.Count == 1, "the TV back to the shared evening");
            c.NightOff(); Del();
        }
        static void EveningPipeStatus()
        {
            FakeDisplay f; var c = Make(out f, false);
            var t = June(23, 30); c.Now = () => t; c.SetTempFollowsSun(true);
            var tv = c.Mons.First(m => m.Id == TvId);
            var r = Call(c, "tempsun evening " + tv.Index + " 5000");
            Ok(r.StartsWith("ok ") && r.Contains("\"eveningKelvin\":5000") && r.Contains("\"own\":true") && c.TempFor(tv) == 5000, "pipe: tempsun evening <monitor> <kelvin>");
            var st = c.StatusJson();
            Ok(st.Contains("\"eveningKelvin\":5000,\"eveningOwn\":true") && st.Contains("\"eveningKelvin\":4500,\"eveningOwn\":false") && st.Contains("\"tempSun\":{\"on\":true,\"active\":true,\"eveningKelvin\":4500,"), "status: each monitor's evening colour (and the shared one unchanged)");
            r = Call(c, "tempsun evening " + tv.Index + " shared");
            Ok(r.StartsWith("ok ") && r.Contains("\"own\":false") && c.TempFor(tv) == 4500, "pipe: ... shared");
            Ok(Call(c, "tempsun evening 2 9000").StartsWith("error") && Call(c, "tempsun evening nobody 5000").StartsWith("error") && Call(c, "tempsun evening 2").StartsWith("error"), "pipe: odd values say why");
            Ok(Call(c, "tempsun").Contains("\"eveningKelvin\":4500") && Call(c, "tempsun nonsense").StartsWith("error"), "pipe: tempsun still answers as before");
            c.NightOff(); Del();
        }
        static void EveningPage()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var mode = light ? " (light)" : " (dark)";
                var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("night");
                var n = Texts(mw.Content as DependencyObject);
                Ok(n.Contains("Evening per monitor") && n.Contains("its own evening") && n.Contains("same as above") && n.Contains("5200 K"), "Night & colour: an evening row per monitor (the TV's own 5200 K)" + mode);
                var pills = Tree(mw.Content as DependencyObject).OfType<ToggleButton>().Where(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "").EndsWith(" own evening colour")).ToList();
                var sliders = Tree(mw.Content as DependencyObject).OfType<Slider>().Where(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "").EndsWith(" evening colour temperature") && System.Windows.Automation.AutomationProperties.GetName(b) != "Evening colour temperature").ToList();
                Ok(pills.Count == c.Mons.Count && pills.Count(p => p.IsChecked == true) == 1 && sliders.Count(s => s.IsEnabled) == 1, "one Own pill per monitor; only the TV's slider moves" + mode);
                var lapPill = pills.First(p => System.Windows.Automation.AutomationProperties.GetName(p).StartsWith(c.Mons.First(m => m.Id == LapId).Short));
                lapPill.IsChecked = true; lapPill.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Ok(c.S.TempEveningOwn.ContainsKey(LapId) && c.S.TempEveningOwn[LapId] == 4500, "Own: starts from the shared evening" + mode);
                mw.CloseForReal();
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Snap.On = false; DisplaySettings.Frozen = false;
        }

        // ---------------- the old dialog is gone; C# 5 in the new file
        static string Src { get { return Path.Combine(Path.GetDirectoryName(typeof(More16).Assembly.Location), "..", "src"); } }
        static void Source()
        {
            var all = string.Join("\n", Directory.GetFiles(Src, "*.cs").Select(File.ReadAllText));
            Ok(!all.Contains("class InputConfirm") && !all.Contains("InputConfirm.Ask"), "every input switch from the window, flyout or a hotkey goes through the one question");
            var mine = File.ReadAllText(Path.Combine(Src, "InputSwitch.cs"));
            Ok(!mine.Contains("$\"") && !mine.Contains("?.") && !mine.Contains("nameof(") && !mine.Contains("out var "), "InputSwitch.cs is C# 5");
        }

        static string Call(Controller c, string line)
        {
            string reply = null; var t = new Thread(() => reply = c.Command(line)) { IsBackground = true }; t.Start();
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (s, e) => { if (!t.IsAlive) frame.Continue = false; }, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame); timer.Stop();
            return reply;
        }
        static List<string> Texts(DependencyObject root)
        {
            var l = new List<string>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (o is TextBlock) l.Add(((TextBlock)o).Text); if (d != null) l.AddRange(Texts(d)); var s = o as string; if (s != null) l.Add(s); }
            var cc = root as ContentControl; if (cc != null && cc.Content is string) l.Add((string)cc.Content);
            return l;
        }
        static List<DependencyObject> Tree(DependencyObject root)
        {
            var l = new List<DependencyObject>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (d != null) { l.Add(d); l.AddRange(Tree(d)); } }
            return l;
        }
    }
}
