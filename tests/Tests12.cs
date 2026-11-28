// Hallow Display 1.2 tests: colour temperature (maths, the combined ramp with night mode, restore.json first, game profiles), the
// brightness OSD (what it shows, never over a full-screen game, off switch), the new hotkeys (only this screen follows the pointer,
// all screens back, save layout, colour cycling, "Suggest free keys") and the pipe / menu / status. Same rules as DisplayTests.cs:
// FAKE monitors only - no real gamma ramp, DDC/CI write, mode or window is touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowDisplay.Tests
{
    public static class More12
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f";
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            TempMaths(); TempOnController(); TempInProfile(); Osd(); NewHotkeys(); PipeMenuStatus();
            Del();
        }
        static void Del()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" })
                foreach (var p in new[] { Path.Combine(Paths.Dir, n), Path.Combine(Paths.Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static Controller Make(out FakeDisplay f)
        {
            f = FakeDisplay.Three();
            Del();   // a clean start: no settings or restore.json from the tests before
            var c = new Controller(false, f, new FakeWindows(), new FakeProcesses());
            c.S.NightOn = false; c.S.NightScheduled = false; c.S.ColourTemp.Clear();
            c.PrepareSnap(); return c;
        }
        static Monitor M(Controller c, string id) { return c.Mons.First(m => m.Id == id); }

        // ---------------- the maths
        static void TempMaths()
        {
            Ok(ColourTemp.Parse("warm") == 5000 && ColourTemp.Parse("Neutral") == 6500 && ColourTemp.Parse("COOL") == 7500 && ColourTemp.Parse("5600K") == 5600 && ColourTemp.Parse("5612") == 5600, "colour temperature: warm / neutral / cool or kelvin (to 50 K)");
            Ok(ColourTemp.Parse("1200") == 0 && ColourTemp.Parse("12000") == 0 && ColourTemp.Parse("blue") == 0, "colour temperature: outside 3000-9300 K or unknown words are refused");
            Ok(ColourTemp.Clamp(20000) == 9300 && ColourTemp.Clamp(100) == 3000 && ColourTemp.Clamp(0) == 6500, "colour temperature: kept within 3000-9300 K");
            Ok(ColourTemp.IsNeutral(ColourTemp.Mult(6500, 3400, 0)), "6500 K and no night tint = no change");
            var warm = ColourTemp.Mult(ColourTemp.Warm, 3400, 0); var cool = ColourTemp.Mult(ColourTemp.Cool, 3400, 0);
            Ok(warm[0] > 0.99 && warm[2] < warm[1] && warm[1] < 1, "warm: red stays, blue is cut most (" + string.Join(" ", warm.Select(x => x.ToString("0.00"))) + ")");
            Ok(cool[2] > 0.99 && cool[0] < cool[1] && cool[0] < 0.97, "cool: blue stays, red is cut (a ramp can't go above full) (" + string.Join(" ", cool.Select(x => x.ToString("0.00"))) + ")");
            var both = ColourTemp.Mult(ColourTemp.Warm, 3400, 1); var night = ColourTemp.Mult(6500, 3400, 1);
            Ok(both[2] < warm[2] && both[2] < night[2] && Math.Abs(both[2] - warm[2] * night[2]) < 1e-9, "warm + night tint multiply (the night tint goes on top)");
            Ok(NightMath.IsIdentity(ColourTemp.Ramp(cool, 0, null)) && !NightMath.IsIdentity(ColourTemp.Ramp(cool, 1, null)), "strength 0 = identity, 1 = the full change");
            var cal = NightMath.Identity(); for (int i = 0; i < 768; i++) cal[i] = (ushort)(cal[i] * 0.9);
            var r = ColourTemp.Ramp(warm, 1, cal);
            Ok(Math.Abs(r[255] - cal[255] * warm[0]) <= 1 && Math.Abs(r[512 + 255] - cal[512 + 255] * warm[2]) <= 1, "laid on top of the monitor's own (calibration) ramp");
            bool mono = true; for (int c = 0; c < 3; c++) for (int i = 1; i < 256; i++) if (r[c * 256 + i] < r[c * 256 + i - 1]) mono = false;
            Ok(mono, "every channel only goes up");
        }

        // ---------------- on a controller (fake monitors): restore.json first, per monitor, together with night mode, all back on quit
        static void TempOnController()
        {
            FakeDisplay f; var c = Make(out f);
            bool inJournal = false, first = true;
            f.BeforeChange = w => { if (first && w.StartsWith("gamma")) { first = false; var j = JsonFile.Read<Journal>(Paths.Journal); inJournal = j != null && j.Gamma != null && j.Gamma.ContainsKey(TvId); } };
            c.SetTemp(M(c, TvId), ColourTemp.Warm);
            Ok(inJournal, "colour temperature: the original ramp is in restore.json before the first gamma change");
            Ok(!NightMath.IsIdentity(f.State[TvId].Gamma) && NightMath.IsIdentity(f.State[DellId].Gamma) && NightMath.IsIdentity(f.State[LapId].Gamma), "colour temperature: only that monitor's ramp changes");
            var warmOnly = (ushort[])f.State[TvId].Gamma.Clone();
            Ok(c.S.ColourTemp[TvId] == 5000 && c.TempFor(M(c, TvId)) == 5000, "colour temperature: kept per monitor in settings");
            c.S.NightOn = true; c.ApplyNight(false);
            var both = f.State[TvId].Gamma;
            Ok(both[512 + 255] < warmOnly[512 + 255] && !NightMath.IsIdentity(f.State[DellId].Gamma), "night mode on: warmer still on the warm TV, and the others get the night tint");
            c.S.NightOn = false; c.ApplyNight(false);
            Ok(f.State[TvId].Gamma.SequenceEqual(warmOnly) && NightMath.IsIdentity(f.State[DellId].Gamma) && File.Exists(Paths.Journal), "night mode off: the TV keeps its colour temperature, the others are back to normal");
            int writes = 0; f.BeforeChange = w => { if (w.StartsWith("gamma")) writes++; };
            c.ApplyNight(false); Ok(writes == 0, "nothing changed = no gamma write");
            c.SetTemp(M(c, LapId), 7000); Ok(writes == 1 && !NightMath.IsIdentity(f.State[LapId].Gamma), "a second monitor (custom 7000 K): one write");
            c.NightOff();
            Ok(NightMath.IsIdentity(f.State[TvId].Gamma) && NightMath.IsIdentity(f.State[LapId].Gamma) && !File.Exists(Paths.Journal) && c.S.ColourTemp.Count == 2, "quit: every ramp back, restore.json gone, the settings kept for next time");
            c.ApplyNight(false); Ok(!NightMath.IsIdentity(f.State[TvId].Gamma), "next start: the colour temperature comes back");
            f.State[DellId].GammaLimit = 0.5; c.SetTemp(M(c, DellId), 3000);
            double got; Ok(c.NightStrength.TryGetValue(DellId, out got) && got > 0 && got < 1, "Windows refuses the full change: a weaker one is used (" + got + ")");
            c.SetTemp(M(c, TvId), 6500); c.SetTemp(M(c, LapId), 6500); c.SetTemp(M(c, DellId), 6500);
            Ok(NightMath.IsIdentity(f.State[TvId].Gamma) && NightMath.IsIdentity(f.State[DellId].Gamma) && !File.Exists(Paths.Journal) && c.S.ColourTemp.Count == 0, "back to neutral: ramps back, nothing kept");
            // crash: restore.json brings the ramp back on the next start
            c.SetTemp(M(c, TvId), ColourTemp.Cool);
            FakeDisplay f2 = f; var c2 = new Controller(false, f2, new FakeWindows(), new FakeProcesses()); c2.PrepareSnap();
            c2.Journal.Load(); var r = c2.Engine.Recover((m, ramp) => f2.SetGamma(m, ramp), m => f2.WritePower(m, true));
            Ok(NightMath.IsIdentity(f2.State[TvId].Gamma), "crash: restore.json puts the original ramp back on the next start");
            c.S.ColourTemp.Clear(); Del();
        }

        // ---------------- a game profile's colour temperature while the game runs
        static void TempInProfile()
        {
            FakeDisplay f; var c = Make(out f);
            c.S.ColourTemp[TvId] = ColourTemp.Warm;
            c.S.Profiles["cs2"] = new GameProfile { Key = "cs2", Name = "Counter-Strike 2", Monitors = new List<MonitorSetting> { new MonitorSetting { MonitorId = DellId, MonitorName = "DELL", Kelvin = ColourTemp.Cool }, new MonitorSetting { MonitorId = TvId, Kelvin = 6500 } } };
            Ok(new MonitorSetting { Kelvin = 7500 }.ChangesSomething && !new MonitorSetting().ChangesSomething, "profiles: a colour temperature alone is a change");
            var err = c.ApplyProfileNow("cs2");
            Ok(err == null && c.Engine.ActiveGame == "cs2" && c.TempFor(M(c, DellId)) == 7500 && c.TempFor(M(c, TvId)) == 6500, "profile on: its colour temperature wins over the monitor's own (" + c.LastProfileResult + ")");
            Ok(!NightMath.IsIdentity(f.State[DellId].Gamma) && f.State[DellId].Gamma[255] < f.State[DellId].Gamma[512 + 255] && NightMath.IsIdentity(f.State[TvId].Gamma), "profile on: the DELL goes cool, the warm TV neutral for the game");
            Ok(c.LastProfileResult.Contains("colour Cool (7500 K)"), "the profile's summary says so");
            c.RestoreProfileNow();
            Ok(NightMath.IsIdentity(f.State[DellId].Gamma) && !NightMath.IsIdentity(f.State[TvId].Gamma) && c.TempFor(M(c, TvId)) == 5000, "game closed: the DELL is back to normal, the TV warm again");
            var s = new DisplaySettings(); s.Profiles = new Dictionary<string, GameProfile> { { "x", new GameProfile { Monitors = new List<MonitorSetting> { new MonitorSetting { MonitorId = "a", Kelvin = 99999 } } } } }; s.ColourTemp = new Dictionary<string, int> { { "a", 6500 }, { "b", 2 } }; s.Fix();
            Ok(s.Profiles["x"].Monitors[0].Kelvin == 9300 && !s.ColourTemp.ContainsKey("a") && s.ColourTemp["b"] == 3000 && s.Osd, "settings: kelvin values are kept in range, neutral isn't stored, the OSD is on by default");
            c.NightOff(); Del();
        }

        // ---------------- the OSD
        static void Osd()
        {
            var mons = FakeDisplay.Three().Enumerate(); foreach (var m in mons) m.CanBrightness = m.Connection != "HDMI"; MonitorNames.Apply(mons, null);
            var one = OsdModel.Lines(mons, m => 40);
            Ok(one.Count == 1 && one[0].Name == "All monitors" && one[0].Level == 40, "OSD: one bar when every monitor is at the same level");
            var many = OsdModel.Lines(mons, m => m.Internal ? 30 : 70);
            Ok(many.Count == 2 && many.Any(l => l.Level == 30) && many.Any(l => l.Level == 70), "OSD: a row per monitor when they differ (only monitors with brightness)");
            Ok(OsdModel.Lines(mons, m => 140)[0].Level == 100 && OsdModel.Lines(mons.Where(m => m.Connection == "HDMI"), m => 5).Count == 0, "OSD: levels kept 0-100; nothing to show without brightness control");
            var p = OsdModel.Place(new Rect(0, 0, 1920, 1040), new Size(260, 80), 8);
            Ok(p.X == 1920 - 260 - 8 && p.Y == 1040 - 80 - 8, "OSD: bottom-right of the main monitor's work area, next to the tray");
            FakeDisplay f; var c = Make(out f);
            c.Nudge(10);
            Ok(c.LastOsd != null && c.LastOsd.StartsWith("Brightness: "), "OSD: a hotkey / wheel step shows it (" + c.LastOsd + ")");
            c.FullscreenInFront = () => true; c.Nudge(-10, false);
            Ok(c.LastOsd.StartsWith("skipped (full-screen game in front)"), "OSD: never over a full-screen game");
            c.FullscreenInFront = () => false; c.ApplyPreset("night");
            Ok(c.LastOsd.StartsWith("Night: "), "OSD: a preset shows its name (" + c.LastOsd + ")");
            c.S.Osd = false; c.Nudge(5, false); Ok(c.LastOsd.StartsWith("off - "), "OSD: can be switched off (then the old notice is used)");
            c.FlushControls(1000);
            var w = new BrightnessOsd(); w.Set("Brightness", many);
            Ok(w.ShowActivated == false && w.Topmost && !w.ShowInTaskbar && !w.IsHitTestVisible, "OSD window: never takes focus, on top, not in the taskbar, clicks go through"); w.Close();
            Del();
        }

        // ---------------- hotkeys
        static void NewHotkeys()
        {
            var s = new DisplaySettings(); s.Fix();
            Ok(Hotkeys.Actions.Contains("only") && Hotkeys.Actions.Contains("screens-back") && Hotkeys.Actions.Contains("layout") && Hotkeys.Actions.Contains("layout-save") && Hotkeys.Actions.Contains("temp-next"), "hotkeys: only this screen, all screens back, put windows back, save layout, colour");
            Ok(Hotkeys.All(s).Values.All(v => v == ""), "hotkeys: still none by default");
            var sug = Hotkeys.Suggest(Hotkeys.All(s), null);
            Ok(sug.Count == 5 && sug["only"] == "Ctrl+Alt+Shift+O" && sug["layout"] == "Ctrl+Alt+Shift+L" && sug.Values.All(k => Hotkeys.FamilyClash(k) == null), "Suggest free keys: five Ctrl+Alt+Shift keys no Hallow app uses");
            var cur = Hotkeys.All(s); cur["only"] = "Ctrl+Alt+Shift+F9"; cur["night"] = "Ctrl+Alt+Shift+L";
            var sug2 = Hotkeys.Suggest(cur, k => k == "Ctrl+Alt+Shift+A");
            Ok(!sug2.ContainsKey("only") && !sug2.ContainsKey("layout") && !sug2.ContainsKey("screens-back") && sug2.ContainsKey("up"), "Suggest free keys: never replaces a key, skips keys in use or refused");

            FakeDisplay f; var c = Make(out f);
            var lap = M(c, LapId); var tv = M(c, TvId);
            c.PointerMonitor = () => lap;
            c.RunHotkey("only"); Ok(c.OnlyOn && c.OnlyKeep == LapId, "Only this screen: the screen with the pointer stays on");
            c.PointerMonitor = () => tv; c.RunHotkey("only"); Ok(c.OnlyOn && c.OnlyKeep == TvId, "Only this screen again with the pointer on another screen: that one stays on instead");
            c.RunHotkey("only"); Ok(!c.OnlyOn, "the same key on the kept screen brings every screen back");
            c.RunHotkey("only"); c.RunHotkey("screens-back"); Ok(!c.OnlyOn, "All screens back");
            c.RunHotkey("layout-save"); Ok(c.LastLayoutResult != null && c.LastLayoutResult.StartsWith("Saved"), "Save this window layout (" + c.LastLayoutResult + ")");
            c.RunHotkey("temp-next"); Ok(c.OwnTemp(tv) == ColourTemp.Cool, "colour key: neutral -> cool on the pointer's screen");
            c.RunHotkey("temp-next"); c.RunHotkey("temp-next"); Ok(c.OwnTemp(tv) == ColourTemp.Neutral && NightMath.IsIdentity(f.State[TvId].Gamma), "cool -> warm -> neutral (ramp back)");
            c.NightOff(); Del();
        }

        // ---------------- pipe, Hub's menu, status
        static string Call(Controller c, string line)
        {
            string reply = null; var t = new Thread(() => reply = c.Command(line)) { IsBackground = true }; t.Start();
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (s, e) => { if (!t.IsAlive) frame.Continue = false; }, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame); timer.Stop();
            return reply;
        }
        static void PipeMenuStatus()
        {
            FakeDisplay f; var c = Make(out f);
            var r = Call(c, "temp all warm");
            Ok(r != null && r.StartsWith("ok ") && c.Mons.All(m => c.TempFor(m) == 5000) && !NightMath.IsIdentity(f.State[DellId].Gamma), "pipe: temp all warm -> " + r);
            r = Call(c, "temp DELL 7200"); Ok(r.StartsWith("ok ") && c.TempFor(M(c, DellId)) == 7200, "pipe: temp <monitor> <kelvin>");
            Ok(Call(c, "temp DELL purple").StartsWith("error ") && Call(c, "temp nosuch warm").StartsWith("error ") && Call(c, "temp all").StartsWith("error "), "pipe: bad temp commands are errors");
            r = Call(c, "temp"); Ok(r.StartsWith("ok ") && r.Contains("\"kelvin\":7200"), "pipe: temp lists each monitor's");
            var st = c.StatusJson();
            Ok(st.Contains("\"colourTemp\":7200") && st.Contains("\"colourTemp\":5000") && st.Contains("\"osd\":true") && st.Contains("\"night\":false"), "status: each monitor's colour temperature, the OSD switch; night stays false for a colour ramp");
            var menu = Family.Json(new Dictionary<string, object> { { "items", c.MenuItems() } });
            Ok(menu.Contains("\"id\":\"temp-warm\"") && menu.Contains("\"id\":\"temp-cool\""), "Hub menu: colour warm / neutral / cool");
            Ok(c.Invoke("temp-neutral") == null && c.Mons.All(m => c.TempFor(m) == 6500) && NightMath.IsIdentity(f.State[DellId].Gamma), "invoke temp-neutral: every monitor back to normal");
            c.OnlyThis(M(c, LapId)); Ok(c.Invoke("screens-back") == null && !c.OnlyOn, "invoke screens-back");
            Ok(Call(c, "ping").Contains("\"version\":\"" + HallowDisplay.Program.Version + "\""), "pipe: version 1.2");
            c.NightOff(); Del();
        }
    }
}
