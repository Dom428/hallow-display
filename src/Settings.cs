// Hallow Display settings: %APPDATA%\HallowDisplay\settings.json. Also there: caps.json (what each monitor can do over DDC/CI),
// layouts.json (where windows were, per monitor setup - process / window class and a hash of the title, never the title itself),
// restore.json (what to put back if Hallow Display stops while a game profile, a 15-second test or night mode is on), status.json.
// Developer tests: HALLOW_DISPLAY_TESTDIR = the data folder, fake monitors and windows only, a separate pipe and mutex, no hotkeys,
// no tray icon, no update check.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace HallowDisplay
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_DISPLAY_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowDisplay"); } }
        public static string Caps { get { return Path.Combine(Dir, "caps.json"); } }
        public static string Layouts { get { return Path.Combine(Dir, "layouts.json"); } }
        public static string Journal { get { return Path.Combine(Dir, "restore.json"); } }
    }

    // one monitor's part of a game profile: null / 0 / -1 = leave it as it is
    [DataContract]
    public class MonitorSetting
    {
        [DataMember] public string MonitorId;
        [DataMember] public string MonitorName;     // for the editor when the monitor isn't connected
        [DataMember] public int Width, Height;      // 0 = keep the resolution
        [DataMember] public int Hz;                 // 0 = keep the refresh rate
        [DataMember] public bool? Hdr;              // null = keep
        [DataMember] public int Brightness = -1;    // -1 = keep
        [DataMember] public int Kelvin;             // 1.2: colour temperature while the game runs, 0 = keep
        [DataMember] public int PictureMode = -1;   // 1.8: the monitor's picture mode (a VCP 0xDC value it lists), -1 = keep
        [DataMember] public int Sharpness = -1;     // 1.8: 0-100 % of the monitor's own range, -1 = keep
        [OnDeserializing] void D(StreamingContext c) { Brightness = PictureMode = Sharpness = -1; }
        public bool ChangesSomething { get { return Width > 0 || Hz > 0 || Hdr.HasValue || Brightness >= 0 || Kelvin > 0 || PictureMode >= 0 || Sharpness >= 0; } }
    }

    [DataContract]
    public class GameProfile
    {
        [DataMember] public string Key;             // the game's exe name, lower case, no ".exe" (same keys as Hallow Mixer)
        [DataMember] public string Name;            // "Elden Ring"
        [DataMember] public bool On = true;
        [DataMember] public List<MonitorSetting> Monitors = new List<MonitorSetting>();
        [OnDeserializing] void D(StreamingContext c) { On = true; Monitors = new List<MonitorSetting>(); }
        public MonitorSetting For(string monitorId) { return Monitors.FirstOrDefault(m => m.MonitorId == monitorId); }
    }

    [DataContract]
    public class DisplaySettings
    {
        public static bool Frozen;   // --snap: never saved
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }

        // ---- brightness
        [DataMember] public int Step = 10;                       // per hotkey press / wheel notch (wheel notches are half of it)
        [DataMember] public Dictionary<string, string> Keys;     // hotkeys: "" = none, null = default (all none - see Hotkeys)
        [DataMember] public bool WheelOnIcon = true;             // scroll over the tray icon changes every monitor's brightness
        [DataMember] public Dictionary<string, string> MonitorNames;   // monitor id -> your own name for it
        // ---- 1.1: fades, presets, brightness that follows the sun
        [DataMember] public int FadeMs = 400;                    // 0 = jump; at most 1000 (DDC/CI allows ~5 steps a second)
        [DataMember] public List<BrightnessPreset> Presets;      // Day, Night, Movie (always there) + your own
        [DataMember] public string LastPreset;
        [DataMember] public bool AutoBrightness;                 // follow sunrise / sunset
        [DataMember] public string SunPlace = "";                // a city from the built-in list, or "lat, long" - typed in, never looked up online
        [DataMember] public int DayLevel = 80, NightLevel = 30;
        [DataMember] public int SunTransition = 60;              // minutes, centred on sunrise / sunset
        // ---- 1.1: per-app rules
        [DataMember] public bool AppRulesOn = true;
        [DataMember] public List<AppRule> AppRules;
        // ---- game profiles
        [DataMember] public bool ProfilesOn = true;
        [DataMember] public Dictionary<string, GameProfile> Profiles;
        [DataMember] public List<string> ExtraGames;             // exe names the user marked as games (besides the game folders)
        // ---- layouts
        [DataMember] public bool AutoLayouts = true;             // put windows back when a monitor setup returns
        // ---- night mode
        [DataMember] public bool NightOn;                        // switched on by hand
        [DataMember] public bool NightScheduled;
        [DataMember] public string NightFrom = "21:00", NightTo = "07:00";
        [DataMember] public int NightKelvin = 3400;
        [DataMember] public List<string> NightSkip;              // monitor ids night mode leaves alone
        // ---- 1.2: colour temperature per monitor (gamma ramp, under the night tint) and the brightness OSD
        [DataMember] public Dictionary<string, int> ColourTemp;  // monitor id -> kelvin (missing / 6500 = neutral)
        [DataMember] public bool Osd = true;                     // a small brightness indicator near the tray (never over a full-screen game)
        // ---- 1.5: per-monitor sun curves, the light sensor, colour temperature that follows the sun, fading ramps
        [DataMember] public Dictionary<string, SunCurve> SunCurves;   // monitor id -> an offset or its own day / night levels (missing = the levels above)
        [DataMember] public bool AmbientOn;                      // follow the laptop's light sensor (when it has one) instead of the sun
        [DataMember] public bool TempFollowsSun;                 // warm in the evening, each monitor's own colour by day (off by default)
        [DataMember] public int TempEvening = 4500;              // kelvin at night when the colour follows the sun
        [DataMember] public Dictionary<string, int> TempEveningOwn = new Dictionary<string, int>();   // 1.6: monitor id -> its own evening kelvin (missing = TempEvening, the shared one)
        [DataMember] public int TintFadeSec;                     // night tint / colour temperature changes glide over this many seconds (0 = one step)
        // ---- only this screen
        [DataMember] public bool OnlyUsesDdc;                   // off = black overlays (default, reliable); on = DDC standby where the monitor says it can
        // ---- family
        [DataMember] public bool UseHallowIcon = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = HallowDisplay.Look.Follow;
        [DataMember] public string LastUpdateCheck;
        [DataMember] public string LastCrashShown;
        [DataMember] public bool TrayHintShown;

        [OnDeserializing] void Defaults(StreamingContext c) { Step = 10; WheelOnIcon = true; ProfilesOn = true; AutoLayouts = true; NightFrom = "21:00"; NightTo = "07:00"; NightKelvin = 3400; UseHallowIcon = true; UseHallowAccent = true; Look = HallowDisplay.Look.Follow;
            FadeMs = 400; SunPlace = ""; DayLevel = 80; NightLevel = 30; SunTransition = 60; AppRulesOn = true; Osd = true; TempEvening = 4500; }

        public void Fix()
        {
            if (Keys == null) Keys = new Dictionary<string, string>();
            if (Profiles == null) Profiles = new Dictionary<string, GameProfile>();
            if (ExtraGames == null) ExtraGames = new List<string>();
            if (NightSkip == null) NightSkip = new List<string>();
            if (ColourTemp == null) ColourTemp = new Dictionary<string, int>();
            foreach (var k in ColourTemp.Keys.ToList()) { var v = HallowDisplay.ColourTemp.Clamp(ColourTemp[k]); if (v == HallowDisplay.ColourTemp.Neutral) ColourTemp.Remove(k); else ColourTemp[k] = v; }
            if (MonitorNames == null) MonitorNames = new Dictionary<string, string>();
            if (Step < 1 || Step > 25) Step = 10;
            FadeMs = FadeMath.Clamp(FadeMs);
            Presets = HallowDisplay.Presets.Fix(Presets);
            if (AppRules == null) AppRules = new List<AppRule>();
            AppRules.RemoveAll(r => r == null || string.IsNullOrWhiteSpace(r.Process));
            foreach (var r in AppRules) { r.Process = HallowDisplay.AppRules.Key(r.Process); if (!HallowDisplay.AppRules.Places.Contains(r.Place)) r.Place = "keep"; }
            if (SunPlace == null) SunPlace = "";
            DayLevel = Math.Max(0, Math.Min(100, DayLevel)); NightLevel = Math.Max(0, Math.Min(100, NightLevel));
            if (SunTransition < 10 || SunTransition > 180) SunTransition = 60;
            if (NightKelvin < NightMath.Warmest || NightKelvin > NightMath.Neutral) NightKelvin = 3400;
            SunCurves = MonitorCurves.Fix(SunCurves);
            TempEvening = TempEvening <= 0 ? 4500 : Math.Min(HallowDisplay.ColourTemp.Neutral, HallowDisplay.ColourTemp.Clamp(TempEvening));
            TempEveningOwn = SunColour.FixEvenings(TempEveningOwn);   // 1.6
            TintFadeSec = TintFade.Clamp(TintFadeSec);
            if (NightMath.Minutes(NightFrom) < 0) NightFrom = "21:00";
            if (NightMath.Minutes(NightTo) < 0) NightTo = "07:00";
            foreach (var k in Profiles.Keys.ToList()) { var p = Profiles[k]; if (p == null) { Profiles.Remove(k); continue; } p.Key = k; if (p.Monitors == null) p.Monitors = new List<MonitorSetting>(); if (string.IsNullOrEmpty(p.Name)) p.Name = GameWatcher.PrettyName(k); foreach (var ms in p.Monitors) if (ms != null) { if (ms.Kelvin != 0) ms.Kelvin = HallowDisplay.ColourTemp.Clamp(ms.Kelvin); PictureStep.Fix(ms); } }
            Look = HallowDisplay.Look.Normalize(Look);
        }
        public string Key(string action) { string v; if (Keys != null && Keys.TryGetValue(action, out v) && v != null) return v; return null; }

        static DataContractJsonSerializer Ser() { return new DataContractJsonSerializer(typeof(DisplaySettings), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); }
        public static DisplaySettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath)) { var s = (DisplaySettings)Ser().ReadObject(f); if (s != null) { s.Fix(); return s; } }
            }
            catch { }
            var d = new DisplaySettings(); d.Fix(); return d;
        }
        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.Dir);
                    var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) Ser().WriteObject(f, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
            }
        }
    }

    // small JSON file helper (atomic write: temp file, then replace)
    public static class JsonFile
    {
        public static T Read<T>(string path) where T : class
        {
            try { if (File.Exists(path)) using (var f = File.OpenRead(path)) return (T)new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(f); }
            catch { }
            return null;
        }
        public static bool Write<T>(string path, T value)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var tmp = path + ".tmp";
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).WriteObject(f, value);
                    f.Flush(true);   // on disk before any hardware is touched
                }
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                return true;
            }
            catch { return false; }
        }
    }
}
