// Hallow Display 1.5 tests: per-monitor sun curves, the light sensor (a FAKE one - the real Windows sensor is never asked here),
// colour temperature that follows the sun (off by default, restore.json first, held during games), fading the night tint / colour
// temperature (steps on the way, Windows refusing a step -> the end in one step, quit never fades), older settings files, the
// pipe / status and the pages. Same rules as DisplayTests.cs: FAKE monitors only - no real gamma ramp, DDC/CI write or sensor.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowDisplay.Tests
{
    public static class More15
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f";
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Maths(); OldSettings(); Curves(); SunColourOnController(); Fades(); FadeRefused(); Sensor(); PipeStatus(); Pages();
            Del();
        }
        static void Del()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" })
                foreach (var p in new[] { Path.Combine(Paths.Dir, n), Path.Combine(Paths.Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static Controller Make(out FakeDisplay f)
        {
            f = FakeDisplay.Three(); Del();
            var c = new Controller(false, f, new FakeWindows(), new FakeProcesses());
            c.S.NightOn = false; c.S.NightScheduled = false; c.S.ColourTemp.Clear();
            c.PrepareSnap(); c.Zone = TimeZoneInfo.Utc; c.S.SunPlace = "London"; c.S.FadeMs = 0;
            return c;
        }
        static Monitor M(Controller c, string id) { return c.Mons.First(m => m.Id == id); }
        static DateTime June(int h, int min) { return new DateTime(2026, 6, 21, h, min, 0); }
        static bool Near(double[] a, double[] b) { return a.Length == b.Length && a.Zip(b, (x, y) => Math.Abs(x - y)).All(d => d < 1e-9); }

        static void Maths()
        {
            Ok(MonitorCurves.Level(1, null, 80, 30) == 80 && MonitorCurves.Level(0, null, 80, 30) == 30 && MonitorCurves.Level(0.5, null, 80, 30) == 55, "sun curve: the shared day / night levels with no curve of its own");
            var off = new SunCurve { Offset = -10 }; var own = new SunCurve { Day = 90, Night = 45 };
            Ok(MonitorCurves.Level(1, off, 80, 30) == 70 && MonitorCurves.Level(0, off, 80, 30) == 20, "sun curve: an offset moves both ends (-10: 70 / 20)");
            Ok(MonitorCurves.Level(1, own, 80, 30) == 90 && MonitorCurves.Level(0, own, 80, 30) == 45, "sun curve: own day / night levels replace the shared ones");
            Ok(MonitorCurves.Level(1, new SunCurve { Offset = 40 }, 80, 30) == 100 && MonitorCurves.Level(0, new SunCurve { Offset = -40 }, 80, 30) == 0, "sun curve: kept within 0-100 %");
            var fx = MonitorCurves.Fix(new Dictionary<string, SunCurve> { { "a", new SunCurve() }, { "b", new SunCurve { Offset = 99 } }, { "c", new SunCurve { Day = 50 } }, { "d", null }, { "e", new SunCurve { Day = 150, Night = 20 } } });
            Ok(!fx.ContainsKey("a") && fx["b"].Offset == 50 && !fx.ContainsKey("c") && !fx.ContainsKey("d") && fx["e"].Day == 100 && fx["e"].Own, "sun curves: unchanged ones dropped, odd values fixed");
            Ok(Ambient.Daylight(0) == 0 && Ambient.Daylight(Ambient.Bright) == 1 && Ambient.Daylight(5000) == 1 && Ambient.Daylight(-1) == -1, "light sensor: dark = night level, a bright office or more = day level, no reading = none");
            Ok(Ambient.Daylight(20) > 0.3 && Ambient.Daylight(20) < Ambient.Daylight(100) && Ambient.Daylight(100) < 1, "light sensor: in between on a log scale (20 lux " + Ambient.Daylight(20).ToString("0.00") + ")");
            Ok(Ambient.Smooth(-1, 100) == 100 && Math.Abs(Ambient.Smooth(100, 0) - 65) < 1e-9 && Ambient.Smooth(50, -1) == 50, "light sensor: readings are smoothed (a lamp doesn't jump the screens)");
            Ok(SunColour.Kelvin(1, 6500, 4500) == 6500 && SunColour.Kelvin(0, 6500, 4500) == 4500 && SunColour.Kelvin(0.5, 6500, 4500) == 5500, "colour follows the sun: own colour by day, evening colour at night, a glide between");
            Ok(SunColour.Kelvin(0, 4000, 4500) == 4000 && SunColour.Kelvin(1, 7500, 4500) == 7500 && SunColour.Kelvin(0, 7500, 4500) == 4500, "colour follows the sun: never cooler than the monitor's own at night; a cool monitor stays cool by day");
            Ok(Near(TintFade.Effective(new[] { 1, 0.8, 0.5 }, 0.5), new[] { 1, 0.9, 0.75 }) && Near(TintFade.Lerp(new[] { 1.0, 1, 1 }, new[] { 1, 0.8, 0.4 }, 0.5), new[] { 1, 0.9, 0.7 }), "fade maths: what a strength shows, steps along the way");
            Ok(Near(TintFade.Lerp(new[] { 1.0, 1, 1 }, new[] { 1.5, -0.2, 0.4 }, 1), new[] { 1, 0, 0.4 }), "fade maths: kept within 0..1 (a ramp can't go above full)");
            Ok(TintFade.Clamp(-5) == 0 && TintFade.Clamp(500) == 120 && TintFade.Text(0).StartsWith("Off") && TintFade.Text(60) == "1 minute", "fade time: 0 (one step) .. 2 minutes");
        }

        static void OldSettings()
        {
            Del(); Directory.CreateDirectory(Paths.Dir);
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"AutoBrightness\":true,\"DayLevel\":70,\"NightOn\":false,\"ColourTemp\":{\"x\":5000}}");
            var s = DisplaySettings.Load();
            Ok(s.DayLevel == 70 && s.AutoBrightness && !s.TempFollowsSun && s.TempEvening == 4500 && s.TintFadeSec == 0 && !s.AmbientOn && s.SunCurves != null && s.SunCurves.Count == 0, "a 1.4 settings.json loads: colour-follows-the-sun off, no fade, no sensor, no curves");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"TempEvening\":9000,\"TintFadeSec\":999,\"SunCurves\":{\"x\":{\"Offset\":-99}}}");
            s = DisplaySettings.Load();
            Ok(s.TempEvening == 6500 && s.TintFadeSec == 120 && s.SunCurves["x"].Offset == -50 && s.SunCurves["x"].Day == -1, "odd 1.5 values are fixed (evening <= 6500 K, fade <= 2 min, offset <= 50)");
            var d = new DisplaySettings(); d.Fix();
            Ok(!d.TempFollowsSun && d.TintFadeSec == 0 && !d.AmbientOn, "new settings: everything new is off");
            Del();
        }

        static void Curves()
        {
            FakeDisplay f; var c = Make(out f);
            var t = June(12, 0); c.Now = () => t;
            c.S.SunCurves[LapId] = new SunCurve { Offset = -10 }; c.S.SunCurves[DellId] = new SunCurve { Day = 90, Night = 40 };
            c.S.AutoBrightness = true; c.AutoTick(true); c.FlushControls(1000);
            var lap = M(c, LapId); var dell = M(c, DellId);
            Ok(lap.Brightness == 70 && dell.Brightness == 90 && c.AutoLevelNow == 80, "per-monitor curves at noon: laptop -10 (70 %), DELL its own day level (90 %), shared 80 %");
            t = June(23, 30); c.AutoTick(true); c.FlushControls(1000);
            Ok(lap.Brightness == 20 && dell.Brightness == 40 && c.AutoLevelNow == 30, "...and at night: 20 % / 40 % (shared 30 %)");
            Ok(c.LevelFor(lap) == 20 && c.StatusJson().Contains("\"sunLevel\":20") && c.StatusJson().Contains("\"sunCurve\":\"own: day 90%, night 40%\""), "status: each monitor's level now and its curve");
            c.Games.Current = "eldenring"; t = June(12, 0); c.AutoTick(false); c.FlushControls(1000);
            Ok(lap.Brightness == 20 && c.AutoPausedForGame, "per-monitor curves also pause during a game");
            c.Games.Current = null; c.AutoTick(false); c.FlushControls(1000);
            Ok(lap.Brightness == 25 && dell.Brightness == 45, "...and catch up 5 % a minute afterwards, each on its own curve");
            c.SetCurve(lap, new SunCurve()); Ok(!c.S.SunCurves.ContainsKey(LapId), "a curve set back to 'same' is dropped");
            Del();
        }

        static void SunColourOnController()
        {
            FakeDisplay f; var c = Make(out f);
            var t = June(23, 0); c.Now = () => t;
            var dell = M(c, DellId); var lap = M(c, LapId);
            c.AutoTick(false);
            Ok(!c.S.TempFollowsSun && c.TempFor(dell) == 6500 && NightMath.IsIdentity(f.State[DellId].Gamma) && !f.Log.Any(x => x.StartsWith("gamma")), "colour follows the sun is off by default: nothing changes at night");
            bool inJournal = false, first = true;
            f.BeforeChange = w => { if (first && w.StartsWith("gamma")) { first = false; var j = JsonFile.Read<Journal>(Paths.Journal); inJournal = j != null && j.Gamma != null && j.Gamma.Count > 0; } };
            c.SetTempFollowsSun(true);
            Ok(inJournal, "colour follows the sun: the original ramp is in restore.json before the first gamma change");
            Ok(c.TempFor(dell) == 4500 && c.TempFor(lap) == 4500 && !NightMath.IsIdentity(f.State[DellId].Gamma) && c.StatusJson().Contains("\"colourTemp\":4500"), "at night every monitor is at the evening colour (4500 K)");
            t = June(12, 0); c.AutoTick(false);
            Ok(c.TempFor(dell) == 6500 && NightMath.IsIdentity(f.State[DellId].Gamma) && (c.Journal.Current.Gamma == null || c.Journal.Current.Gamma.Count == 0), "by day: neutral again, ramps back, restore.json lets go");
            c.SetTemp(lap, 7000);
            Ok(c.TempFor(lap) == 7000 && c.OwnTemp(lap) == 7000, "by day a monitor keeps its own colour (7000 K)");
            t = June(20, 20); c.AutoTick(false);
            var mid = c.TempFor(lap);
            Ok(mid > 4500 && mid < 7000 && mid % 50 == 0, "around sunset it glides (" + mid + " K, in 50 K steps)");
            // games: the colour stays where it is
            t = June(12, 0); c.AutoTick(false); f.Log.Clear();
            c.Games.Current = "eldenring"; t = June(23, 30); c.AutoTick(false);
            Ok(c.TempFor(dell) == 6500 && c.SunTempPausedForGame && !f.Log.Any(x => x.StartsWith("gamma")) && c.StatusJson().Contains("\"tempSun\":{\"on\":true,\"active\":true,\"eveningKelvin\":4500,\"pausedForGame\":true}"), "during a game the colour doesn't change (status says so)");
            c.Games.Current = null; c.AutoTick(false);
            Ok(c.TempFor(dell) == 4500 && !c.SunTempPausedForGame, "after the game it catches up");
            c.NightOff();
            Ok(NightMath.IsIdentity(f.State[DellId].Gamma) && NightMath.IsIdentity(f.State[LapId].Gamma) && !File.Exists(Paths.Journal) && c.S.TempFollowsSun, "quit: every ramp back, the setting kept");
            c.S.SunPlace = ""; c.ApplyNight(false); c.AutoTick(false);
            Ok(!c.SunTempActive && c.TempFor(dell) == 6500 && c.SunTempText().Contains("place"), "no place set: it does nothing and says why");
            c.SetTempFollowsSun(false); c.NightOff(); Del();
        }

        static void Fades()
        {
            FakeDisplay f; var c = Make(out f);
            var ft = new DateTime(2026, 1, 1); c.FadeClock = () => ft; c.S.TintFadeSec = 2;
            var dell = M(c, DellId);
            bool inJournal = false, first = true;
            f.BeforeChange = w => { if (first && w.StartsWith("gamma " + DellId)) { first = false; var j = JsonFile.Read<Journal>(Paths.Journal); inJournal = j != null && j.Gamma != null && j.Gamma.ContainsKey(DellId); } };
            c.S.NightOn = true; c.ApplyNight(false);
            Ok(c.TintFading && NightMath.IsIdentity(f.State[DellId].Gamma), "fade on: night mode starts gliding (no jump)");
            var full = ColourTemp.Ramp(ColourTemp.Mult(6500, c.S.NightKelvin, 1), 1, NightMath.Identity());
            ft = ft.AddMilliseconds(1000); c.TintTick();
            var midDev = NightMath.Deviation(f.State[DellId].Gamma);
            Ok(inJournal && midDev > 0.05 && midDev < NightMath.Deviation(full) - 0.05, "half way through a 2 s fade the ramp is part way (" + midDev.ToString("0.00") + " of " + NightMath.Deviation(full).ToString("0.00") + "), restore.json written first");
            c.ApplyNight(true);
            Ok(c.TintFading, "a re-lay (every 30 s) doesn't cut a fade short");
            ft = ft.AddMilliseconds(1100); c.TintTick();
            Ok(!c.TintFading && f.State[DellId].Gamma.SequenceEqual(full) && c.NightStrength[DellId] == 1, "at the end: exactly the full tint");
            int writes = f.Log.Count(x => x.StartsWith("gamma " + DellId));
            Ok(writes >= 2 && writes <= 4, "gamma writes for the DELL: " + writes + " (a step per tick, never a flood)");
            // fading back
            c.S.NightOn = false; c.ApplyNight(false);
            Ok(c.TintFading && !NightMath.IsIdentity(f.State[DellId].Gamma) && File.Exists(Paths.Journal), "night off fades back too (restore.json kept while it does)");
            ft = ft.AddMilliseconds(2100); c.TintTick();
            Ok(!c.TintFading && NightMath.IsIdentity(f.State[DellId].Gamma) && !File.Exists(Paths.Journal), "...then the monitor's own ramp, and restore.json goes");
            // turned around half way: starts from where it is, no jump
            c.S.NightOn = true; c.ApplyNight(false); ft = ft.AddMilliseconds(1000); c.TintTick();
            var half = (ushort[])f.State[DellId].Gamma.Clone();
            c.S.NightOn = false; c.ApplyNight(false); ft = ft.AddMilliseconds(60); c.TintTick();
            Ok(Math.Abs(NightMath.Deviation(f.State[DellId].Gamma) - NightMath.Deviation(half)) < 0.05, "turned around mid-fade: it glides back from where it is (no jump)");
            // quit in the middle of a fade: everything back at once
            c.S.NightOn = true; c.ApplyNight(false); ft = ft.AddMilliseconds(500); c.TintTick();
            c.NightOff();
            Ok(!c.TintFading && NightMath.IsIdentity(f.State[DellId].Gamma) && NightMath.IsIdentity(f.State[LapId].Gamma) && !File.Exists(Paths.Journal), "quit during a fade: every ramp back at once, restore.json gone");
            c.S.TintFadeSec = 0; c.S.NightOn = true; c.ApplyNight(false);
            Ok(!c.TintFading && f.State[DellId].Gamma.SequenceEqual(full), "fade off: one step, like 1.4");
            c.S.NightOn = false; c.ApplyNight(false); c.FadeClock = () => DateTime.UtcNow; Del();
        }

        // Windows' gamma limit refuses a step on the way: the fade stops and the end comes in one step, with the weaker-tint fallback
        static void FadeRefused()
        {
            FakeDisplay f; var c = Make(out f);
            var ft = new DateTime(2026, 1, 1); c.FadeClock = () => ft; c.S.TintFadeSec = 3;
            f.State[DellId].GammaLimit = 0.55;
            c.S.NightKelvin = NightMath.Warmest; c.S.NightOn = true; c.ApplyNight(false);
            for (int i = 1; i <= 50 && c.TintFading; i++) { ft = ft.AddMilliseconds(60); c.TintTick(); }
            double got; c.NightStrength.TryGetValue(DellId, out got);
            Ok(!c.TintFading && c.TintRefusals >= 1 && got > 0 && got < 1, "a step Windows refuses ends the fade: the end in one step at the strength Windows allows (" + got + ")");
            Ok(NightMath.Deviation(f.State[DellId].Gamma) <= NightMath.Deviation(NightMath.Ramp(NightMath.Warmest, 0.55, null)) + 1e-6 && f.State[LapId].Gamma.SequenceEqual(ColourTemp.Ramp(ColourTemp.Mult(6500, NightMath.Warmest, 1), 1, NightMath.Identity())), "the DELL stays within Windows' limit; the laptop (no limit) got the full fade");
            c.NightOff();
            // a second fade: steps past the ramp Windows already refused aren't even tried
            f.BeforeChange = null;
            c.S.NightOn = true; c.ApplyNight(false);
            var before = c.TintRefusals;
            for (int i = 1; i <= 60 && c.TintFading; i++) { ft = ft.AddMilliseconds(60); c.TintTick(); }
            Ok(!c.TintFading && c.TintRefusals == before + 1 && NightMath.Deviation(f.State[DellId].Gamma) <= NightMath.Deviation(NightMath.Ramp(NightMath.Warmest, 0.55, null)) + 1e-6, "the next fade stops at the known limit (clamped) and ends the same way");
            f.State[DellId].GammaLimit = 0; c.NightOff(); c.ForgetRampLimits();
            c.S.NightOn = true; c.ApplyNight(false);
            for (int i = 1; i <= 60 && c.TintFading; i++) { ft = ft.AddMilliseconds(60); c.TintTick(); }
            Ok(!c.TintFading && NightMath.IsIdentity(f.State[DellId].Gamma) && c.NightStrength[DellId] == 0 && (c.Journal.Current.Gamma == null || !c.Journal.Current.Gamma.ContainsKey(DellId)), "Windows refuses every ramp: back to the monitor's own ramp, nothing left in restore.json");
            c.NightOff(); c.S.NightOn = false; c.FadeClock = () => DateTime.UtcNow; Del();
        }

        static void Sensor()
        {
            FakeDisplay f; var c = Make(out f);
            Ok(c.Light == null && !c.SensorHere, "test mode never asks Windows' light sensor");
            var t = June(12, 0); c.Now = () => t;
            var sensor = new FakeLightSensor { Value = 0 }; c.Light = sensor;
            c.S.AutoBrightness = true; c.S.AmbientOn = true; c.S.SunCurves[LapId] = new SunCurve { Offset = -10 };
            c.AmbientTick();
            Ok(c.AutoSource == "sensor" && c.LuxNow == 0 && c.AutoLevelNow == 30, "light sensor in a dark room at noon: the night level (30 %), not the sun's");
            for (int i = 0; i < 20; i++) c.AmbientTick(); c.FlushControls(1000);
            var lap = M(c, LapId); var dell = M(c, DellId);
            Ok(dell.Brightness == 30 && lap.Brightness == 20, "...each monitor on its curve (DELL 30 %, laptop -10 = 20 %)");
            sensor.Value = 1000; c.AmbientTick(); c.FlushControls(1000);
            Ok(dell.Brightness > 30 && dell.Brightness <= 35, "the room gets bright: it moves gently (5 % a step) - " + dell.Brightness + " %");
            for (int i = 0; i < 30; i++) c.AmbientTick(); c.FlushControls(1000);
            Ok(dell.Brightness == 80 && lap.Brightness == 70, "...up to the day level (80 % / 70 %)");
            var w = f.WriteCount; sensor.Value = 950; for (int i = 0; i < 5; i++) c.AmbientTick(); c.FlushControls(1000);
            Ok(dell.Brightness == 80, "a small flicker in the light changes nothing");
            c.Games.Current = "eldenring"; sensor.Value = 0; for (int i = 0; i < 10; i++) c.AmbientTick(); c.FlushControls(1000);
            Ok(dell.Brightness == 80 && c.AutoPausedForGame, "during a game the sensor doesn't change brightness either");
            c.Games.Current = null;
            c.SetBrightness(dell, 55); c.AmbientTick(); c.FlushControls(1000);
            Ok(dell.Brightness == 55 && c.AutoHoldUntil.HasValue && (c.AutoHoldUntil.Value - t).TotalMinutes == 30, "a change by hand holds the sensor for half an hour");
            Ok(c.StatusJson().Contains("\"source\":\"sensor\"") && c.StatusJson().Contains("\"sensor\":true"), "status: brightness follows the sensor");
            sensor.Here = false; c.AmbientTick();
            Ok(c.AutoSource == "sun" && c.AutoLevelNow == 80, "sensor gone: back to the sun");
            c.S.AmbientOn = false; c.S.AutoBrightness = false; Del();
        }

        static string Call(Controller c, string line)
        {
            string reply = null; var t = new Thread(() => reply = c.Command(line)) { IsBackground = true }; t.Start();
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (s, e) => { if (!t.IsAlive) frame.Continue = false; }, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame); timer.Stop();
            return reply;
        }
        static void PipeStatus()
        {
            FakeDisplay f; var c = Make(out f);
            var t = June(23, 0); c.Now = () => t;
            var r = Call(c, "tempsun on");
            Ok(r != null && r.StartsWith("ok ") && r.Contains("\"tempSun\":true") && r.Contains("\"kelvin\":4500") && c.S.TempFollowsSun, "pipe: tempsun on -> " + r);
            Ok(Call(c, "tempsun").Contains("\"active\":true") && Call(c, "tempsun maybe").StartsWith("error "), "pipe: tempsun (state); a bad word is an error");
            Ok(Call(c, "tempsun off").Contains("\"tempSun\":false") && NightMath.IsIdentity(f.State[DellId].Gamma), "pipe: tempsun off -> ramps back");
            var menu = Call(c, "menu");
            Ok(menu.Contains("\"id\":\"tempsun\"") && Call(c, "invoke tempsun") == "ok" && c.S.TempFollowsSun, "Hub's menu: Colour follows the sun (invoke tempsun)");
            c.S.SunPlace = ""; c.SetTempFollowsSun(false);
            Ok(Call(c, "tempsun on").Contains("city") && Call(c, "invoke tempsun").StartsWith("error"), "no place: tempsun on says why");
            var st = c.StatusJson();
            Ok(st.Contains("\"tintFadeS\":0") && st.Contains("\"sensorOn\":false") && st.Contains("\"lux\":-1") && st.Contains("\"sunCurve\":\"same as above\"") && st.Contains("\"version\":\"" + HallowDisplay.Program.Version + "\""), "status: the new 1.5 fields (fade, sensor, curves), version");
            c.NightOff(); Del();
        }

        static void Pages()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                var c = Snaps.Seeded(); var mw = new MainWindow(c);
                mw.Go("brightness"); var b = Texts(mw.Content as DependencyObject);
                Ok(b.Contains("SUN CURVE PER MONITOR") && b.Contains("Own levels") && b.Any(x => x.StartsWith("day 70%, night 20%")) && b.Any(x => x.Contains("light sensor")), "Brightness page: a curve per monitor and the light sensor (" + (light ? "light" : "dark") + ")");
                mw.Go("night"); var n = Texts(mw.Content as DependencyObject);
                Ok(n.Contains("COLOUR FOLLOWS THE SUN") && n.Contains("Evening") && n.Contains("Fade") && n.Any(x => x.Contains("held while a game runs")), "Night & colour: colour follows the sun (held - a game runs) and the fade (" + (light ? "light" : "dark") + ")");
                mw.CloseForReal();
            }
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        static List<string> Texts(DependencyObject root)
        {
            var l = new List<string>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (o is System.Windows.Controls.TextBlock) l.Add(((System.Windows.Controls.TextBlock)o).Text); if (d != null) l.AddRange(Texts(d)); var s = o as string; if (s != null) l.Add(s); }
            var cc = root as System.Windows.Controls.ContentControl; if (cc != null && cc.Content is string) l.Add((string)cc.Content);
            return l;
        }
    }
}
