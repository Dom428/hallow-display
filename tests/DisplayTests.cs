// Hallow Display unit tests. Strict rules: only FAKE monitors, windows and processes (FakeDisplay, FakeWindows, FakeProcesses) -
// no real resolution / refresh / HDR change, no gamma ramp, no DDC/CI write, no real window moved, no monitor power change.
// HALLOW_DISPLAY_TESTDIR = test mode (data in a temp folder, its own pipe and mutex, no hotkeys, no tray). Every file a test writes
// is deleted again by name - never a recursive delete.
//   tests\DisplayTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowDisplay.Tests
{
    public static class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;

        [STAThread]
        public static int Main(string[] args)
        {
            Dpi.Setup();   // 1.7: as Program.Main does, before any window (WPF per-monitor DPI)
            Dir = Path.Combine(Path.GetTempPath(), "HallowDisplayTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_DISPLAY_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (data in the temp folder)");
                Modes(); ProfileOrder(); CrashRestore(); JournalUnwritable(); Trial();
                Throttle(); Pump(); CapsParsing();
                LayoutKeys(); LayoutRules(); NightRamps(); NightJournal();
                Names(); GamesDetect(); HotkeyDefaults();
                Ui(); PipeAndStatus();
                More.All(Ok);
                More12.All(Ok);   // tests\Tests12.cs (1.2)
                More14.All(Ok);   // tests\Tests14.cs (1.4)
                More15.All(Ok);   // tests\Tests15.cs (1.5)
                More151.All(Ok);   // tests\Tests151.cs (1.5.1: the app's own dialogs)
                More16.All(Ok);   // tests\Tests16.cs (1.6: input switching from the flyout / hotkeys, evening colour per monitor)
                More17.All(Ok);   // tests\Tests17.cs (1.7: rules for programs not running, per-monitor DPI, sharpness / picture mode)
                More18.All(Ok);   // tests\Tests18.cs (1.8: picture mode and sharpness in game profiles)
                More19.All(Ok);   // tests\Tests19.cs (1.9: the icon bar)
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Cleanup();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static FakeDisplay Fake(out List<Monitor> mons)
        {
            var f = FakeDisplay.Three(); mons = f.Enumerate();
            foreach (var m in mons) f.ProbeControls(m, null, true);
            MonitorNames.Apply(mons, null);
            return f;
        }
        static Monitor Dell(List<Monitor> mons) { return mons.First(m => m.Id == "DEL-41A8-93be"); }
        static Monitor Lap(List<Monitor> mons) { return mons.First(m => m.Internal); }
        static Monitor Tv(List<Monitor> mons) { return mons.First(m => m.Connection == "HDMI"); }

        // ---------------- modes: only reported ones, CDS_TEST first
        static void Modes()
        {
            List<Monitor> mons; var f = Fake(out mons); var dell = Dell(mons); var offered = f.Modes(dell); string why;
            var r = ModeCheck.Resolve(offered, dell.Mode, 1920, 1080, 0, out why);
            Ok(r != null && r.Width == 1920 && r.Hz == 165, "new size keeps the current refresh rate when offered (1920x1080 @ 165)");
            r = ModeCheck.Resolve(offered, dell.Mode, 0, 0, 120, out why);
            Ok(r != null && r.Width == 2560 && r.Hz == 120, "refresh only: keeps the size (2560x1440 @ 120)");
            r = ModeCheck.Resolve(offered, dell.Mode, 3840, 2160, 0, out why);
            Ok(r == null && why.Contains("3840 x 2160"), "a size the monitor doesn't report is refused: " + why);
            r = ModeCheck.Resolve(offered, dell.Mode, 1920, 1080, 240, out why);
            Ok(r == null && why.Contains("240 Hz"), "a refresh rate the monitor doesn't report is refused: " + why);
            var tv = Tv(mons); r = ModeCheck.Resolve(f.Modes(tv), new DisplayMode(1920, 1080, 75), 1280, 720, 0, out why);
            Ok(r != null && r.Hz == 60, "current rate not offered at the new size: the highest one there (60 Hz)");
            Ok(ModeCheck.Resolve(new List<DisplayMode>(), dell.Mode, 0, 0, 60, out why) == null, "no modes reported: nothing resolves");

            f.Log.Clear();
            var err = ModeCheck.Change(f, dell, new DisplayMode(1920, 1080, 144), false);
            Ok(err == null && f.Log.Count == 2 && f.Log[0].StartsWith("test ") && f.Log[1].StartsWith("mode "), "change = CDS_TEST first, then the change (" + string.Join(", ", f.Log) + ")");
            Ok(!f.Log[1].Contains("(saved)"), "a game / test change isn't saved to Windows' settings");
            f.Log.Clear();
            err = ModeCheck.Change(f, dell, new DisplayMode(1366, 768, 60), false);
            Ok(err != null && f.Log.Count == 0, "an unreported mode is never even tested or set");
            f.Log.Clear(); f.FailModes = true;
            err = ModeCheck.Change(f, dell, new DisplayMode(1920, 1080, 60), false);
            Ok(err != null && f.Log.All(l => l.StartsWith("test ")), "CDS_TEST says no: the mode isn't set");
            Ok(DispChange.Text(DispChange.BadMode).Contains("doesn't support"), "DISP_CHANGE_BADMODE in words");
        }

        // ---------------- profile: journal first, then modes -> HDR -> brightness; restore: brightness -> HDR -> modes
        static GameProfile Elden()
        {
            return new GameProfile { Key = "eldenring", Name = "ELDEN RING", Monitors = new List<MonitorSetting> {
                new MonitorSetting { MonitorId = "BOE-0A1F-7c21", Brightness = 40 },
                new MonitorSetting { MonitorId = "DEL-41A8-93be", Width = 1920, Height = 1080, Hz = 144, Hdr = true, Brightness = 90 },
                new MonitorSetting { MonitorId = "GSM-7726-0d4f", Hz = 50 } } };
        }
        static void ProfileOrder()
        {
            List<Monitor> mons; var f = Fake(out mons);
            var path = Path.Combine(Dir, "restore-order.json");
            var j = new JournalStore(path); var log = f.Log;
            j.OnWrite = w => log.Add(w);
            bool journalOnDiskAtFirstChange = false; bool first = true;
            f.BeforeChange = what => { if (first) { first = false; journalOnDiskAtFirstChange = File.Exists(path) && File.ReadAllText(path).Contains("eldenring"); } };
            var e = new ProfileEngine(f, j, () => mons);
            var r = e.Apply(Elden());
            var changes = log.Where(l => !l.StartsWith("test ")).ToList();
            Ok(r.Ok, "profile applied: " + r.Summary);
            Ok(journalOnDiskAtFirstChange, "restore.json is on disk (with the game) before the first hardware change");
            Ok(changes[0] == "journal-write", "the journal write comes first (" + changes[0] + ")");
            int lastMode = changes.FindLastIndex(l => l.StartsWith("mode ")), firstHdr = changes.FindIndex(l => l.StartsWith("hdr ")), lastHdr = changes.FindLastIndex(l => l.StartsWith("hdr ")), firstBright = changes.FindIndex(l => l.StartsWith("brightness "));
            Ok(lastMode > 0 && firstHdr > lastMode && firstBright > lastHdr, "apply order: modes, then HDR, then brightness (" + string.Join(" | ", changes) + ")");
            Ok(changes.Count(l => l.StartsWith("mode ")) == 2, "both mode changes made (DELL size, TV refresh)");
            Ok(e.ActiveGame == "eldenring" && e.ActiveName == "ELDEN RING", "the profile is active");
            var saved = JsonFile.Read<Journal>(path);
            var ds = saved.Profile.First(s => s.MonitorId == "DEL-41A8-93be");
            Ok(ds.Width == 2560 && ds.Hz == 165 && ds.Hdr == false && ds.Brightness == 65, "the journal holds the DELL's before-state (2560x1440 @ 165, HDR off, 65%)");
            Ok(saved.Profile.First(s => s.Internal()).Width == 0, "untouched things aren't in the journal (laptop mode)");
            Ok(Dell(mons).Mode.Same(new DisplayMode(1920, 1080, 144)) && Dell(mons).HdrOn && f.State["DEL-41A8-93be"].Brightness == 90, "fake DELL now 1920x1080 @ 144, HDR on, 90%");

            log.Clear();
            var back = e.Restore();
            var rc = log.Where(l => !l.StartsWith("test ")).ToList();
            int lastB = rc.FindLastIndex(l => l.StartsWith("brightness ")), fH = rc.FindIndex(l => l.StartsWith("hdr ")), lH = rc.FindLastIndex(l => l.StartsWith("hdr ")), fM = rc.FindIndex(l => l.StartsWith("mode "));
            Ok(back.Ok, "restored: " + back.Summary);
            Ok(lastB >= 0 && fH > lastB && fM > lH, "restore order: brightness, then HDR, then modes (" + string.Join(" | ", rc) + ")");
            Ok(rc.Last() == "journal-delete" && !File.Exists(path), "the journal is removed after the restore");
            Ok(Dell(mons).Mode.Same(new DisplayMode(2560, 1440, 165)) && !Dell(mons).HdrOn && f.State["DEL-41A8-93be"].Brightness == 65 && f.State["BOE-0A1F-7c21"].Brightness == 80, "everything is back as it was");
            Ok(Tv(mons).Mode.Hz == 60, "the TV's refresh rate is back too");

            // a monitor that isn't connected, a setting that's impossible
            log.Clear();
            var p = new GameProfile { Key = "x", Name = "X", Monitors = new List<MonitorSetting> { new MonitorSetting { MonitorId = "NOPE-0000", MonitorName = "Old monitor", Brightness = 10 }, new MonitorSetting { MonitorId = "GSM-7726-0d4f", Brightness = 30, Width = 3840, Height = 2160 } } };
            r = e.Apply(p);
            Ok(!r.Ok && r.Problems.Any(x => x.Contains("isn't connected")) && r.Problems.Any(x => x.Contains("3840")) && r.Problems.Any(x => x.Contains("no brightness")), "problems are reported in words: " + r.Summary);
            Ok(!log.Any(l => l.StartsWith("mode ") || l.StartsWith("brightness ")), "nothing impossible is attempted");
            e.Restore();
            Ok(!File.Exists(path), "journal gone again");
        }
        static bool Internal(this SavedState s) { return s.MonitorId == "BOE-0A1F-7c21"; }

        // ---------------- crash: the next start puts everything back from restore.json
        static void CrashRestore()
        {
            List<Monitor> mons; var f = Fake(out mons);
            var path = Path.Combine(Dir, "restore-crash.json");
            var e1 = new ProfileEngine(f, new JournalStore(path), () => mons);
            e1.Apply(Elden());
            // night tint and standby recorded too (as the controller does)
            var j1 = e1.J; j1.Gamma = new Dictionary<string, string> { { "DEL-41A8-93be", JournalStore.Pack(NightMath.Identity()) } }; j1.Standby = new List<string> { "DEL-41A8-93be" };
            new JournalStore(path) { Current = j1 }.Save();
            f.SetGamma(Dell(mons), NightMath.Ramp(3400, 0.5, null)); f.State["DEL-41A8-93be"].PoweredOn = false;
            // "crash": e1 is gone; a new start reads the file
            var j2 = new JournalStore(path);
            Ok(j2.Load(), "after a crash restore.json is found");
            var mons2 = f.Enumerate(); foreach (var m in mons2) f.ProbeControls(m, null, true);
            var e2 = new ProfileEngine(f, j2, () => mons2);
            Ok(e2.ActiveGame == "eldenring", "the crashed profile is known again");
            f.Log.Clear();
            var r = e2.Recover((m, ramp) => f.SetGamma(m, ramp), m => f.WritePower(m, true));
            Ok(r.Ok, "recovered: " + r.Summary);
            Ok(f.State["DEL-41A8-93be"].Brightness == 65 && !Dell(mons2).HdrOn && f.Mons.First(m => m.Id == "DEL-41A8-93be").Mode.Same(new DisplayMode(2560, 1440, 165)), "brightness, HDR and mode are back after the crash");
            Ok(NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma), "the gamma ramp is back after the crash");
            Ok(f.State["DEL-41A8-93be"].PoweredOn, "a monitor left in standby is switched back on");
            Ok(!File.Exists(path) && e2.ActiveGame == null, "restore.json is gone once everything is back");
            var rb = f.Log.FindIndex(l => l.StartsWith("brightness ")); var rm = f.Log.FindIndex(l => l.StartsWith("mode "));
            Ok(rb >= 0 && rm > rb, "recovery uses the same order (brightness before modes)");
            Ok(!new JournalStore(path).Load(), "a clean start finds nothing to put back");
        }

        // ---------------- no restore file = no change
        static void JournalUnwritable()
        {
            List<Monitor> mons; var f = Fake(out mons);
            var blocker = Path.Combine(Dir, "blocker"); File.WriteAllText(blocker, "a file where a folder should be");
            var e = new ProfileEngine(f, new JournalStore(Path.Combine(blocker, "restore.json")), () => mons);
            f.Log.Clear();
            var r = e.Apply(Elden());
            Ok(!r.Ok && r.Problems[0].Contains("restore file") && !f.Log.Any(l => !l.StartsWith("test ")), "if restore.json can't be written, nothing is changed");
            Ok(e.ActiveGame == null, "and no profile counts as on");
            var t = e.StartTrial(Dell(mons), new DisplayMode(1920, 1080, 60), null);
            Ok(t != null && t.Contains("restore file") && !f.Log.Any(l => l.StartsWith("mode ")), "the 15-second test refuses too");
            File.Delete(blocker);
        }

        // ---------------- the 15-second test
        static void Trial()
        {
            List<Monitor> mons; var f = Fake(out mons); var dell = Dell(mons);
            var path = Path.Combine(Dir, "restore-trial.json");
            var e = new ProfileEngine(f, new JournalStore(path), () => mons);
            Ok(e.StartTrial(dell, new DisplayMode(1366, 768, 60), null) != null && !File.Exists(path), "test of an unreported mode refused before anything changes");
            Ok(e.StartTrial(dell, dell.Mode.Copy(), null) == "Nothing to change", "same mode: nothing to test");
            f.Log.Clear();
            var err = e.StartTrial(dell, new DisplayMode(1920, 1080, 120), true);
            Ok(err == null && e.TrialRunning && File.Exists(path), "test started, journal written: " + e.TrialText);
            Ok(f.Log.IndexOf("test DEL-41A8-93be 1920 x 1080 @ 120 Hz") < f.Log.FindIndex(l => l.StartsWith("mode ")), "CDS_TEST before the test's mode change");
            Ok(e.StartTrial(Lap(mons), new DisplayMode(1920, 1200, 60), null) != null, "only one test at a time");
            var r = e.RevertTrial();
            Ok(r.Ok && dell.Mode.Same(new DisplayMode(2560, 1440, 165)) && !dell.HdrOn && !File.Exists(path), "Go back (or 15 s without an answer): mode and HDR back, journal gone");
            f.Log.Clear();
            e.StartTrial(dell, new DisplayMode(1920, 1080, 120), null);
            Ok(e.KeepTrial() == null && f.Log.Any(l => l.EndsWith("(saved)")) && !e.TrialRunning && !File.Exists(path), "Keep: the mode is saved to Windows' settings only now");
            Ok(f.Log.Count(l => l.EndsWith("(saved)")) == 1 && f.Log.Where(l => l.StartsWith("mode ")).First().EndsWith("Hz"), "the first switch wasn't saved, only the Keep");
            // a crash during the test: next start goes back
            e.StartTrial(dell, new DisplayMode(1600, 900, 60), null);
            var e2 = new ProfileEngine(f, new JournalStore(path), () => mons); new JournalStore(path).Load();
            var j2 = new JournalStore(path); j2.Load(); e2 = new ProfileEngine(f, j2, () => mons);
            e2.Recover(null, null);
            Ok(dell.Mode.Same(new DisplayMode(1920, 1080, 120)) && !File.Exists(path), "a test left running by a crash is undone on the next start");
        }

        // ---------------- DDC throttle: newest value wins, one write per 150 ms per monitor
        static void Throttle()
        {
            var t = new DateTime(2026, 1, 1); Func<DateTime> clock = () => t;
            var q = new Coalescer(150, clock);
            for (int v = 0; v <= 50; v++) q.Request("b:A", v);
            var due = q.Due();
            Ok(due.Count == 1 && due[0].Value == 50, "51 slider steps at once: one write, with the newest value (50)");
            q.Done("b:A", 50, true);
            Ok(q.Due().Count == 0, "nothing more to send");
            q.Request("b:A", 60); t = t.AddMilliseconds(100);
            Ok(q.Due().Count == 0, "100 ms after the last write: waits");
            Ok(q.NextIn().HasValue && Math.Abs(q.NextIn().Value.TotalMilliseconds - 50) < 1, "next write in 50 ms");
            q.Request("b:A", 61); q.Request("b:A", 62);
            t = t.AddMilliseconds(50);
            due = q.Due(); Ok(due.Count == 1 && due[0].Value == 62, "at 150 ms: one write with the newest value (62)");
            Ok(q.Due().Count == 0, "a busy write isn't started twice");
            t = t.AddMilliseconds(400); q.Done("b:A", 62, true);
            q.Request("b:A", 70); t = t.AddMilliseconds(149);
            Ok(q.Due().Count == 0, "the gap counts from the END of a slow write");
            t = t.AddMilliseconds(1); Ok(q.Due().Count == 1, "...and then goes");
            q.Done("b:A", 70, true);
            t = t.AddSeconds(1); q.Request("b:A", 70);
            Ok(q.Due().Count == 0 && q.Idle, "a value the monitor already has isn't sent again");
            q.Request("b:B", 10); q.Request("b:C", 20); due = q.Due();
            Ok(due.Count == 2, "monitors are throttled separately");
            q.Done("b:B", 10, false); q.Done("b:C", 20, true);
            for (int i = 0; i < 4; i++) { t = t.AddSeconds(1); foreach (var d in q.Due()) q.Done(d.Key, d.Value, false); }
            t = t.AddSeconds(1);
            Ok(q.Due().Count == 0 && q.Idle, "a monitor that keeps failing is given up on after 3 tries (no endless retries)");
            q.Request("b:B", 11); t = t.AddSeconds(1);
            Ok(q.Due().Count == 1, "...until a new value is asked for");
        }
        static void Pump()
        {
            List<Monitor> mons; var f = Fake(out mons); var dell = Dell(mons);
            var times = new List<DateTime>(); var vals = new List<int>();
            f.BeforeChange = w => { lock (times) times.Add(DateTime.UtcNow); };
            var p = new ControlPump((k, v) => { Thread.Sleep(40); lock (times) vals.Add(v); return f.WriteBrightness(dell, v); });
            p.Known("b:" + dell.Id, 65);
            var sw = Stopwatch.StartNew();
            for (int v = 0; v <= 100; v++) { p.Request("b:" + dell.Id, v); Thread.Sleep(3); }
            var spent = sw.ElapsedMilliseconds;
            p.Flush(5000);
            List<DateTime> ts; lock (times) ts = times.ToList();
            var gaps = ts.Zip(ts.Skip(1), (a, b) => (b - a).TotalMilliseconds).ToList();
            Ok(f.State[dell.Id].Brightness == 100, "the pump ends on the last value (100)");
            Ok(ts.Count >= 1 && ts.Count <= spent / 190 + 2 && ts.Count < 30, "101 requests in " + spent + " ms became " + ts.Count + " DDC writes");
            Ok(gaps.All(g => g >= 150 + 40 - 15), "writes to one monitor are at least 150 ms apart (gaps " + string.Join(", ", gaps.Select(g => (int)g)) + " ms)");
            p.Dispose();
        }

        static void CapsParsing()
        {
            var caps = "(prot(monitor)type(lcd)model(XL2546K)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 08 0B) 60(0F 11 12) D6(01 04 05) DC(00 01 02) FE)mswhql(1)mccs_ver(2.2))";
            var codes = CapsCache.VcpCodes(caps);
            Ok(codes.Contains("10") && codes.Contains("12") && codes.Contains("D6") && !codes.Contains("05 08"), "capabilities: VCP codes found (" + string.Join(" ", codes) + ")");
            Ok(CapsCache.VcpValues(caps, "D6") == "01 04 05", "capabilities: D6 power values 01 04 05");
            Ok(CapsCache.VcpValues(caps, "14") == "05 08 0B" && CapsCache.VcpValues(caps, "AA") == null, "other values, and a missing code");
            Ok(CapsCache.VcpCodes(null).Count == 0 && CapsCache.VcpCodes("garbage(").Count == 0, "broken capabilities strings don't throw");
            var file = Path.Combine(Dir, "caps-test.json");
            var c = new CapsCache(file); c.Put("M1", new Caps { Ddc = false, Reason = "no answer" }); c.Put("M2", new Caps { Ddc = true, Brightness = true, Checked = "2020-01-01" });
            var c2 = new CapsCache(file);
            Ok(c2.Get("M1") != null && !c2.Get("M1").Ddc && c2.Get("M1").Reason == "no answer", "capabilities are cached on disk");
            Ok(c2.Fresh("M1", DateTime.Now) != null && c2.Fresh("M2", DateTime.Now) == null, "a cached answer older than 30 days is asked again");
            c2.Forget("M1"); Ok(new CapsCache(file).Get("M1") == null, "Check again forgets the cached answer");
            // the fake probe fills the cache like the real one: no DDC = greyed with a reason
            List<Monitor> mons; var f = Fake(out mons); var cc = new CapsCache(null); var tv = Tv(mons); f.ProbeControls(tv, cc, true);
            Ok(!tv.CanBrightness && tv.NoBrightnessReason.Contains("DDC/CI"), "a monitor without DDC/CI: no brightness, and why");
            File.Delete(file);
        }

        // ---------------- layouts
        static List<WinRec> Wins(FakeWindows fw) { return fw.List(); }
        static void LayoutKeys()
        {
            List<Monitor> mons; Fake(out mons);
            var k1 = Layouts.Key(mons); var k2 = Layouts.Key(mons.AsEnumerable().Reverse());
            Ok(k1 == k2, "the setup key doesn't depend on order");
            Ok(k1.Contains("DEL-41A8-93be@2560x1440") && k1.Split('|').Length == 3, "key = monitors + resolutions: " + k1);
            var other = mons.Select(m => new Monitor { Id = m.Id, Mode = m.Mode.Copy(), Bounds = m.Bounds }).ToList(); other[1].Mode = new DisplayMode(1920, 1080, 60);
            Ok(Layouts.Key(other) != k1, "a different resolution is a different setup");
            var moved = mons.Select(m => new Monitor { Id = m.Id, Mode = m.Mode.Copy(), Bounds = new PxRect(m.Bounds.X + 100, m.Bounds.Y, m.Bounds.W, m.Bounds.H) }).ToList();
            Ok(Layouts.Key(moved) == k1, "moving a monitor in Windows' arrangement is the same setup (windows are kept relative to their monitor)");
            Ok(Layouts.Key(mons.Take(2)) != k1, "unplugging one is a different setup");
            Ok(Layouts.TitleHash("Secret document.docx - Word").Length == 12 && Layouts.TitleHash("a") != Layouts.TitleHash("b"), "titles become a 12-digit hash");
            Ok(typeof(WinPlace).GetFields().All(fi => fi.Name.IndexOf("Title", StringComparison.Ordinal) < 0 || fi.Name == "TitleHash"), "a saved window has no title field (only TitleHash)");
        }
        static void LayoutRules()
        {
            List<Monitor> mons; Fake(out mons);
            var dell = Dell(mons); var lap = Lap(mons); var tv = Tv(mons);
            var fw = new FakeWindows();
            var code = FakeWindows.Make(1, "code", "Chrome_WidgetWin_1", "h1", new PxRect(100, 100, 1200, 800)); fw.Wins.Add(code);
            var max = FakeWindows.Make(2, "chrome", "Chrome_WidgetWin_1", "h2", dell.Work); max.Maximized = true; max.Normal = new PxRect(2700, 0, 1400, 900); fw.Wins.Add(max);
            var game = FakeWindows.Make(3, "eldenring", "ELDEN RING", "h3", dell.Bounds); game.Fullscreen = true; fw.Wins.Add(game);
            var admin = FakeWindows.Make(4, "taskmgr", "TaskManagerWindow", "h4", new PxRect(-1800, 300, 900, 700)); admin.Elevated = true; fw.Wins.Add(admin);
            var mini = FakeWindows.Make(5, "notepad", "Notepad", "h5", new PxRect(200, 200, 600, 400)); fw.Wins.Add(mini);
            var cloak = FakeWindows.Make(6, "mail", "ApplicationFrameWindow", "h6", new PxRect(300, 300, 900, 600)); fw.Wins.Add(cloak);
            var own = FakeWindows.Make(7, "hallowdisplay", "HwndWrapper", "h7", new PxRect(50, 50, 900, 700)); own.Own = true; fw.Wins.Add(own);
            var t1 = FakeWindows.Make(8, "explorer", "CabinetWClass", "t1", new PxRect(-1900, 220, 800, 600)); fw.Wins.Add(t1);
            var t2 = FakeWindows.Make(9, "explorer", "CabinetWClass", "t2", new PxRect(-1000, 400, 800, 600)); fw.Wins.Add(t2);
            var saved = Layouts.Capture(fw.List(), mons, null, DateTime.Now);
            Ok(saved.Windows.Count == 7, "capture: the game and Hallow Display's own window aren't saved (" + saved.Windows.Count + " saved)");
            var pc = saved.Windows.First(w => w.Process == "code");
            Ok(pc.MonitorId == lap.Id && pc.X == 100 && pc.Y == 100, "windows are saved relative to their monitor");
            var pm = saved.Windows.First(w => w.Process == "chrome");
            Ok(pm.Max && pm.MonitorId == dell.Id && pm.X == 2700 - dell.Bounds.X, "a maximized window: its monitor and its normal size are saved");

            // now everything got shuffled (a monitor slept and Windows moved windows around)
            code.Rect = code.Normal = new PxRect(2600, 0, 1200, 800);
            max.Rect = lap.Work; max.Normal = new PxRect(10, 10, 1400, 900);   // maximized on the OTHER monitor now
            admin.Rect = admin.Normal = new PxRect(100, 100, 900, 700);
            mini.Minimized = true;
            cloak.Cloaked = true; cloak.Rect = cloak.Normal = new PxRect(0, 0, 900, 600);
            t1.Rect = t1.Normal = new PxRect(10, 10, 800, 600); t2.Rect = t2.Normal = new PxRect(20, 20, 800, 600);
            t2.Handle = new IntPtr(99);   // reopened: new handle, same title hash
            var plan = Layouts.Plan(saved, fw.List(), mons, false);
            Func<string, LayoutMove> mv = p => plan.Moves.FirstOrDefault(m => m.Win.Process == p && (p != "explorer"));
            Ok(mv("code") != null && mv("code").Target.Same(new PxRect(100, 100, 1200, 800)), "a normal window goes back to its spot");
            Ok(mv("chrome") != null && mv("chrome").Maximize && Layouts.MonitorOf(mv("chrome").Target, mons) == dell, "maximized on the other monitor: maximized back on its own monitor");
            Ok(plan.Skipped.Any(s => s.Key == "taskmgr" && s.Value == "run as administrator"), "a program running as administrator is left alone");
            Ok(plan.Skipped.Any(s => s.Key == "notepad" && s.Value == "minimized"), "a minimized window is left alone");
            Ok(plan.Skipped.Any(s => s.Key == "mail" && s.Value == "on another desktop"), "a window on another virtual desktop is left alone");
            Ok(!plan.Moves.Any(m => m.Win.Process == "eldenring" || m.Win.Own), "the full-screen game and our own windows are never moved");
            Ok(plan.Moves.Count(m => m.Win.Process == "explorer") == 2 && plan.Moves.Any(m => m.Win.Handle == new IntPtr(99) && m.Target.X == tv.Bounds.X + (-1000 - tv.Bounds.X)), "two windows of one program are told apart by their title hash (even with a new handle)");
            var planAdmin = Layouts.Plan(saved, fw.List(), mons, true);
            Ok(planAdmin.Moves.Any(m => m.Win.Process == "taskmgr"), "...but moved when Hallow Display itself runs as administrator");
            var moved = Layouts.Execute(plan, fw);
            Ok(moved == plan.Moves.Count && fw.Wins.First(w => w.Process == "code").Rect.Same(new PxRect(100, 100, 1200, 800)), "executed on the fake windows: " + plan.Summary(moved));
            var again = Layouts.Plan(saved, fw.List(), mons, false);
            Ok(again.Moves.Count == 0 && again.AlreadyThere >= 4, "a second restore finds everything already in place");
            // a monitor that isn't connected; a window that closed; clamping into the work area
            var two = mons.Where(m => m.Id != tv.Id).ToList();
            var p2 = Layouts.Plan(saved, fw.List(), two, false);
            Ok(p2.Skipped.Count(s => s.Value == "monitor not connected") >= 2, "windows of a monitor that isn't there are left where they are");
            fw.Wins.Remove(code);
            Ok(Layouts.Plan(saved, fw.List(), mons, false).NotOpen == 1, "a window that's closed now is counted, not guessed");
            var huge = new WinPlace { MonitorId = lap.Id, X = 2400, Y = 1500, W = 4000, H = 3000 };
            var tg = Layouts.Target(huge, lap);
            Ok(tg.X >= lap.Work.X && tg.Right <= lap.Work.Right && tg.Bottom <= lap.Work.Bottom && tg.W == lap.Work.W, "a window is kept inside the monitor's work area");
            // a window the system refuses (elevated, discovered only at move time)
            var fw2 = new FakeWindows(); var sneaky = FakeWindows.Make(1, "code", "Chrome_WidgetWin_1", "h1", new PxRect(2600, 0, 1200, 800)); fw2.Wins.Add(sneaky);
            var p3 = Layouts.Plan(saved, fw2.List(), mons, false); sneaky.Elevated = true;
            Ok(Layouts.Execute(p3, fw2) == 0 && p3.Skipped.Any(s => s.Value == "run as administrator"), "a move Windows refuses is reported, not retried");
            var store = new LayoutStore(Path.Combine(Dir, "layouts-test.json"));
            store.PutAuto(saved); store.PutNamed(Layouts.Capture(fw.List(), mons, "Work", DateTime.Now));
            var st2 = new LayoutStore(Path.Combine(Dir, "layouts-test.json"));
            Ok(st2.Auto(saved.Setup) != null && st2.Named("work") != null, "layouts are saved per setup, and by name");
            var text = File.ReadAllText(Path.Combine(Dir, "layouts-test.json"));
            Ok(!text.Contains("Secret") && text.Contains("TitleHash"), "layouts.json holds title hashes, never titles");
            for (int i = 0; i < 30; i++) st2.PutAuto(new SavedLayout { Setup = "S" + i, Windows = new List<WinPlace>() });
            Ok(st2.Data.Auto.Count == LayoutStore.MaxSetups, "only the newest " + LayoutStore.MaxSetups + " setups are kept");
            File.Delete(Path.Combine(Dir, "layouts-test.json"));
        }

        // ---------------- night mode ramps
        static void NightRamps()
        {
            var id = NightMath.Identity();
            Ok(id[0] == 0 && id[255] == 65535 && id[256 + 128] == 128 * 257, "identity ramp");
            Ok(NightMath.IsIdentity(NightMath.Ramp(6500, 1, null)), "6500 K = no change");
            Ok(NightMath.IsIdentity(NightMath.Ramp(2700, 0, null)), "strength 0 = no change");
            var m = NightMath.Rgb(3400);
            Ok(m[0] >= 0.99 && m[1] < m[0] && m[2] < m[1] && m[2] > 0.3, "3400 K: red stays, green less, blue least (" + string.Join(", ", m.Select(x => x.ToString("0.00"))) + ")");
            var w = NightMath.Ramp(3400, 1, null);
            bool mono = true; for (int c = 0; c < 3; c++) for (int i = 1; i < 256; i++) if (w[c * 256 + i] < w[c * 256 + i - 1]) mono = false;
            Ok(mono, "every channel of a warm ramp only goes up");
            Ok(w[255] == 65535 && w[512 + 255] < w[256 + 255] && w[256 + 255] < 65535, "warm ramp: red full, green and blue capped");
            Ok(NightMath.Deviation(NightMath.Ramp(2700, 1, null)) > NightMath.Deviation(NightMath.Ramp(2700, 0.5, null)), "a weaker tint strays less");
            var cal = NightMath.Identity(); for (int i = 0; i < 768; i++) cal[i] = (ushort)(cal[i] * 0.9);
            var oncal = NightMath.Ramp(3400, 1, cal);
            Ok(oncal[255] == (ushort)Math.Round(cal[255] * m[0]) && Math.Abs(oncal[512 + 200] - cal[512 + 200] * m[2]) <= 1, "the tint is laid on the monitor's own (calibrated) ramp");
            var bad = NightMath.Identity(); bad[100] = 0;
            var fixedR = NightMath.Ramp(5000, 1, bad); bool mono2 = true; for (int i = 1; i < 256; i++) if (fixedR[i] < fixedR[i - 1]) mono2 = false;
            Ok(mono2, "a jagged base ramp still gives a non-decreasing result");
            // Windows refusing: the fake accepts at most 55 % of the tint
            List<Monitor> mons; var f = Fake(out mons); var dell = Dell(mons);
            f.State[dell.Id].GammaLimit = 0.55;
            var got = NightMath.Apply(r => f.SetGamma(dell, r), 2700, null);
            Ok(Math.Abs(got - 0.55) < 1e-9 && !NightMath.IsIdentity(f.State[dell.Id].Gamma), "Windows refuses the full tint: the strongest one it takes is used (55%)");
            f.State[dell.Id].GammaLimit = 0; f.State[dell.Id].Gamma = NightMath.Identity();
            Ok(NightMath.Apply(r => f.SetGamma(dell, r), 2700, null) == 0 && NightMath.IsIdentity(f.State[dell.Id].Gamma), "refuses every tint: 0, and the ramp is untouched");
            Ok(NightMath.Apply(r => { throw new InvalidOperationException(); }, 3400, null) == 0, "a driver that throws doesn't break night mode");
            Ok(NightMath.InWindow(new DateTime(2026, 1, 1, 23, 0, 0), "21:00", "07:00") && NightMath.InWindow(new DateTime(2026, 1, 1, 6, 59, 0), "21:00", "07:00") && !NightMath.InWindow(new DateTime(2026, 1, 1, 7, 0, 0), "21:00", "07:00"), "schedule over midnight");
            Ok(NightMath.InWindow(new DateTime(2026, 1, 1, 13, 0, 0), "12:30", "14:00") && !NightMath.InWindow(new DateTime(2026, 1, 1, 15, 0, 0), "12:30", "14:00") && !NightMath.InWindow(DateTime.Now, "10:00", "10:00"), "schedule in a day; from = to is never");
            Ok(NightMath.Minutes("7:05") == 425 && NightMath.Minutes("25:00") < 0 && NightMath.Minutes("x") < 0, "times are read as 24-hour H:mm");
        }
        // night mode on a controller: the original ramp goes into restore.json before the first SetGamma, and comes back
        static void NightJournal()
        {
            var f = FakeDisplay.Three();
            var c = new Controller(false, f, new FakeWindows(), new FakeProcesses());
            c.PrepareSnap();
            bool inJournal = false; bool first = true;
            f.BeforeChange = w => { if (first && w.StartsWith("gamma")) { first = false; var j = JsonFile.Read<Journal>(Paths.Journal); inJournal = j != null && j.Gamma != null && j.Gamma.Count > 0; } };
            c.S.NightOn = true; c.S.NightSkip.Add("GSM-7726-0d4f");
            c.ApplyNight(false);
            Ok(inJournal, "the original ramp is in restore.json before the first gamma change");
            Ok(!NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma) && NightMath.IsIdentity(f.State["GSM-7726-0d4f"].Gamma), "night mode tints the chosen monitors only");
            Ok(c.NightStrength["DEL-41A8-93be"] == 1.0, "full tint taken by the fake");
            c.S.NightOn = false; c.ApplyNight(false);
            Ok(NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma) && !File.Exists(Paths.Journal), "night mode off: ramps back, restore.json gone");
            f.State["BOE-0A1F-7c21"].GammaLimit = 0; c.S.NightOn = true; c.ApplyNight(false);
            Ok(c.NightStrength["BOE-0A1F-7c21"] == 0 && (c.Journal.Current.Gamma == null || !c.Journal.Current.Gamma.ContainsKey("BOE-0A1F-7c21")), "a monitor that refuses every tint isn't left in the journal");
            c.NightOff();
            Ok(!File.Exists(Paths.Journal), "all back");
            DeleteData();
        }

        static void Names()
        {
            var z = new List<Monitor> {
                new Monitor { Id = "a", Name = "ZOWIE XL LCD", Bounds = new PxRect(0, 0, 1920, 1080) },
                new Monitor { Id = "b", Name = "ZOWIE XL LCD", Bounds = new PxRect(-1920, 0, 1920, 1080) },
                new Monitor { Id = "c", Name = "ZOWIE XL LCD", Bounds = new PxRect(1920, 0, 1920, 1080) },
                new Monitor { Id = "d", Name = "DELL U2720Q", Bounds = new PxRect(0, -1080, 1920, 1080) } };
            MonitorNames.Apply(z, null);
            Ok(z[1].Short == "ZOWIE XL LCD (left)" && z[0].Short == "ZOWIE XL LCD (middle)" && z[2].Short == "ZOWIE XL LCD (right)", "three monitors with one EDID name: left / middle / right");
            Ok(z[3].Short == "DELL U2720Q", "a unique name stays as it is");
            MonitorNames.Apply(z, new Dictionary<string, string> { { "a", "Main" } });
            Ok(z[0].Short == "Main" && z[1].Short == "ZOWIE XL LCD (left)", "your own name wins");
            var two = new List<Monitor> { new Monitor { Id = "x", Name = "LG", Bounds = new PxRect(0, 0, 1920, 1080) }, new Monitor { Id = "y", Name = "LG", Bounds = new PxRect(0, -1080, 1920, 1080) } };
            MonitorNames.Apply(two, null);
            Ok(two[1].Short == "LG (top)" && two[0].Short == "LG (bottom)", "two stacked: top / bottom");
        }

        static void GamesDetect()
        {
            var root = Path.Combine(Dir, "Games"); Directory.CreateDirectory(root);
            var fp = new FakeProcesses();
            var g = new GameWatcher(fp); g.AddRoot(root);
            var extra = new List<string>(); g.Extra = () => extra;
            fp.Procs.Add(new ProcInfo { Pid = 10, Name = "code", Path = @"C:\Program Files\Microsoft VS Code\Code.exe" });
            fp.Procs.Add(new ProcInfo { Pid = 11, Name = "steam", Path = Path.Combine(root, "Steam", "steam.exe") });
            Ok(!g.Poll() && g.Current == null, "no game: an editor and a launcher in a game folder aren't games");
            fp.Procs.Add(new ProcInfo { Pid = 12, Name = "eldenring", Path = Path.Combine(root, "ELDEN RING", "Game", "eldenring.exe") });
            Ok(g.Poll() && g.Current == "eldenring" && g.CurrentPid == 12, "a program in a game folder is the game");
            Ok(!g.Poll(), "still running: no change");
            fp.Procs.Add(new ProcInfo { Pid = 13, Name = "minecraft", Path = @"C:\Users\x\AppData\Roaming\.minecraft\javaw.exe" });
            extra.Add("minecraft");
            Ok(!g.Poll() && g.Current == "eldenring", "the game that's running stays the current one");
            fp.Procs.RemoveAll(p => p.Pid == 12);
            Ok(g.Poll() && g.Current == "minecraft", "a game you added yourself (or one with a profile) counts too");
            fp.Procs.RemoveAll(p => p.Pid == 13);
            Ok(g.Poll() && g.Current == null, "game closed");
            Ok(GameWatcher.LibraryFolders("\"libraryfolders\" { \"0\" { \"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\" } \"1\" { \"path\" \"D:\\\\SteamLibrary\" } }").SequenceEqual(new[] { @"C:\Program Files (x86)\Steam", @"D:\SteamLibrary" }), "Steam library folders are read from libraryfolders.vdf");
            Ok(GameWatcher.PrettyName("DeltaForceClient-Win64-Shipping") == "Delta Force" && GameWatcher.KeyOf(@"D:\G\EldenRing.exe") == "eldenring", "names and keys like Hallow Mixer's");
            Directory.Delete(root);
        }

        static void HotkeyDefaults()
        {
            var s = new DisplaySettings(); s.Fix();
            Ok(Hotkeys.All(s).Values.All(v => v == ""), "every hotkey starts empty (nothing clashes with Mixer, Capture or Clips)");
            Ok(Hotkeys.FamilyClash("Ctrl+Alt+PageUp") != null && Hotkeys.FamilyClash("Ctrl+Alt+PageDown") != null && Hotkeys.FamilyClash("Ctrl+Alt+3") != null && Hotkeys.FamilyClash("Ctrl+Alt+V") != null, "the family's keys are recognised (Mixer's Ctrl+Alt+PageUp / PageDown / digits, Capture's Ctrl+Alt+V)");
            Ok(Hotkeys.FamilyClash("Ctrl+Alt+Shift+Up") == null, "Ctrl+Alt+Shift+Up is free");
            Ok(Hotkey.Parse("Ctrl+Alt+Shift+Down").ToString() == "Ctrl+Alt+Shift+Down" && Hotkey.ReservedReason(Hotkey.Parse("Win+B")) != null, "hotkeys parse; Win+ keys stay Windows'");
            var hh = new HotkeyHost(); hh.Apply(new Dictionary<string, string> { { "up", "Ctrl+Alt+Shift+Up" } });
            Ok(hh.Taken.Count == 0, "in test mode no hotkey is registered at all"); hh.Dispose();
        }

        // ---------------- the 15-second dialog itself (closing it without Keep = Go back)
        static Application app;
        static void Ui()
        {
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Program.LoadTheme(app);
            bool? got = null;
            var d = new ConfirmDialog("DELL: 2560 x 1440 @ 165 Hz -> 1920 x 1080 @ 144 Hz", 15) { Decided = k => got = k };
            d.Close();
            Ok(got == false, "closing the 15-second dialog any way but Keep goes back");
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded();
            var fl = new Flyout(c); var tree = Texts(fl.Content as DependencyObject);
            Ok(tree.Any(t => t.Contains("didn't answer DDC/CI")) && tree.Contains("Built-in display") && tree.Contains("All monitors"), "the flyout: a slider row per monitor, the TV greyed with its reason, an All slider");
            Ok(c.Mons.Count(m => m.CanBrightness) == 2, "two of the three fake monitors have brightness");
            var mw = new MainWindow(c); var pages = new Dictionary<string, List<string>>();
            foreach (var p in new[] { "monitors", "games", "layouts", "night", "settings" }) { mw.Go(p); pages[p] = Texts(mw.Content as DependencyObject); }
            Ok(pages["games"].Contains("ELDEN RING") && pages["layouts"].Any(t => t.Contains("Work")) && pages["night"].Any(t => t.Contains("70%")), "every page fills from the fake data");
            Ok(!pages.Values.SelectMany(x => x).Any(t => t.Contains("h1") && t.Length < 4), "no title hash on screen");
            mw.CloseForReal(); fl.Close();
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        static List<string> Texts(DependencyObject root)
        {
            var l = new List<string>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (o is System.Windows.Controls.TextBlock) l.Add(((System.Windows.Controls.TextBlock)o).Text); if (d != null) l.AddRange(Texts(d)); var s = o as string; if (s != null) l.Add(s); }
            var cc = root as System.Windows.Controls.ContentControl; if (cc != null && cc.Content is string) l.Add((string)cc.Content);
            return l;
        }

        // ---------------- the family pipe and status.json (test pipe; fake hardware; never a window title)
        static string Send(string line)
        {
            string reply = null; var t = new Thread(() => reply = Family.Send("Display", line, 15000)) { IsBackground = true }; t.Start();
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(20), DispatcherPriority.Background, (s, e) => { if (!t.IsAlive) frame.Continue = false; }, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame); timer.Stop();
            return reply;
        }
        static void PipeAndStatus()
        {
            var f = FakeDisplay.WithClone(); var fw = Controller.SampleWindows(); var fp = new FakeProcesses();
            var root = Path.Combine(Dir, "Lib"); Directory.CreateDirectory(root);
            var c = new Controller(false, f, fw, fp);
            c.Games.AddRoot(root);
            c.S.Profiles["eldenring"] = Elden();
            c.Start(true);
            var ping = Send("ping");
            Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Display\""), "pipe: ping -> " + ping);
            Ok(Family.PipeName("Display").Contains(".test"), "tests use their own pipe name (Hub never sees them)");
            var st = Send("status");
            Ok(st != null && st.StartsWith("ok ") && st.Contains("\"name\":\"DELL S2721DGF\"") && st.Contains("\"refresh\":165") && st.Contains("\"hdr\":false") && st.Contains("\"brightness\":65"), "status: monitor names, refresh, HDR and brightness");
            Ok(st.Contains("\"brightnessSupported\":false") && st.Contains("\"profileActive\":null"), "status: the TV without brightness; no profile on");
            foreach (var bad in new[] { "code", "discord", "spotify", "a1b2c3d4e5f6", "Chrome_WidgetWin_1", "TitleHash", "title" })
                Ok(!st.Contains(bad), "status never has window details: no \"" + bad + "\"");

            var b = Send("brightness all 40");
            c.FlushControls(3000);
            Ok(b != null && b.StartsWith("ok ") && b.Contains("\"skipped\"") && f.State["DEL-41A8-93be"].Brightness == 40 && f.State["BOE-0A1F-7c21"].Brightness == 40, "brightness all 40 -> " + b);
            b = Send("brightness DELL 55"); c.FlushControls(3000);
            Ok(b.StartsWith("ok ") && f.State["DEL-41A8-93be"].Brightness == 55 && f.State["BOE-0A1F-7c21"].Brightness == 40, "brightness by part of the name");
            b = Send("brightness 3 20");
            Ok(b.StartsWith("ok ") && b.Contains("no brightness control"), "brightness on the monitor without DDC/CI: skipped with the reason");
            Ok(Send("brightness 9 20").StartsWith("error ") && Send("brightness all 140").StartsWith("error ") && Send("brightness").StartsWith("error "), "bad brightness commands are errors");

            Ok(Send("profile apply").StartsWith("error "), "profile apply with no game running: error");
            fp.Procs.Add(new ProcInfo { Pid = 77, Name = "eldenring", Path = Path.Combine(root, "ELDEN RING", "eldenring.exe") });
            RunOnUi(() => c.CheckGame());
            st = Send("status");
            Ok(st.Contains("\"profileActive\":\"ELDEN RING\"") && st.Contains("\"refresh\":144") && File.Exists(Paths.Journal), "a game starts: its profile goes on (status shows it, restore.json exists)");
            fp.Procs.Clear(); RunOnUi(() => c.CheckGame());
            st = Send("status");
            Ok(st.Contains("\"profileActive\":null") && st.Contains("\"refresh\":165") && !File.Exists(Paths.Journal), "the game closes: everything back, restore.json gone");
            var pa = Send("profile apply eldenring");
            Ok(pa.StartsWith("ok ") && pa.Contains("ELDEN RING"), "profile apply <game> by hand -> " + pa);
            var pr = Send("profile restore");
            Ok(pr.StartsWith("ok ") && pr.Contains("\"restored\":true") && f.Mons.First(m => m.Id == "DEL-41A8-93be").Mode.Hz == 165, "profile restore -> " + pr);

            var ls = Send("layout save");
            Ok(ls.StartsWith("ok ") && ls.Contains("\"saved\":4"), "layout save -> " + ls);
            fw.Wins[0].Rect = fw.Wins[0].Normal = new PxRect(2600, 0, 1600, 1100);
            var lr = Send("layout restore");
            Ok(lr.StartsWith("ok ") && lr.Contains("\"moved\":1") && fw.Wins[0].Rect.X == 120, "layout restore puts the moved window back -> " + lr);
            Ok(Send("layout save Work").Contains("\"name\":\"Work\"") && Send("layout restore Work").StartsWith("ok ") && Send("layout restore Nope").StartsWith("error "), "named layouts over the pipe");
            var lj = File.ReadAllText(Paths.Layouts);
            Ok(!lj.ToLowerInvariant().Contains("\"title\""), "layouts.json has no titles");

            var n = Send("night on");
            Ok(n.Contains("\"night\":true") && !NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma), "night on -> fake ramps warm");
            n = Send("night off");
            Ok(n.Contains("\"night\":false") && NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma), "night off -> ramps back");
            var menu = Send("menu");
            Ok(menu.StartsWith("ok ") && menu.Contains("\"id\":\"night\"") && menu.Contains("\"id\":\"layout-restore\"") && menu.Contains("\"enabled\":false"), "menu for Hub's tray (profile item greyed while no profile is on)");
            Ok(Send("invoke night") == "ok" && f.State["DEL-41A8-93be"].Gamma != null && !NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma), "invoke night");
            Ok(Send("invoke only") == "ok" && Send("status").Contains("\"onlyThisScreen\":1"), "invoke only (overlay; nothing is drawn in test mode)");
            Ok(Send("invoke only") == "ok" && Send("invoke nope").StartsWith("error "), "only off again; unknown item is an error");
            Ok(Send("open games") == "ok" && Send("bogus").StartsWith("error "), "open works (no window in test mode); unknown command is an error");

            // ---------------- 1.1 over the pipe (FAKE monitors, one of them duplicated)
            const string D = "DEL-41A8-93be", L = "BOE-0A1F-7c21", C = "BNQ-7F8F-21aa";
            st = Send("status");
            Ok(st.Contains("\"cloneOf\":2") && st.Contains("\"index\":4") && st.Contains("\"inputSupported\":true") && st.Contains("\"fadeMs\":400"), "status: the duplicate screen (#4, cloneOf 2), monitor-menu support, fade time");
            var b4 = Send("brightness 4 33"); c.FlushControls(3000);
            Ok(b4.StartsWith("ok ") && f.State[C].Brightness == 33 && f.State[D].Brightness != 33, "brightness 4 33: only the duplicate screen changes (DDC per physical monitor)");
            int d0 = f.State[D].Brightness, l0 = f.State[L].Brightness;
            var rel = Send("brightness all +5"); c.FlushControls(3000);
            Ok(rel.StartsWith("ok ") && f.State[D].Brightness == d0 + 5 && f.State[L].Brightness == l0 + 5 && f.State[C].Brightness == 38, "brightness all +5 (for Hub's wheel): each monitor 5 up from its own level -> " + rel);
            Ok(Send("brightness all -5").StartsWith("ok ") && c.FlushControls(3000) && f.State[D].Brightness == d0, "brightness all -5");
            Ok(Send("brightness all +500").StartsWith("error "), "a silly relative step is an error");
            Ok(Send("invoke wheel-up") == "ok" && c.FlushControls(3000) && f.State[D].Brightness == d0 + c.WheelStep, "invoke wheel-up: half a hotkey step (" + c.WheelStep + "), at once - what Hub sends per wheel notch");
            Ok(Send("invoke wheel-down") == "ok" && c.FlushControls(3000) && f.State[D].Brightness == d0, "invoke wheel-down");
            var pn = Send("preset night"); c.FlushControls(3000);
            Ok(pn.StartsWith("ok ") && pn.Contains("\"preset\":\"Night\"") && f.State[D].Brightness == 25 && f.State[L].Brightness == 25 && f.State[C].Brightness == 25 && pn.Contains("no brightness control"), "preset night: every monitor to 25 % (the TV skipped with its reason) -> " + pn);
            Ok(Send("preset list").Contains("\"id\":\"movie\"") && Send("preset nope").StartsWith("error "), "preset list; an unknown preset is an error");
            RunOnUi(() => c.SetBrightness(c.FindMonitor("2"), 60)); c.FlushControls(3000);
            var ps = Send("preset save Evening");
            Ok(ps.StartsWith("ok ") && c.S.Presets.Any(p => p.Name == "Evening" && p.For(D) == 60 && p.For(L) == 25), "preset save <name>: the current levels per monitor");
            Ok(Send("invoke preset-day") == "ok" && c.FlushControls(3000) && f.State[D].Brightness == 80 && Send("invoke preset-next") == "ok" && c.S.LastPreset == "night", "invoke preset-day / preset-next (Hub's menu, hotkeys)");
            Ok(Send("preset Evening").StartsWith("ok ") && c.FlushControls(3000) && f.State[D].Brightness == 60, "a saved preset applies its own levels");
            var menu11 = Send("menu");
            Ok(menu11.Contains("\"id\":\"preset-night\"") && menu11.Contains("\"id\":\"auto\"") && menu11.Contains("\"id\":\"layout:Work\""), "Hub's menu: presets, follow the sun, named layouts");
            Ok(Send("invoke layout:Work") == "ok" && Send("invoke layout:Nope").StartsWith("error ") && Send("layout list").Contains("\"name\":\"Work\""), "restore a named layout from Hub's menu; layout list");

            // fades through the controller: the steady clock is the test's; the real pump keeps its 150 ms gap
            var ft = new DateTime(2026, 1, 1); c.FadeClock = () => ft; c.S.FadeMs = 1000;
            var dm = c.FindMonitor("2"); f.Log.Clear();
            RunOnUi(() => c.FadeTo(dm, 100, true));
            ft = ft.AddMilliseconds(500); c.FadeTick(); System.Threading.Thread.Sleep(450);
            var midB = f.State[D].Brightness;
            Ok(midB > 60 && midB < 100 && c.Fades.Active, "half a second into a 1 s fade the monitor is part way (" + midB + " %)");
            ft = ft.AddMilliseconds(600); c.FadeTick(); System.Threading.Thread.Sleep(450);
            Ok(f.State[D].Brightness == 100 && !c.Fades.Active, "...and on the target when it ends; the fade timer stops itself");
            Ok(f.Log.Count(l => l.StartsWith("brightness " + D)) <= 3, "the fade sent only " + f.Log.Count(l => l.StartsWith("brightness " + D)) + " writes");
            c.S.FadeMs = 400; c.FadeClock = () => DateTime.UtcNow;

            // the monitor's own menu: input (asks for "confirm"), volume, colour preset - only what the capabilities list
            f.Log.Clear();
            var il = Send("input 2");
            Ok(il.StartsWith("ok ") && il.Contains("DisplayPort 1") && il.Contains("HDMI 2") && il.Contains("\"current\":true"), "input 2: the inputs the monitor lists -> " + il);
            Ok(Send("input 2 hdmi1").Contains("confirm") && Send("input 2 dvi1 confirm").Contains("isn't one of the inputs") && Send("input 3 hdmi1 confirm").StartsWith("error ") && !f.Log.Any(l => l.StartsWith("vcp ")), "no switch without \"confirm\", never to an unlisted input, never on a monitor without the list");
            var isw = Send("input 2 hdmi1 confirm"); c.FlushControls(3000);
            Ok(isw.StartsWith("ok ") && f.Log.Contains("vcp " + D + " 60=11") && f.State[D].Vcp[0x60] == 0x11, "input 2 hdmi1 confirm -> VCP 0x60 = 0x11 on the FAKE");
            Ok(Send("input 2 hdmi1 confirm").Contains("already"), "switching to the input it's on: nothing sent");
            Ok(Send("volume 2 45").StartsWith("ok ") && c.FlushControls(3000) && f.State[D].Vcp[0x62] == 45, "volume 2 45 -> VCP 0x62");
            Ok(Send("colour 2 9300 K").StartsWith("ok ") && c.FlushControls(3000) && f.State[D].Vcp[0x14] == 0x08 && Send("colour 2 sRGB").StartsWith("error "), "colour 2 9300 K -> VCP 0x14 = 08; an unlisted preset is refused");
            Ok(Send("volume 1 20").StartsWith("error ") && Send("contrast 2 70").StartsWith("ok "), "no volume on the laptop panel; contrast on the DELL");
            var caps = Send("caps 2");
            Ok(caps.Contains("\"60\"") && caps.Contains("\"62\"") && caps.Contains("\"volume\":true"), "caps 2: the VCP codes it lists");

            // follow the sun (London, clock and zone are the test's)
            Ok(Send("auto on").Contains("city"), "auto on without a place: error, says why");
            c.Zone = TimeZoneInfo.Utc; c.S.SunPlace = "London"; var noon = new DateTime(2026, 6, 21, 12, 0, 0); c.Now = () => noon;
            var ao = Send("auto on"); c.FlushControls(3000);
            Ok(ao.Contains("\"auto\":true") && ao.Contains("\"level\":80") && f.State[D].Brightness == 80 && f.State[L].Brightness == 80, "auto on at noon in June: the day level (80) -> " + ao);
            Send("brightness 2 50"); c.FlushControls(3000);
            RunOnUi(() => c.AutoTick(false)); c.FlushControls(3000);
            Ok(f.State[D].Brightness == 50 && c.AutoHoldUntil.HasValue && c.AutoHoldUntil.Value.Hour == 19, "a change by hand holds the schedule (until the evening glide, " + (c.AutoHoldUntil.HasValue ? c.AutoHoldUntil.Value.ToString("HH:mm") : "-") + ")");
            noon = new DateTime(2026, 6, 21, 19, 55, 0);
            RunOnUi(() => c.AutoTick(false)); c.FlushControls(3000);
            Ok(f.State[D].Brightness == 55 && !c.AutoHoldUntil.HasValue, "the hold ends at the glide; it catches up 5 % a minute (50 -> 55)");
            c.Games.Current = "eldenring"; noon = new DateTime(2026, 6, 21, 23, 0, 0); var before = f.State[D].Brightness;
            RunOnUi(() => c.AutoTick(false)); c.FlushControls(3000);
            Ok(f.State[D].Brightness == before && c.AutoPausedForGame && c.StatusJson().Contains("\"pausedForGame\":true"), "during a game the schedule pauses (status says so)");
            c.Games.Current = null;
            RunOnUi(() => c.AutoTick(false)); c.FlushControls(3000);
            Ok(f.State[D].Brightness == before - 5 && !c.AutoPausedForGame, "after the game it carries on gently (" + before + " -> " + f.State[D].Brightness + ")");
            Ok(Send("auto off").Contains("\"auto\":false"), "auto off");
            c.Now = () => DateTime.Now; c.Zone = TimeZoneInfo.Local;

            // per-app rules (FAKE windows): new windows only, after they settle; never games; nothing while a game runs
            var rt = new DateTime(2026, 1, 1); c.RuleWatch = new NewWindowWatch(() => rt, 1500);
            var tvMon = c.Mons.First(m => m.Connection == "HDMI");
            Ok(c.AddRule("eldenring", tvMon, "left") != null, "a rule for a game is refused");
            Ok(c.AddRule("Spotify.exe", tvMon, "left") == null && c.S.AppRules.Single().Process == "spotify", "a rule: spotify -> the TV, left half");
            fw.Log.Clear(); RunOnUi(() => c.RulesTick());
            Ok(fw.Log.Count == 0, "windows already open aren't moved (Spotify is open on the TV already)");
            fw.Wins.Add(FakeWindows.Make(201, "spotify", "Chrome_WidgetWin_1", "abcdabcdabcd", new PxRect(200, 200, 900, 700)));
            RunOnUi(() => c.RulesTick()); Ok(fw.Log.Count == 0, "a new Spotify window: waits to settle");
            rt = rt.AddSeconds(2); RunOnUi(() => c.RulesTick());
            Ok(fw.Log.Count == 1 && fw.Wins.First(w => w.Handle.ToInt32() == 201).Rect.Same(new PxRect(-1920, 200, 960, 1032)), "...then goes to the TV's left half (" + string.Join(", ", fw.Log) + ")");
            c.Games.Current = "eldenring"; fw.Log.Clear();
            fw.Wins.Add(FakeWindows.Make(202, "spotify", "Chrome_WidgetWin_1", "eeeeeeeeeeee", new PxRect(300, 300, 900, 700)));
            RunOnUi(() => c.RulesTick()); rt = rt.AddSeconds(3); RunOnUi(() => c.RulesTick());
            Ok(fw.Log.Count == 0, "while a game runs nothing is moved");
            c.Games.Current = null; RunOnUi(() => c.RulesTick()); rt = rt.AddSeconds(2); RunOnUi(() => c.RulesTick());
            Ok(fw.Log.Count == 1 && fw.Log[0].StartsWith("place spotify"), "after the game, the window that appeared meanwhile gets its rule");
            Ok(c.StatusJson().Contains("\"appRules\":1") && !c.StatusJson().Contains("spotify"), "status counts rules but never names the programs");
            var rr = Send("rules apply"); Ok(rr.StartsWith("ok ") && rr.Contains("\"alreadyThere\""), "rules apply over the pipe -> " + rr);
            c.RemoveRule(c.S.AppRules.Single());

            RunOnUi(() => { c.PutEverythingBack(); c.WriteStatusNow(); });
            var file = File.ReadAllText(Path.Combine(Paths.Dir, "status.json"));
            Ok(file.Contains("\"app\":\"Display\"") && file.Contains("\"monitors\"") && !file.Contains("discord") && !file.Contains("a1b2c3d4e5f6"), "status.json: monitors, no window details");
            Ok(NightMath.IsIdentity(f.State["DEL-41A8-93be"].Gamma) && !File.Exists(Paths.Journal), "quitting puts the night tint back and leaves no restore.json");
            Ok(!f.Log.Any(l => l.StartsWith("power ")), "no monitor power change was ever made (overlay mode)");
            c.StopForTests();
            Directory.Delete(root);
        }
        static void RunOnUi(Action a) { a(); }

        static void DeleteData()
        {
            foreach (var n in new[] { "settings.json", "caps.json", "layouts.json", "restore.json", "status.json", "notice.log", "restore-order.json", "restore-crash.json", "restore-trial.json" })
                foreach (var p in new[] { Path.Combine(Dir, n), Path.Combine(Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static void Cleanup()
        {
            DeleteData();
            try { foreach (var f in Directory.GetFiles(Dir)) Console.WriteLine("left over: " + Path.GetFileName(f)); Directory.Delete(Dir); } catch (Exception e) { Console.WriteLine("cleanup: " + e.Message); }
        }
    }
}
