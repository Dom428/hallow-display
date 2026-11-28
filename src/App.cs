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
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace HallowDisplay
{
    public static class Program
    {
        public const string Version = "1.0";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2: real pixels everywhere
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

    public class Controller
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

        public Controller(bool snap) : this(snap, null, null, null) { }
        // tests hand in their own fakes; otherwise: fakes in test mode and --snap, the real thing otherwise
        public Controller(bool snap, IDisplayHardware hw, IWindowSystem wins, IProcessSource procs)
        {
            SnapMode = snap;
            S = snap ? new DisplaySettings() : DisplaySettings.Load(); S.Fix();
            bool fake = snap || Paths.TestMode;
            Hw = hw ?? (fake ? (IDisplayHardware)FakeDisplay.Three() : new RealDisplay());
            Wins = wins ?? (fake ? (IWindowSystem)SampleWindows() : new RealWindows());
            Games = new GameWatcher(procs ?? (fake ? (IProcessSource)new FakeProcesses() : new RealProcesses()));
            Games.Extra = () => S.ExtraGames.Concat(S.Profiles.Keys);
            if (!fake) Games.FindRoots();
            var rw = Wins as RealWindows; if (rw != null) rw.IsGamePid = pid => pid != 0 && pid == Games.CurrentPid;
            Caps = new CapsCache(snap ? null : Paths.Caps);
            Journal = new JournalStore(snap ? Path.Combine(Path.GetTempPath(), "HallowDisplaySnapNeverWritten.json") : Paths.Journal);
            Layouts = new LayoutStore(snap ? null : Paths.Layouts);
            Engine = new ProfileEngine(Hw, Journal, () => Mons);
            Engine.BrightnessWritten = (m, v) => { if (pump != null) pump.Known("b:" + m.Id, v); };
        }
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
            var night = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; night.Tick += (s, e) => ApplyNight(NightWanted); night.Start();   // re-laid every 30 s: Windows resets ramps on sleep, UAC prompts and some driver events
            var snapT = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; snapT.Tick += (s, e) => AutoSnapshot(); snapT.Start();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            if (!Paths.TestMode) { var host = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; host.Tick += (s, e) => CheckTrayHost(); host.Start(); CheckTrayHost(); }
            ProbeAll(false, false);
            ApplyNight(false);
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
            foreach (var m in list)
            {
                var old = Mons.FirstOrDefault(o => o.Id == m.Id);
                if (old == null || !old.Probed) continue;
                m.Via = old.Via; m.CanBrightness = old.CanBrightness; m.CanContrast = old.CanContrast; m.CanPower = old.CanPower;
                m.NoBrightnessReason = old.NoBrightnessReason; m.Brightness = old.Brightness; m.Contrast = old.Contrast; m.Probed = true;
                if (old.Native != null && m.Native == null) m.Native = old.Native;
            }
            MonitorNames.Apply(list, S.MonitorNames);
            pumpView = list.ToArray();
            return list;
        }
        public void Rename(Monitor m, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) S.MonitorNames.Remove(m.Id); else S.MonitorNames[m.Id] = name.Trim();
            S.Save(); MonitorNames.Apply(Mons, S.MonitorNames); RefreshViews(); WriteStatus(false);
        }
        // brightness support - DDC/CI can take a second or two per monitor, so it's done off the UI thread (sync = tests / recovery)
        public void ProbeAll(bool fresh, bool sync)
        {
            var todo = Mons.Where(m => fresh || !m.Probed).ToList(); if (todo.Count == 0) return;
            Action work = () =>
            {
                foreach (var m in todo) { try { Hw.ProbeControls(m, Caps, fresh); } catch { m.Probed = true; m.NoBrightnessReason = "Couldn't ask it."; } if (m.CanBrightness && pump != null) pump.Known("b:" + m.Id, m.Brightness); }
            };
            if (sync || !Hw.Real) { work(); RefreshViews(); WriteStatus(false); return; }
            new Thread(() => { work(); ui.BeginInvoke(new Action(() => { RefreshViews(); WriteStatus(false); })); }) { IsBackground = true, Name = "ddc probe" }.Start();
        }
        public void CheckAgain(Monitor m) { Caps.Forget(m.Id); m.Probed = false; m.NoBrightnessReason = "Asking the monitor..."; RefreshViews(); ProbeAll(false, false); }

        bool WriteControl(string key, int v)
        {
            var id = key.Substring(2); var m = pumpView.FirstOrDefault(x => x.Id == id); if (m == null) return false;
            return key.StartsWith("b:") ? Hw.WriteBrightness(m, v) : Hw.WriteContrast(m, v);
        }
        public void SetBrightness(Monitor m, int v)
        {
            if (m == null || !m.CanBrightness) return;
            v = Math.Max(0, Math.Min(100, v)); m.Brightness = v; if (pump != null) pump.Request("b:" + m.Id, v); WriteStatus(false);
        }
        public void SetContrast(Monitor m, int v) { if (m == null || !m.CanContrast) return; v = Math.Max(0, Math.Min(100, v)); m.Contrast = v; if (pump != null) pump.Request("c:" + m.Id, v); }
        public void SetAll(int v) { foreach (var m in Mons.Where(x => x.CanBrightness)) SetBrightness(m, v); }
        public int AllLevel { get { var l = Mons.Where(m => m.CanBrightness && m.Brightness >= 0).ToList(); return l.Count == 0 ? -1 : (int)Math.Round(l.Average(m => m.Brightness)); } }
        public void Nudge(int delta)
        {
            var l = Mons.Where(m => m.CanBrightness).ToList(); if (l.Count == 0) { Flash("triangle-exclamation", "No monitor here lets Hallow Display change its brightness.", 3); return; }
            foreach (var m in l) SetBrightness(m, (m.Brightness < 0 ? 50 : m.Brightness) + delta);
            if (flyout != null && flyout.IsVisible) flyout.Refresh(); else Flash("sun", "Brightness " + AllLevel + "%", 1.2);
            if (main != null && main.IsVisible) main.RefreshValues();
        }
        public bool FlushControls(int ms) { if (pump == null) return true; pump.Flush(ms); return pump.Idle; }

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
                var r = Engine.Apply(p);
                LastProfileResult = p.Name + " display profile: " + r.Summary;
                Flash("gamepad", LastProfileResult, 4); ApplyNight(true);
            }
            if (key == null && pendingAutoRestore) { pendingAutoRestore = false; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; t.Tick += (s, e) => { t.Stop(); RestoreAuto(true); }; t.Start(); }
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
            var r = Engine.Apply(p); LastProfileResult = p.Name + " display profile: " + r.Summary;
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

        // ================================================================ night mode
        public bool NightWanted { get { return !nightPaused && (S.NightOn || (S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo))); } }
        public void ToggleNight()
        {
            if (NightWanted) { S.NightOn = false; if (S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo)) nightPaused = true; }
            else { nightPaused = false; S.NightOn = true; }
            S.Save(); ApplyNight(false); RefreshViews(); WriteStatus(false);
        }
        public void SetNight(bool on) { if (on != NightWanted) ToggleNight(); }
        public void ApplyNight(bool force)
        {
            if (nightPaused && !(S.NightScheduled && NightMath.InWindow(Now(), S.NightFrom, S.NightTo))) nightPaused = false;   // the scheduled night ended
            var want = NightWanted; var j = Journal.Current; bool changed = false;
            foreach (var m in Mons)
            {
                bool mw = want && !S.NightSkip.Contains(m.Id);
                bool has = j.Gamma != null && j.Gamma.ContainsKey(m.Id);
                if (mw && (!has || force))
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
                    var mm = m;
                    var got = NightMath.Apply(r => Hw.SetGamma(mm, r), S.NightKelvin, orig);
                    NightStrength[m.Id] = got;
                    if (got == 0) { j.Gamma.Remove(m.Id); Journal.Save(); }
                    changed = true;
                }
                else if (!mw && has)
                {
                    var orig = JournalStore.Unpack(j.Gamma[m.Id]);
                    try { Hw.SetGamma(m, orig ?? NightMath.Identity()); } catch { }
                    j.Gamma.Remove(m.Id); Journal.Save(); NightStrength.Remove(m.Id); changed = true;
                }
            }
            if (changed) { RefreshViews(); WriteStatus(false); }
        }
        public void NightOff() { var was = S.NightOn; var sched = S.NightScheduled; S.NightOn = false; S.NightScheduled = false; ApplyNight(false); S.NightOn = was; S.NightScheduled = sched; }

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
        void OnHotkey(string action)
        {
            switch (action)
            {
                case "up": Nudge(S.Step); break;
                case "down": Nudge(-S.Step); break;
                case "night": ToggleNight(); Flash("moon", NightWanted ? "Night mode on" : "Night mode off", 1.5); break;
                case "only": ToggleOnly(null); break;
                case "layout": RestoreAuto(false); Flash("window-restore", LastLayoutResult, 3); break;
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
            wheel = new TrayWheel(tray, d => Nudge(d > 0 ? Math.Max(1, S.Step / 2) : -Math.Max(1, S.Step / 2)), () => S.WheelOnIcon && !hostedByHub && !GameWatcher.FullscreenOn);
        }
        void FillTrayMenu()
        {
            trayMenu.Items.Clear();
            Func<string, Action, WF.ToolStripMenuItem> add = (text, a) => { var it = new WF.ToolStripMenuItem(text); it.Click += (s, e) => ui.BeginInvoke(a, DispatcherPriority.Background); trayMenu.Items.Add(it); return it; };
            var open = add("Open Hallow Display", () => OpenMain(null)); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            add("Brightness...", OpenFlyout);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            var night = add("Night mode", ToggleNight); night.Checked = NightWanted;
            var only = add("Only this screen", () => ToggleOnly(null)); only.Checked = OnlyOn;
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Save window layout", () => { SaveLayout(null); Flash("floppy-disk", LastLayoutResult, 2.5); });
            var rest = add("Put windows back", () => { RestoreAuto(false); Flash("window-restore", LastLayoutResult, 3); }); rest.Enabled = Layouts.Auto(SetupKey) != null;
            if (Layouts.Data.Named.Count > 0)
            {
                var named = new WF.ToolStripMenuItem("Named layouts");
                foreach (var l in Layouts.Data.Named) { var ll = l; var it = new WF.ToolStripMenuItem(l.Name); it.Click += (s, e) => ui.BeginInvoke(new Action(() => { RestoreLayout(ll, false); Flash("window-restore", LastLayoutResult, 3); })); named.DropDownItems.Add(it); }
                trayMenu.Items.Add(named);
            }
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
            int n; if (int.TryParse(sel, out n)) return Mons.FirstOrDefault(m => m.Index == n);
            return Mons.FirstOrDefault(m => string.Equals(m.Id, sel, StringComparison.OrdinalIgnoreCase))
                ?? Mons.FirstOrDefault(m => m.Short.IndexOf(sel, StringComparison.OrdinalIgnoreCase) >= 0)
                ?? Mons.FirstOrDefault(m => (m.Name ?? "").IndexOf(sel, StringComparison.OrdinalIgnoreCase) >= 0);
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
                if (arg == "flyout" || arg == "brightness") return OnUi(OpenFlyout) ? "ok" : "error busy";
                var page = new[] { "monitors", "games", "layouts", "night", "settings" }.Contains(arg) ? arg : null;
                return OnUi(() => OpenMain(page)) ? "ok" : "error busy";
            }
            if (cmd == "brightness")
            {
                // brightness <monitor|all> <0-100>   (also "brightness <0-100>" = all)
                string sel = arg, val = parts.Length > 2 ? parts[parts.Length - 1] : null;
                if (parts.Length == 2) { sel = "all"; val = parts[1]; }
                else if (parts.Length > 3) sel = string.Join(" ", parts.Skip(1).Take(parts.Length - 2));
                int v; if (val == null || !int.TryParse(val.TrimEnd('%'), out v) || v < 0 || v > 100) return "error use brightness <monitor|all> <0-100>";
                string err = null; var set = new List<object>(); var skipped = new List<object>();
                if (!OnUi(() =>
                {
                    var targets = sel.ToLowerInvariant() == "all" ? Mons.ToList() : new List<Monitor>();
                    if (targets.Count == 0) { var m = FindMonitor(sel); if (m == null) { err = "no monitor \"" + sel + "\" - use a number (1 = first), its id or part of its name"; return; } targets.Add(m); }
                    foreach (var m in targets)
                    {
                        if (m.CanBrightness) { SetBrightness(m, v); set.Add(new Dictionary<string, object> { { "monitor", m.Index }, { "brightness", v } }); }
                        else skipped.Add(new Dictionary<string, object> { { "monitor", m.Index }, { "reason", m.Probed ? "no brightness control" : "still checking" } });
                    }
                    if (flyout != null && flyout.IsVisible) flyout.Refresh();
                })) return "error busy";
                if (err != null) return "error " + err;
                return Ok(new Dictionary<string, object> { { "set", set }, { "skipped", skipped } });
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
                return "error use layout save [<name>] or layout restore [<name>]";
            }
            if (cmd == "night")
            {
                bool? on = arg == "on" ? true : arg == "off" ? false : arg == "" ? (bool?)null : null;
                if (arg != "" && on == null) return "error use night on or night off";
                bool now = false; if (!OnUi(() => { if (on == null) ToggleNight(); else SetNight(on.Value); now = NightWanted; })) return "error busy";
                return Ok(new Dictionary<string, object> { { "night", now } });
            }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Display" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; var id = parts.Length > 1 ? parts[1] : ""; if (!OnUi(() => err = Invoke(id))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, object, Dictionary<string, object>> it = (id, label, chk) => { var d = new Dictionary<string, object> { { "id", id }, { "label", label } }; if (chk != null) d["checked"] = chk; return d; };
            var rest = it("layout-restore", "Put windows back", null); if (Layouts.Auto(SetupKey) == null) rest["enabled"] = false;
            var prof = it("profile-restore", Engine.ActiveGame != null ? "Stop the " + Engine.ActiveName + " profile" : "Stop the game profile", null); if (Engine.ActiveGame == null) prof["enabled"] = false;
            return new List<object> {
                it("flyout", "Brightness...", null), it("up", "Brighter", null), it("down", "Dimmer", null), new Dictionary<string, object> { { "id", "-" } },
                it("night", "Night mode", NightWanted), it("only", "Only this screen", OnlyOn), new Dictionary<string, object> { { "id", "-" } },
                it("layout-save", "Save window layout", null), rest, prof, it("settings", "Settings", null) };
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "flyout": OpenFlyout(); return null;
                case "up": Nudge(S.Step); return null;
                case "down": Nudge(-S.Step); return null;
                case "night": ToggleNight(); return null;
                case "only": ToggleOnly(null); return null;
                case "layout-save": SaveLayout(null); return null;
                case "layout-restore": return RestoreAuto(false) == null ? "no saved layout for this monitor setup yet" : null;
                case "profile-restore": return Engine.ActiveGame == null ? "no game profile is on" : RestoreProfileNow();
                case "settings": OpenMain(null); return null;
            }
            return "unknown item";
        }

        // ---- status.json: monitors and settings only. Never a window title (layouts only ever hold title hashes, and aren't in here).
        public string StatusJson()
        {
            var mons = Mons.Select(m => (object)new Dictionary<string, object> {
                { "index", m.Index }, { "id", m.Id }, { "name", m.Short }, { "connection", m.Connection }, { "primary", m.Primary },
                { "width", m.Mode.Width }, { "height", m.Mode.Height }, { "refresh", m.Mode.Hz }, { "hdr", m.HdrOn }, { "hdrSupported", m.HdrSupported },
                { "brightness", m.CanBrightness ? m.Brightness : -1 }, { "brightnessVia", m.Via }, { "brightnessSupported", m.CanBrightness },
                { "night", Journal.Current.Gamma != null && Journal.Current.Gamma.ContainsKey(m.Id) } }).ToList();
            return Family.Json(new Dictionary<string, object> {
                { "app", "Display" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "monitors", mons }, { "profileActive", Engine.ActiveName }, { "game", Games.CurrentName }, { "profilesOn", S.ProfilesOn }, { "profileCount", S.Profiles.Count },
                { "testRunning", Engine.TrialRunning }, { "autoLayouts", S.AutoLayouts }, { "layoutKnown", Layouts.Auto(SetupKey) != null }, { "layoutSetups", Layouts.Data.Auto.Count },
                { "namedLayouts", Layouts.Data.Named.Select(l => l.Name).ToList() },
                { "night", new Dictionary<string, object> { { "on", NightWanted }, { "scheduled", S.NightScheduled }, { "from", S.NightFrom }, { "to", S.NightTo }, { "kelvin", S.NightKelvin } } },
                { "onlyThisScreen", OnlyKeep == null ? null : (object)Mons.Where(m => m.Id == OnlyKeep).Select(m => m.Index).FirstOrDefault() },
                { "hotkeys", Keys }, { "hotkeysTaken", new List<string>(TakenKeys) }, { "trayHosted", hostedByHub }, { "look", Look.IsLight ? "light" : "dark" },
                { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        DispatcherTimer statusSoon;
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            var key = string.Join(",", Mons.Select(m => m.Id + m.Mode + m.HdrOn + m.Brightness + m.CanBrightness + m.Short)) + "|" + Engine.ActiveGame + Games.Current + S.ProfilesOn + S.Profiles.Count + Engine.TrialRunning + S.AutoLayouts + Layouts.Data.Auto.Count + Layouts.Data.Named.Count
                + NightWanted + S.NightScheduled + S.NightFrom + S.NightTo + S.NightKelvin + (Journal.Current.Gamma == null ? 0 : Journal.Current.Gamma.Count) + OnlyKeep + string.Join(",", Keys.Values) + string.Join(",", TakenKeys) + hostedByHub + Look.IsLight + exiting;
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
                    else { pending = r; UpdateText = "Hallow Display v" + r.Version.ToString(2) + " is available."; if (!manual) Balloon("Hallow Display", UpdateText + " Open it to update."); }
                    if (main != null) main.Refresh();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (MessageBox.Show(owner, "Install Hallow Display v" + pending.Version.ToString(2) + " now?\n\nIt downloads from GitHub, checks the file, and reopens by itself. Your settings, profiles and layouts are kept, and any display change it made is put back first.", "Update Hallow Display", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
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
        public void StopForTests() { exiting = true; Family.Stopping = true; if (pump != null) pump.Dispose(); if (hotkeys != null) hotkeys.Dispose(); }
        // --snap and tests: monitors and brightness support from the fake hardware, without tray, pipe, timers or hotkeys
        public void PrepareSnap() { Mons = Enumerate(); ProbeAll(false, true); SetupKey = global::HallowDisplay.Layouts.Key(Mons); }
    }
}
