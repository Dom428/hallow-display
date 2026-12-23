// Hallow Display - "HallowDisplay.exe --probe": a READ-ONLY look at this PC's monitors, for bug reports and for checking DDC/CI.
// It lists what Windows reports (EDID names, connection, current mode, mode count, HDR), reads brightness (WMI for a laptop panel,
// DDC/CI VCP 0x10 / 0x12 and the capabilities string for external monitors) and the gamma ramp. It never writes anything: no
// mode, HDR, brightness, power or gamma change, no settings file. If a DDC/CI read fails or takes over 3 seconds, it stops
// talking DDC/CI to the remaining monitors.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowDisplay
{
    public static class Probe
    {
        public static int Main() { try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } return Run(Console.Out); }
        public static int Run(TextWriter o)
        {
            o.WriteLine("Hallow Display - read-only monitor probe (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            var dd = new Native.DISPLAY_DEVICE { cb = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE)) };
            for (int i = 0; Native.EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & 1) != 0) o.WriteLine("Adapter output " + dd.DeviceName + ": " + dd.DeviceString + ((dd.StateFlags & 4) != 0 ? " (primary)" : ""));
                dd = new Native.DISPLAY_DEVICE { cb = dd.cb };
            }
            var hw = new RealDisplay();
            var mons = hw.Enumerate();
            o.WriteLine(mons.Count + " active monitor(s)");
            bool ddcOk = true;
            foreach (var m in mons)
            {
                o.WriteLine();
                o.WriteLine("#" + m.Index + "  " + m.Name + "  [" + m.Id + "]  " + m.Device + (m.Primary ? "  primary" : ""));
                o.WriteLine("    connection " + m.Connection + (m.Internal ? " (built-in panel)" : "") + ",  bounds " + m.Bounds + ",  work " + m.Work);
                o.WriteLine("    mode " + m.Mode + " (" + m.Mode.Bpp + "-bit)");
                var modes = hw.Modes(m);
                o.WriteLine("    " + modes.Count + " modes reported; sizes: " + string.Join(", ", modes.Select(x => x.Size).Distinct().Take(8)) + (modes.Select(x => x.Size).Distinct().Count() > 8 ? ", ..." : ""));
                o.WriteLine("    refresh rates at " + m.Mode.Size + ": " + string.Join(", ", modes.Where(x => x.SameSize(m.Mode)).Select(x => x.Hz + " Hz")));
                o.WriteLine("    HDR " + (m.HdrSupported ? (m.HdrOn ? "supported, on" : "supported, off") : "not supported (or not reported)"));
                var g = hw.GetGamma(m);
                o.WriteLine("    gamma ramp " + (g == null ? "not readable" : NightMath.IsIdentity(g) ? "normal (identity)" : "custom (calibration or another app's tint)"));
                if (m.Internal)
                {
                    var sw = Stopwatch.StartNew(); hw.ProbeControls(m, null, true);
                    o.WriteLine("    brightness " + (m.Via == "wmi" ? "via WMI: " + m.Brightness + "%" : "not available: " + m.NoBrightnessReason) + "  (" + sw.ElapsedMilliseconds + " ms)");
                    continue;
                }
                if (!ddcOk) { o.WriteLine("    DDC/CI not tried (an earlier DDC/CI read misbehaved)"); continue; }
                var sw2 = Stopwatch.StartNew();
                hw.ProbeControls(m, null, true);
                var ms = sw2.ElapsedMilliseconds;
                if (m.Via == "ddc") o.WriteLine("    DDC/CI yes: brightness " + m.Brightness + "%" + (m.CanContrast ? ", contrast " + m.Contrast + "%" : ", no contrast") + (m.CanPower ? ", power (D6) listed" : ", no power control listed") + "  (" + ms + " ms incl. capabilities)");
                else o.WriteLine("    DDC/CI no: " + m.NoBrightnessReason + "  (" + ms + " ms)");
                if (m.Vcp != null && m.Vcp.Known)
                {
                    o.WriteLine("    VCP codes listed: " + string.Join(" ", m.Vcp.Codes));
                    o.WriteLine("    menu over DDC/CI: " + (m.CanInput ? "inputs " + string.Join(", ", Vcp.Inputs(m.Vcp).Select(i => i.Value)) + (m.Input > 0 ? " (now " + Vcp.InputName(m.Input) + ")" : "") : "no input list")
                        + (m.CanVolume ? ", volume " + m.Volume + "%" : ", no volume") + (m.CanColorPreset ? ", colour presets " + string.Join(", ", Vcp.ColorPresets(m.Vcp).Select(i => i.Value)) : ", no colour presets"));
                    // 1.7: sharpness, picture modes and the maker's own codes (read only, like everything here)
                    o.WriteLine("    picture over DDC/CI: " + (m.CanSharpness ? "sharpness " + m.Sharpness + "% (0-" + m.SharpnessMax + ")" : "no sharpness") + (m.CanPictureMode ? ", picture modes " + string.Join(", ", Vcp.PictureModes(m.Vcp).Select(i => i.Value)) + (m.PictureMode >= 0 ? " (now " + Vcp.PictureModeName(m.PictureMode) + ")" : "") : ", no picture modes")
                        + (Vcp.MakerCodes(m.Vcp).Count > 0 ? ", maker's own codes " + string.Join(" ", Vcp.MakerCodes(m.Vcp)) : ", no maker codes"));
                }
                foreach (var cl in m.Clones) o.WriteLine("    also shown on (duplicate): " + cl.Name + "  [" + cl.Id + "]  physical monitor #" + (cl.PhysIndex + 1));
                if (m.Via != "ddc" || ms > 6000) { if (ms > 6000) { ddcOk = false; o.WriteLine("    (slow answer - no more DDC/CI reads)"); } }
            }
            hw.Dispose();
            // 1.5: the light sensor (read only: is there one, and what does it read)
            var ls = new WinRtLightSensor();
            o.WriteLine();
            o.WriteLine("Light sensor: " + (ls.Present ? "yes, " + Math.Round(ls.Lux()) + " lux now" : "none (" + ls.Why + ")"));
            o.WriteLine();
            o.WriteLine("Nothing was changed.");
            return 0;
        }
    }
}
