// Hallow Display 1.7 tests: per-app rules for programs that aren't running (typed names and picked .exe paths, refused shortcuts /
// wildcards / folders, the rule waits and then works when the program opens, the "not open now" note, the "Open now" chips, the
// pipe's rules list / add / remove), per-monitor DPI (the embedded PerMonitorV2 manifest, WPF's per-monitor scaling switch, the
// pixel placement maths on a made-up mixed-DPI desk, snapshots drawn at 125-200 %), and sharpness (0x87) / picture mode (0xDC)
// only where the capabilities string lists them - the maker's own codes are listed, never written. Same rules as DisplayTests.cs:
// FAKE monitors and windows only - no DDC/CI write, gamma ramp or window move ever reaches real hardware, nothing is shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowDisplay.Tests
{
    public static class More17
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f", ZowieId = "BNQ-7F8F-21aa";
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            ParseProgram(); RuleWaits(); RulesPipe(); RulesPage();
            Manifest(); Awareness(); PlaceMaths(); Desk(); ScaledSnap(); PlacedWindows();
            VcpParse(); VcpFill(); VcpRefusals(); VcpController(); VcpPipeStatus(); VcpPage(); Source();
            Ok(HallowDisplay.Program.Version == "1.8" && typeof(HallowDisplay.Program).Assembly.GetName().Version.ToString() == "1.8.0.0", "version 1.8 (1.8.0.0)");
            Del();
        }
        static void Del()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" })
                foreach (var p in new[] { Path.Combine(Paths.Dir, n), Path.Combine(Paths.Dir, n + ".tmp") }) try { if (File.Exists(p)) File.Delete(p); } catch { }
        }
        static Controller Make(out FakeDisplay f, out FakeWindows w)
        {
            f = FakeDisplay.WithClone(); w = new FakeWindows(); Del();
            w.Wins.Add(FakeWindows.Make(101, "code", "Chrome_WidgetWin_1", "a1b2c3d4e5f6", new PxRect(120, 80, 1600, 1100)));
            var c = new Controller(false, f, w, new FakeProcesses());
            c.S.NightOn = false; c.S.NightScheduled = false; c.S.ColourTemp.Clear();
            c.PrepareSnap(); c.Zone = TimeZoneInfo.Utc; c.S.FadeMs = 0;
            return c;
        }
        static Monitor P(Controller c, string id) { return c.Physical.First(m => m.Id == id); }

        // ---------------- 1. rules for programs that aren't running
        static void ParseProgram()
        {
            string e;
            Ok(AppRules.ParseProgram("Discord", out e) == "discord" && e == null, "a typed name: Discord -> discord");
            Ok(AppRules.ParseProgram("  OBS64.EXE ", out e) == "obs64", "a typed exe name: OBS64.EXE -> obs64");
            Ok(AppRules.ParseProgram(@"C:\Program Files\Made Up\Tool.exe", out e) == "tool", "a picked .exe path -> just its name");
            Ok(AppRules.ParseProgram("\"C:\\Program Files (x86)\\Made Up\\My App.exe\"", out e) == "my app", "a path in quotes with spaces -> \"my app\"");
            Ok(AppRules.ParseProgram("D:/games-free/editor.exe", out e) == "editor", "forward slashes work too");
            Ok(AppRules.ParseProgram("node.helper", out e) == "node.helper", "a name with a dot that isn't .exe is kept whole");
            Ok(AppRules.ParseProgram("", out e) == null && e.Contains("Type a program"), "empty: asks for a name (" + e + ")");
            Ok(AppRules.ParseProgram("   \"\"  ", out e) == null && e != null, "only quotes / spaces: refused");
            Ok(AppRules.ParseProgram("*.exe", out e) == null && e.Contains("wildcard"), "wildcards are refused");
            Ok(AppRules.ParseProgram(@"C:\Users\Public\Desktop\Thing.lnk", out e) == null && e.Contains(".lnk"), "a shortcut is refused with a hint (" + e + ")");
            Ok(AppRules.ParseProgram("setup.msi", out e) == null && AppRules.ParseProgram("go.bat", out e) == null && AppRules.ParseProgram("a.url", out e) == null, ".msi / .bat / .url are refused");
            Ok(AppRules.ParseProgram(@"C:\Program Files\", out e) == null && e.Contains("folder"), "a folder is refused");
            Ok(AppRules.ParseProgram("C:", out e) == null && AppRules.ParseProgram(new string('x', 81), out e) == null, "a drive or an over-long name is refused");
            Ok(AppRules.ParseProgram("discord.exe", out e) == AppRules.Key("Discord.exe"), "the same key the window watcher uses for a running program");
        }
        static void RuleWaits()
        {
            FakeDisplay f; FakeWindows w; var c = Make(out f, out w);
            var rt = new DateTime(2026, 1, 1); c.RuleWatch = new NewWindowWatch(() => rt, 1500);
            var tv = P(c, TvId);
            Ok(c.AddRule(@"C:\Program Files\Made Up OBS\bin\obs64.exe", tv, "max") == null && c.S.AppRules.Single().Process == "obs64", "a rule for a program that isn't open: added from its .exe path");
            Ok(c.AddRule("thing.lnk", tv, "keep").Contains(".lnk") && c.S.AppRules.Count == 1, "a shortcut is refused, nothing added");
            Ok(c.AddRule("hallowdisplay.exe", tv, "keep") != null && c.AddRule("", tv, "keep") != null, "Hallow Display itself and an empty name are refused");
            var re = DisplaySettings.Load();
            Ok(re.AppRules.Count == 1 && re.AppRules[0].Process == "obs64" && re.AppRules[0].Place == "max" && re.AppRules[0].MonitorId == TvId, "saved like any rule (settings.json has no new fields)");
            c.RulesTick(); w.Log.Clear();
            c.RulesTick(); Ok(w.Log.Count == 0, "nothing to do while it isn't open");
            w.Wins.Add(FakeWindows.Make(301, "obs64", "Qt5152QWindowIcon", "abababababab", new PxRect(400, 300, 1280, 800)));
            c.RulesTick(); rt = rt.AddSeconds(2); c.RulesTick();
            Ok(w.Log.Count == 1 && w.Log[0].StartsWith("place obs64") && w.Log[0].EndsWith(" max") && w.Wins.Last().Rect.X >= tv.Bounds.X && w.Wins.Last().Rect.Right <= tv.Bounds.Right,
                "when it opens later, its window goes to the TV, maximized (" + string.Join(", ", w.Log) + ")");
            Ok(AppRules.OpenPrograms(c.SafeWindows()).SequenceEqual(new[] { "code", "obs64" }) && AppRules.OpenPrograms(null).Count == 0, "open programs: one name each, sorted (for the chips and the note)");
            Del();
        }
        static void RulesPipe()
        {
            FakeDisplay f; FakeWindows w; var c = Make(out f, out w);
            var r = Call(c, "rules add obs64.exe 3 left");
            Ok(r.StartsWith("ok ") && r.Contains("\"program\":\"obs64\"") && c.S.AppRules.Single().MonitorId == TvId && c.S.AppRules.Single().Place == "left", "pipe: rules add obs64.exe 3 left -> " + r);
            var l = Call(c, "rules list");
            Ok(l.StartsWith("ok ") && l.Contains("\"program\":\"obs64\"") && l.Contains("\"running\":false") && l.Contains("\"on\":true"), "pipe: rules list (not running) -> " + l);
            Call(c, "rules add code 2"); l = Call(c, "rules list");
            Ok(l.Contains("\"program\":\"code\"") && l.Contains("\"running\":true") && c.S.AppRules.First(x => x.Process == "code").Place == "keep", "pipe: a running one says so; the place defaults to keep");
            Ok(Call(c, "rules add x.lnk 1").StartsWith("error ") && Call(c, "rules add foo 1 sideways").StartsWith("error ") && Call(c, "rules add foo 9").StartsWith("error ") && Call(c, "rules add foo").StartsWith("error "), "pipe: shortcuts, odd places, unknown monitors and missing parts are errors");
            Ok(Call(c, "rules remove OBS64.exe").Contains("\"removed\":\"obs64\"") && !c.S.AppRules.Any(x => x.Process == "obs64") && Call(c, "rules remove obs64").StartsWith("error "), "pipe: rules remove (by any spelling of the name)");
            Ok(Call(c, "rules apply").StartsWith("ok ") && Call(c, "rules frobnicate").StartsWith("error use rules apply"), "pipe: rules apply still works; other words list the choices");
            Del();
        }
        static void RulesPage()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var mode = light ? " (light)" : " (dark)";
                var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("layouts");
                var t = Texts(mw.Content as DependencyObject);
                Ok(t.Contains("obs64") && t.Any(x => x.Contains("not open now - waits for it")) && Blocks(mw).Count(x => x.Contains("not open now")) == 1, "a rule for a program that isn't open says it waits (and only that one)" + mode);
                Ok(t.Contains("Program, e.g. discord.exe") && t.Contains("Choose .exe...") && t.Contains("Open now"), "the add box: a name field with a hint, Choose .exe..., the Open now chips" + mode);
                var chips = Tree(mw.Content as DependencyObject).OfType<Button>().Where(b => b.Content is string && ((string)b.Content == "chrome" || (string)b.Content == "code" || (string)b.Content == "discord")).ToList();
                Ok(chips.Count == 2 && !chips.Any(b => (string)b.Content == "discord"), "chips only for open programs without a rule (chrome, code)" + mode);
                chips.First(b => (string)b.Content == "code").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Ok(mw.RuleProgramBox.Text == "code", "a chip fills the name field" + mode);
                mw.RuleProgramBox.Text = @"C:\Users\Public\Desktop\Thing.lnk";
                var add = Tree(mw.Content as DependencyObject).OfType<Button>().First(b => (b.Content as string) == "Add rule");
                add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                t = Texts(mw.Content as DependencyObject);
                Ok(t.Any(x => x.Contains("That's a .lnk file")) && !c.S.AppRules.Any(r => r.Process == "thing"), "a shortcut shows the reason under the field; nothing is added" + mode);
                mw.RuleProgramBox.Text = @"D:\Tools\Made Up\Recorder.exe";
                Ok(!Texts(mw.Content as DependencyObject).Any(x => x.Contains("That's a .lnk file")), "typing clears the message" + mode);
                add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                t = Texts(mw.Content as DependencyObject);
                Ok(c.S.AppRules.Any(r => r.Process == "recorder" && r.MonitorId == c.Mons[0].Id) && t.Contains("recorder") && Blocks(mw).Count(x => x.Contains("not open now")) == 2, "Add rule: the picked .exe becomes a rule that waits for it" + mode);
                mw.CloseForReal();
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Snap.On = false; DisplaySettings.Frozen = false;
        }

        // ---------------- 2. per-monitor DPI
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr FindResource(IntPtr h, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr h, IntPtr res);
        [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr data);
        [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr h, IntPtr res);
        // the RT_MANIFEST resource of an exe, read as data (the exe is never run)
        static string ManifestOf(string exe)
        {
            var h = LoadLibraryEx(exe, IntPtr.Zero, 0x2 | 0x20);   // LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE
            if (h == IntPtr.Zero) return null;
            try
            {
                var r = FindResource(h, new IntPtr(1), new IntPtr(24)); if (r == IntPtr.Zero) return null;
                var p = LockResource(LoadResource(h, r)); var n = (int)SizeofResource(h, r);
                var b = new byte[n]; Marshal.Copy(p, b, 0, n); return System.Text.Encoding.UTF8.GetString(b);
            }
            finally { FreeLibrary(h); }
        }
        static void Manifest()
        {
            var testExe = typeof(More17).Assembly.Location;
            var appExe = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testExe), "..", "HallowDisplay.exe"));
            foreach (var exe in new[] { appExe, testExe })
            {
                var m = ManifestOf(exe) ?? "";
                Ok(m.Contains("PerMonitorV2") && m.Contains("true/pm") && m.Contains("asInvoker") && !m.Contains("requireAdministrator"), Path.GetFileName(exe) + " carries the per-monitor v2 manifest (asInvoker, never admin)");
            }
            var src = File.ReadAllText(Path.Combine(Src, "app.manifest"));
            Ok(src.Contains("<dpiAwareness") && src.Contains("PerMonitorV2, PerMonitor"), "src\\app.manifest: PerMonitorV2 with PerMonitor as the fallback");
            Ok(File.ReadAllText(Path.Combine(Src, "..", "build.ps1")).Contains("/win32manifest:$src\\app.manifest"), "build.ps1 embeds it in both exes");
        }
        static void Awareness()
        {
            var ctx = Dpi.GetThreadDpiAwarenessContext();
            Ok(Dpi.GetAwarenessFromDpiAwarenessContext(ctx) == 2 && Dpi.AreDpiAwarenessContextsEqual(ctx, new IntPtr(-4)), "this process is per-monitor v2 aware (from the manifest)");
            bool sw; Ok(AppContext.TryGetSwitch(Dpi.SwitchName, out sw) && !sw, "WPF's DoNotScaleForDpiChanges switch is off (set by Dpi.Setup)");
            var prop = typeof(System.Windows.Interop.HwndTarget).GetProperty("IsPerMonitorDpiScalingEnabled", BindingFlags.NonPublic | BindingFlags.Static);
            Ok(prop != null && (bool)prop.GetValue(null) == true, "WPF scales each window to its monitor's DPI (HwndTarget.IsPerMonitorDpiScalingEnabled)");
        }
        static void PlaceMaths()
        {
            var work = new PxRect(0, 0, 3840, 2088);
            var p = Dpi.Corner(work, Dpi.Px(384, 1.5), Dpi.Px(420, 1.5), Dpi.Px(12, 1.5));
            Ok(p.X == 3840 - 576 - 18 && p.Y == 2088 - 630 - 18, "the flyout at 150 %: 576 x 630 px, 18 px from the tray corner (" + p + ")");
            var q = Dpi.Corner(new PxRect(-1920, 240, 1920, 1040), 384, 420, 12);
            Ok(q.X == -1920 + 1920 - 384 - 12 && q.Y == 240 + 1040 - 420 - 12, "...and at 100 % on a monitor left of the main one (negative coordinates)");
            var big = Dpi.Corner(new PxRect(100, 100, 300, 200), 600, 500, 12);
            Ok(big.X == 100 && big.Y == 100, "bigger than the work area: starts at its top-left");
            var c = Dpi.Centre(new PxRect(3840, -200, 2560, 1440), 615, 375);
            Ok(c.X == 3840 + (2560 - 615) / 2 && c.Y == -200 + (1440 - 375) / 2, "the question centred on a 125 % monitor above the main one (" + c + ")");
            var cb = Dpi.Centre(new PxRect(100, 100, 300, 200), 615, 375);
            Ok(cb.X == 100 && cb.Y == 100, "a question bigger than its monitor starts at its corner (never on the next one)");
            var a = Dpi.AboveCentre(new PxRect(0, 0, 3840, 2160), 780, 345, 1.5);
            Ok(a.X == (3840 - 780) / 2 && a.Y == 1080 - 180, "the 15-second test: 120 units (180 px at 150 %) above the middle");
            var a2 = Dpi.AboveCentre(new PxRect(0, 0, 800, 300), 780, 345, 2.0);
            Ok(a2.Y == 0, "...kept on its monitor when it doesn't fit");
            Ok(Dpi.ScaleOf(96) == 1.0 && Dpi.ScaleOf(120) == 1.25 && Dpi.ScaleOf(144) == 1.5 && Dpi.ScaleOf(192) == 2.0 && Dpi.ScaleOf(0) == 1.0, "DPI -> scale (0 = unknown -> 100 %)");
            var mons = Dpi.Desk(1).Select(d => d.Bounds).ToArray();
            Ok(Dpi.MonitorAt(mons, 10, 10) == 1 && Dpi.MonitorAt(mons, -5, 500) == 0 && Dpi.MonitorAt(mons, 5000, 0) == 2 && Dpi.MonitorAt(mons, -1000, -5000) == 1 && Dpi.MonitorAt(new PxRect[0], 0, 0) == -1, "the monitor a point is on, else the nearest");
        }
        static void Desk()
        {
            foreach (var tray in new[] { 1, 0, 2 })
            {
                var desk = Dpi.Desk(tray);
                Ok(desk.Count(d => !d.Work.Same(d.Bounds)) == 1 && desk[tray].Work.H == desk[tray].Bounds.H - Dpi.Px(48, desk[tray].Scale), "the made-up taskbar is on monitor " + tray + " only");
                var lands = Dpi.Landings(desk, tray);
                Ok(lands.Count == 3 && lands.All(l => { var d = desk[l.Monitor]; var r = l.What == "Tray flyout" ? d.Work : d.Bounds; return l.Rect.X >= r.X && l.Rect.Y >= r.Y && l.Rect.Right <= r.Right && l.Rect.Bottom <= r.Bottom; }),
                    "mixed-DPI desk, taskbar on monitor " + tray + ": every window lands wholly on its own monitor");
                var fl = lands.First(l => l.What == "Tray flyout");
                Ok(fl.Monitor == tray && fl.Rect.W == Dpi.Px(384, desk[tray].Scale) && fl.Rect.H == Dpi.Px(420, desk[tray].Scale), "...the flyout is sized at that monitor's own scale (" + fl.Rect.W + " x " + fl.Rect.H + ")");
                Ok(lands.Where(l => l.What == "Input question").All(l => l.Monitor != tray && l.Rect.W == Dpi.Px(492, desk[l.Monitor].Scale)), "...each question at the scale of the monitor it's on");
            }
        }
        static void ScaledSnap()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var dir = Path.Combine(Paths.Dir, "dpisnap"); Directory.CreateDirectory(dir);
            var c = Snaps.Seeded();
            foreach (var sc in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                var fl = new Flyout(c); var path = Path.Combine(dir, "f" + (int)(sc * 100) + ".png");
                Snap.SaveScaled(fl, path, Flyout.W, 0, sc); fl.Close();
                BitmapFrame fr; using (var s = File.OpenRead(path)) fr = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                Ok(fr.PixelWidth == (int)Math.Ceiling(Flyout.W * sc) && Math.Abs(fr.DpiX - 96 * sc) < 0.5, "the flyout drawn at " + (int)(sc * 100) + " %: " + fr.PixelWidth + " px wide (real pixels, not stretched)");
            }
            try { Directory.Delete(dir, true); } catch { }
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        // every window that goes to a particular place uses the pixel placement; the blackout covers its monitor again after a DPI change
        static void PlacedWindows()
        {
            Func<string, string> F = n => File.ReadAllText(Path.Combine(Src, n));
            Ok(F("Flyout.cs").Contains("Dpi.Place(this, work") && F("Flyout.cs").Contains("Dpi.Keep(this"), "the flyout is placed in pixels by the tray (and again when it grows)");
            Ok(F("Colour.cs").Contains("Dpi.Place(this, work") && F("Hallow.cs").Contains("Dpi.Place(this, work"), "the OSD and the notice too");
            Ok(F("Ask.cs").Contains("Dpi.Place(w, b, at)") && F("UiBits.cs").Contains("Dpi.Place(this, b, at)"), "the input question and the 15-second test are centred in pixels on their monitor");
            Ok(F("UiBits.cs").Contains("DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Place))"), "a blackout covers its monitor again after a DPI change");
            Ok(F("App.cs").Contains("Dpi.Setup();") && F("Probe.cs").Contains("SetProcessDpiAwarenessContext"), "Main sets DPI up first; --probe stays per-monitor aware");
            Ok(F("Dpi.cs").Contains("if (w == null || Snap.On) return;"), "placement never runs in --snap");
        }

        // ---------------- 3. sharpness / picture mode only where listed; the maker's codes listed, never written
        static void VcpParse()
        {
            var v = Vcp.Parse(FakeDisplay.DellCaps);
            Ok(v.Has(Vcp.Sharpness) && v.Has(Vcp.PictureMode), "the fake DELL lists sharpness (0x87) and picture mode (0xDC)");
            var pm = Vcp.PictureModes(v);
            Ok(pm.Select(x => x.Value).SequenceEqual(new[] { "Standard", "Movie", "Games" }), "its picture modes: Standard, Movie, Games (00 03 05)");
            Ok(Vcp.MakerCodes(v).SequenceEqual(new[] { "FD" }) && Vcp.MakerCodes(null).Count == 0, "the maker's own codes it lists: FD (E0-FF only)");
            var demo = Vcp.Parse("(vcp(10 DC(00 0A 05 F0 21) E0 E8 FF))");
            Ok(Vcp.PictureModes(demo).Select(x => x.Value).SequenceEqual(new[] { "Standard", "Games", "Dynamic contrast", "Mode 0x21" }) && Vcp.MakerCodes(demo).SequenceEqual(new[] { "E0", "E8", "FF" }), "Demonstration (0x0A) is never offered; unknown modes show their number");
            Ok(Vcp.PictureModes(Vcp.Parse("(vcp(10 DC))")).Count == 0, "0xDC listed without values: nothing offered (no guessing)");
            Ok(Vcp.ParsePictureMode("games", v) == 5 && Vcp.ParsePictureMode("Game", v) == 5 && Vcp.ParsePictureMode("0x03", v) == 3 && Vcp.ParsePictureMode("STANDARD", v) == 0 && Vcp.ParsePictureMode("sports", v) == null && Vcp.ParsePictureMode("", v) == null, "picture mode names / numbers -> a listed value, else nothing");
            Ok(Vcp.PictureModeName(0x07) == "Professional" && Vcp.PictureModeName(0x08) == "Standard (less power)", "MCCS names for the standard modes");
        }
        static void VcpFill()
        {
            var f = FakeDisplay.WithClone(); var mons = f.Enumerate(); foreach (var m in Controller.PhysicalOf(mons)) f.ProbeControls(m, null, true);
            var all = Controller.PhysicalOf(mons).ToList();
            var dell = all.First(m => m.Id == DellId); var zowie = all.First(m => m.Id == ZowieId); var tv = all.First(m => m.Id == TvId); var lap = all.First(m => m.Id == LapId);
            Ok(dell.CanSharpness && dell.SharpnessMax == 10 && dell.Sharpness == 50 && dell.CanPictureMode && dell.PictureMode == 5, "DELL: sharpness 5 of 10 = 50 %, picture mode Games (read only)");
            Ok(!zowie.CanSharpness && !zowie.CanPictureMode && !tv.CanSharpness && !tv.CanPictureMode && !lap.CanSharpness && !lap.CanPictureMode, "monitors that don't list them (ZOWIE, the TV, the laptop panel): neither control");
            var g = new FakeDisplay();
            g.Add(new Monitor { Id = "MAD-0001-aaaa", Name = "Made Up", Bounds = new PxRect(0, 0, 1920, 1080), Mode = new DisplayMode(1920, 1080, 60) },
                new FakeMonitorState { Ddc = true, Caps = "(vcp(10 12 87 DC(00 03)))", Vcp = new Dictionary<byte, int>() });
            var gm = g.Enumerate()[0]; g.ProbeControls(gm, null, true);
            Ok(!gm.CanSharpness && gm.CanPictureMode && gm.PictureMode == -1, "listed but no answer: no sharpness slider; picture mode offered with no current value");
        }
        static void VcpRefusals()
        {
            var v = Vcp.Parse(FakeDisplay.DellCaps);
            Ok(Vcp.WriteRefusal(v, Vcp.Sharpness, 7) == null && Vcp.WriteRefusal(v, Vcp.PictureMode, 3) == null, "listed sharpness / a listed picture mode may be written");
            Ok(Vcp.WriteRefusal(v, Vcp.PictureMode, 1) != null && Vcp.WriteRefusal(Vcp.Parse("(vcp(10 DC(00 0A)))"), Vcp.PictureMode, 0x0A) != null, "an unlisted picture mode, or Demonstration, is refused");
            Ok(Vcp.WriteRefusal(v, 0xFD, 1).Contains("maker's own") && Vcp.WriteRefusal(Vcp.Parse("(vcp(10 E8(00 01)))"), 0xE8, 1) != null, "the maker's own codes are never written, even when listed");
            Ok(Vcp.WriteRefusal(Vcp.Parse("(vcp(10 12))"), Vcp.Sharpness, 5) != null, "sharpness not listed: refused");
            var f = FakeDisplay.Three(); var mons = f.Enumerate(); foreach (var m in mons) f.ProbeControls(m, null, true);
            var dell = mons.First(m => m.Id == DellId); f.Log.Clear();
            Ok(!f.WriteVcp(dell, 0xFD, 1) && !f.WriteVcp(dell, 0xDC, 0x01) && f.Log.Count == 0, "the FAKE refuses them before anything is 'sent'");
            Ok(f.WriteVcp(dell, 0xDC, 0x03) && f.Log.Single() == "vcp DEL-41A8-93be DC=03", "a listed picture mode is written (to the FAKE)");
        }
        static void VcpController()
        {
            FakeDisplay f; FakeWindows w; var c = Make(out f, out w);
            var dell = P(c, DellId); var lap = P(c, LapId);
            var write = typeof(Controller).GetMethod("WriteControl", BindingFlags.NonPublic | BindingFlags.Instance);
            c.SetSharpness(dell, 40); Ok(dell.Sharpness == 40, "SetSharpness: 40 %");
            Ok((bool)write.Invoke(c, new object[] { "s:" + DellId, 40 }) && f.State[DellId].Vcp[0x87] == 4, "...goes over the (fake) cable as 4 of the monitor's 0-10");
            c.SetSharpness(dell, 250); Ok(dell.Sharpness == 100, "kept within 0-100 %");
            c.SetSharpness(lap, 30); Ok(lap.Sharpness == -1, "a monitor without sharpness: nothing happens");
            Ok(c.SetPictureMode(dell, 0x01) != null && dell.PictureMode == 5, "an unlisted picture mode: refused, nothing changes");
            Ok(c.SetPictureMode(dell, 0x03) == null && dell.PictureMode == 3 && (bool)write.Invoke(c, new object[] { "p:" + DellId, 3 }) && f.State[DellId].Vcp[0xDC] == 3, "Movie: set, and written to the FAKE");
            Ok(c.SetPictureMode(lap, 0x00) != null, "the laptop panel has no picture modes");
            Del();
        }
        static void VcpPipeStatus()
        {
            FakeDisplay f; FakeWindows w; var c = Make(out f, out w);
            var s = Call(c, "sharpness 2 60");
            Ok(s.StartsWith("ok ") && s.Contains("\"sharpness\":60") && P(c, DellId).Sharpness == 60, "pipe: sharpness 2 60 -> " + s);
            Ok(Call(c, "sharpness 1 60").Contains("doesn't list sharpness") && Call(c, "sharpness 2 160").StartsWith("error use"), "pipe: no sharpness on the laptop; 0-100 only");
            var pl = Call(c, "picture 2");
            Ok(pl.Contains("\"pictureModes\"") && pl.Contains("\"name\":\"Games\"") && pl.Contains("\"current\":true"), "pipe: picture 2 lists the modes -> " + pl);
            Ok(Call(c, "picture 2 movie").Contains("\"pictureMode\":\"Movie\"") && P(c, DellId).PictureMode == 3, "pipe: picture 2 movie");
            Ok(Call(c, "picture 2 sports").StartsWith("error not a picture mode") && Call(c, "picture 3 games").StartsWith("error ") && P(c, DellId).PictureMode == 3, "pipe: unlisted modes and monitors without them are errors");
            var caps = Call(c, "caps 2");
            Ok(caps.Contains("\"makerCodes\":[\"FD\"]") && caps.Contains("\"sharpness\":true") && caps.Contains("\"pictureModes\""), "pipe: caps adds sharpness, picture modes and the maker's codes");
            var st = c.StatusJson();
            Ok(st.Contains("\"sharpnessSupported\":true") && st.Contains("\"sharpness\":60") && st.Contains("\"pictureMode\":\"Movie\"") && st.Contains("\"pictureModes\":[\"Standard\",\"Movie\",\"Games\"]") && st.Contains("\"makerCodes\":[\"FD\"]") && st.Contains("\"sharpnessSupported\":false"),
                "status.json per monitor: sharpness, sharpnessSupported, pictureMode, pictureModes, makerCodes (older fields unchanged)");
            Del();
        }
        static void VcpPage()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("monitors");
            var t = Texts(mw.Content as DependencyObject);
            Ok(Blocks(mw).Count(x => x == "Sharpness") == 1 && Blocks(mw).Count(x => x == "Picture mode") == 1, "Monitors page: one Sharpness slider and one Picture mode list (the DELL - nobody else lists them)");
            Ok(t.Any(x => x.Contains("maker's own code 0xFD") && x.Contains("own menu")), "the maker's own code is named, and left to the monitor's menu");
            var pm = Tree(mw.Content as DependencyObject).OfType<ComboBox>().FirstOrDefault(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "").EndsWith(" picture mode"));
            Ok(pm != null && pm.Items.Count == 3 && (string)pm.SelectedItem == "Games", "the picture mode list: the three it lists, Games picked");
            mw.CloseForReal();
            Snap.On = false; DisplaySettings.Frozen = false;
        }

        static string Src { get { return Path.Combine(Path.GetDirectoryName(typeof(More17).Assembly.Location), "..", "src"); } }
        static void Source()
        {
            foreach (var n in new[] { "Dpi.cs", "AppRules.cs", "Vcp.cs" })
            {
                var s = File.ReadAllText(Path.Combine(Src, n));
                Ok(!s.Contains("$\"") && !s.Contains("?.") && !s.Contains("nameof(") && !s.Contains("out var "), n + " is C# 5");
            }
            var mw = File.ReadAllText(Path.Combine(Src, "MainWindow.cs"));
            Ok(mw.Contains("OpenFileDialog") && mw.Contains("Filter = \"Programs (*.exe)|*.exe\"") && !mw.Contains("Process.Start(dlg"), "Choose .exe... only reads the picked file's name - it never starts it");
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
        static List<string> Blocks(Window w) { return Tree(w.Content as DependencyObject).OfType<TextBlock>().Select(b => b.Text).ToList(); }   // each TextBlock once
        static List<DependencyObject> Tree(DependencyObject root)
        {
            var l = new List<DependencyObject>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (d != null) { l.Add(d); l.AddRange(Tree(d)); } }
            return l;
        }
    }
}
