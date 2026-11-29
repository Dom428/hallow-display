// Hallow Display 1.4 - colour profiles (ICC) and the HDR helper.
//  - Colour profiles: which ICC profile Windows uses for each monitor, every profile installed in Windows' colour folder, switch a
//    monitor to another one, or reset it to Windows' default. Only YOUR user's setting is changed (Windows' per-user colour
//    settings - no admin, other accounts keep theirs), and every change is a 15-second test like a new resolution: the "before"
//    goes into restore.json first, and doing nothing (or a crash) puts it back. Reset = "stop using my own profile for this
//    monitor", so Windows' system-wide default (or sRGB when there is none) applies again.
//  - HDR: on / off per monitor (the same 15-second test as the Monitors page), the SDR content brightness Windows uses in HDR
//    (read only - change it in Windows' HDR settings), Windows' HDR settings, and a short calibration guide that opens Windows HDR
//    Calibration when it's installed (or its Microsoft Store page when it isn't - Hallow Display never downloads anything).
// Every call goes through IColourSystem; tests, test mode and --snap use FakeColour and never touch a real profile or setting.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace HallowDisplay
{
    // what a monitor's colour setting is: whether your own (per-user) profile list is on, your default, and the profile in use now
    public class ColourState
    {
        public bool PerUser;          // Windows' "Use my settings for this device"
        public string UserDefault;    // your default profile for it (file name; may be set while PerUser is off)
        public string InUse;          // the profile Windows applies now (file name), null = none (Windows treats it as sRGB)
    }

    public interface IColourSystem
    {
        bool Real { get; }
        List<string> Installed();                        // file names in Windows' colour folder (.icc / .icm), sorted
        ColourState Get(Monitor m);
        bool SetProfile(Monitor m, string file);         // per user: associate, make it the default, use my settings
        bool Restore(Monitor m, ColourState before);     // put a saved state back (a reset is Restore with PerUser = false)
        double SdrWhiteNits(Monitor m);                  // the SDR content brightness in HDR (nits), -1 = unknown
        bool CalibrationAppInstalled();
        bool Open(string what);                          // "calibration" | "store" | "hdr-settings" | "colour-management"
    }

    public static class ColourText
    {
        public const string DefaultName = "Windows' default";
        // Windows' SDR content brightness slider: 0-100 maps to 80-480 nits (5 % per 20 nits)
        public static int SdrSliderPercent(double nits) { return nits < 0 ? -1 : (int)Math.Round(Math.Max(0, Math.Min(100, (nits - 80) / 4.0))); }
        public static string Pretty(string file)
        {
            if (string.IsNullOrEmpty(file)) return "none (sRGB)";
            var n = Path.GetFileNameWithoutExtension(file);
            return n.Length > 0 ? n : file;
        }
        public static bool Same(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }
        // a file name only - never a path (Windows looks it up in its colour folder)
        public static bool ValidFile(string f)
        {
            if (string.IsNullOrWhiteSpace(f) || f.Length > 200 || f.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || f.Contains("..")) return false;
            var ext = Path.GetExtension(f).ToLowerInvariant();
            return ext == ".icc" || ext == ".icm";
        }
        // the short HDR calibration guide
        public static readonly string[] CalibrationSteps = {
            "Turn HDR on for the monitor (above). Calibrate each HDR monitor on its own.",
            "On the monitor itself, pick its HDR picture mode and switch off extras like dynamic contrast or \"HDR effect\" - they fight the calibration.",
            "Open Windows HDR Calibration and follow its three patterns: the darkest visible black, the brightest visible white, and full-screen brightness. Then pick how vivid colours should be.",
            "Save the profile it makes - Windows uses it for this monitor in HDR from then on. Run the app again any time to redo it.",
            "Last, set \"SDR content brightness\" in Windows' HDR settings so ordinary windows look right next to HDR games." };
    }

    // ======================================================================== the fake (tests, test mode, --snap)
    public class FakeColour : IColourSystem
    {
        public bool Real { get { return false; } }
        public readonly List<string> Files = new List<string>();
        public readonly Dictionary<string, ColourState> State = new Dictionary<string, ColourState>();
        public readonly Dictionary<string, string> SystemDefault = new Dictionary<string, string>();
        public readonly Dictionary<string, double> Nits = new Dictionary<string, double>();
        public readonly List<string> Log = new List<string>();
        public bool Fail, CalibrationApp = true;
        public static FakeColour Sample()
        {
            var f = new FakeColour();
            f.Files.AddRange(new[] { "sRGB Color Space Profile.icm", "DELL S2721DGF.icm", "S2721DGF calibrated D65 120cd.icc", "LG TV SSCR2.icm", "Built-in display.icm", "HDR calibration (DELL S2721DGF).icc" });
            f.SystemDefault["BOE-0A1F-7c21"] = "Built-in display.icm"; f.State["BOE-0A1F-7c21"] = new ColourState();
            f.SystemDefault["DEL-41A8-93be"] = "DELL S2721DGF.icm"; f.State["DEL-41A8-93be"] = new ColourState { PerUser = true, UserDefault = "S2721DGF calibrated D65 120cd.icc" };
            f.State["GSM-7726-0d4f"] = new ColourState();
            f.Nits["DEL-41A8-93be"] = 240; f.Nits["GSM-7726-0d4f"] = 200;
            return f;
        }
        ColourState S(Monitor m) { ColourState s; if (!State.TryGetValue(m.Id, out s)) State[m.Id] = s = new ColourState(); return s; }
        public List<string> Installed() { return Files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(); }
        public ColourState Get(Monitor m)
        {
            var s = S(m); string sys; SystemDefault.TryGetValue(m.Id, out sys);
            return new ColourState { PerUser = s.PerUser, UserDefault = s.UserDefault, InUse = s.PerUser ? s.UserDefault : sys };
        }
        public bool SetProfile(Monitor m, string file)
        {
            if (Fail || !ColourText.ValidFile(file) || !Files.Contains(file, StringComparer.OrdinalIgnoreCase)) return false;
            var s = S(m); s.PerUser = true; s.UserDefault = file; Log.Add("icc " + m.Id + " " + file); return true;
        }
        public bool Restore(Monitor m, ColourState b)
        {
            if (Fail || b == null) return false;
            var s = S(m); s.PerUser = b.PerUser; s.UserDefault = b.UserDefault; Log.Add("icc " + m.Id + (b.PerUser ? " " + b.UserDefault : " default")); return true;
        }
        public double SdrWhiteNits(Monitor m) { double n; return m.HdrOn && Nits.TryGetValue(m.Id, out n) ? n : -1; }
        public bool CalibrationAppInstalled() { return CalibrationApp; }
        public bool Open(string what) { Log.Add("open " + what); return true; }
    }

    // ======================================================================== the real thing (mscms.dll - per-user scope only)
    public class RealColour : IColourSystem
    {
        readonly RealDisplay hw;
        public RealColour(RealDisplay display) { hw = display; }
        public bool Real { get { return true; } }
        const int UserScope = 1, CPT_ICC = 0, CPST_PERCEPTUAL = 0;
        const uint CLASS_MONITOR = 0x6D6E7472;   // 'mntr'
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsGetDefaultColorProfileSize(int scope, string device, int cpt, int cpst, uint id, out uint size);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsGetDefaultColorProfile(int scope, string device, int cpt, int cpst, uint id, uint size, StringBuilder name);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsSetDefaultColorProfile(int scope, string device, int cpt, int cpst, uint id, string name);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsAssociateColorProfileWithDevice(int scope, string profile, string device);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsGetUsePerUserProfiles(string device, uint cls, out bool use);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool WcsSetUsePerUserProfiles(string device, uint cls, bool use);
        [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool GetColorDirectory(string machine, StringBuilder dir, ref uint size);

        // the monitor's device key (what the colour system calls it): the first monitor under its GDI display device
        static string Key(Monitor m)
        {
            if (m == null || m.Device == null) return null;
            var dd = new Native.DISPLAY_DEVICE(); dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
            return Native.EnumDisplayDevices(m.Device, 0, ref dd, 0) ? dd.DeviceKey : null;
        }
        static string Dir()
        {
            uint size = 520; var sb = new StringBuilder(260);
            try { if (GetColorDirectory(null, sb, ref size)) return sb.ToString(); } catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\drivers\color");
        }
        public List<string> Installed()
        {
            try { return Directory.GetFiles(Dir()).Select(Path.GetFileName).Where(ColourText.ValidFile).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(); }
            catch { return new List<string>(); }
        }
        static string Default(int scope, string key)
        {
            uint size;
            if (!WcsGetDefaultColorProfileSize(scope, key, CPT_ICC, CPST_PERCEPTUAL, 1, out size) || size == 0) return null;
            var sb = new StringBuilder((int)size / 2 + 1);
            return WcsGetDefaultColorProfile(scope, key, CPT_ICC, CPST_PERCEPTUAL, 1, size, sb) ? Path.GetFileName(sb.ToString()) : null;
        }
        public ColourState Get(Monitor m)
        {
            var st = new ColourState(); var key = Key(m); if (key == null) return st;
            try
            {
                bool use; if (WcsGetUsePerUserProfiles(key, CLASS_MONITOR, out use)) st.PerUser = use;
                st.UserDefault = Default(UserScope, key);
                st.InUse = st.PerUser ? st.UserDefault : Default(0, key);
            }
            catch { }
            return st;
        }
        public bool SetProfile(Monitor m, string file)
        {
            var key = Key(m); if (key == null || !ColourText.ValidFile(file)) return false;
            try
            {
                WcsAssociateColorProfileWithDevice(UserScope, file, key);
                return WcsSetDefaultColorProfile(UserScope, key, CPT_ICC, CPST_PERCEPTUAL, 1, file) && WcsSetUsePerUserProfiles(key, CLASS_MONITOR, true);
            }
            catch { return false; }
        }
        public bool Restore(Monitor m, ColourState b)
        {
            var key = Key(m); if (key == null || b == null) return false;
            try
            {
                bool ok = true;
                if (ColourText.ValidFile(b.UserDefault)) ok = WcsSetDefaultColorProfile(UserScope, key, CPT_ICC, CPST_PERCEPTUAL, 1, b.UserDefault);
                return WcsSetUsePerUserProfiles(key, CLASS_MONITOR, b.PerUser) && ok;
            }
            catch { return false; }
        }
        public double SdrWhiteNits(Monitor m) { return m.HdrOn ? hw.SdrWhiteNits(m) : -1; }
        // Windows HDR Calibration is a Microsoft Store app: installed = its package is registered for this user (read only)
        public bool CalibrationAppInstalled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                    return k != null && k.GetSubKeyNames().Any(n => n.StartsWith("Microsoft.WindowsHDRCalibration_", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }
        public bool Open(string what)
        {
            string target;
            switch (what)
            {
                case "calibration": target = @"shell:AppsFolder\Microsoft.WindowsHDRCalibration_8wekyb3d8bbwe!App"; break;
                case "store": target = "ms-windows-store://pdp/?productid=9N7F2SM5D1LR"; break;
                case "hdr-settings": target = "ms-settings:display-hdr"; break;
                case "colour-management": target = "colorcpl.exe"; break;
                default: return false;
            }
            try
            {
                if (target.StartsWith("shell:")) Process.Start("explorer.exe", target);
                else Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }
    }
}
