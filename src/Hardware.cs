// Hallow Display - every hardware call goes through these interfaces:
//   IDisplayHardware  monitors, modes, HDR, brightness / contrast / power (DDC/CI or WMI) and gamma ramps
//   IWindowSystem     top-level windows: list them, put one somewhere
//   IProcessSource    running programs (for game detection)
// The real ones live in RealDisplay.cs / RealWindows.cs; the fakes below are what tests, test mode (HALLOW_DISPLAY_TESTDIR) and
// --snap use: three made-up monitors (one without DDC/CI) and made-up windows. A fake never touches anything real.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowDisplay
{
    public struct PxRect
    {
        public int X, Y, W, H;
        public PxRect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public int Right { get { return X + W; } }
        public int Bottom { get { return Y + H; } }
        public bool IsEmpty { get { return W <= 0 || H <= 0; } }
        public bool Contains(int x, int y) { return x >= X && y >= Y && x < Right && y < Bottom; }
        public PxRect Intersect(PxRect o) { int l = Math.Max(X, o.X), t = Math.Max(Y, o.Y), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom); return r > l && b > t ? new PxRect(l, t, r - l, b - t) : new PxRect(); }
        public long Area { get { return IsEmpty ? 0 : (long)W * H; } }
        public bool Same(PxRect o) { return X == o.X && Y == o.Y && W == o.W && H == o.H; }
        public override string ToString() { return X + "," + Y + " " + W + "x" + H; }
    }

    public class DisplayMode
    {
        public int Width, Height, Hz, Bpp = 32;
        public DisplayMode() { }
        public DisplayMode(int w, int h, int hz) { Width = w; Height = h; Hz = hz; }
        public bool Same(DisplayMode o) { return o != null && o.Width == Width && o.Height == Height && o.Hz == Hz; }
        public bool SameSize(DisplayMode o) { return o != null && o.Width == Width && o.Height == Height; }
        public DisplayMode Copy() { return new DisplayMode(Width, Height, Hz) { Bpp = Bpp }; }
        public string Size { get { return Width + " x " + Height; } }
        public override string ToString() { return Width + " x " + Height + " @ " + Hz + " Hz"; }
    }

    // DISP_CHANGE_* from ChangeDisplaySettingsEx
    public static class DispChange
    {
        public const int Successful = 0, Restart = 1, Failed = -1, BadMode = -2, NotUpdated = -3, BadFlags = -4, BadParam = -5, BadDualView = -6;
        public static string Text(int r)
        {
            switch (r)
            {
                case Successful: return "OK"; case Restart: return "Windows needs a restart for that mode";
                case BadMode: return "the monitor or graphics driver doesn't support that mode"; case NotUpdated: return "Windows couldn't save the setting";
                case BadFlags: case BadParam: return "Windows rejected the request"; case BadDualView: return "not possible while the monitors are duplicated";
            }
            return "the graphics driver refused the change";
        }
    }

    public class Monitor
    {
        public int Index;            // 1 = first (primary first, then left to right)
        public string Id;            // stable across restarts: EDID maker + product + a short hash of the device path (connector)
        public string Name;          // EDID friendly name ("DELL S2721DGF"); "Built-in display" for a laptop panel
        public string Device;        // GDI name, \\.\DISPLAY1
        public string Connection;    // HDMI, DisplayPort, Built-in, ...
        public PxRect Bounds, Work;
        public bool Primary, Internal;
        public DisplayMode Mode;
        public bool HdrSupported, HdrOn;
        // brightness and friends (filled by ProbeControls; DDC answers are cached in caps.json)
        public string Via;           // "ddc" | "wmi" | null
        public bool CanBrightness, CanContrast, CanPower;
        public string NoBrightnessReason;
        public int Brightness = -1, Contrast = -1;
        public bool Probed;
        // 1.1: the monitor's own menu over DDC/CI - only what its capabilities string lists (see Vcp.cs)
        public VcpInfo Vcp;
        public bool CanVolume, CanInput, CanColorPreset;
        public int Volume = -1, VolumeMax = 100, Input = -1, ColorPreset = -1;
        public bool CanSharpness, CanPictureMode;                       // 1.7: sharpness (0x87) and picture mode (0xDC), only where listed
        public int Sharpness = -1, SharpnessMax = 100, PictureMode = -1;
        // 1.1: duplicate (clone) mode - one Windows monitor, several physical screens. The extra screens hang off the first one
        // (Clones) and get their own brightness slider; they share its picture, so modes, HDR, night tint and layouts stay with it.
        public Monitor CloneOf;
        public readonly List<Monitor> Clones = new List<Monitor>();
        public int PhysIndex;        // which physical monitor behind the Windows monitor (0 = the first)
        public object Native;        // the real hardware's handles (never used by the fakes)
        public string Label;         // what the window shows: your own name for it, or Name with "(left)" etc. when two share a name
        public string Short { get { return !string.IsNullOrEmpty(Label) ? Label : string.IsNullOrEmpty(Name) ? "Display " + Index : Name; } }
    }

    public interface IDisplayHardware
    {
        bool Real { get; }
        List<Monitor> Enumerate();                         // what's connected now: names, bounds, current mode, HDR (no DDC)
        void ProbeControls(Monitor m, CapsCache cache, bool fresh);   // brightness / contrast / power support (DDC answers cached)
        int ReadBrightness(Monitor m);                     // 0-100, -1 = unknown
        bool WriteBrightness(Monitor m, int percent);
        int ReadContrast(Monitor m);
        bool WriteContrast(Monitor m, int percent);
        bool WritePower(Monitor m, bool on);               // DDC VCP 0xD6 (on = 01, standby = 04, or 05 when that's all it lists)
        int ReadVcp(Monitor m, byte code, out int max);    // 1.1: raw current value of a listed VCP code (-1 = no answer)
        bool WriteVcp(Monitor m, byte code, int value);    // 1.1: refused unless the monitor lists the code (and, for 0x60 / 0x14, the value)
        List<DisplayMode> Modes(Monitor m);                // only the modes the monitor and driver report
        int TestMode(Monitor m, DisplayMode d);            // ChangeDisplaySettingsEx(CDS_TEST): DispChange.*
        int SetMode(Monitor m, DisplayMode d, bool persist);   // persist = written to Windows' settings (only after "Keep")
        bool SetHdr(Monitor m, bool on);
        ushort[] GetGamma(Monitor m);                      // 3 x 256 (R, G, B), null if Windows won't say
        bool SetGamma(Monitor m, ushort[] ramp);
    }

    public class WinRec
    {
        public IntPtr Handle;
        public int Pid;
        public string Process, Class;
        public string TitleHash;     // SHA-1 of the title, to tell windows of one app apart - the title itself is never stored or sent
        public PxRect Rect;          // where it is now (screen pixels)
        public PxRect Normal;        // where it goes when not minimized / maximized (screen pixels)
        public bool Minimized, Maximized, Fullscreen, Elevated, Cloaked, Own, Game, Tool;
    }

    public interface IWindowSystem
    {
        bool Real { get; }
        List<WinRec> List();
        // normal = the restored (not maximized) rectangle in screen pixels; maximize = maximize it there afterwards
        bool Place(WinRec w, PxRect normal, bool maximize, out string error);
        bool WeAreElevated { get; }
    }

    public class ProcInfo { public int Pid; public string Name, Path; }
    public interface IProcessSource { List<ProcInfo> List(); }

    // ======================================================================== fakes (tests, test mode, --snap)
    public class FakeMonitorState
    {
        public List<DisplayMode> Modes = new List<DisplayMode>();
        public bool Ddc = true, Wmi, ContrastOk = true, PowerOk = true, HdrOk;
        public string NoDdcReason;
        public int Brightness = 70, Contrast = 50;
        public bool PoweredOn = true;
        public ushort[] Gamma = NightMath.Identity();
        public double GammaLimit = 1.0;   // the warmest tint (0..1 of the requested strength) this fake "Windows" accepts
        public string Caps;               // 1.1: the made-up MCCS capabilities string (null = none)
        public Dictionary<byte, int> Vcp = new Dictionary<byte, int>();   // raw values of the other VCP codes (input, volume, colour preset)
        public int VolumeMax = 100, SharpnessMax = 10;   // 1.7: sharpness answers 0-10 like many real monitors
    }

    public class FakeDisplay : IDisplayHardware
    {
        public bool Real { get { return false; } }
        public readonly List<Monitor> Mons = new List<Monitor>();
        public readonly Dictionary<string, FakeMonitorState> State = new Dictionary<string, FakeMonitorState>();
        public readonly List<string> Log = new List<string>();     // every call that would change something, in order
        public Action<string> BeforeChange;                         // tests: look at the world right before a change
        public int WriteCount;
        public bool FailHdr, FailModes;

        // three made-up monitors: a laptop panel (WMI), a DisplayPort monitor (DDC/CI, HDR) and an HDMI TV that doesn't answer DDC/CI
        public static FakeDisplay Three()
        {
            var f = new FakeDisplay();
            f.Add(new Monitor { Id = "BOE-0A1F-7c21", Name = "Built-in display", Device = @"\\.\DISPLAY1", Connection = "Built-in", Internal = true, Primary = true,
                Bounds = new PxRect(0, 0, 2560, 1600), Work = new PxRect(0, 0, 2560, 1552), Mode = new DisplayMode(2560, 1600, 165) },
                new FakeMonitorState { Ddc = false, Wmi = true, ContrastOk = false, PowerOk = false, Brightness = 80, Modes = ModesOf(new[] { "2560x1600", "1920x1200", "1680x1050", "1280x800" }, new[] { 60, 165 }) });
            f.Add(new Monitor { Id = "DEL-41A8-93be", Name = "DELL S2721DGF", Device = @"\\.\DISPLAY2", Connection = "DisplayPort",
                Bounds = new PxRect(2560, -160, 2560, 1440), Work = new PxRect(2560, -160, 2560, 1392), Mode = new DisplayMode(2560, 1440, 165) },
                new FakeMonitorState { Ddc = true, HdrOk = true, Brightness = 65, Contrast = 75, Modes = ModesOf(new[] { "2560x1440", "1920x1080", "1600x900", "1280x720" }, new[] { 60, 120, 144, 165 }),
                    Caps = DellCaps, Vcp = new Dictionary<byte, int> { { 0x60, 0x0F }, { 0x62, 30 }, { 0x14, 0x05 }, { 0x87, 5 }, { 0xDC, 0x05 } } });
            f.Add(new Monitor { Id = "GSM-7726-0d4f", Name = "LG TV SSCR2", Device = @"\\.\DISPLAY3", Connection = "HDMI",
                Bounds = new PxRect(-1920, 200, 1920, 1080), Work = new PxRect(-1920, 200, 1920, 1032), Mode = new DisplayMode(1920, 1080, 60) },
                new FakeMonitorState { Ddc = false, NoDdcReason = "It didn't answer DDC/CI. TVs usually don't; on a monitor, turn DDC/CI on in its own menu - some docks and adapters block it.", ContrastOk = false, PowerOk = false, HdrOk = true,
                    Modes = ModesOf(new[] { "1920x1080", "1280x720" }, new[] { 50, 60 }) });
            return f;
        }
        // a made-up capabilities string in the style real monitors send (no space after "60(...)" - like the ZOWIE XL2540K)
        public const string DellCaps = "(prot(monitor)type(LCD)model(S2721DGF)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(04 05 08 0B) 16 18 1A 60(0F 11 12)62 87 AC AE B6 C6 C8 D6(01 04 05) DC(00 03 05) DF FD)mswhql(1)mccs_ver(2.1))";
        // 1.1: Three() plus a second physical monitor duplicating (clone mode) the DELL - one Windows monitor, two screens
        public static FakeDisplay WithClone()
        {
            var f = Three();
            f.AddClone("DEL-41A8-93be", new Monitor { Id = "BNQ-7F8F-21aa", Name = "ZOWIE XL LCD", Connection = "DisplayPort" },
                new FakeMonitorState { Ddc = true, Brightness = 90, Contrast = 50, Caps = "(prot(monitor)type(LCD)model(XL2540K)vcp(04 08 10 12 14(04 05 08 0B) 60(0F 11 12 13)62 D6(01 04 05))mccs_ver(2.2))",
                    Vcp = new Dictionary<byte, int> { { 0x60, 0x0F }, { 0x62, 50 }, { 0x14, 0x0B } } });
            return f;
        }
        public readonly Dictionary<string, List<Monitor>> CloneMons = new Dictionary<string, List<Monitor>>();
        public void AddClone(string parentId, Monitor m, FakeMonitorState s)
        {
            List<Monitor> l; if (!CloneMons.TryGetValue(parentId, out l)) CloneMons[parentId] = l = new List<Monitor>();
            m.PhysIndex = l.Count + 1; l.Add(m); State[m.Id] = s;
        }
        public static List<DisplayMode> ModesOf(string[] sizes, int[] hz)
        {
            var l = new List<DisplayMode>();
            foreach (var s in sizes) { var p = s.Split('x'); foreach (var h in hz) l.Add(new DisplayMode(int.Parse(p[0]), int.Parse(p[1]), h)); }
            return l;
        }
        public void Add(Monitor m, FakeMonitorState s) { m.Index = Mons.Count + 1; Mons.Add(m); State[m.Id] = s; }
        FakeMonitorState S(Monitor m) { FakeMonitorState s; if (m == null || !State.TryGetValue(m.Id, out s)) throw new InvalidOperationException("unknown fake monitor"); return s; }
        Monitor Live(Monitor m) { return Mons.First(x => x.Id == m.Id); }
        void Change(string what) { if (BeforeChange != null) BeforeChange(what); Log.Add(what); }

        public List<Monitor> Enumerate()
        {
            var list = Mons.Select(m => new Monitor { Index = m.Index, Id = m.Id, Name = m.Name, Device = m.Device, Connection = m.Connection, Bounds = m.Bounds, Work = m.Work,
                Primary = m.Primary, Internal = m.Internal, Mode = m.Mode.Copy(), HdrSupported = S(m).HdrOk, HdrOn = m.HdrOn }).ToList();
            foreach (var p in list)
            {
                List<Monitor> cl; if (!CloneMons.TryGetValue(p.Id, out cl)) continue;
                foreach (var c in cl) p.Clones.Add(new Monitor { Id = c.Id, Name = c.Name, Connection = c.Connection, Device = p.Device, Bounds = p.Bounds, Work = p.Work, Mode = p.Mode.Copy(), CloneOf = p, PhysIndex = c.PhysIndex });
            }
            return list;
        }
        public void ProbeControls(Monitor m, CapsCache cache, bool fresh)
        {
            var s = S(m);
            if (s.Wmi) { m.Via = "wmi"; m.CanBrightness = true; m.CanContrast = false; m.CanPower = false; }
            else if (s.Ddc) { m.Via = "ddc"; m.CanBrightness = true; m.CanContrast = s.ContrastOk; m.CanPower = s.PowerOk; }
            else { m.Via = null; m.CanBrightness = m.CanContrast = m.CanPower = false; m.NoBrightnessReason = s.NoDdcReason ?? "It didn't answer DDC/CI."; }
            if (cache != null && m.Via != "wmi") cache.Put(m.Id, new Caps { Ddc = s.Ddc, Brightness = s.Ddc, Contrast = s.Ddc && s.ContrastOk, Power = s.Ddc && s.PowerOk, Reason = m.NoBrightnessReason, Raw = s.Ddc ? s.Caps : null });
            m.Brightness = m.CanBrightness ? s.Brightness : -1; m.Contrast = m.CanContrast ? s.Contrast : -1; m.Probed = true;
            m.Vcp = s.Ddc ? HallowDisplay.Vcp.Parse(s.Caps) : null;
            var mm = m; int max;
            HallowDisplay.Vcp.FillExtras(m, code => { var v = ReadVcp(mm, code, out max); return v < 0 ? null : new[] { v, max }; });
        }
        public int ReadVcp(Monitor m, byte code, out int max)
        {
            var s = S(m); max = code == 0x62 ? s.VolumeMax : code == 0x87 ? s.SharpnessMax : 0xFF; int v;
            if (!s.Ddc || m.Vcp == null || !m.Vcp.Has(code)) return -1;
            return s.Vcp.TryGetValue(code, out v) ? v : -1;
        }
        public bool WriteVcp(Monitor m, byte code, int value)
        {
            var s = S(m);
            if (!s.Ddc || HallowDisplay.Vcp.WriteRefusal(HallowDisplay.Vcp.Parse(s.Caps), code, value) != null) return false;
            Change("vcp " + m.Id + " " + code.ToString("X2") + "=" + value.ToString("X2")); WriteCount++; s.Vcp[code] = value; return true;
        }
        public int ReadBrightness(Monitor m) { var s = S(m); return s.Ddc || s.Wmi ? s.Brightness : -1; }
        public bool WriteBrightness(Monitor m, int v) { var s = S(m); if (!s.Ddc && !s.Wmi) return false; Change("brightness " + m.Id + " " + v); WriteCount++; s.Brightness = v; return true; }
        public int ReadContrast(Monitor m) { var s = S(m); return s.Ddc && s.ContrastOk ? s.Contrast : -1; }
        public bool WriteContrast(Monitor m, int v) { var s = S(m); if (!s.Ddc || !s.ContrastOk) return false; Change("contrast " + m.Id + " " + v); WriteCount++; s.Contrast = v; return true; }
        public bool WritePower(Monitor m, bool on) { var s = S(m); if (!s.Ddc || !s.PowerOk) return false; Change("power " + m.Id + " " + (on ? "on" : "standby")); s.PoweredOn = on; return true; }
        public List<DisplayMode> Modes(Monitor m) { return S(m).Modes.Select(x => x.Copy()).ToList(); }
        public int TestMode(Monitor m, DisplayMode d)
        {
            Log.Add("test " + m.Id + " " + d);
            if (FailModes) return DispChange.Failed;
            return S(m).Modes.Any(x => x.Same(d)) ? DispChange.Successful : DispChange.BadMode;
        }
        public int SetMode(Monitor m, DisplayMode d, bool persist)
        {
            if (FailModes) return DispChange.Failed;
            if (!S(m).Modes.Any(x => x.Same(d))) return DispChange.BadMode;
            Change("mode " + m.Id + " " + d + (persist ? " (saved)" : ""));
            var live = Live(m); live.Mode = d.Copy(); live.Bounds = new PxRect(live.Bounds.X, live.Bounds.Y, d.Width, d.Height);
            return DispChange.Successful;
        }
        public bool SetHdr(Monitor m, bool on)
        {
            if (FailHdr || !S(m).HdrOk) return false;
            Change("hdr " + m.Id + " " + (on ? "on" : "off")); Live(m).HdrOn = on; return true;
        }
        public ushort[] GetGamma(Monitor m) { return (ushort[])S(m).Gamma.Clone(); }
        public bool SetGamma(Monitor m, ushort[] ramp)
        {
            var s = S(m);
            if (ramp == null || ramp.Length != 768) return false;
            // a stand-in for Windows' own limit: refuse ramps that pull a channel further below identity than GammaLimit allows
            if (NightMath.Deviation(ramp) > NightMath.Deviation(NightMath.Ramp(NightMath.Warmest, s.GammaLimit, null)) + 1e-6) return false;
            Change("gamma " + m.Id + (NightMath.IsIdentity(ramp) ? " identity" : " warm")); s.Gamma = (ushort[])ramp.Clone(); return true;
        }
    }

    public class FakeWindows : IWindowSystem
    {
        public bool Real { get { return false; } }
        public bool WeAreElevated { get; set; }
        public readonly List<WinRec> Wins = new List<WinRec>();
        public readonly List<string> Log = new List<string>();
        public List<WinRec> List()
        {
            return Wins.Select(w => new WinRec { Handle = w.Handle, Pid = w.Pid, Process = w.Process, Class = w.Class, TitleHash = w.TitleHash, Rect = w.Rect, Normal = w.Normal,
                Minimized = w.Minimized, Maximized = w.Maximized, Fullscreen = w.Fullscreen, Elevated = w.Elevated, Cloaked = w.Cloaked, Own = w.Own, Game = w.Game, Tool = w.Tool }).ToList();
        }
        public bool Place(WinRec w, PxRect normal, bool maximize, out string error)
        {
            error = null;
            var live = Wins.FirstOrDefault(x => x.Handle == w.Handle);
            if (live == null) { error = "gone"; return false; }
            if (live.Elevated && !WeAreElevated) { error = "access denied"; return false; }
            Log.Add("place " + live.Process + " " + normal + (maximize ? " max" : ""));
            live.Normal = normal; live.Maximized = maximize; live.Rect = normal; live.Minimized = false;
            return true;
        }
        public static WinRec Make(int h, string proc, string cls, string titleHash, PxRect r) { return new WinRec { Handle = new IntPtr(h), Pid = 1000 + h, Process = proc, Class = cls, TitleHash = titleHash, Rect = r, Normal = r }; }
    }

    public class FakeProcesses : IProcessSource
    {
        public readonly List<ProcInfo> Procs = new List<ProcInfo>();
        public List<ProcInfo> List() { return Procs.ToList(); }
    }
}

