// Hallow Display - the real monitors. Read side: QueryDisplayConfig + DisplayConfigGetDeviceInfo (EDID names, connection, HDR),
// EnumDisplayMonitors (where each one is), EnumDisplaySettings (its modes - only ones the monitor and driver report, never raw
// modes), WMI WmiMonitorBrightness (laptop panels) and DDC/CI reads through dxva2 (external monitors). Write side, only ever from
// the user's own action or a game profile: ChangeDisplaySettingsEx (always CDS_TEST first), DisplayConfigSetDeviceInfo (HDR),
// SetVCPFeature (0x10 brightness, 0x12 contrast, 0xD6 power), WmiSetBrightness, SetDeviceGammaRamp.
// Never used in test mode (HALLOW_DISPLAY_TESTDIR), by the tests or by --snap - those get FakeDisplay.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace HallowDisplay
{
    public class RealDisplay : IDisplayHardware, IDisposable
    {
        public bool Real { get { return true; } }
        readonly object ddcGate = new object();
        readonly List<Phys> handles = new List<Phys>();
        class Phys { public IntPtr HMon, Handle; public string Device; public int Index; public uint Max = 100, MaxContrast = 100; public bool Broken; }
        class Tag { public IntPtr HMon; public string HwId; public uint AdapterLow; public int AdapterHigh; public uint TargetId; public bool Info2; public int PhysIndex; }

        // ================================================================ enumerate (read only)
        public List<Monitor> Enumerate()
        {
            var list = new List<Monitor>();
            var where = new Dictionary<string, Tuple<IntPtr, Native.MONITORINFOEX>>(StringComparer.OrdinalIgnoreCase);
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) =>
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (Native.GetMonitorInfo(h, ref mi)) where[mi.szDevice] = Tuple.Create(h, mi);
                return true;
            }, IntPtr.Zero);

            foreach (var p in Paths())
            {
                var src = new DC.SOURCE_NAME(); src.header = Header(1, Marshal.SizeOf(typeof(DC.SOURCE_NAME)), p.sourceInfo.adapterId, p.sourceInfo.id);
                if (DC.DisplayConfigGetDeviceInfo(ref src) != 0) continue;
                var tgt = new DC.TARGET_NAME(); tgt.header = Header(2, Marshal.SizeOf(typeof(DC.TARGET_NAME)), p.targetInfo.adapterId, p.targetInfo.id);
                DC.DisplayConfigGetDeviceInfo(ref tgt);
                Tuple<IntPtr, Native.MONITORINFOEX> w;
                if (!where.TryGetValue(src.viewGdiDeviceName ?? "", out w)) continue;
                var tech = p.targetInfo.outputTechnology;
                var internalPanel = tech == 0x80000000 || tech == 11 || tech == 13 || tech == 6;
                var hw = HardwareId(tgt.monitorDevicePath);
                var first = list.FirstOrDefault(x => string.Equals(x.Device, src.viewGdiDeviceName, StringComparison.OrdinalIgnoreCase));
                if (first != null)
                {
                    // 1.1: a duplicate (clone) target of a monitor already listed - its own brightness slider, sharing everything else.
                    // dxva2 gives the physical monitors of one HMONITOR in its own order; path order is assumed to match it.
                    var cl = new Monitor
                    {
                        Device = first.Device, Bounds = first.Bounds, Work = first.Work, Connection = ConnectionName(tech), Mode = first.Mode, CloneOf = first,
                        Name = !string.IsNullOrWhiteSpace(tgt.monitorFriendlyDeviceName) ? tgt.monitorFriendlyDeviceName.Trim() : "Display",
                        Id = (hw ?? "MON") + "-" + Hash4(tgt.monitorDevicePath ?? (src.viewGdiDeviceName + "#" + (first.Clones.Count + 1))), PhysIndex = first.Clones.Count + 1,
                    };
                    cl.Native = new Tag { HMon = w.Item1, HwId = hw, AdapterLow = p.targetInfo.adapterId.Low, AdapterHigh = p.targetInfo.adapterId.High, TargetId = p.targetInfo.id, PhysIndex = cl.PhysIndex };
                    first.Clones.Add(cl);
                    continue;
                }
                var m = new Monitor
                {
                    Device = src.viewGdiDeviceName, Bounds = w.Item2.rcMonitor.Px, Work = w.Item2.rcWork.Px, Primary = (w.Item2.dwFlags & 1) != 0,
                    Internal = internalPanel, Connection = ConnectionName(tech),
                    Name = !string.IsNullOrWhiteSpace(tgt.monitorFriendlyDeviceName) ? tgt.monitorFriendlyDeviceName.Trim() : internalPanel ? "Built-in display" : "Display",
                    Id = (hw ?? "MON") + "-" + Hash4(tgt.monitorDevicePath ?? src.viewGdiDeviceName),
                    Mode = CurrentMode(src.viewGdiDeviceName),
                };
                if (internalPanel && string.IsNullOrWhiteSpace(tgt.monitorFriendlyDeviceName)) m.Name = "Built-in display";
                var tag = new Tag { HMon = w.Item1, HwId = hw, AdapterLow = p.targetInfo.adapterId.Low, AdapterHigh = p.targetInfo.adapterId.High, TargetId = p.targetInfo.id };
                ReadHdr(m, tag);
                m.Native = tag;
                list.Add(m);
            }
            var ordered = list.OrderByDescending(x => x.Primary).ThenBy(x => x.Bounds.X).ThenBy(x => x.Bounds.Y).ToList();
            for (int i = 0; i < ordered.Count; i++) ordered[i].Index = i + 1;
            lock (ddcGate) ReleaseHandlesNotIn(ordered.Concat(ordered.SelectMany(x => x.Clones)).ToList());
            return ordered;
        }

        static List<DC.PATH_INFO> Paths()
        {
            uint np, nm;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (DC.GetDisplayConfigBufferSizes(2, out np, out nm) != 0) return new List<DC.PATH_INFO>();   // QDC_ONLY_ACTIVE_PATHS
                var paths = new DC.PATH_INFO[np]; var modes = new DC.MODE_INFO[nm];
                var r = DC.QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero);
                if (r == 122) continue;   // ERROR_INSUFFICIENT_BUFFER: the setup changed between the two calls
                if (r != 0) return new List<DC.PATH_INFO>();
                return paths.Take((int)np).ToList();
            }
            return new List<DC.PATH_INFO>();
        }
        static DC.HEADER Header(uint type, int size, DC.LUID adapter, uint id) { return new DC.HEADER { type = type, size = (uint)size, adapterId = adapter, id = id }; }

        // "\\?\DISPLAY#DEL41A8#5&2b3f...&UID4352#{e6f07b5f-...}" -> "DEL41A8"
        public static string HardwareId(string devicePath)
        {
            if (string.IsNullOrEmpty(devicePath)) return null;
            var parts = devicePath.Split('#'); return parts.Length > 1 && parts[1].Length >= 4 ? parts[1].ToUpperInvariant() : null;
        }
        // FNV-1a, 16 bits as 4 hex digits (string.GetHashCode isn't promised to stay the same)
        public static string Hash4(string s)
        {
            uint h = 2166136261; foreach (var ch in (s ?? "").ToLowerInvariant()) { h ^= ch; h *= 16777619; }
            return ((h >> 16) ^ (h & 0xFFFF)).ToString("x4");
        }
        public static string ConnectionName(uint tech)
        {
            switch (tech)
            {
                case 0: return "VGA"; case 4: return "DVI"; case 5: return "HDMI"; case 6: return "Built-in (LVDS)"; case 10: return "DisplayPort"; case 11: return "Built-in (eDP)";
                case 12: return "UDI"; case 13: return "Built-in (UDI)"; case 15: return "Miracast (wireless)"; case 16: return "Indirect (USB / dock)"; case 17: return "Virtual";
                case 0x80000000: return "Built-in";
            }
            return "Other";
        }

        public static DisplayMode CurrentMode(string device)
        {
            var dm = Native.NewDevMode();
            if (!Native.EnumDisplaySettings(device, -1, ref dm)) return new DisplayMode(0, 0, 0);
            return new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency) { Bpp = dm.dmBitsPerPel };
        }

        void ReadHdr(Monitor m, Tag t)
        {
            try
            {
                var adapter = new DC.LUID { Low = t.AdapterLow, High = t.AdapterHigh };
                var i2 = new DC.ADVANCED_COLOR_INFO_2(); i2.header = Header(15, Marshal.SizeOf(typeof(DC.ADVANCED_COLOR_INFO_2)), adapter, t.TargetId);
                if (DC.DisplayConfigGetDeviceInfo(ref i2) == 0)
                {
                    t.Info2 = true;
                    m.HdrSupported = (i2.value & 0x10) != 0;                    // highDynamicRangeSupported
                    m.HdrOn = i2.activeColorMode == 2 || (m.HdrSupported && (i2.value & 0x20) != 0);   // HDR active / user-enabled
                    return;
                }
                var i1 = new DC.ADVANCED_COLOR_INFO(); i1.header = Header(9, Marshal.SizeOf(typeof(DC.ADVANCED_COLOR_INFO)), adapter, t.TargetId);
                if (DC.DisplayConfigGetDeviceInfo(ref i1) == 0) { m.HdrSupported = (i1.value & 1) != 0; m.HdrOn = (i1.value & 2) != 0; }
            }
            catch { }
        }

        // ================================================================ brightness: WMI (laptop panels) or DDC/CI
        public void ProbeControls(Monitor m, CapsCache cache, bool fresh)
        {
            m.Probed = true; m.Via = null; m.CanBrightness = m.CanContrast = m.CanPower = false; m.Brightness = m.Contrast = -1;
            if (m.Internal)
            {
                var b = WmiRead(m);
                if (b >= 0) { m.Via = "wmi"; m.CanBrightness = true; m.Brightness = b; return; }
                m.NoBrightnessReason = "Windows doesn't offer brightness for this built-in panel (no WMI brightness - often the graphics driver).";
                return;
            }
            var cached = fresh || cache == null ? null : cache.Fresh(m.Id, DateTime.Now);
            if (cached != null && !cached.Ddc) { m.NoBrightnessReason = cached.Reason ?? NoAnswer; return; }
            lock (ddcGate)
            {
                var ph = Handle(m);
                if (ph == null) { m.NoBrightnessReason = "Windows gave no DDC/CI handle for it (common for TVs, USB / DisplayLink docks and wireless displays)."; Store(cache, m, false, false, false, null, m.NoBrightnessReason); return; }
                uint type, cur, max;
                if (!Native.GetVCPFeatureAndVCPFeatureReply(ph.Handle, 0x10, out type, out cur, out max) || max == 0)
                {
                    m.NoBrightnessReason = NoAnswer; ph.Broken = true;
                    Store(cache, m, false, false, false, null, m.NoBrightnessReason); return;
                }
                ph.Max = max; m.Via = "ddc"; m.CanBrightness = true; m.Brightness = Pct(cur, max);
                if (cached != null && cached.Raw != null)
                {
                    m.Vcp = Vcp.Parse(cached.Raw);
                    m.CanContrast = cached.Contrast; m.CanPower = cached.Power; if (m.CanContrast) m.Contrast = ReadVcp(ph, 0x12, true);
                    Extras(m, ph); return;
                }
                uint ctype, ccur, cmax;
                var caps = CapsString(ph);
                m.Vcp = Vcp.Parse(caps);
                // contrast: it has to answer, and (when the capabilities are known) be listed
                if ((!m.Vcp.Known || m.Vcp.Has(0x12)) && Native.GetVCPFeatureAndVCPFeatureReply(ph.Handle, 0x12, out ctype, out ccur, out cmax) && cmax > 0) { ph.MaxContrast = cmax; m.CanContrast = true; m.Contrast = Pct(ccur, cmax); }
                var codes = CapsCache.VcpCodes(caps);
                var power = CapsCache.VcpValues(caps, "D6");
                m.CanPower = codes.Contains("D6") && (power == null || power.Contains("04") || power.Contains("05"));
                Store(cache, m, true, m.CanContrast, m.CanPower, power, null, caps);
                Extras(m, ph);
            }
        }
        // volume / input / colour preset: reads only, and only for codes the monitor lists
        void Extras(Monitor m, Phys ph)
        {
            Vcp.FillExtras(m, code =>
            {
                uint type, cur, max;
                if (!Native.GetVCPFeatureAndVCPFeatureReply(ph.Handle, code, out type, out cur, out max)) return null;
                return new[] { (int)cur, (int)max };
            });
        }
        public int ReadVcp(Monitor m, byte code, out int max)
        {
            max = 0;
            if (m.Via != "ddc" || m.Vcp == null || !m.Vcp.Has(code)) return -1;
            lock (ddcGate)
            {
                var ph = Handle(m); uint type, cur, mx; if (ph == null) return -1;
                if (!Native.GetVCPFeatureAndVCPFeatureReply(ph.Handle, code, out type, out cur, out mx)) return -1;
                max = (int)mx; return (int)cur;
            }
        }
        public bool WriteVcp(Monitor m, byte code, int value)
        {
            if (m.Via != "ddc" || value < 0 || value > 0xFFFF) return false;
            if (Vcp.WriteRefusal(m.Vcp, code, value) != null) return false;   // never a code (or input / preset value) the monitor didn't list
            lock (ddcGate) { var ph = Handle(m); return ph != null && Native.SetVCPFeature(ph.Handle, code, (uint)value); }
        }
        const string NoAnswer = "It didn't answer DDC/CI. Turn DDC/CI on in the monitor's own menu; some cables, docks, KVMs and adapters block it, and TVs usually don't support it.";
        static void Store(CapsCache c, Monitor m, bool ddc, bool contrast, bool power, string powerValues, string reason) { Store(c, m, ddc, contrast, power, powerValues, reason, null); }
        static void Store(CapsCache c, Monitor m, bool ddc, bool contrast, bool power, string powerValues, string reason, string raw)
        {
            if (c != null) c.Put(m.Id, new Caps { Ddc = ddc, Brightness = ddc, Contrast = contrast, Power = power, PowerValues = powerValues, Reason = reason, Raw = raw });
        }
        static int Pct(uint cur, uint max) { return max == 0 ? -1 : (int)Math.Round(Math.Min(cur, max) * 100.0 / max); }

        public int ReadBrightness(Monitor m)
        {
            if (m.Via == "wmi") return WmiRead(m);
            if (m.Via != "ddc") return -1;
            lock (ddcGate) { var ph = Handle(m); return ph == null ? -1 : ReadVcp(ph, 0x10, false); }
        }
        public int ReadContrast(Monitor m)
        {
            if (m.Via != "ddc" || !m.CanContrast) return -1;
            lock (ddcGate) { var ph = Handle(m); return ph == null ? -1 : ReadVcp(ph, 0x12, true); }
        }
        int ReadVcp(Phys ph, byte code, bool contrast)
        {
            uint type, cur, max;
            if (!Native.GetVCPFeatureAndVCPFeatureReply(ph.Handle, code, out type, out cur, out max) || max == 0) return -1;
            if (contrast) ph.MaxContrast = max; else ph.Max = max;
            return Pct(cur, max);
        }
        public bool WriteBrightness(Monitor m, int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            if (m.Via == "wmi") return WmiWrite(m, percent);
            if (m.Via != "ddc") return false;
            lock (ddcGate) { var ph = Handle(m); return ph != null && Native.SetVCPFeature(ph.Handle, 0x10, (uint)Math.Round(percent * ph.Max / 100.0)); }
        }
        public bool WriteContrast(Monitor m, int percent)
        {
            if (m.Via != "ddc" || !m.CanContrast) return false;
            percent = Math.Max(0, Math.Min(100, percent));
            lock (ddcGate) { var ph = Handle(m); return ph != null && Native.SetVCPFeature(ph.Handle, 0x12, (uint)Math.Round(percent * ph.MaxContrast / 100.0)); }
        }
        public bool WritePower(Monitor m, bool on)
        {
            if (m.Via != "ddc" || !m.CanPower) return false;
            lock (ddcGate) { var ph = Handle(m); return ph != null && Native.SetVCPFeature(ph.Handle, 0xD6, on ? 1u : (uint)Vcp.StandbyValue(m.Vcp)); }
        }

        // physical monitor number PhysIndex behind this HMONITOR (one per monitor unless the screens are duplicated - 1.1 keeps them all)
        Phys Handle(Monitor m)
        {
            var t = m.Native as Tag; if (t == null) return null;
            var have = handles.FirstOrDefault(h => h.HMon == t.HMon && h.Index == t.PhysIndex && string.Equals(h.Device, m.Device, StringComparison.OrdinalIgnoreCase));
            if (have != null) return have.Broken && have.Handle == IntPtr.Zero ? null : have;
            if (handles.Any(h => h.HMon == t.HMon && string.Equals(h.Device, m.Device, StringComparison.OrdinalIgnoreCase))) return null;   // asked before: this index doesn't exist
            uint n;
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(t.HMon, out n) || n == 0) return null;
            var arr = new Native.PHYSICAL_MONITOR[n];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(t.HMon, n, arr)) return null;
            for (int i = 0; i < arr.Length; i++) handles.Add(new Phys { HMon = t.HMon, Handle = arr[i].hPhysicalMonitor, Device = m.Device, Index = i });
            return handles.FirstOrDefault(h => h.HMon == t.HMon && h.Index == t.PhysIndex && string.Equals(h.Device, m.Device, StringComparison.OrdinalIgnoreCase));
        }
        string CapsString(Phys ph)
        {
            try
            {
                uint len; if (!Native.GetCapabilitiesStringLength(ph.Handle, out len) || len == 0 || len > 65536) return null;
                var sb = new StringBuilder((int)len);
                return Native.CapabilitiesRequestAndCapabilitiesReply(ph.Handle, sb, len) ? sb.ToString() : null;
            }
            catch { return null; }
        }
        void ReleaseHandlesNotIn(List<Monitor> now)
        {
            foreach (var h in handles.ToList())
            {
                bool still = now.Any(m => { var t = m.Native as Tag; return t != null && t.HMon == h.HMon && string.Equals(m.Device, h.Device, StringComparison.OrdinalIgnoreCase); });   // all physical handles of a live HMONITOR stay
                if (still) continue;
                try { if (h.Handle != IntPtr.Zero) Native.DestroyPhysicalMonitor(h.Handle); } catch { }
                handles.Remove(h);
            }
        }
        public void Dispose() { lock (ddcGate) { foreach (var h in handles) try { if (h.Handle != IntPtr.Zero) Native.DestroyPhysicalMonitor(h.Handle); } catch { } handles.Clear(); } }

        // WMI: root\wmi WmiMonitorBrightness / WmiMonitorBrightnessMethods, matched to the monitor by its hardware id
        static ManagementObject WmiFind(string cls, Monitor m)
        {
            var t = m.Native as Tag;
            using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\wmi"), new SelectQuery(cls)))
            {
                ManagementObject first = null; int count = 0;
                foreach (ManagementObject o in s.Get())
                {
                    count++;
                    var inst = (o["InstanceName"] as string) ?? "";
                    if (t != null && t.HwId != null && inst.IndexOf("\\" + t.HwId + "\\", StringComparison.OrdinalIgnoreCase) >= 0) { if (first != null && first != o) first.Dispose(); return o; }
                    if (first == null) first = o; else o.Dispose();
                }
                return count == 1 ? first : null;   // one panel: it's this one even if the ids are spelled differently
            }
        }
        static int WmiRead(Monitor m)
        {
            try { using (var o = WmiFind("WmiMonitorBrightness", m)) return o == null ? -1 : Convert.ToInt32(o["CurrentBrightness"]); }
            catch { return -1; }
        }
        static bool WmiWrite(Monitor m, int v)
        {
            try { using (var o = WmiFind("WmiMonitorBrightnessMethods", m)) { if (o == null) return false; o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)v }); return true; } }
            catch { return false; }
        }

        // ================================================================ modes (CDS_TEST first, always)
        public List<DisplayMode> Modes(Monitor m)
        {
            var list = new List<DisplayMode>();
            var dm = Native.NewDevMode();
            for (int i = 0; Native.EnumDisplaySettings(m.Device, i, ref dm); i++)
            {
                if (dm.dmBitsPerPel != 32 || (dm.dmDisplayFlags & 2) != 0 || dm.dmDisplayFixedOutput != 0) continue;   // 32-bit, not interlaced, default scaling
                var d = new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
                if (d.Hz <= 1 || list.Any(x => x.Same(d))) continue;
                list.Add(d); dm = Native.NewDevMode();
            }
            return list.OrderByDescending(x => x.Width * x.Height).ThenByDescending(x => x.Hz).ToList();
        }
        Native.DEVMODE ModeFor(Monitor m, DisplayMode d)
        {
            var dm = Native.NewDevMode();
            Native.EnumDisplaySettings(m.Device, -1, ref dm);
            dm.dmPelsWidth = d.Width; dm.dmPelsHeight = d.Height; dm.dmDisplayFrequency = d.Hz;
            dm.dmFields = 0x80000 | 0x100000 | 0x400000;   // DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY
            return dm;
        }
        public int TestMode(Monitor m, DisplayMode d) { var dm = ModeFor(m, d); return Native.ChangeDisplaySettingsEx(m.Device, ref dm, IntPtr.Zero, 2, IntPtr.Zero); }   // CDS_TEST
        public int SetMode(Monitor m, DisplayMode d, bool persist)
        {
            var dm = ModeFor(m, d);
            var test = Native.ChangeDisplaySettingsEx(m.Device, ref dm, IntPtr.Zero, 2, IntPtr.Zero);
            if (test != 0) return test;
            return Native.ChangeDisplaySettingsEx(m.Device, ref dm, IntPtr.Zero, persist ? 1u : 0u, IntPtr.Zero);   // CDS_UPDATEREGISTRY only after "Keep"
        }

        // ================================================================ HDR
        public bool SetHdr(Monitor m, bool on)
        {
            var t = m.Native as Tag; if (t == null) return false;
            var adapter = new DC.LUID { Low = t.AdapterLow, High = t.AdapterHigh };
            if (t.Info2)
            {
                var s2 = new DC.SET_STATE(); s2.header = Header(16, Marshal.SizeOf(typeof(DC.SET_STATE)), adapter, t.TargetId); s2.value = on ? 1u : 0u;   // SET_HDR_STATE (24H2+)
                if (DC.DisplayConfigSetDeviceInfo(ref s2) == 0) return true;
            }
            var s = new DC.SET_STATE(); s.header = Header(10, Marshal.SizeOf(typeof(DC.SET_STATE)), adapter, t.TargetId); s.value = on ? 1u : 0u;   // SET_ADVANCED_COLOR_STATE
            return DC.DisplayConfigSetDeviceInfo(ref s) == 0;
        }

        // 1.4: the SDR content brightness Windows uses while HDR is on (DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL, read only):
        // SDRWhiteLevel is in thousandths of 80 nits. -1 = Windows didn't say.
        public double SdrWhiteNits(Monitor m)
        {
            var t = m.Native as Tag; if (t == null) return -1;
            var w = new DC.SDR_WHITE_LEVEL(); w.header = Header(11, Marshal.SizeOf(typeof(DC.SDR_WHITE_LEVEL)), new DC.LUID { Low = t.AdapterLow, High = t.AdapterHigh }, t.TargetId);
            try { return DC.DisplayConfigGetDeviceInfo(ref w) == 0 && w.level > 0 ? w.level * 80.0 / 1000 : -1; } catch { return -1; }
        }

        // ================================================================ gamma
        public ushort[] GetGamma(Monitor m)
        {
            var dc = Native.CreateDC("DISPLAY", m.Device, null, IntPtr.Zero); if (dc == IntPtr.Zero) return null;
            try { var r = new ushort[768]; return Native.GetDeviceGammaRamp(dc, r) ? r : null; }
            finally { Native.DeleteDC(dc); }
        }
        public bool SetGamma(Monitor m, ushort[] ramp)
        {
            if (ramp == null || ramp.Length != 768) return false;
            var dc = Native.CreateDC("DISPLAY", m.Device, null, IntPtr.Zero); if (dc == IntPtr.Zero) return false;
            try { return Native.SetDeviceGammaRamp(dc, ramp); }
            finally { Native.DeleteDC(dc); }
        }
    }

    // QueryDisplayConfig / DisplayConfigGetDeviceInfo structures (wingdi.h)
    public static class DC
    {
        [StructLayout(LayoutKind.Sequential)] public struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] public struct RATIONAL { public uint Numerator, Denominator; }
        [StructLayout(LayoutKind.Sequential)] public struct PATH_SOURCE_INFO { public LUID adapterId; public uint id, modeInfoIdx, statusFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct PATH_TARGET_INFO { public LUID adapterId; public uint id, modeInfoIdx, outputTechnology, rotation, scaling; public RATIONAL refreshRate; public uint scanLineOrdering; public int targetAvailable; public uint statusFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct PATH_INFO { public PATH_SOURCE_INFO sourceInfo; public PATH_TARGET_INFO targetInfo; public uint flags; }
        [StructLayout(LayoutKind.Sequential, Size = 64)] public struct MODE_INFO { public uint infoType, id; public LUID adapterId; }
        [StructLayout(LayoutKind.Sequential)] public struct HEADER { public uint type, size; public LUID adapterId; public uint id; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct SOURCE_NAME { public HEADER header; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct TARGET_NAME
        {
            public HEADER header; public uint flags, outputTechnology; public ushort edidManufactureId, edidProductCodeId; public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
        }
        [StructLayout(LayoutKind.Sequential)] public struct ADVANCED_COLOR_INFO { public HEADER header; public uint value, colorEncoding, bitsPerColorChannel; }
        [StructLayout(LayoutKind.Sequential)] public struct ADVANCED_COLOR_INFO_2 { public HEADER header; public uint value, colorEncoding, bitsPerColorChannel, activeColorMode; }
        [StructLayout(LayoutKind.Sequential)] public struct SET_STATE { public HEADER header; public uint value; }
        [StructLayout(LayoutKind.Sequential)] public struct SDR_WHITE_LEVEL { public HEADER header; public uint level; }   // 1.4

        [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] MODE_INFO[] modes, IntPtr topology);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME p);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME p);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref ADVANCED_COLOR_INFO p);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref ADVANCED_COLOR_INFO_2 p);
        [DllImport("user32.dll")] public static extern int DisplayConfigSetDeviceInfo(ref SET_STATE p);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref SDR_WHITE_LEVEL p);
    }
}
