// Hallow Display - monitors done right on Windows 11. Part of the Hallow family: single instance in the tray (or in Hallow Hub's
// one Hallow icon), the family pipe, status.json, theme.json light / dark + accent, crash reports on this PC, updates from GitHub
// that ask first. Brightness for every monitor (WMI for laptop panels, DDC/CI for external ones), per-game display profiles that
// put everything back when the game closes (or after a crash), window layouts per monitor setup, night mode and "only this screen".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Display")]
[assembly: AssemblyProduct("Hallow Display")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Monitors done right: brightness, game profiles, window layouts, night mode")]
[assembly: AssemblyVersion("1.8.0.0")]
[assembly: AssemblyFileVersion("1.8.0.0")]

namespace HallowDisplay
{
    public static class Program
    {
        public const string Version = "1.8";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            Dpi.Setup();   // per-monitor v2: real pixels everywhere, and (1.7) WPF windows drawn sharp at each monitor's own DPI
            if (args.Contains("--probe")) return Probe.Run(Family.ConsoleOut());
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; DisplaySettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var startS = DisplaySettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowDisplay" + leaf, out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowDisplayShow" + leaf);
            if (!created) { showEvent.Set(); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(false);
            c.Start(args.Contains("--tray") || Paths.TestMode);
            new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => c.OpenMain(null))); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowDisplay.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowDisplay\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowDisplay.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    public partial class Controller
    {
        public readonly DisplaySettings S;
        public readonly bool SnapMode;
        public readonly IDisplayHardware Hw;
        public readonly IWindowSystem Wins;
        public readonly GameWatcher Games;
        public readonly CapsCache Caps;
        public readonly JournalStore Journal;
        public readonly ProfileEngine Engine;
        public readonly LayoutStore Layouts;
        public List<Monitor> Mons = new List<Monitor>();
        public string SetupKey;
        public string LastLayoutResult, LastProfileResult;
        public readonly Dictionary<string, double> NightStrength = new Dictionary<string, double>();   // monitor id -> tint Windows took (0 = refused)
        public string OnlyKeep, OnlyVia;      // "Only this screen": the monitor kept on, and how ("overlay" | "ddc")
        ControlPump pump; volatile Monitor[] pumpView = new Monitor[0];
        HotkeyHost hotkeys; WF.NotifyIcon tray; WF.ContextMenuStrip trayMenu; TrayWheel wheel; HwndSource events;
        readonly Notice notice = new Notice();
        MainWindow main; Flyout flyout; ConfirmDialog confirm;
        readonly List<Blackout> blackouts = new List<Blackout>();
        bool exiting, hostedByHub, checkingHost, nightPaused, pendingAutoRestore; string lastStatus, lastSnapSig;
        DateTime lastDisplayEvent = DateTime.MinValue, flyoutClosed = DateTime.MinValue;
        DispatcherTimer settle;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        public Func<DateTime> Now = () => DateTime.Now;
        // 1.1
        public Func<DateTime> FadeClock = () => DateTime.UtcNow;    // fades run on a steady clock (tests replace it)
        public readonly Fader Fades;
        DispatcherTimer fadeTimer, rulesTimer;
        public DateTime? AutoHoldUntil;                              // a brightness change by hand holds the sun schedule until the next glide
        public bool AutoPausedForGame;
        public int AutoLastTarget = -1;
        public string LastRuleResult;
        public NewWindowWatch RuleWatch;
        public TimeZoneInfo Zone = TimeZoneInfo.Local;

        public Controller(bool snap) : this(snap, null, null, null) { }
        // tests hand in their own fakes; otherwise: fakes in test mode and --snap, the real thing otherwise
        public Controller(bool snap, IDisplayHardware hw, IWindowSystem wins, IProcessSource procs)
        {
            SnapMode = snap;
            S = snap ? new DisplaySettings() : DisplaySettings.Load(); S.Fix();
            bool fake = snap || Paths.TestMode;
            Hw = hw ?? (snap ? FakeDisplay.WithClone() : fake ? (IDisplayHardware)FakeDisplay.Three() : new RealDisplay());
            Fades = new Fader(() => FadeClock());
            RuleWatch = new NewWindowWatch(() => FadeClock(), 1500);
            Wins = wins ?? (fake ? (IWindowSystem)SampleWindows() : new RealWindows());
            Games = new GameWatcher(procs ?? (fake ? (IProcessSource)new FakeProcesses() : new RealProcesses()));
            Games.Extra = () => S.ExtraGames.Concat(S.Profiles.Keys);
            if (!fake) Games.FindRoots();
            var rw = Wins as RealWindows; if (rw != null) rw.IsGamePid = pid => pid != 0 && pid == Games.CurrentPid;
            Caps = new CapsCache(snap ? null : Paths.Caps);
            Journal = new JournalStore(snap ? Path.Combine(Path.GetTempPath(), "HallowDisplaySnapNeverWritten.json") : Paths.Journal);
            Layouts = new LayoutStore(snap ? null : Paths.Layouts);
            Engine = new ProfileEngine(Hw, Journal, () => Mons);
            Engine.BrightnessWritten = (m, v) => { if (pump != null) pump.Settled("b:" + m.Id, v); };
            // 1.8: contrast / sharpness (percent) / picture mode written by a profile; a new picture mode may have reset the other three
            Engine.ControlWritten = (kind, m, v) =>
            {
                if (pump == null) return;
                if (kind == 'p') foreach (var k in "bcs") pump.Unknown(k + ":" + m.Id);
                pump.Settled(kind + ":" + m.Id, v);
            };
            Engine.BeforeControls = () => { if (pump != null && !pump.Idle) { pump.Flush(1000); Thread.Sleep(ControlPump.GapMs); } };   // what a slider still wants to send goes out before a profile reads or writes
            var rd = Hw as RealDisplay;   // 1.4: colour profiles / HDR info - fakes in tests, test mode and --snap
            Colour = rd != null && !fake ? (IColourSystem)new RealColour(rd) : FakeColour.Sample();
            Engine.Colour = Colour;
            Light = fake ? null : new WinRtLightSensor();   // 1.5: never asked in tests, test mode or --snap
        }
        public IColourSystem Colour;
        // test mode / --snap: made-up windows on the made-up monitors (never real ones)
        public static FakeWindows SampleWindows()
        {
            var f = new FakeWindows();
            f.Wins.Add(FakeWindows.Make(101, "code", "Chrome_WidgetWin_1", "a1b2c3d4e5f6", new PxRect(120, 80, 1600, 1100)));
            f.Wins.Add(FakeWindows.Make(102, "discord", "Chrome_WidgetWin_1", "0f1e2d3c4b5a", new PxRect(2700, 0, 1200, 900)));
            f.Wins.Add(FakeWindows.Make(103, "spotify", "Chrome_WidgetWin_1", "99aa88bb77cc", new PxRect(-1800, 300, 1000, 700)));
            var mx = FakeWindows.Make(104, "chrome", "Chrome_WidgetWin_1", "1234abcd5678", new PxRect(2560, -160, 2560, 1392)); mx.Maximized = true; mx.Normal = new PxRect(2800, 0, 1400, 900); f.Wins.Add(mx);
            return f;
        }

        public void Start(bool hidden)
        {
            if (Paths.TestMode) Notice.Log = msg => { try { File.AppendAllText(Path.Combine(Paths.Dir, "notice.log"), DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); } catch { } };
            Mons = Enumerate();
            // anything Hallow Display changed before it last stopped goes back first (game profile, 15-second test, night tint, standby)
            if (Journal.Load())
            {
                ProbeAll(false, true);
                var r = Engine.Recover((m, ramp) => Hw.SetGamma(m, ramp), m => Hw.WritePower(m, true));
                LastProfileResult = "Put back after Hallow Display stopped unexpectedly: " + r.Summary;
                Balloon("Hallow Display", "Your display settings were put back (Hallow Display stopped while it had changed them).");
            }
            SetupKey = global::HallowDisplay.Layouts.Key(Mons);
            pump = new ControlPump(WriteControl);
            pump.Written += (key, v, ok) => ui.BeginInvoke(new Action(() => { if (!ok) Flash("triangle-exclamation", "A monitor didn't take the new brightness - DDC/CI may have hiccupped.", 3); }));
            if (!Paths.TestMode) SetupTray();
            hotkeys = new HotkeyHost(); hotkeys.Pressed += OnHotkey; ApplyHotkeys();
            Family.Serve("Display", Command);
            if (!Paths.TestMode)
            {
                events = new HwndSource(new HwndSourceParameters("HallowDisplayEvents") { Width = 0, Height = 0, WindowStyle = 0 });   // top level (broadcasts don't reach message-only windows), never shown
                events.AddHook(EventHook);
            }
            settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) }; settle.Tick += (s, e) => { settle.Stop(); Settle(); };
            var game = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; game.Tick += (s, e) => CheckGame(); game.Start();
            var night = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; night.Tick += (s, e) => ApplyNight(NightWanted || S.ColourTemp.Count > 0 || Engine.ActiveGame != null || SunTempActive); night.Start();  // re-laid every 30 s: Windows resets ramps on sleep, UAC prompts and some driver events
            var snapT = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; snapT.Tick += (s, e) => AutoSnapshot(); snapT.Start();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            if (!Paths.TestMode) { var host = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; host.Tick += (s, e) => CheckTrayHost(); host.Start(); CheckTrayHost(); }
            var sun = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) }; sun.Tick += (s, e) => AutoTick(false); sun.Start();   // brightness (1.5: and colour) follows the sun
            StartAmbient();   // 1.5: the light sensor, read only while it's switched on (every 5 s)
            rulesTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; rulesTimer.Tick += (s, e) => RulesTick(); UpdateRulesTimer();   // per-app rules: only runs while there are rules
            ProbeAll(false, false);
            ApplyNight(false);
            AutoTick(true);
            WriteStatus(true);
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            if (!hidden) OpenMain(null);
            else if (!Paths.TestMode && !S.TrayHintShown) { S.TrayHintShown = true; S.Save(); Balloon("Hallow Display", "Running - click the icon for brightness, scroll over it to dim or brighten every monitor."); }
            ShowCrashNotice();
        }

        // ================================================================ monitors
        List<Monitor> Enumerate()
        {
            List<Monitor> list; try { list = Hw.Enumerate(); } catch { list = new List<Monitor>(); }
            var oldAll = PhysicalOf(Mons).ToList();
            foreach (var m in PhysicalOf(list))
            {
                var old = oldAll.FirstOrDefault(o => o.Id == m.Id);
                if (old == null || !old.Probed) continue;
                m.Via = old.Via; m.CanBrightness = old.CanBrightness; m.CanContrast = old.CanContrast; m.CanPower = old.CanPower;
                m.NoBrightnessReason = old.NoBrightnessReason; m.Brightness = old.Brightness; m.Contrast = old.Contrast; m.Probed = true;
                m.Vcp = old.Vcp; m.CanVolume = old.CanVolume; m.CanInput = old.CanInput; m.CanColorPreset = old.CanColorPreset;
                m.Volume = old.Volume; m.VolumeMax = old.VolumeMax; m.Input = old.Input; m.ColorPreset = old.ColorPreset;
                m.CanSharpness = old.CanSharpness; m.CanPictureMode = old.CanPictureMode; m.Sharpness = old.Sharpness; m.SharpnessMax = old.SharpnessMax; m.PictureMode = old.PictureMode;
                if (old.Native != null && m.Native == null) m.Native = old.Native;
            }
            NameAll(list);
            pumpView = PhysicalOf(list).ToArray();
            return list;
        }
        // the Windows monitors and, after them, the extra physical screens of duplicated (clone) monitors
        public static IEnumerable<Monitor> PhysicalOf(List<Monitor> mons) { foreach (var m in mons) { yield return m; foreach (var c in m.Clones) yield return c; } }
        public List<Monitor> Physical { get { return PhysicalOf(Mons).ToList(); } }
        void NameAll(List<Monitor> list)
        {
            MonitorNames.Apply(list, S.MonitorNames);
            int n = list.Count;
            foreach (var m in list)
                foreach (var cl in m.Clones)
                {
                    cl.Index = ++n; string own;
                    cl.Label = S.MonitorNames.TryGetValue(cl.Id, out own) && !string.IsNullOrWhiteSpace(own) ? own.Trim() : (cl.Name ?? "Display") + " (duplicate of " + m.Short + ")";
                }
        }
        public void Rename(Monitor m, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) S.MonitorNames.Remove(m.Id); else S.MonitorNames[m.Id] = name.Trim();
            S.Save(); NameAll(Mons); RefreshViews(); WriteStatus(false);
        }
        // brightness support - DDC/CI can take a second or two per monitor, so it's done off the UI thread (sync = tests / recovery)
        public void ProbeAll(bool fresh, bool sync)
        {
            var todo = Physical.Where(m => fresh || !m.Probed).ToList(); if (todo.Count == 0) return;
            Action work = () =>
            {
                foreach (var m in todo) { try { Hw.ProbeControls(m, Caps, fresh); } catch { m.Probed = true; m.NoBrightnessReason = "Couldn't ask it."; } if (m.CanBrightness && pump != null) pump.Known("b:" + m.Id, m.Brightness); }
            };
            if (sync || !Hw.Real) { work(); RefreshViews(); WriteStatus(false); return; }
            new Thread(() => { work(); ui.BeginInvoke(new Action(() => { RefreshViews(); WriteStatus(false); })); }) { IsBackground = true, Name = "ddc probe" }.Start();
        }
        public void CheckAgain(Monitor m) { Caps.Forget(m.Id); m.Probed = false; m.NoBrightnessReason = "Asking the monitor..."; RefreshViews(); ProbeAll(false, false); }

        // pump keys: b: brightness, c: contrast, v: volume (percent), k: colour preset (raw), i: input (raw) - all throttled the same way
        bool WriteControl(string key, int v)
        {
            var id = key.Substring(2); var m = pumpView.FirstOrDefault(x => x.Id == id); if (m == null) return false;
            switch (key[0])
            {
                case 'b': return Hw.WriteBrightness(m, v);
                case 'c': return Hw.WriteContrast(m, v);
                case 'v': return Hw.WriteVcp(m, Vcp.Volume, (int)Math.Round(v * Math.Max(1, m.VolumeMax) / 100.0));
                case 'k': return Hw.WriteVcp(m, Vcp.ColorPreset, v);
                case 'i': return Hw.WriteVcp(m, Vcp.Input, v);
                case 's': return Hw.WriteVcp(m, Vcp.Sharpness, (int)Math.Round(v * Math.Max(1, m.SharpnessMax) / 100.0));   // 1.7
                case 'p': return Hw.WriteVcp(m, Vcp.PictureMode, v);
            }
            return false;
        }
        // a brightness change by hand (slider, hotkey, wheel, pipe, preset): also holds the sun schedule until its next glide
        public void SetBrightness(Monitor m, int v) { if (m == null || !m.CanBrightness) return; Fades.Cancel(m.Id); HoldAuto(); SetLevel(m, v); }
        void SetLevel(Monitor m, int v)
        {
            if (m == null || !m.CanBrightness) return;
            v = Math.Max(0, Math.Min(100, v)); m.Brightness = v; if (pump != null) pump.Request("b:" + m.Id, v); WriteStatus(false);
        }
        // glide to a level over FadeMs (0 = jump). The throttle still decides what actually goes over the cable.
        public void FadeTo(Monitor m, int v, bool byHand)
        {
            if (m == null || !m.CanBrightness) return;
            v = Math.Max(0, Math.Min(100, v));
            if (byHand) HoldAuto();
            if (S.FadeMs <= 0 || m.Brightness < 0 || SnapMode) { Fades.Cancel(m.Id); SetLevel(m, v); return; }
            Fades.Start(m.Id, m.Brightness, v, S.FadeMs);
            if (fadeTimer == null) { fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) }; fadeTimer.Tick += (s, e) => FadeTick(); }
            if (!fadeTimer.IsEnabled) fadeTimer.Start();
            FadeTick();
        }
        public void FadeTick()
        {
            var phys = Physical;
            foreach (var kv in Fades.Tick()) SetLevel(phys.FirstOrDefault(x => x.Id == kv.Key), kv.Value);
            if (!Fades.Active && fadeTimer != null) fadeTimer.Stop();   // no timer left running when nothing fades
            if (flyout != null && flyout.IsVisible) flyout.Refresh();
            if (main != null && main.IsVisible) main.RefreshValues();
        }
        public int TargetOf(Monitor m) { var t = Fades.Target(m.Id); return t.HasValue ? t.Value : m.Brightness; }
        public void SetContrast(Monitor m, int v) { if (m == null || !m.CanContrast) return; v = Math.Max(0, Math.Min(100, v)); m.Contrast = v; if (pump != null) pump.Request("c:" + m.Id, v); }
        public void SetVolume(Monitor m, int v) { if (m == null || !m.CanVolume) return; v = Math.Max(0, Math.Min(100, v)); m.Volume = v; if (pump != null) pump.Request("v:" + m.Id, v); }
        public string SetColorPreset(Monitor m, int value)
        {
            if (m == null || !m.CanColorPreset) return "no colour presets listed for this monitor";
            var why = Vcp.WriteRefusal(m.Vcp, Vcp.ColorPreset, value); if (why != null) return why;
            m.ColorPreset = value; if (pump != null) pump.Request("k:" + m.Id, value); return null;
        }
        // 1.7: sharpness (percent of the monitor's own range) and picture mode (a value it lists) - same throttle, same listed-only rule
        public void SetSharpness(Monitor m, int v) { if (m == null || !m.CanSharpness) return; v = Math.Max(0, Math.Min(100, v)); m.Sharpness = v; if (pump != null) pump.Request("s:" + m.Id, v); WriteStatus(false); }
        public string SetPictureMode(Monitor m, int value)
        {
            if (m == null || !m.CanPictureMode) return "no picture modes listed for this monitor";
            var why = Vcp.WriteRefusal(m.Vcp, Vcp.PictureMode, value); if (why != null) return why;
            m.PictureMode = value; if (pump != null) pump.Request("p:" + m.Id, value); WriteStatus(false); return null;
        }
        // input switching: the screen goes away, so callers confirm first (the window asks; the pipe needs the word "confirm")
        public string SwitchInput(Monitor m, int value)
        {
            if (m == null || !m.CanInput) return "this monitor doesn't list its inputs";
            var why = Vcp.WriteRefusal(m.Vcp, Vcp.Input, value); if (why != null) return why;
            if (value == m.Input) return m.Short + " is already on " + Vcp.InputName(value);
            m.Input = value; if (pump != null) pump.Request("i:" + m.Id, value);
            Flash("display", m.Short + " -> " + Vcp.InputName(value) + ". Use the monitor's own buttons to come back.", 4);
            return null;
        }
        public void SetAll(int v) { foreach (var m in Physical.Where(x => x.CanBrightness)) SetBrightness(m, v); }
        public int AllLevel { get { var l = Physical.Where(m => m.CanBrightness && m.Brightness >= 0).ToList(); return l.Count == 0 ? -1 : (int)Math.Round(l.Average(m => m.Brightness)); } }
        // hotkeys / Hub fade a step; the wheel (fade = false) moves at once so every notch is felt
        public void Nudge(int delta) { Nudge(delta, true); }
        public void Nudge(int delta, bool fade)
        {
            var l = Physical.Where(m => m.CanBrightness).ToList(); if (l.Count == 0) { Flash("triangle-exclamation", "No monitor here lets Hallow Display change its brightness.", 3); return; }
            foreach (var m in l) { var from = TargetOf(m); var to = (from < 0 ? 50 : from) + delta; if (fade) FadeTo(m, to, true); else SetBrightness(m, to); }
            if (flyout != null && flyout.IsVisible) flyout.Refresh(); else ShowOsd("Brightness");
            if (main != null && main.IsVisible) main.RefreshValues();
        }
        // quit, flush, tests: fades jump to their end, then the throttle drains
        public bool FlushControls(int ms)
        {
            var phys = Physical;
            foreach (var kv in Fades.FinishAll()) SetLevel(phys.FirstOrDefault(x => x.Id == kv.Key), kv.Value);
            if (fadeTimer != null) fadeTimer.Stop();
            if (pump == null) return true; pump.Flush(ms); return pump.Idle;
        }

        // ================================================================ 1.1: presets
        public BrightnessPreset ApplyPreset(BrightnessPreset p, List<object> set, List<object> skipped)
        {
            if (p == null) return null;
            foreach (var m in Physical)
            {
                var v = p.For(m.Id);
                if (v < 0) continue;
                if (!m.CanBrightness) { if (skipped != null) skipped.Add(new Dictionary<string, object> { { "monitor", m.Index }, { "reason", m.Probed ? "no brightness control" : "still checking" } }); continue; }
                FadeTo(m, v, true);
                if (set != null) set.Add(new Dictionary<string, object> { { "monitor", m.Index }, { "brightness", v } });
            }
            S.LastPreset = p.Id; S.Save();
            if (flyout != null && flyout.IsVisible) flyout.Refresh(); else ShowOsd(p.Name);
            if (main != null && main.IsVisible) main.RefreshValues();
            WriteStatus(false);
            return p;
        }
        public BrightnessPreset ApplyPreset(string sel) { return ApplyPreset(sel == "next" ? Presets.Next(S.Presets, S.LastPreset) : Presets.Find(S.Presets, sel), null, null); }
        public BrightnessPreset SavePresetFromCurrent(string name)
        {
            var have = S.Presets.FirstOrDefault(x => string.Equals(x.Name, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            var p = Presets.FromCurrent(S.Presets, name, Physical);
            if (have != null) { have.Monitors = p.Monitors; have.Level = have.BuiltIn ? p.Level : p.Level; p = have; } else S.Presets.Add(p);
            S.Save(); WriteStatus(false); return p;
        }
        public void DeletePreset(BrightnessPreset p) { if (p == null || p.BuiltIn) return; S.Presets.Remove(p); S.Save(); WriteStatus(false); }

        // ================================================================ 1.1: brightness follows the sun
        public Places.Place SunPlace { get { return Places.Parse(S.SunPlace); } }
        public SunTimes SunToday { get { var p = SunPlace; return p == null ? null : SunMath.Times(Now().Date, p.Lat, p.Lon, Zone); } }
        // 1.5: the shared level (the light sensor's when it's in use, else the sun's); each monitor's own curve: LevelFor
        public int AutoLevelNow { get { var d = DaylightNow(); return d < 0 ? -1 : MonitorCurves.Level(d, null, S.DayLevel, S.NightLevel); } }
        void HoldAuto()
        {
            if (!S.AutoBrightness) return;
            if (AmbientActive && LuxNow >= 0) { AutoHoldUntil = Now().AddMinutes(30); return; }   // 1.5: the room's light has no "next glide" - half an hour
            var p = SunPlace; if (p == null) return;
            var now = Now();
            AutoHoldUntil = SunSchedule.NextGlide(now, SunMath.Times(now.Date, p.Lat, p.Lon, Zone), SunMath.Times(now.Date.AddDays(1), p.Lat, p.Lon, Zone), S.SunTransition);
        }
        public void ResumeAuto() { AutoHoldUntil = null; AutoTick(true); }
        // every minute (and when switched on): the level for now, at most 5 % a minute after a pause, never during a game
        public void AutoTick(bool jump)
        {
            UpdateSunTemp(false);   // 1.5: colour temperature follows the sun (held during games the same way)
            if (!S.AutoBrightness) { AutoPausedForGame = false; return; }
            var target = AutoLevelNow; if (target < 0) return;
            AutoLastTarget = target;
            if (Gaming || Engine.ActiveGame != null) { if (!AutoPausedForGame) { AutoPausedForGame = true; WriteStatus(false); RefreshViews(); } return; }
            AutoPausedForGame = false;
            if (AutoHoldUntil.HasValue) { if (Now() < AutoHoldUntil.Value) return; AutoHoldUntil = null; }
            bool sensor = AutoSource == "sensor";
            foreach (var m in Physical.Where(x => x.CanBrightness))
            {
                var want = LevelFor(m); if (want < 0) continue;   // 1.5: each monitor on its own curve
                var cur = TargetOf(m);
                if (sensor && !jump && cur >= 0 && Math.Abs(want - cur) < 3) continue;   // the room's light flickers: small changes wait
                var to = jump ? want : SunSchedule.StepToward(cur, want, 5);
                if (cur != to) FadeTo(m, to, false);
            }
            WriteStatus(false);
        }
        public void SetAuto(bool on) { S.AutoBrightness = on; S.Save(); AutoHoldUntil = null; AutoTick(true); RefreshViews(); WriteStatus(false); }
        public string AutoText()
        {
            if (!S.AutoBrightness) return "Off";
            string s;
            if (AutoSource == "sensor") s = "Now " + AutoLevelNow + "% - light sensor: " + (int)Math.Round(LuxNow) + " lux";   // 1.5
            else
            {
                var p = SunPlace; if (p == null) return S.AmbientOn && SensorHere ? "Waiting for the light sensor..." : "Type a city or \"lat, long\" first";
                var t = SunToday; s = "Now " + AutoLevelNow + "% - " + p.Name + ": " + t.Text();
            }
            if (AutoPausedForGame) s += " - paused while a game runs";
            else if (AutoHoldUntil.HasValue && AutoHoldUntil.Value > Now()) s += " - held (changed by hand) until " + AutoHoldUntil.Value.ToString("HH:mm");
            return s;
        }

        // ================================================================ 1.1: per-app rules
        bool IsGameProcess(string process)
        {
            var k = AppRules.Key(process);
            return k == Games.Current || S.ExtraGames.Contains(k) || S.Profiles.ContainsKey(k);
        }
        public void UpdateRulesTimer() { if (rulesTimer == null) return; if (S.AppRulesOn && S.AppRules.Any(r => r.On) && !SnapMode) rulesTimer.Start(); else rulesTimer.Stop(); }
        // every 2 s while there are rules: windows that appeared (and settled) get their rule; nothing moves during a game
        public void RulesTick()
        {
            if (!S.AppRulesOn || Gaming) return;
            List<WinRec> all; try { all = Wins.List(); } catch { return; }
            var due = RuleWatch.Due(all); if (due.Count == 0) return;
            var plan = AppRules.Plan(S.AppRules, due, Mons, Wins.WeAreElevated, IsGameProcess);
            RuleWatch.Done(due);
            if (plan.Moves.Count == 0) return;
            var moved = global::HallowDisplay.Layouts.Execute(plan, Wins);
            LastRuleResult = "Per-app rules: " + plan.Summary(moved).Replace("put back", "moved");
            if (main != null && main.IsVisible) main.RefreshLayouts();
        }
        public LayoutPlan ApplyRulesNow()
        {
            if (Gaming) { LastRuleResult = "Not while a game runs."; return null; }
            List<WinRec> all; try { all = Wins.List(); } catch { return null; }
            var plan = AppRules.Plan(S.AppRules, all, Mons, Wins.WeAreElevated, IsGameProcess);
            var moved = global::HallowDisplay.Layouts.Execute(plan, Wins);
            LastRuleResult = "Per-app rules: " + plan.Summary(moved).Replace("put back", "moved");
            RuleWatch.Done(all);
            return plan;
        }
        public string AddRule(string process, Monitor m, string place)
        {
            string perr; var k = AppRules.ParseProgram(process, out perr); if (k == null) return perr;   // 1.7: typed, picked as an .exe, or open now
            if (m == null) return "Pick a monitor";
            if (IsGameProcess(k)) return k + " is a game - games are never moved";
            if (k == "hallowdisplay") return "Hallow Display's own windows are never moved";
            S.AppRules.RemoveAll(r => r.Process == k);
            S.AppRules.Add(new AppRule { Process = k, MonitorId = m.Id, MonitorName = m.Short, Place = AppRules.Places.Contains(place) ? place : "keep", On = true });
            S.Save(); UpdateRulesTimer(); WriteStatus(false); return null;
        }
        public List<WinRec> SafeWindows() { try { return Wins.List(); } catch { return new List<WinRec>(); } }
        public void RemoveRule(AppRule r) { S.AppRules.Remove(r); S.Save(); UpdateRulesTimer(); WriteStatus(false); }

        // ================================================================ display changes: debounce, then layouts / night / names
        IntPtr EventHook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x007E || (msg == 0x001A && wp.ToInt32() == 0x2F)) DisplayChanged();   // WM_DISPLAYCHANGE, WM_SETTINGCHANGE(SPI_SETWORKAREA)
            return IntPtr.Zero;
        }
        public void DisplayChanged() { lastDisplayEvent = Now(); if (settle != null) { settle.Stop(); settle.Start(); } }
        public void Settle()
        {
            Mons = Enumerate();
            ProbeAll(false, false);
            var key = global::HallowDisplay.Layouts.Key(Mons);
            if (OnlyKeep != null && !Mons.Any(m => m.Id == OnlyKeep)) OnlyOff();
            if (key != SetupKey)
            {
                var had = SetupKey; SetupKey = key; lastSnapSig = null;
                if (had != null && S.AutoLayouts && Layouts.Auto(key) != null)
                {
                    if (Gaming) pendingAutoRestore = true;
                    else { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) }; t.Tick += (s, e) => { t.Stop(); RestoreAuto(true); }; t.Start(); }
                }
            }
            ForgetRampLimits();   // 1.5: a new mode / monitor may allow other ramps
            ApplyNight(true);   // a mode change resets gamma ramps
            RefreshViews(); WriteStatus(false);
        }
        public bool Gaming { get { return Games.Current != null || (!Paths.TestMode && !SnapMode && GameWatcher.FullscreenOn); } }

        // every 20 s while nothing changes: this setup's layout, so it can come back after a dock / sleep / unplug
        public void AutoSnapshot()
        {
            if (!S.AutoLayouts || Gaming || (Now() - lastDisplayEvent).TotalSeconds < 10 || (settle != null && settle.IsEnabled)) return;
            List<Monitor> now; try { now = Hw.Enumerate(); } catch { return; }
            if (global::HallowDisplay.Layouts.Key(now) != SetupKey) { DisplayChanged(); return; }
            var l = global::HallowDisplay.Layouts.Capture(Wins.List(), Mons, null, Now());
            if (l.Windows.Count == 0) return;
            var sig = string.Join(";", l.Windows.Select(w => w.Process + w.Class + w.TitleHash + w.MonitorId + w.X + "," + w.Y + "," + w.W + "," + w.H + w.Max + w.Min));
            if (sig == lastSnapSig) return;
            lastSnapSig = sig; Layouts.PutAuto(l);
            if (main != null && main.IsVisible) main.RefreshLayouts();
        }
        public SavedLayout SaveLayout(string name)
        {
            var l = global::HallowDisplay.Layouts.Capture(Wins.List(), Mons, string.IsNullOrWhiteSpace(name) ? null : name.Trim(), Now());
            if (l.Name == null) { Layouts.PutAuto(l); lastSnapSig = null; } else Layouts.PutNamed(l);
            LastLayoutResult = "Saved " + l.Windows.Count + (l.Windows.Count == 1 ? " window" : " windows") + (l.Name != null ? " as \"" + l.Name + "\"." : " for this setup.");
            WriteStatus(false); return l;
        }
        public LayoutPlan RestoreLayout(SavedLayout l, bool auto)
        {
            if (l == null) { LastLayoutResult = "There's no saved layout for this monitor setup yet."; return null; }
            var plan = global::HallowDisplay.Layouts.Plan(l, Wins.List(), Mons, Wins.WeAreElevated);
            var moved = global::HallowDisplay.Layouts.Execute(plan, Wins);
            LastLayoutResult = (auto ? "Monitor setup came back - " : "") + plan.Summary(moved);
            if (auto && moved > 0) Flash("window-restore", LastLayoutResult, 3);
            if (main != null && main.IsVisible) main.RefreshLayouts();
            return plan;
        }
        public LayoutPlan RestoreAuto(bool auto) { return RestoreLayout(Layouts.Auto(SetupKey), auto); }

        // ================================================================ games
        public void CheckGame()
        {
            if (!Games.Poll()) { if (pendingAutoRestore && !Gaming) { pendingAutoRestore = false; RestoreAuto(true); } return; }
            var key = Games.Current;
            if (Engine.ActiveGame != null && Engine.ActiveGame != key)
            {
                var name = Engine.ActiveName; var r = Engine.Restore();
                LastProfileResult = name + " closed - " + (r.Problems.Count == 0 ? "your display settings are back." : r.Summary);
                Flash("gamepad", LastProfileResult, 4); ApplyNight(true);
            }
            GameProfile p;
            if (key != null && S.ProfilesOn && S.Profiles.TryGetValue(key, out p) && p.On)
            {
                Fades.CancelAll(); var r = Engine.Apply(p);
                LastProfileResult = p.Name + " display profile: " + ProfileSummary(r, p);
                Flash("gamepad", LastProfileResult, 4); ApplyNight(true);
            }
            if (key == null && pendingAutoRestore) { pendingAutoRestore = false; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; t.Tick += (s, e) => { t.Stop(); RestoreAuto(true); }; t.Start(); }
            AutoTick(false);   // a game started: the sun schedule pauses; it ended: it catches up gently
            RefreshViews(); WriteStatus(false);
        }
        public string ApplyProfileNow(string key)
        {
            GameProfile p;
            if (string.IsNullOrEmpty(key)) key = Games.Current;
            if (key == null || !S.Profiles.TryGetValue(key, out p))
            {
                p = S.Profiles.Values.FirstOrDefault(x => string.Equals(x.Name, key, StringComparison.OrdinalIgnoreCase));
                if (p == null) return key == null ? "No game is running - name one: profile apply <game>" : "There's no display profile for " + key;
            }
            Fades.CancelAll(); var r = Engine.Apply(p); LastProfileResult = p.Name + " display profile: " + ProfileSummary(r, p);
            ApplyNight(true); RefreshViews(); WriteStatus(false);
            return r.Ok ? null : r.Summary;
        }
        public string RestoreProfileNow()
        {
            if (Engine.ActiveGame == null) return null;
            var name = Engine.ActiveName; var r = Engine.Restore();
            LastProfileResult = name + " profile stopped - " + (r.Ok ? "your display settings are back." : r.Summary);
            ApplyNight(true); RefreshViews(); WriteStatus(false);
            return r.Ok ? null : r.Summary;
        }
        public void SaveProfile(GameProfile p) { S.Profiles[p.Key] = p; S.Save(); RefreshViews(); WriteStatus(false); }
        public void DeleteProfile(string key) { if (Engine.ActiveGame == key) RestoreProfileNow(); S.Profiles.Remove(key); S.Save(); RefreshViews(); WriteStatus(false); }

        // ================================================================ mode / HDR from the window: the 15-second test
        public string TryChange(Monitor m, DisplayMode mode, bool? hdr, Window owner)
        {
            var err = Engine.StartTrial(m, mode, hdr);
            if (err != null) return err;
            ApplyNight(true);
            if (Paths.TestMode) return null;   // tests drive Keep / Go back themselves
            confirm = new ConfirmDialog(Engine.TrialText, 15);
            confirm.Decided = keep =>
            {
                confirm = null;
                if (keep) { var e = Engine.KeepTrial(); if (e != null) Flash("triangle-exclamation", e, 5); }
                else { var r = Engine.RevertTrial(); if (!r.Ok) Flash("triangle-exclamation", r.Summary, 5); ApplyNight(true); }
                RefreshViews(); WriteStatus(false);
            };
            confirm.PlaceOn(m);
            confirm.Show(); confirm.Activate();
            RefreshViews();
            return null;
        }

        // ================================================================ 1.4: colour profiles - the same 15-second test (file = null: Windows' default)
        public string TryColour(Monitor m, string file, Window owner)
        {
            var err = Engine.StartColourTrial(m, file);
            if (err != null) return err;
            if (Paths.TestMode || SnapMode) { RefreshViews(); return null; }   // tests drive Keep / Go back themselves
            confirm = new ConfirmDialog(Engine.TrialText, 15);
            confirm.Decided = keep =>
            {
                confirm = null;
                if (keep) Engine.KeepTrial();
                else { var r = Engine.RevertTrial(); if (!r.Ok) Flash("triangle-exclamation", r.Summary, 5); }
                RefreshViews(); WriteStatus(false);
            };
            confirm.PlaceOn(m);
            confirm.Show(); confirm.Activate();
            RefreshViews();
            return null;
        }
        public string IccFor(Monitor m) { try { return Colour.Get(m).InUse; } catch { return null; } }
        public int SdrFor(Monitor m) { try { var n = Colour.SdrWhiteNits(m); return n < 0 ? -1 : (int)Math.Round(n); } catch { return -1; } }
        public bool OpenColourThing(string what) { if (Paths.TestMode || SnapMode) return false; return Colour.Open(what); }

        // ================================================================ night mode
        public bool NightWanted { get { return !nightPaused && (S.NightOn || (S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo))); } }
        public void ToggleNight()
        {
            if (NightWanted) { S.NightOn = false; if (S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo)) nightPaused = true; }
            else { nightPaused = false; S.NightOn = true; }
            S.Save(); ApplyNight(false); RefreshViews(); WriteStatus(false);
        }
        public void SetNight(bool on) { if (on != NightWanted) ToggleNight(); }
        // 1.2: the ramp is the monitor's own ramp x its colour temperature (or the game profile's) x the night tint
        readonly Dictionary<string, string> rampSig = new Dictionary<string, string>();
        public void ApplyNight(bool force)
        {
            if (nightPaused && !(S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo))) nightPaused = false;   // the scheduled night ended
            var want = NightWanted; var j = Journal.Current; bool changed = false;
            if (rampsOff) StopTints();
            foreach (var m in Mons)
            {
                bool night = want && !S.NightSkip.Contains(m.Id);
                int temp = TempFor(m);
                var mult = ColourTemp.Mult(temp, S.NightKelvin, night ? 1 : 0);
                bool mw = !ColourTemp.IsNeutral(mult);
                var sig = temp + "|" + (night ? S.NightKelvin : 0); string had;
                bool has = j.Gamma != null && j.Gamma.ContainsKey(m.Id);
                bool sigChanged = !rampSig.TryGetValue(m.Id, out had) || had != sig;
                // 1.5: already fading there - a re-lay waits for the fade's end
                TintRun run; bool fading = tintRuns.TryGetValue(m.Id, out run);
                if (fading && run.Sig == sig) continue;
                bool fade = FadeRamps(sig, sigChanged);
                if (mw && (!has || force || sigChanged))
                {
                    var orig = has ? JournalStore.Unpack(j.Gamma[m.Id]) : null;
                    if (orig == null) { try { orig = Hw.GetGamma(m); } catch { } }
                    if (orig == null) orig = NightMath.Identity();
                    if (!has)
                    {
                        if (j.Gamma == null) j.Gamma = new Dictionary<string, string>();
                        j.Gamma[m.Id] = JournalStore.Pack(orig);
                        if (!Journal.Save()) { j.Gamma.Remove(m.Id); NightStrength[m.Id] = 0; continue; }   // no restore point, no change
                    }
                    if (fade) { StartTint(m, mult, orig, false, sig); changed = true; continue; }   // 1.5: glide there (restore.json is already written)
                    tintRuns.Remove(m.Id);
                    var mm = m;
                    var got = ColourTemp.Apply(r => Hw.SetGamma(mm, r), mult, orig);
                    NightStrength[m.Id] = got; rampSig[m.Id] = sig;
                    if (got == 0)
                    {
                        if (fading || TintShown.ContainsKey(m.Id)) try { Hw.SetGamma(m, orig); } catch { }   // a fade had laid steps: back to its own ramp
                        j.Gamma.Remove(m.Id); Journal.Save(); rampSig.Remove(m.Id); TintShown.Remove(m.Id);
                    }
                    else TintShown[m.Id] = TintFade.Effective(mult, got);
                    changed = true;
                }
                else if (!mw && has)
                {
                    var orig = JournalStore.Unpack(j.Gamma[m.Id]);
                    if (fade) { StartTint(m, TintFade.Neutral, orig ?? NightMath.Identity(), true, sig); changed = true; continue; }   // 1.5: glide back, then let go
                    tintRuns.Remove(m.Id);
                    try { Hw.SetGamma(m, orig ?? NightMath.Identity()); } catch { }
                    j.Gamma.Remove(m.Id); Journal.Save(); NightStrength.Remove(m.Id); rampSig.Remove(m.Id); TintShown.Remove(m.Id); changed = true;
                }
            }
            if (changed) { RefreshViews(); WriteStatus(false); }
        }
        // every ramp back (quit, update): night and colour temperature off for a moment, then the settings as they were
        public void NightOff() { var was = S.NightOn; var sched = S.NightScheduled; var temps = S.ColourTemp; var off = rampsOff; S.NightOn = false; S.NightScheduled = false; S.ColourTemp = new Dictionary<string, int>(); rampsOff = true; ApplyNight(false); S.NightOn = was; S.NightScheduled = sched; S.ColourTemp = temps; rampsOff = off; }

        // ================================================================ only this screen
        public bool OnlyOn { get { return OnlyKeep != null; } }
        public Monitor MonitorUnderCursor()
        {
            if (!Hw.Real) return Mons.FirstOrDefault(m => m.Primary) ?? Mons.FirstOrDefault();
            Native.POINT p; Native.GetCursorPos(out p);
            return Mons.FirstOrDefault(m => m.Bounds.Contains(p.X, p.Y)) ?? Mons.FirstOrDefault(m => m.Primary) ?? Mons.FirstOrDefault();
        }
        public string OnlyThis(Monitor keep)
        {
            if (keep == null) return "No monitor";
            if (OnlyKeep != null) OnlyOff();
            var others = Mons.Where(m => m.Id != keep.Id).ToList();
            if (others.Count == 0) return "There's only one screen";
            if (S.OnlyUsesDdc && others.All(m => m.CanPower))
            {
                var j = Journal.Current; j.Standby = others.Select(m => m.Id).ToList();
                if (!Journal.Save()) { j.Standby = null; return "Couldn't write the restore file"; }
                foreach (var m in others) Hw.WritePower(m, false);
                OnlyVia = "ddc";
            }
            else
            {
                if (!SnapMode && !Paths.TestMode) foreach (var m in others) { var b = new Blackout(m, () => ui.BeginInvoke(new Action(OnlyOff))); blackouts.Add(b); b.Show(); }
                OnlyVia = "overlay";
            }
            OnlyKeep = keep.Id; RefreshViews(); WriteStatus(false);
            return null;
        }
        public void OnlyOff()
        {
            foreach (var b in blackouts.ToList()) try { b.Close(); } catch { }
            blackouts.Clear();
            var j = Journal.Current;
            if (j.Standby != null) { foreach (var id in j.Standby) { var m = Mons.FirstOrDefault(x => x.Id == id); if (m != null) Hw.WritePower(m, true); } j.Standby = null; Journal.Save(); }
            OnlyKeep = null; OnlyVia = null; RefreshViews(); WriteStatus(false);
        }
        public void ToggleOnly(Monitor m) { if (OnlyOn) OnlyOff(); else { var e = OnlyThis(m ?? MonitorUnderCursor()); if (e != null) Flash("triangle-exclamation", e, 3); } }

        // ================================================================ hotkeys
        public Dictionary<string, string> Keys { get { return Hotkeys.All(S); } }
        public List<string> TakenKeys { get { return hotkeys == null ? new List<string>() : hotkeys.Taken; } }
        public void ApplyHotkeys() { if (hotkeys == null) return; hotkeys.Apply(Keys); WriteStatus(false); }
        public void SuspendHotkeys() { if (hotkeys != null) hotkeys.Clear(); }
        public void RunHotkey(string action) { OnHotkey(action); }   // tests
        void OnHotkey(string action)
        {
            // 1.6: an input hotkey asks first - after the key message is handled, so the question isn't inside the hotkey hook
            if (InputSwitch.IsAction(action)) { var a = action; ui.BeginInvoke(new Action(() => InputHotkey(a))); return; }
            switch (action)
            {
                case "up": Nudge(S.Step); break;
                case "down": Nudge(-S.Step); break;
                case "night": ToggleNight(); Flash("moon", NightWanted ? "Night mode on" : "Night mode off", 1.5); break;
                case "only": OnlyHotkey(); break;
                case "screens-back": if (OnlyOn) { OnlyOff(); Flash("display", "All screens are back", 1.5); } else Flash("display", "All screens are already on", 1.5); break;
                case "layout": RestoreAuto(false); Flash("window-restore", LastLayoutResult, 3); break;
                case "layout-save": SaveLayout(null); Flash("floppy-disk", LastLayoutResult, 2.5); break;
                case "temp-next": Flash("temperature-half", CycleTemp(PointerMonitor != null ? PointerMonitor() : MonitorUnderCursor()), 2); break;
                case "preset-day": ApplyPreset("day"); break;
                case "preset-night": ApplyPreset("night"); break;
                case "preset-movie": ApplyPreset("movie"); break;
                case "preset-next": ApplyPreset("next"); break;
                case "auto": SetAuto(!S.AutoBrightness); Flash("sun", S.AutoBrightness ? "Brightness follows the sun" : "Brightness by hand", 1.5); break;
            }
        }

        // ================================================================ windows
        public void OpenMain(string page)
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_DISPLAY_TEST_SHOW") != "1") return;
            if (main == null) { main = new MainWindow(this); main.Closed += (s, e) => main = null; }
            if (page != null) main.Go(page);
            main.Refresh(); main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate();
        }
        public void OpenFlyout()
        {
            if (Paths.TestMode) return;
            if (flyout != null && flyout.IsVisible) { flyout.CloseQuietly(); flyout = null; return; }
            if ((DateTime.UtcNow - flyoutClosed).TotalMilliseconds < 400) return;   // the click on the icon that just closed it (focus left it)
            flyout = new Flyout(this); var f = flyout; f.Closed += (s, e) => { flyoutClosed = DateTime.UtcNow; if (flyout == f) flyout = null; };
            f.ShowNearTray();
        }
        public void RefreshViews()
        {
            if (flyout != null && flyout.IsVisible) flyout.Rebuild();
            if (main != null && main.IsVisible) main.Refresh();
        }
        void ShowCrashNotice()
        {
            if (Paths.TestMode) return;
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Balloon("Hallow Display closed unexpectedly last time", "A crash report was saved on this PC (Settings > About > Crash reports). Nothing was sent anywhere.");
        }
        public void Flash(string icon, string msg, double seconds) { if (!SnapMode) notice.Flash(icon, msg, seconds); }

        string lookKey;
        public void ApplyLook(bool force)
        {
            try
            {
                var hex = Accent.Pick(S.UseHallowAccent); var light = Look.Resolve(S.Look, Accent.FilePath); var key = hex + light;
                if (!force && (key == lookKey || (lookKey == null && hex == Accent.Hex && light == Look.IsLight))) { lookKey = key; return; }
                lookKey = key; Accent.Hex = hex; Look.IsLight = light; Program.LoadTheme(Application.Current);
                Look.TitleBars();
                if (main != null) main.Rebuild();
                if (flyout != null) { flyout.CloseQuietly(); flyout = null; }
                CloseOsd();   // rebuilt in the new look next time
            }
            catch { }
        }

        // ================================================================ tray / Hallow Hub's one icon
        void SetupTray()
        {
            trayMenu = new WF.ContextMenuStrip();
            trayMenu.Opening += (s, e) => FillTrayMenu();
            tray = new WF.NotifyIcon { Text = "Hallow Display", ContextMenuStrip = trayMenu, Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ui.BeginInvoke(new Action(OpenFlyout)); };
            FillTrayMenu();
            wheel = new TrayWheel(tray, d => Nudge(d > 0 ? WheelStep : -WheelStep, false), () => S.WheelOnIcon && !hostedByHub && !GameWatcher.FullscreenOn);
        }
        public int WheelStep { get { return Math.Max(1, S.Step / 2); } }
        // 1.1: "Restore a layout" - this setup's own layout first, then the named ones, then other setups seen with this one's monitors
        public List<SavedLayout> LayoutChoices()
        {
            var l = new List<SavedLayout>(); var auto = Layouts.Auto(SetupKey); if (auto != null) l.Add(auto);
            l.AddRange(Layouts.Data.Named.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase));
            return l;
        }
        public string LayoutChoiceText(SavedLayout l) { return l.Name == null ? "This setup (" + l.Windows.Count + (l.Windows.Count == 1 ? " window)" : " windows)") : l.Name + (l.Setup == SetupKey ? "" : "  (another setup)"); }
        void FillTrayMenu()
        {
            trayMenu.Items.Clear();
            Func<string, Action, WF.ToolStripMenuItem> add = (text, a) => { var it = new WF.ToolStripMenuItem(text); it.Click += (s, e) => ui.BeginInvoke(a, DispatcherPriority.Background); trayMenu.Items.Add(it); return it; };
            var open = add("Open Hallow Display", () => OpenMain(null)); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            add("Brightness...", OpenFlyout);
            var pre = new WF.ToolStripMenuItem("Brightness presets");
            foreach (var p in S.Presets) { var pp = p; var it = new WF.ToolStripMenuItem(p.Name + "  (" + p.Summary() + ")") { Checked = p.Id == S.LastPreset }; it.Click += (s, e) => ui.BeginInvoke(new Action(() => ApplyPreset(pp, null, null))); pre.DropDownItems.Add(it); }
            pre.DropDownItems.Add(new WF.ToolStripSeparator());
            var autoIt = new WF.ToolStripMenuItem("Follow the sun") { Checked = S.AutoBrightness, Enabled = SunPlace != null || S.AutoBrightness, ToolTipText = SunPlace == null ? "Set your city on the Brightness page first" : null };
            autoIt.Click += (s, e) => ui.BeginInvoke(new Action(() => SetAuto(!S.AutoBrightness))); pre.DropDownItems.Add(autoIt);
            trayMenu.Items.Add(pre);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            var night = add("Night mode", ToggleNight); night.Checked = NightWanted;
            var only = add("Only this screen", () => ToggleOnly(null)); only.Checked = OnlyOn;
            // 1.2: colour temperature for every monitor (per monitor: the Night & colour page)
            var temp = new WF.ToolStripMenuItem("Colour temperature");
            foreach (var k in new[] { ColourTemp.Warm, ColourTemp.Neutral, ColourTemp.Cool })
            {
                var kk = k; var it = new WF.ToolStripMenuItem(ColourTemp.Text(k)) { Checked = Mons.Count > 0 && Mons.All(m => OwnTemp(m) == kk) };
                it.Click += (s, e) => ui.BeginInvoke(new Action(() => { foreach (var m in Mons.ToList()) SetTemp(m, kk); })); temp.DropDownItems.Add(it);
            }
            var per = new WF.ToolStripMenuItem("Per monitor..."); per.Click += (s, e) => ui.BeginInvoke(new Action(() => OpenMain("night"))); temp.DropDownItems.Add(per);
            trayMenu.Items.Add(temp);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Save window layout", () => { SaveLayout(null); Flash("floppy-disk", LastLayoutResult, 2.5); });
            var rest = add("Put windows back", () => { RestoreAuto(false); Flash("window-restore", LastLayoutResult, 3); }); rest.Enabled = Layouts.Auto(SetupKey) != null;
            var choices = LayoutChoices();
            var pick = new WF.ToolStripMenuItem("Restore a layout") { Enabled = choices.Count > 0 };
            foreach (var l in choices) { var ll = l; var it = new WF.ToolStripMenuItem(LayoutChoiceText(l)); it.Click += (s, e) => ui.BeginInvoke(new Action(() => { RestoreLayout(ll, false); Flash("window-restore", LastLayoutResult, 3); })); pick.DropDownItems.Add(it); }
            trayMenu.Items.Add(pick);
            if (S.AppRules.Count > 0) add("Apply per-app rules now", () => { ApplyRulesNow(); Flash("window-restore", LastRuleResult, 3); });
            if (Engine.ActiveGame != null) { trayMenu.Items.Add(new WF.ToolStripSeparator()); add("Stop the " + Engine.ActiveName + " profile", () => RestoreProfileNow()); }
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Quit", Quit);
        }
        void CheckTrayHost()
        {
            if (tray == null || checkingHost) return;
            if (!S.UseHallowIcon) { SetHosted(false); return; }
            checkingHost = true;
            new Thread(() =>
            {
                var r = Family.Send("Hub", "tray-host", 1500);
                bool on = r != null && r.StartsWith("ok ") && System.Text.RegularExpressions.Regex.IsMatch(r, "\"on\"\\s*:\\s*true");
                ui.BeginInvoke(new Action(() => { checkingHost = false; SetHosted(on && S.UseHallowIcon); }));
            }) { IsBackground = true }.Start();
        }
        void SetHosted(bool on) { var was = hostedByHub; hostedByHub = on; if (tray != null && !exiting) tray.Visible = !on; if (was != on) WriteStatus(false); }
        void Balloon(string title, string text)
        {
            if (Paths.TestMode) { if (Notice.Log != null) Notice.Log(title + " | " + text); return; }
            if (tray == null) return;
            if (!hostedByHub) { tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); return; }
            new Thread(() =>
            {
                var r = Family.Send("Hub", "notify Display\t" + title + "\t" + text, 3000);
                if (r == null || !(r == "ok" || r.StartsWith("ok "))) ui.BeginInvoke(new Action(() => { tray.Visible = true; tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); }));
            }) { IsBackground = true }.Start();
        }

        // ================================================================ the family pipe
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public Monitor FindMonitor(string sel)
        {
            if (string.IsNullOrWhiteSpace(sel)) return null;
            var all = Physical;
            int n; if (int.TryParse(sel, out n)) return all.FirstOrDefault(m => m.Index == n);
            return all.FirstOrDefault(m => string.Equals(m.Id, sel, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(m => m.Short.IndexOf(sel, StringComparison.OrdinalIgnoreCase) >= 0)
                ?? all.FirstOrDefault(m => (m.Name ?? "").IndexOf(sel, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        static Dictionary<string, object> MonRef(Monitor m, string key, object v) { return new Dictionary<string, object> { { "monitor", m.Index }, { key, v } }; }
        static List<object> Choices(List<KeyValuePair<int, string>> l, int current)
        {
            return l.Select(kv => (object)new Dictionary<string, object> { { "value", kv.Key.ToString("X2") }, { "name", kv.Value }, { "current", kv.Key == current } }).ToList();
        }
        public static int? ParseColorPreset(string text, VcpInfo v)
        {
            var listed = Vcp.ColorPresets(v); if (listed.Count == 0 || string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().ToLowerInvariant().Replace(" ", "");
            foreach (var kv in listed) if (kv.Value.ToLowerInvariant().Replace(" ", "") == t) return kv.Key;
            var hex = t.StartsWith("0x") ? t.Substring(2) : t; int h;
            if (hex.Length <= 2 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out h) && listed.Any(kv => kv.Key == h)) return h;
            return null;
        }
        public string Command(string line)
        {
            var parts = (line ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "error no command";
            var cmd = parts[0].ToLowerInvariant(); var arg = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            var rest = parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : "";
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Display" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open")
            {
                if (arg == "flyout") return OnUi(OpenFlyout) ? "ok" : "error busy";
                var page = MainWindow.PageIds.Contains(arg) ? arg : null;
                if (arg == "brightness" && page == null) return OnUi(OpenFlyout) ? "ok" : "error busy";
                return OnUi(() => OpenMain(page)) ? "ok" : "error busy";
            }
            if (cmd == "brightness")
            {
                // brightness <monitor|all> <0-100>   (also "brightness <0-100>" = all). 1.1: +n / -n = relative, at once (Hub's wheel)
                string sel = arg, val = parts.Length > 2 ? parts[parts.Length - 1] : null;
                if (parts.Length == 2) { sel = "all"; val = parts[1]; }
                else if (parts.Length > 3) sel = string.Join(" ", parts.Skip(1).Take(parts.Length - 2));
                bool rel = val != null && (val.StartsWith("+") || val.StartsWith("-"));
                int v; if (val == null || !int.TryParse(val.TrimEnd('%'), out v) || (!rel && (v < 0 || v > 100)) || (rel && Math.Abs(v) > 100)) return "error use brightness <monitor|all> <0-100|+n|-n>";
                string err = null; var set = new List<object>(); var skipped = new List<object>();
                if (!OnUi(() =>
                {
                    var targets = sel.ToLowerInvariant() == "all" ? Physical : new List<Monitor>();
                    if (targets.Count == 0) { var m = FindMonitor(sel); if (m == null) { err = "no monitor \"" + sel + "\" - use a number (1 = first), its id or part of its name"; return; } targets.Add(m); }
                    foreach (var m in targets)
                    {
                        if (m.CanBrightness)
                        {
                            var to = rel ? Math.Max(0, Math.Min(100, (TargetOf(m) < 0 ? 50 : TargetOf(m)) + v)) : v;
                            if (rel) SetBrightness(m, to); else FadeTo(m, to, true);
                            set.Add(MonRef(m, "brightness", to));
                        }
                        else skipped.Add(MonRef(m, "reason", m.Probed ? "no brightness control" : "still checking"));
                    }
                    if (flyout != null && flyout.IsVisible) flyout.Refresh();
                    if (main != null && main.IsVisible) main.RefreshValues();
                })) return "error busy";
                if (err != null) return "error " + err;
                return Ok(new Dictionary<string, object> { { "set", set }, { "skipped", skipped } });
            }
            if (cmd == "preset")
            {
                // preset <name|next> | preset list | preset save <name>
                if (arg == "" || arg == "list") { List<object> l = null; if (!OnUi(() => l = S.Presets.Select(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "summary", p.Summary() }, { "last", p.Id == S.LastPreset } }).ToList())) return "error busy"; return Ok(new Dictionary<string, object> { { "presets", l } }); }
                if (arg == "save") { if (rest.Length == 0) return "error use preset save <name>"; BrightnessPreset p = null; if (!OnUi(() => p = SavePresetFromCurrent(rest))) return "error busy"; return Ok(new Dictionary<string, object> { { "saved", p.Name }, { "id", p.Id } }); }
                var name = string.Join(" ", parts.Skip(1)); BrightnessPreset got = null; var set = new List<object>(); var skipped = new List<object>();
                if (!OnUi(() => got = ApplyPreset(name.ToLowerInvariant() == "next" ? Presets.Next(S.Presets, S.LastPreset) : Presets.Find(S.Presets, name), set, skipped))) return "error busy";
                if (got == null) return "error no preset \"" + name + "\" - preset list shows them";
                return Ok(new Dictionary<string, object> { { "preset", got.Name }, { "set", set }, { "skipped", skipped } });
            }
            if (cmd == "auto")
            {
                if (arg != "" && arg != "on" && arg != "off") return "error use auto on|off";
                string err = null; bool on = false; int level = -1; string text = null;
                if (!OnUi(() =>
                {
                    if (arg == "on" && SunPlace == null) { err = "set a city or \"lat, long\" first (Brightness page)"; return; }
                    if (arg != "") SetAuto(arg == "on");
                    on = S.AutoBrightness; level = AutoLevelNow; text = AutoText();
                })) return "error busy";
                if (err != null) return "error " + err;
                return Ok(new Dictionary<string, object> { { "auto", on }, { "level", level }, { "text", text } });
            }
            if (cmd == "input" || cmd == "volume" || cmd == "contrast" || cmd == "colour" || cmd == "color" || cmd == "caps" || cmd == "sharpness" || cmd == "picture")
            {
                // input <monitor> [<input> confirm] | volume <monitor> <0-100> | contrast <monitor> <0-100> | colour <monitor> <preset> | caps <monitor>
                // 1.7: sharpness <monitor> <0-100> | picture <monitor> [<mode>]
                if (arg == "") return "error use " + cmd + " <monitor> ...";
                string err = null; Dictionary<string, object> reply = null;
                if (!OnUi(() =>
                {
                    var m = FindMonitor(parts[1]); if (m == null) { err = "no monitor \"" + parts[1] + "\""; return; }
                    if (cmd == "caps")
                    {
                        reply = MonRef(m, "vcp", m.Vcp == null ? new List<string>() : m.Vcp.Codes.ToList());
                        reply["inputs"] = Choices(Vcp.Inputs(m.Vcp), m.Input); reply["volume"] = m.CanVolume; reply["contrast"] = m.CanContrast;
                        reply["colourPresets"] = Choices(Vcp.ColorPresets(m.Vcp), m.ColorPreset);
                        reply["sharpness"] = m.CanSharpness; reply["pictureModes"] = Choices(Vcp.PictureModes(m.Vcp), m.PictureMode); reply["makerCodes"] = Vcp.MakerCodes(m.Vcp); return;   // 1.7
                    }
                    if (cmd == "picture")
                    {
                        if (!m.CanPictureMode) { err = m.Short + " doesn't list picture modes over DDC/CI (VCP 0xDC)"; return; }
                        if (parts.Length == 2) { reply = MonRef(m, "pictureModes", Choices(Vcp.PictureModes(m.Vcp), m.PictureMode)); return; }
                        var want = Vcp.ParsePictureMode(string.Join(" ", parts.Skip(2)), m.Vcp);
                        if (want == null) { err = "not a picture mode " + m.Short + " lists (" + string.Join(", ", Vcp.PictureModes(m.Vcp).Select(i => i.Value)) + ")"; return; }
                        err = SetPictureMode(m, want.Value); if (err == null) reply = MonRef(m, "pictureMode", Vcp.PictureModeName(want.Value)); return;
                    }
                    if (cmd == "input")
                    {
                        if (!m.CanInput) { err = m.Short + " doesn't list its inputs over DDC/CI"; return; }
                        if (parts.Length == 2) { reply = MonRef(m, "inputs", Choices(Vcp.Inputs(m.Vcp), m.Input)); return; }
                        var want = Vcp.ParseInput(parts[2], m.Vcp);
                        if (want == null) { err = "\"" + parts[2] + "\" isn't one of the inputs " + m.Short + " lists (" + string.Join(", ", Vcp.Inputs(m.Vcp).Select(i => i.Value)) + ")"; return; }
                        if (parts.Length < 4 || parts[3].ToLowerInvariant() != "confirm") { err = "switching the input makes the screen go away - add \"confirm\": input " + parts[1] + " " + parts[2] + " confirm"; return; }
                        err = SwitchInput(m, want.Value); if (err == null) reply = MonRef(m, "input", Vcp.InputName(want.Value)); return;
                    }
                    if (cmd == "colour" || cmd == "color")
                    {
                        if (!m.CanColorPreset) { err = m.Short + " doesn't list colour presets over DDC/CI"; return; }
                        if (parts.Length == 2) { reply = MonRef(m, "colourPresets", Choices(Vcp.ColorPresets(m.Vcp), m.ColorPreset)); return; }
                        var want = ParseColorPreset(string.Join(" ", parts.Skip(2)), m.Vcp);
                        if (want == null) { err = "not a colour preset " + m.Short + " lists (" + string.Join(", ", Vcp.ColorPresets(m.Vcp).Select(i => i.Value)) + ")"; return; }
                        err = SetColorPreset(m, want.Value); if (err == null) reply = MonRef(m, "colourPreset", Vcp.ColorPresetName(want.Value)); return;
                    }
                    int v; if (parts.Length < 3 || !int.TryParse(parts[2].TrimEnd('%'), out v) || v < 0 || v > 100) { err = "use " + cmd + " <monitor> <0-100>"; return; }
                    if (cmd == "volume") { if (!m.CanVolume) { err = m.Short + " doesn't list volume (VCP 0x62)"; return; } SetVolume(m, v); reply = MonRef(m, "volume", v); }
                    else if (cmd == "sharpness") { if (!m.CanSharpness) { err = m.Short + " doesn't list sharpness (VCP 0x87)"; return; } SetSharpness(m, v); reply = MonRef(m, "sharpness", v); }
                    else { if (!m.CanContrast) { err = m.Short + " has no contrast control"; return; } SetContrast(m, v); reply = MonRef(m, "contrast", v); }
                })) return "error busy";
                if (err != null) return "error " + Family.OneLine(err);
                return Ok(reply);
            }
            if (cmd == "rules")
            {
                // 1.7: rules list | rules add <program> <monitor> [keep|max|left|right|top|bottom] | rules remove <program>
                if (arg == "list")
                {
                    List<object> l = null;
                    if (!OnUi(() => { var open = AppRules.OpenPrograms(SafeWindows()); l = S.AppRules.OrderBy(r => r.Process).Select(r => (object)new Dictionary<string, object> { { "program", r.Process }, { "monitor", r.MonitorName }, { "monitorId", r.MonitorId }, { "place", r.Place }, { "on", r.On }, { "running", open.Contains(r.Process) } }).ToList(); })) return "error busy";
                    return Ok(new Dictionary<string, object> { { "rules", l }, { "on", S.AppRulesOn } });
                }
                if (arg == "add")
                {
                    if (parts.Length < 4) return "error use rules add <program> <monitor> [keep|max|left|right|top|bottom]";
                    var place = parts.Length > 4 ? parts[4].ToLowerInvariant() : "keep";
                    if (!AppRules.Places.Contains(place)) return "error the place is one of " + string.Join(", ", AppRules.Places);
                    string err = null, key = null;
                    if (!OnUi(() =>
                    {
                        var m = FindMonitor(parts[3]); if (m == null || m.CloneOf != null) { err = "no monitor \"" + parts[3] + "\""; return; }
                        err = AddRule(parts[2], m, place); if (err == null) { string e2; key = AppRules.ParseProgram(parts[2], out e2); }
                    })) return "error busy";
                    if (err != null) return "error " + Family.OneLine(err);
                    return Ok(new Dictionary<string, object> { { "program", key }, { "place", place } });
                }
                if (arg == "remove")
                {
                    if (parts.Length < 3) return "error use rules remove <program>";
                    string e3; var key = AppRules.ParseProgram(parts[2], out e3); if (key == null) return "error " + Family.OneLine(e3);
                    bool had = false; if (!OnUi(() => { var r = S.AppRules.FirstOrDefault(x => x.Process == key); had = r != null; if (had) RemoveRule(r); })) return "error busy";
                    return had ? Ok(new Dictionary<string, object> { { "removed", key } }) : "error no rule for " + key;
                }
                if (arg != "apply") return "error use rules apply, rules list, rules add <program> <monitor> [place] or rules remove <program>";
                LayoutPlan plan = null; if (!OnUi(() => plan = ApplyRulesNow())) return "error busy";
                if (plan == null) return "error " + (LastRuleResult ?? "couldn't list windows");
                return Ok(new Dictionary<string, object> { { "moved", plan.Moved }, { "skipped", plan.Skipped.Count }, { "alreadyThere", plan.AlreadyThere } });
            }
            if (cmd == "profile")
            {
                string err = null, active = null;
                if (arg == "apply") { if (!OnUi(() => { err = ApplyProfileNow(parts.Length > 2 ? rest : null); active = Engine.ActiveName; })) return "error busy"; return err != null && active == null ? "error " + Family.OneLine(err) : Ok(new Dictionary<string, object> { { "active", active }, { "problems", err } }); }
                if (arg == "restore" || arg == "stop") { bool was = false; if (!OnUi(() => { was = Engine.ActiveGame != null; err = RestoreProfileNow(); })) return "error busy"; return Ok(new Dictionary<string, object> { { "restored", was }, { "problems", err } }); }
                return "error use profile apply [<game>] or profile restore";
            }
            if (cmd == "layout")
            {
                if (arg == "save") { int n = 0; if (!OnUi(() => n = SaveLayout(rest).Windows.Count)) return "error busy"; return Ok(new Dictionary<string, object> { { "saved", n }, { "name", rest.Length > 0 ? rest : null } }); }
                if (arg == "list") { List<object> l = null; if (!OnUi(() => l = LayoutChoices().Select(x => (object)new Dictionary<string, object> { { "name", x.Name }, { "label", LayoutChoiceText(x) }, { "windows", x.Windows.Count }, { "thisSetup", x.Setup == SetupKey } }).ToList())) return "error busy"; return Ok(new Dictionary<string, object> { { "layouts", l } }); }
                if (arg == "restore")
                {
                    LayoutPlan plan = null; string err = null; int moved = 0;
                    if (!OnUi(() =>
                    {
                        var l = rest.Length > 0 ? Layouts.Named(rest) : Layouts.Auto(SetupKey);
                        if (l == null) { err = rest.Length > 0 ? "no layout called \"" + rest + "\"" : "no saved layout for this monitor setup yet"; return; }
                        plan = RestoreLayout(l, false); moved = plan == null ? 0 : plan.Moved;
                    })) return "error busy";
                    if (err != null) return "error " + err;
                    return Ok(new Dictionary<string, object> { { "moved", Math.Max(0, moved) }, { "skipped", plan.Skipped.Count }, { "alreadyThere", plan.AlreadyThere }, { "notOpen", plan.NotOpen } });
                }
                return "error use layout save [<name>], layout list or layout restore [<name>]";
            }
            if (cmd == "temp" || cmd == "temperature")
            {
                // 1.2: temp <monitor|all> <warm|neutral|cool|kelvin>  /  temp (each monitor's now)
                if (arg == "") { List<object> l = null; if (!OnUi(() => l = Mons.Select(m => (object)MonRef(m, "kelvin", TempFor(m))).ToList())) return "error busy"; return Ok(new Dictionary<string, object> { { "temp", l } }); }
                if (parts.Length < 3) return "error use temp <monitor|all> <warm|neutral|cool|3000-9300>";
                var k = ColourTemp.Parse(parts[parts.Length - 1]); if (k == 0) return "error use warm, neutral, cool or 3000-9300 (kelvin)";
                var sel = string.Join(" ", parts.Skip(1).Take(parts.Length - 2)); string err = null; var set = new List<object>();
                if (!OnUi(() =>
                {
                    var targets = sel.ToLowerInvariant() == "all" ? Mons.ToList() : new List<Monitor>();
                    if (targets.Count == 0) { var m = FindMonitor(sel); if (m == null) { err = "no monitor \"" + sel + "\""; return; } targets.Add(m.CloneOf ?? m); }
                    foreach (var m in targets) { SetTemp(m, k); set.Add(MonRef(m, "kelvin", k)); }
                })) return "error busy";
                if (err != null) return "error " + err;
                return Ok(new Dictionary<string, object> { { "set", set } });
            }
            if (cmd == "tempsun")
            {
                // 1.5: tempsun on|off / tempsun - colour temperature follows the sun
                // 1.6: tempsun evening <monitor> <3000-6500|shared> - a monitor's own evening colour (shared = the one for every monitor)
                if (arg == "evening")
                {
                    if (parts.Length != 4) return "error use tempsun evening <monitor> <3000-6500|shared>";
                    var v = parts[3].ToLowerInvariant(); int ek = 0;
                    if (v != "shared" && (!int.TryParse(v.TrimEnd('k'), out ek) || ek < ColourTemp.Min || ek > ColourTemp.Neutral)) return "error evening colour is 3000-6500 K, or \"shared\"";
                    string eerr = null; object one = null;
                    if (!OnUi(() =>
                    {
                        var m = FindMonitor(parts[2]); if (m == null) { eerr = "no monitor \"" + parts[2] + "\""; return; }
                        m = m.CloneOf ?? m; SetEvening(m, ek); RefreshViews();
                        var r = MonRef(m, "eveningKelvin", EveningFor(m)); r["own"] = OwnEvening(m); one = r;
                    })) return "error busy";
                    if (eerr != null) return "error " + eerr;
                    return Ok(new Dictionary<string, object> { { "set", one }, { "sharedKelvin", S.TempEvening } });
                }
                if (arg != "" && arg != "on" && arg != "off") return "error use tempsun on|off | tempsun evening <monitor> <kelvin|shared>";
                string err = null; bool on = false, active = false; string text = null; List<object> l = null;
                if (!OnUi(() =>
                {
                    if (arg == "on" && SunPlace == null) { err = "set a city or \"lat, long\" first (Brightness page)"; return; }
                    if (arg != "") SetTempFollowsSun(arg == "on");
                    on = S.TempFollowsSun; active = SunTempActive; text = SunTempText(); l = Mons.Select(m => (object)MonRef(m, "kelvin", TempFor(m))).ToList();
                })) return "error busy";
                if (err != null) return "error " + err;
                return Ok(new Dictionary<string, object> { { "tempSun", on }, { "active", active }, { "eveningKelvin", S.TempEvening }, { "text", text }, { "temp", l } });
            }
            if (cmd == "night")
            {
                bool? on = arg == "on" ? true : arg == "off" ? false : arg == "" ? (bool?)null : null;
                if (arg != "" && on == null) return "error use night on or night off";
                bool now = false; if (!OnUi(() => { if (on == null) ToggleNight(); else SetNight(on.Value); now = NightWanted; })) return "error busy";
                return Ok(new Dictionary<string, object> { { "night", now } });
            }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Display" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; var id = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : ""; if (!OnUi(() => err = Invoke(id))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, object, Dictionary<string, object>> it = (id, label, chk) => { var d = new Dictionary<string, object> { { "id", id }, { "label", label } }; if (chk != null) d["checked"] = chk; return d; };
            var sep = new Dictionary<string, object> { { "id", "-" } };
            var rest = it("layout-restore", "Put windows back", null); if (Layouts.Auto(SetupKey) == null) rest["enabled"] = false;
            var prof = it("profile-restore", Engine.ActiveGame != null ? "Stop the " + Engine.ActiveName + " profile" : "Stop the game profile", null); if (Engine.ActiveGame == null) prof["enabled"] = false;
            var l = new List<object> { it("flyout", "Brightness...", null), it("up", "Brighter", null), it("down", "Dimmer", null) };
            foreach (var p in S.Presets) l.Add(it("preset-" + p.Id, "Preset: " + p.Name, p.Id == S.LastPreset));
            var auto = it("auto", "Follow the sun", S.AutoBrightness); if (SunPlace == null && !S.AutoBrightness) auto["enabled"] = false; l.Add(auto);
            l.Add(sep); l.Add(it("night", "Night mode", NightWanted)); l.Add(it("only", "Only this screen", OnlyOn));
            int allTemp = Mons.Count == 0 ? ColourTemp.Neutral : Mons.All(m => TempFor(m) == TempFor(Mons[0])) ? TempFor(Mons[0]) : -1;
            l.Add(it("temp-warm", "Colour: warm", allTemp == ColourTemp.Warm)); l.Add(it("temp-neutral", "Colour: neutral", allTemp == ColourTemp.Neutral)); l.Add(it("temp-cool", "Colour: cool", allTemp == ColourTemp.Cool));
            var ts = it("tempsun", "Colour follows the sun", S.TempFollowsSun); if (SunPlace == null && !S.TempFollowsSun) ts["enabled"] = false; l.Add(ts);   // 1.5
            l.Add(sep);
            l.Add(it("layout-save", "Save window layout", null)); l.Add(rest);
            foreach (var n in Layouts.Data.Named.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)) l.Add(it("layout:" + n.Name, "Restore layout: " + n.Name, null));
            l.Add(prof); l.Add(it("settings", "Settings", null));
            return l;
        }
        // Hub's tray menu, Hub's wheel ("wheel-up" / "wheel-down": half a step per notch, at once - like scrolling over Display's own icon)
        public string Invoke(string id)
        {
            id = (id ?? "").Trim();
            if (id.StartsWith("preset-")) { var p = id == "preset-next" ? Presets.Next(S.Presets, S.LastPreset) : Presets.Find(S.Presets, id.Substring(7)); if (p == null) return "no such preset"; ApplyPreset(p, null, null); return null; }
            if (id.StartsWith("layout:")) { var l = Layouts.Named(id.Substring(7)); if (l == null) return "no layout called \"" + id.Substring(7) + "\""; RestoreLayout(l, false); return null; }
            switch (id)
            {
                case "flyout": OpenFlyout(); return null;
                case "up": Nudge(S.Step); return null;
                case "down": Nudge(-S.Step); return null;
                case "wheel-up": Nudge(WheelStep, false); return null;
                case "wheel-down": Nudge(-WheelStep, false); return null;
                case "auto": if (SunPlace == null && !S.AutoBrightness) return "set a city first"; SetAuto(!S.AutoBrightness); return null;
                case "night": ToggleNight(); return null;
                case "only": ToggleOnly(null); return null;
                case "screens-back": if (OnlyOn) OnlyOff(); return null;
                case "temp-warm": case "temp-neutral": case "temp-cool": foreach (var m in Mons.ToList()) SetTemp(m, ColourTemp.Parse(id.Substring(5))); return null;
                case "tempsun": if (SunPlace == null && !S.TempFollowsSun) return "set a city first"; SetTempFollowsSun(!S.TempFollowsSun); return null;   // 1.5
                case "layout-save": SaveLayout(null); return null;
                case "layout-restore": return RestoreAuto(false) == null ? "no saved layout for this monitor setup yet" : null;
                case "rules-apply": return ApplyRulesNow() == null ? LastRuleResult : null;
                case "profile-restore": return Engine.ActiveGame == null ? "no game profile is on" : RestoreProfileNow();
                case "settings": OpenMain(null); return null;
            }
            return "unknown item";
        }

        // ---- status.json: monitors and settings only. Never a window title (layouts only ever hold title hashes, and aren't in here);
        // per-app rules only as a count (they name programs).
        public string StatusJson()
        {
            var mons = Physical.Select(m => (object)new Dictionary<string, object> {
                { "index", m.Index }, { "id", m.Id }, { "name", m.Short }, { "connection", m.Connection }, { "primary", m.Primary },
                { "width", m.Mode.Width }, { "height", m.Mode.Height }, { "refresh", m.Mode.Hz }, { "hdr", m.HdrOn }, { "hdrSupported", m.HdrSupported },
                { "brightness", m.CanBrightness ? m.Brightness : -1 }, { "brightnessVia", m.Via }, { "brightnessSupported", m.CanBrightness },
                { "night", NightWanted && !S.NightSkip.Contains((m.CloneOf ?? m).Id) && Journal.Current.Gamma != null && Journal.Current.Gamma.ContainsKey((m.CloneOf ?? m).Id) }, { "colourTemp", TempFor(m.CloneOf ?? m) },
                { "cloneOf", m.CloneOf == null ? null : (object)m.CloneOf.Index },
                { "contrastSupported", m.CanContrast }, { "volume", m.CanVolume ? m.Volume : -1 }, { "volumeSupported", m.CanVolume },
                { "inputSupported", m.CanInput }, { "input", m.CanInput && m.Input > 0 ? Vcp.InputName(m.Input) : null },
                { "inputs", Vcp.Inputs(m.Vcp).Select(i => i.Value).ToList() }, { "colourPresetSupported", m.CanColorPreset },
                { "sharpness", m.CanSharpness ? m.Sharpness : -1 }, { "sharpnessSupported", m.CanSharpness }, { "pictureMode", m.CanPictureMode && m.PictureMode >= 0 ? Vcp.PictureModeName(m.PictureMode) : null },
                { "pictureModes", Vcp.PictureModes(m.Vcp).Select(i => i.Value).ToList() }, { "makerCodes", Vcp.MakerCodes(m.Vcp) },   // 1.7
                { "iccProfile", m.CloneOf == null ? IccFor(m) : null }, { "sdrNits", m.CloneOf == null ? SdrFor(m) : -1 },   // 1.4
                { "sunLevel", S.AutoBrightness && m.CanBrightness ? LevelFor(m) : -1 }, { "sunCurve", MonitorCurves.Text(CurveFor(m)) },   // 1.5
                { "eveningKelvin", EveningFor(m.CloneOf ?? m) }, { "eveningOwn", S.TempEveningOwn.ContainsKey((m.CloneOf ?? m).Id) } }).ToList();   // 1.6
            return Family.Json(new Dictionary<string, object> {
                { "app", "Display" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "monitors", mons }, { "profileActive", Engine.ActiveName }, { "game", Games.CurrentName }, { "profilesOn", S.ProfilesOn }, { "profileCount", S.Profiles.Count },
                { "testRunning", Engine.TrialRunning }, { "autoLayouts", S.AutoLayouts }, { "layoutKnown", Layouts.Auto(SetupKey) != null }, { "layoutSetups", Layouts.Data.Auto.Count },
                { "namedLayouts", Layouts.Data.Named.Select(l => l.Name).ToList() },
                { "night", new Dictionary<string, object> { { "on", NightWanted }, { "scheduled", S.NightScheduled }, { "from", S.NightFrom }, { "to", S.NightTo }, { "kelvin", S.NightKelvin } } },
                { "onlyThisScreen", OnlyKeep == null ? null : (object)Mons.Where(m => m.Id == OnlyKeep).Select(m => m.Index).FirstOrDefault() },
                { "fadeMs", S.FadeMs }, { "wheelStep", WheelStep }, { "osd", S.Osd },
                { "presets", S.Presets.Select(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name } }).ToList() }, { "lastPreset", S.LastPreset },
                { "auto", new Dictionary<string, object> { { "on", S.AutoBrightness }, { "placeSet", SunPlace != null }, { "level", S.AutoBrightness ? AutoLevelNow : -1 }, { "dayLevel", S.DayLevel }, { "nightLevel", S.NightLevel },
                    { "pausedForGame", AutoPausedForGame }, { "heldUntil", AutoHoldUntil.HasValue ? Family.Time(AutoHoldUntil.Value) : null },
                    { "source", S.AutoBrightness ? AutoSource : null }, { "sensorOn", S.AmbientOn }, { "sensor", SensorHere }, { "lux", LuxNow < 0 ? -1 : (int)Math.Round(LuxNow) } } },   // 1.5
                { "tempSun", new Dictionary<string, object> { { "on", S.TempFollowsSun }, { "active", SunTempActive }, { "eveningKelvin", S.TempEvening }, { "pausedForGame", SunTempPausedForGame } } },   // 1.5
                { "tintFadeS", S.TintFadeSec },   // 1.5
                { "appRules", S.AppRules.Count(r => r.On) },
                { "hotkeys", Keys }, { "hotkeysTaken", new List<string>(TakenKeys) }, { "trayHosted", hostedByHub }, { "look", Look.IsLight ? "light" : "dark" },
                { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        DispatcherTimer statusSoon;
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            var key = string.Join(",", Physical.Select(m => m.Id + m.Mode + m.HdrOn + m.Brightness + m.CanBrightness + m.Short + m.Volume + m.Input)) + "|" + Engine.ActiveGame + Games.Current + S.ProfilesOn + S.Profiles.Count + Engine.TrialRunning + S.AutoLayouts + Layouts.Data.Auto.Count + Layouts.Data.Named.Count
                + NightWanted + S.NightScheduled + S.NightFrom + S.NightTo + S.NightKelvin + (Journal.Current.Gamma == null ? 0 : Journal.Current.Gamma.Count) + OnlyKeep + string.Join(",", Keys.Values) + string.Join(",", TakenKeys) + hostedByHub + Look.IsLight + exiting
                + S.FadeMs + S.Step + string.Join(",", S.Presets.Select(p => p.Name)) + S.LastPreset + S.AutoBrightness + S.SunPlace + S.DayLevel + S.NightLevel + AutoPausedForGame + AutoHoldUntil + S.AppRules.Count(r => r.On) + S.Osd + string.Join(",", Mons.Select(m => TempFor(m)))
                + S.TempFollowsSun + S.TempEvening + SunTempPausedForGame + S.TintFadeSec + S.AmbientOn + (int)Math.Round(LuxNow) + string.Join(",", S.SunCurves.Select(kv => kv.Key + MonitorCurves.Text(kv.Value)))   // 1.5
                + string.Join(",", S.TempEveningOwn.Select(kv => kv.Key + kv.Value))   // 1.6
                + string.Join(",", Physical.Select(m => m.Sharpness + ":" + m.PictureMode));   // 1.7
            if (!force && key == lastStatus) return; lastStatus = key;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            statusSoon.Stop(); statusSoon.Start();
        }
        public void WriteStatusNow() { Family.WriteStatus(StatusJson()); }

        // ================================================================ updates
        GhRelease pending;
        public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking GitHub for a newer Hallow Display...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach GitHub - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Display v" + Updater.Show(r.Version) + " is available."; if (!manual) Balloon("Hallow Display", UpdateText + " Open it to update."); }
                    if (main != null) main.Refresh();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (!Ask.Confirm(owner, "Update Hallow Display", "Install Hallow Display v" + Updater.Show(pending.Version) + " now?\n\nIt downloads from GitHub, checks the file, and reopens by itself. Your settings, profiles and layouts are kept, and any display change it made is put back first.", "Install now", "Not now", AskTone.Plain)) return;
            PutEverythingBack();
            var r = pending; UpdateText = "Updating...";
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Display reopens by itself."; if (main != null) main.Refresh(); })); }) { IsBackground = true }.Start();
        }

        // game profile, test, night tint, standby: all back to how they were (quit, update, tests)
        public void PutEverythingBack()
        {
            try { if (confirm != null) { confirm.Decided = null; confirm.Close(); confirm = null; } } catch { }
            try { if (Engine.TrialRunning) Engine.RevertTrial(); } catch { }
            try { if (Engine.ActiveGame != null) Engine.Restore(); } catch { }
            try { NightOff(); } catch { }
            try { OnlyOff(); } catch { }
            FlushControls(1500);
        }
        public void Quit()
        {
            if (exiting) return; exiting = true;
            PutEverythingBack();
            try { WriteStatusNow(); } catch { }
            Family.Stopping = true;
            if (rulesTimer != null) rulesTimer.Stop();
            if (ambientTimer != null) ambientTimer.Stop();
            if (pump != null) pump.Dispose();
            if (hotkeys != null) hotkeys.Dispose();
            if (wheel != null) wheel.Dispose();
            if (events != null) events.Dispose();
            var rd = Hw as IDisposable; if (rd != null) try { rd.Dispose(); } catch { }
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            foreach (Window w in Application.Current.Windows.Cast<Window>().ToList()) try { w.Close(); } catch { }
            Application.Current.Shutdown();
        }
        // tests: stop the background bits without touching the WPF application
        public void StopForTests() { exiting = true; Family.Stopping = true; if (rulesTimer != null) rulesTimer.Stop(); if (fadeTimer != null) fadeTimer.Stop(); if (ambientTimer != null) ambientTimer.Stop(); StopTints(); if (pump != null) pump.Dispose(); if (hotkeys != null) hotkeys.Dispose(); }
        // --snap and tests: monitors and brightness support from the fake hardware, without tray, pipe, timers or hotkeys
        public void PrepareSnap() { Mons = Enumerate(); ProbeAll(false, true); SetupKey = global::HallowDisplay.Layouts.Key(Mons); }
    }
}