namespace HallowDisplay
{
    // names people can tell apart: your own name for a monitor wins; monitors that share an EDID name (three "ZOWIE XL LCD"s)
    // get "(left)", "(middle)", "(right)" - or "(2)", "(3)" when there are more than three of them.
    public static class MonitorNames
    {
        public static void Apply(List<Monitor> mons, IDictionary<string, string> own)
        {
            foreach (var m in mons) m.Label = null;
            foreach (var g in mons.GroupBy(m => m.Name ?? "", StringComparer.OrdinalIgnoreCase))
            {
                var same = g.OrderBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ToList();
                if (same.Count < 2) continue;
                for (int i = 0; i < same.Count; i++)
                {
                    string pos = same.Count == 2 ? (i == 0 ? "left" : "right") : same.Count == 3 ? new[] { "left", "middle", "right" }[i] : (i + 1).ToString();
                    if (same.Count == 2 && Math.Abs(same[0].Bounds.X - same[1].Bounds.X) < same[0].Bounds.W / 2) pos = i == 0 ? (same[0].Bounds.Y <= same[1].Bounds.Y ? "top" : "bottom") : (same[0].Bounds.Y <= same[1].Bounds.Y ? "bottom" : "top");
                    same[i].Label = same[i].Name + " (" + pos + ")";
                }
            }
            if (own != null) foreach (var m in mons) { string n; if (own.TryGetValue(m.Id, out n) && !string.IsNullOrWhiteSpace(n)) m.Label = n.Trim(); }
        }
    }
}
