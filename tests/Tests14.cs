// Hallow Display 1.4 tests: colour profiles (ICC) - switch and reset as 15-second tests with restore.json written first, Keep, Go back,
// crash restore, refusals - and the HDR helper (SDR content brightness, the page, the calibration guide), status.json, and the update
// version text. Same rules as DisplayTests.cs: FAKE monitors and a FAKE colour system only - no real profile, HDR state or setting
// is touched, and nothing is opened.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowDisplay.Tests
{
    public static class More14
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f";
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Words(); Switching(); CrashBack(); HdrAndStatus(); Pages();
            Del();
        }
        static void Del()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" })
                foreach (var p in new[] { Path.Combine(Paths.Dir, n), Path.Combine(Paths.Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static Controller Make(out FakeDisplay f, out FakeColour fc)
        {
            f = FakeDisplay.Three(); Del();
            var c = new Controller(false, f, new FakeWindows(), new FakeProcesses());
            c.PrepareSnap(); fc = c.Colour as FakeColour; return c;
        }
        static Monitor M(Controller c, string id) { return c.Mons.First(m => m.Id == id); }

        static void Words()
        {
            Ok(ColourText.SdrSliderPercent(80) == 0 && ColourText.SdrSliderPercent(240) == 40 && ColourText.SdrSliderPercent(480) == 100 && ColourText.SdrSliderPercent(700) == 100 && ColourText.SdrSliderPercent(-1) == -1, "SDR content brightness: nits -> Windows' slider (80-480 nits = 0-100)");
            Ok(ColourText.ValidFile("DELL S2721DGF.icm") && ColourText.ValidFile("x.ICC") && !ColourText.ValidFile(@"..\x.icc") && !ColourText.ValidFile(@"C:\x\y.icc") && !ColourText.ValidFile("y.txt") && !ColourText.ValidFile(""), "colour profiles: only .icc / .icm file names, never a path");
            Ok(ColourText.Pretty("DELL S2721DGF.icm") == "DELL S2721DGF" && ColourText.Pretty(null) == "none (sRGB)", "colour profiles: shown without the extension; none = sRGB");
            Ok(ColourText.CalibrationSteps.Length == 5 && ColourText.CalibrationSteps.Any(s => s.Contains("Windows HDR Calibration")), "HDR: a short calibration guide");
            Ok(Updater.Show(new Version(1, 4)) == "1.4" && Updater.Show(new Version(1, 4, 1)) == "1.4.1" && Updater.Show(new Version(1, 4, 0)) == "1.4", "updates: patch versions show as 1.4.1, others as 1.4");
        }

        static void Switching()
        {
            FakeDisplay f; FakeColour fc; var c = Make(out f, out fc);
            Ok(fc != null && !c.Colour.Real, "test mode uses the fake colour system (no real profile is touched)");
            var dell = M(c, DellId); var lap = M(c, LapId);
            int logAtWrite = -1; c.Journal.OnWrite = w => { if (w == "journal-write" && logAtWrite < 0) logAtWrite = fc.Log.Count; };
            var err = c.TryColour(dell, "DELL S2721DGF.icm", null);
            var j = JsonFile.Read<Journal>(Paths.Journal);
            Ok(err == null && c.Engine.TrialRunning && logAtWrite == 0 && fc.Log.Count == 1, "switch: restore.json is written before the profile changes");
            Ok(j != null && j.Trial != null && j.Trial[0].Icc && j.Trial[0].IccPerUser && j.Trial[0].IccDefault == "S2721DGF calibrated D65 120cd.icc", "switch: restore.json holds the profile before (" + (j == null || j.Trial == null ? "-" : j.Trial[0].IccDefault) + ")");
            Ok(c.Colour.Get(dell).InUse == "DELL S2721DGF.icm" && c.Engine.TrialText.Contains("S2721DGF calibrated D65 120cd") && c.Engine.TrialText.Contains("->"), "switch: the new profile is on, and the test says from -> to");
            Ok(c.TryColour(lap, "Built-in display.icm", null) == "Another change is waiting for Keep or Go back", "switch: one test at a time");
            var r = c.Engine.RevertTrial();
            Ok(r.Ok && !c.Engine.TrialRunning && c.Colour.Get(dell).UserDefault == "S2721DGF calibrated D65 120cd.icc" && c.Colour.Get(dell).PerUser && !File.Exists(Paths.Journal), "Go back (or no answer in 15 s): the profile before comes back, restore.json goes");
            c.TryColour(dell, "DELL S2721DGF.icm", null); c.Engine.KeepTrial();
            Ok(!c.Engine.TrialRunning && c.Colour.Get(dell).InUse == "DELL S2721DGF.icm" && !File.Exists(Paths.Journal), "Keep: the new profile stays");
            // reset to Windows' default
            Ok(c.TryColour(dell, null, null) == null && !c.Colour.Get(dell).PerUser && c.Colour.Get(dell).InUse == "DELL S2721DGF.icm", "reset: your own profile is switched off, Windows' default applies");
            c.Engine.RevertTrial();
            Ok(c.Colour.Get(dell).PerUser && c.Colour.Get(dell).UserDefault == "DELL S2721DGF.icm", "reset can be undone (Go back)");
            Ok(c.TryColour(lap, null, null).Contains("already uses"), "reset: a monitor already on Windows' default says so");
            Ok(c.TryColour(dell, "DELL S2721DGF.icm", null) == "Nothing to change", "switch: the same profile changes nothing");
            int before = fc.Log.Count;
            Ok(c.TryColour(dell, @"..\evil.icc", null) != null && c.TryColour(dell, "not installed.icc", null).Contains("didn't switch") && !c.Engine.TrialRunning && fc.Log.Count == before && !File.Exists(Paths.Journal), "refused: a path, or a profile Windows doesn't have - nothing changed, no test left behind");
            c.TryColour(dell, "sRGB Color Space Profile.icm", null); fc.Fail = true;
            r = c.Engine.RevertTrial(); fc.Fail = false;
            Ok(!r.Ok && r.Summary.Contains("colour profile not put back"), "Go back that Windows refuses is reported, not hidden");
            Ok(c.OpenColourThing("calibration") == false && !fc.Log.Any(x => x.StartsWith("open")), "test mode never opens Windows' apps or the Store");
            Del();
        }

        // Hallow Display stopped during a 15-second profile test: the next start puts the profile back
        static void CrashBack()
        {
            FakeDisplay f; FakeColour fc; var c = Make(out f, out fc);
            var dell = M(c, DellId);
            c.TryColour(dell, "LG TV SSCR2.icm", null);
            Ok(File.Exists(Paths.Journal) && fc.Get(dell).InUse == "LG TV SSCR2.icm", "crash: a test is running when it stops");
            var j = new JournalStore(Paths.Journal); var had = j.Load();
            var eng = new ProfileEngine(f, j, () => c.Mons) { Colour = fc };
            var r = eng.Recover(null, null);
            Ok(had && r.Ok && fc.Get(dell).UserDefault == "S2721DGF calibrated D65 120cd.icc" && fc.Get(dell).PerUser && !File.Exists(Paths.Journal), "crash: the next start puts the colour profile back first");
            File.WriteAllText(Paths.Journal, "{\"Trial\":[{\"MonitorId\":\"" + DellId + "\",\"Name\":\"DELL\",\"Width\":2560,\"Height\":1440,\"Hz\":165}],\"Written\":\"2026-11-28T10:00:00\"}");
            var old = JsonFile.Read<Journal>(Paths.Journal);
            Ok(old != null && old.Trial.Count == 1 && !old.Trial[0].Icc && old.Trial[0].Width == 2560, "a 1.3 restore.json still loads (no colour profile in it)");
            Del();
        }

        static void HdrAndStatus()
        {
            FakeDisplay f; FakeColour fc; var c = Make(out f, out fc);
            var dell = M(c, DellId);
            Ok(c.SdrFor(dell) == -1, "SDR content brightness: unknown while HDR is off");
            Ok(c.TryChange(dell, null, true, null) == null && dell.HdrOn && c.Engine.TrialRunning, "HDR quick switch: the 15-second test (as on the Monitors page)");
            Ok(c.SdrFor(dell) == 240, "SDR content brightness while HDR is on (240 nits)");
            var st = c.StatusJson();
            Ok(st.Contains("\"iccProfile\":\"S2721DGF calibrated D65 120cd.icc\"") && st.Contains("\"sdrNits\":240") && st.Contains("\"iccProfile\":\"Built-in display.icm\""), "status.json: each monitor's colour profile and SDR content brightness");
            c.Engine.RevertTrial();
            Ok(!dell.HdrOn && f.Log.Count(x => x.StartsWith("hdr")) == 2, "HDR: Go back switches it off again");
            Del();
        }

        static void Pages()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                var c = Snaps.Seeded(); var mw = new MainWindow(c);
                Ok(MainWindow.PageIds.Contains("hdr") && MainWindow.PageIds.Contains("night"), "1.4: an HDR page (pipe: open hdr)");
                c.Mons.First(m => m.Id == DellId).HdrOn = true; mw.Go("hdr"); var h = Texts(mw.Content as DependencyObject);
                Ok(h.Contains("CALIBRATE HDR") && h.Contains("Open Windows HDR Calibration") && h.Any(t => t.StartsWith("SDR content brightness: 240 nits")) && h.Contains("NO HDR") && h.Contains("HDR ON"), "HDR page: state, SDR brightness, the guide and the app (" + (light ? "light" : "dark") + ")");
                ((FakeColour)c.Colour).CalibrationApp = false; mw.Go("hdr"); h = Texts(mw.Content as DependencyObject);
                Ok(h.Contains("Get Windows HDR Calibration") && !h.Contains("Open Windows HDR Calibration"), "HDR page: not installed -> its Store page, never a download");
                mw.Go("night"); var n = Texts(mw.Content as DependencyObject);
                Ok(n.Contains("COLOUR PROFILES (ICC)") && n.Contains("YOUR PROFILE") && n.Contains("Reset to default") && n.Contains("Try for 15 seconds") && n.Any(t => t.StartsWith("In use: S2721DGF calibrated D65 120cd")), "Night & colour: a colour profile row per monitor (" + (light ? "light" : "dark") + ")");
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
