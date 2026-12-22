// Hallow Display 1.5 - the sun, per monitor and in colour:
//   - per-monitor sun curves: each monitor can sit above / below the day and night levels (an offset) or have its own pair
//   - the light sensor: on a laptop that has one (Windows.Devices.Sensors.LightSensor, reached through .NET 4.8's own WinRT
//     support by reflection - no package, no extra reference), the level follows the room instead of the sun
//   - colour temperature that follows the sun: warm in the evening, each monitor's own colour by day (off by default; held
//     while a game runs, like the brightness schedule)
//   - fading the night tint and colour temperature: a smooth ramp over a chosen time. Each step is a full gamma ramp on top of the
//     monitor's own; if Windows refuses one on the way (its gamma limits), the fade stops and the end is laid in one step with the
//     usual weaker-tint fallback. Steps beyond a ramp Windows already refused aren't even tried.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Threading;

namespace HallowDisplay
{
    // one monitor's sun curve: an offset on the shared levels, or its own day / night levels (both set = own)
    [DataContract]
    public class SunCurve
    {
        [DataMember] public int Offset;             // -50..50 percentage points on the shared day and night levels
        [DataMember] public int Day = -1, Night = -1;
        [OnDeserializing] void D(StreamingContext c) { Day = -1; Night = -1; }
        public bool Own { get { return Day >= 0 && Night >= 0; } }
        public bool IsDefault { get { return Offset == 0 && !Own; } }
    }

    public static class MonitorCurves
    {
        public const int MaxOffset = 50;
        static int Pct(int v) { return Math.Max(0, Math.Min(100, v)); }
        public static int Day(SunCurve c, int day) { return c == null ? Pct(day) : c.Own ? Pct(c.Day) : Pct(day + c.Offset); }
        public static int Night(SunCurve c, int night) { return c == null ? Pct(night) : c.Own ? Pct(c.Night) : Pct(night + c.Offset); }
        // the level at `daylight` (0 = night, 1 = day) for this monitor
        public static int Level(double daylight, SunCurve c, int day, int night)
        {
            int d = Day(c, day), n = Night(c, night); var t = daylight < 0 ? 0 : daylight > 1 ? 1 : daylight;
            return (int)Math.Round(n + (d - n) * t);
        }
        public static string Text(SunCurve c)
        {
            if (c == null || c.IsDefault) return "same as above";
            if (c.Own) return "own: day " + c.Day + "%, night " + c.Night + "%";
            return (c.Offset > 0 ? "+" : "") + c.Offset + "% on both";
        }
        // older settings (none), out-of-range values, entries that change nothing
        public static Dictionary<string, SunCurve> Fix(Dictionary<string, SunCurve> d)
        {
            var o = new Dictionary<string, SunCurve>();
            if (d == null) return o;
            foreach (var kv in d)
            {
                var c = kv.Value; if (c == null || string.IsNullOrWhiteSpace(kv.Key)) continue;
                c.Offset = Math.Max(-MaxOffset, Math.Min(MaxOffset, c.Offset));
                c.Day = c.Day < 0 ? -1 : Pct(c.Day); c.Night = c.Night < 0 ? -1 : Pct(c.Night);
                if (!c.Own) { c.Day = -1; c.Night = -1; }
                if (!c.IsDefault) o[kv.Key] = c;
            }
            return o;
        }
    }

    // ---- the light sensor
    public interface ILightSensor
    {
        bool Present { get; }
        double Lux();              // -1 = no reading
        string Why { get; }        // why there's none, in words
    }
    public class FakeLightSensor : ILightSensor
    {
        public double Value = 150; public bool Here = true;
        public bool Present { get { return Here; } }
        public double Lux() { return Here ? Value : -1; }
        public string Why { get { return Here ? null : "no light sensor"; } }
    }
    // Windows.Devices.Sensors.LightSensor through .NET Framework's WinRT projection, by reflection (C# 5 / csc can't reference the
    // winmd without the Windows SDK). Read only: GetDefault() and GetCurrentReading().IlluminanceInLux - nothing is set.
    public class WinRtLightSensor : ILightSensor
    {
        object sensor; MethodInfo read; PropertyInfo lux; bool tried; string why;
        void Init()
        {
            if (tried) return; tried = true;
            try
            {
                Type t = null;
                foreach (var asm in new[] { "Windows", "Windows.Devices" })
                {
                    try { t = Type.GetType("Windows.Devices.Sensors.LightSensor, " + asm + ", ContentType=WindowsRuntime"); } catch { }
                    if (t != null) break;
                }
                if (t == null) { why = "Windows' sensor API isn't reachable on this PC"; return; }
                var get = t.GetMethod("GetDefault", Type.EmptyTypes);
                sensor = get == null ? null : get.Invoke(null, null);
                if (sensor == null) { why = "This PC has no light sensor"; return; }
                read = t.GetMethod("GetCurrentReading", Type.EmptyTypes);
                lux = read == null ? null : read.ReturnType.GetProperty("IlluminanceInLux");
                if (read == null || lux == null) { sensor = null; why = "Windows' light sensor didn't answer"; }
            }
            catch { sensor = null; why = "Windows' light sensor didn't answer"; }
        }
        public bool Present { get { Init(); return sensor != null; } }
        public string Why { get { Init(); return why; } }
        public double Lux()
        {
            Init(); if (sensor == null) return -1;
            try { var r = read.Invoke(sensor, null); if (r == null) return -1; var v = Convert.ToDouble(lux.GetValue(r, null)); return v < 0 || double.IsNaN(v) ? -1 : v; }
            catch { return -1; }
        }
    }
    public static class Ambient
    {
        public const double Bright = 400;   // lux that counts as full day (a bright office); a dark room is ~0-10
        // 0 (dark) .. 1 (bright), on a log scale like the eye; -1 = no reading
        public static double Daylight(double lux)
        {
            if (lux < 0 || double.IsNaN(lux)) return -1;
            var t = Math.Log10(lux + 1) / Math.Log10(Bright + 1);
            return t < 0 ? 0 : t > 1 ? 1 : t;
        }
        // a lamp switched on shouldn't jump the screens: each reading moves the smoothed value a third of the way
        public static double Smooth(double prev, double lux) { if (lux < 0) return prev; return prev < 0 ? lux : prev + (lux - prev) * 0.35; }
    }

    // ---- colour temperature that follows the sun
    public static class SunColour
    {
        // own = the monitor's own colour (its day colour); evening = the night colour (never cooler than its own)
        public static int Kelvin(double daylight, int own, int evening)
        {
            own = own <= 0 ? ColourTemp.Neutral : own; var night = Math.Min(own, evening <= 0 ? 4500 : evening);
            var t = daylight < 0 ? 1 : daylight > 1 ? 1 : daylight;
            return ColourTemp.Clamp((int)Math.Round(night + (own - night) * t));
        }
        // 1.6: a monitor's evening colour - its own when it has one, else the shared one
        public static int Evening(Dictionary<string, int> own, string monitorId, int shared)
        {
            int k; if (own != null && monitorId != null && own.TryGetValue(monitorId, out k) && k > 0) return Clamp(k);
            return shared <= 0 ? 4500 : Clamp(shared);
        }
        public static int Clamp(int k) { return Math.Min(ColourTemp.Neutral, ColourTemp.Clamp(k)); }
        // older settings (none), odd values (kept 3000-6500 K), empty ids
        public static Dictionary<string, int> FixEvenings(Dictionary<string, int> d)
        {
            var o = new Dictionary<string, int>();
            if (d == null) return o;
            foreach (var kv in d) if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0) o[kv.Key] = Clamp(kv.Value);
            return o;
        }
    }

    // ---- fading the ramps
    public static class TintFade
    {
        public static readonly int[] Choices = { 0, 1, 3, 10, 30, 60 };
        public static int Clamp(int s) { return s <= 0 ? 0 : Math.Min(120, s); }
        public static string Text(int s) { return s <= 0 ? "Off (one step)" : s < 60 ? s + (s == 1 ? " second" : " seconds") : s == 60 ? "1 minute" : s + " seconds"; }
        public static readonly double[] Neutral = { 1.0, 1.0, 1.0 };
        // what a strength makes of a multiplier on screen (1 = all of it)
        public static double[] Effective(double[] mult, double strength)
        {
            var s = Math.Max(0, Math.Min(1, strength));
            return mult.Select(m => 1 - (1 - m) * s).ToArray();
        }
        public static double[] Lerp(double[] a, double[] b, double t)
        {
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t }.Select(v => Math.Max(0, Math.Min(1, v))).ToArray();
        }
    }
    public class TintRun
    {
        public double[] From, To, Now;
        public ushort[] Orig;
        public DateTime Start; public int Ms;
        public bool Remove;          // fading back to the monitor's own ramp (then restore.json lets go of it)
        public string Sig;
    }

    public partial class Controller
    {
        // ================================================================ 1.5: per-monitor sun curves and the light sensor
        public ILightSensor Light;                 // null = none (tests, test mode and --snap use a fake or none)
        public double LuxNow = -1;                 // smoothed reading, -1 = none
        DispatcherTimer ambientTimer, tintTimer;
        public SunCurve CurveFor(Monitor m) { SunCurve c; return m != null && S.SunCurves.TryGetValue(m.Id, out c) ? c : null; }
        public void SetCurve(Monitor m, SunCurve c)
        {
            if (m == null) return;
            if (c == null || MonitorCurves.Fix(new Dictionary<string, SunCurve> { { m.Id, c } }).Count == 0) S.SunCurves.Remove(m.Id); else S.SunCurves[m.Id] = c;
            S.Save(); ResumeAuto(); WriteStatus(false);
        }
        public bool SensorHere { get { try { return Light != null && Light.Present; } catch { return false; } } }
        public bool AmbientActive { get { return S.AutoBrightness && S.AmbientOn && SensorHere; } }
        // 0 = night .. 1 = day right now: the light sensor (when on and reading), else the sun; -1 = neither
        public double DaylightNow()
        {
            if (S.AmbientOn && LuxNow >= 0 && SensorHere) return Ambient.Daylight(LuxNow);
            var t = SunToday; return t == null ? -1 : SunSchedule.Daylight(Now(), t, S.SunTransition);
        }
        public string AutoSource { get { if (S.AmbientOn && LuxNow >= 0 && SensorHere) return "sensor"; return SunPlace != null ? "sun" : null; } }
        public int LevelFor(Monitor m) { var d = DaylightNow(); return d < 0 ? -1 : MonitorCurves.Level(d, CurveFor(m), S.DayLevel, S.NightLevel); }
        // every 5 s while the sensor is in use: read it, smooth it, follow it (the same pauses and holds as the sun)
        public void AmbientTick()
        {
            if (!AmbientActive) { LuxNow = -1; return; }
            double lux; try { lux = Light.Lux(); } catch { lux = -1; }
            if (lux < 0) { LuxNow = -1; return; }
            LuxNow = Ambient.Smooth(LuxNow, lux);
            AutoTick(false);
        }
        void StartAmbient()
        {
            ambientTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            ambientTimer.Tick += (s, e) => AmbientTick();
            ambientTimer.Start();
        }

        // ================================================================ 1.5: colour temperature follows the sun
        readonly Dictionary<string, int> sunTemp = new Dictionary<string, int>();   // monitor id -> kelvin the sun gives it now
        public bool SunTempPausedForGame;
        public bool SunTempActive { get { return S.TempFollowsSun && SunPlace != null; } }
        public int SunTempOf(Monitor m) { int k; return m != null && SunTempActive && sunTemp.TryGetValue(m.Id, out k) ? k : 0; }
        // every minute (with the brightness schedule) and after a change by hand; during a game the colour stays where it is
        public void UpdateSunTemp(bool byHand)
        {
            if (!SunTempActive) { SunTempPausedForGame = false; if (sunTemp.Count > 0) { sunTemp.Clear(); ApplyNight(false); } return; }
            if (!byHand && (Gaming || Engine.ActiveGame != null)) { if (!SunTempPausedForGame) { SunTempPausedForGame = true; WriteStatus(false); } return; }
            SunTempPausedForGame = false;
            var t = SunToday; var d = t == null ? 1 : SunSchedule.Daylight(Now(), t, S.SunTransition);
            bool changed = false;
            foreach (var m in Mons)
            {
                var k = SunColour.Kelvin(d, OwnTemp(m), EveningFor(m)); int had;   // 1.6: each monitor's own evening colour (or the shared one)
                if (!sunTemp.TryGetValue(m.Id, out had) || had != k) { sunTemp[m.Id] = k; changed = true; }
            }
            if (changed) { ApplyNight(false); RefreshViews(); WriteStatus(false); }
        }
        public void SetTempFollowsSun(bool on) { S.TempFollowsSun = on; S.Save(); UpdateSunTemp(true); RefreshViews(); WriteStatus(false); }
        // 1.6: per-monitor evening colour (a duplicated screen shares its picture's ramp, so the Windows monitor it hangs off counts)
        public int EveningFor(Monitor m) { return SunColour.Evening(S.TempEveningOwn, m == null ? null : (m.CloneOf ?? m).Id, S.TempEvening); }
        public bool OwnEvening(Monitor m) { return m != null && S.TempEveningOwn.ContainsKey((m.CloneOf ?? m).Id); }
        // kelvin = its own evening colour; 0 = back to the shared one
        public void SetEvening(Monitor m, int kelvin)
        {
            if (m == null) return; var id = (m.CloneOf ?? m).Id;
            if (kelvin <= 0) S.TempEveningOwn.Remove(id); else S.TempEveningOwn[id] = SunColour.Clamp(kelvin);
            S.Save(); UpdateSunTemp(true); WriteStatus(false);
        }
        public string SunTempText()
        {
            if (!S.TempFollowsSun) return "Off";
            var p = SunPlace; if (p == null) return "Set your place on the Brightness page first";
            var ks = Mons.Select(m => TempFor(m)).Distinct().ToList();
            var s = "Now " + (ks.Count == 1 ? ks[0] + " K" : string.Join(" / ", ks.Select(k => k + " K"))) + " - " + p.Name + ": " + SunToday.Text();
            if (SunTempPausedForGame) s += " - held while a game runs";
            return s;
        }

        // ================================================================ 1.5: fading the ramps
        readonly Dictionary<string, TintRun> tintRuns = new Dictionary<string, TintRun>();
        public readonly Dictionary<string, double[]> TintShown = new Dictionary<string, double[]>();   // monitor id -> multipliers on screen now
        readonly Dictionary<string, double> refusedDev = new Dictionary<string, double>();             // the mildest ramp Windows refused per monitor
        public bool TintFading { get { return tintRuns.Count > 0; } }
        public int TintRefusals;   // fades that Windows stopped on the way (tests, the page)
        bool FadeRamps(string sig, bool sigChanged) { return S.TintFadeSec > 0 && !rampsOff && !SnapMode && sigChanged && !exiting; }
        void StartTint(Monitor m, double[] to, ushort[] orig, bool remove, string sig)
        {
            double[] from; TintRun old;
            if (tintRuns.TryGetValue(m.Id, out old) && old.Now != null) from = old.Now;
            else if (!TintShown.TryGetValue(m.Id, out from)) from = TintFade.Neutral;
            tintRuns[m.Id] = new TintRun { From = from, To = to, Now = from, Orig = orig, Start = FadeClock(), Ms = S.TintFadeSec * 1000, Remove = remove, Sig = sig };
            rampSig[m.Id] = sig;
            if (tintTimer == null) { tintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; tintTimer.Tick += (s, e) => TintTick(); }
            if (!tintTimer.IsEnabled) tintTimer.Start();
        }
        bool SetRamp(Monitor m, ushort[] ramp)
        {
            var dev = NightMath.Deviation(ramp); double worst;
            if (refusedDev.TryGetValue(m.Id, out worst) && dev >= worst - 1e-9) return false;   // clamp: never past what Windows already said no to
            bool ok; try { ok = Hw.SetGamma(m, ramp); } catch { ok = false; }
            if (!ok && (!refusedDev.TryGetValue(m.Id, out worst) || dev < worst)) refusedDev[m.Id] = dev;
            return ok;
        }
        // every 60 ms while a ramp fades: the next step; at the end (or when Windows refuses a step) the target in one go
        public void TintTick()
        {
            bool done = false;
            foreach (var kv in tintRuns.ToList())
            {
                var r = kv.Value; var m = Mons.FirstOrDefault(x => x.Id == kv.Key);
                if (m == null) { tintRuns.Remove(kv.Key); continue; }
                var t = r.Ms <= 0 ? 1 : (FadeClock() - r.Start).TotalMilliseconds / r.Ms;
                if (t < 1)
                {
                    var e = TintFade.Lerp(r.From, r.To, FadeMath.Ease(t));
                    if (SetRamp(m, ColourTemp.Ramp(e, 1, r.Orig))) { r.Now = e; TintShown[m.Id] = e; continue; }
                    TintRefusals++;   // Windows' limit on the way: no more steps, the end comes in one
                }
                tintRuns.Remove(kv.Key); FinishTint(m, r); done = true;
            }
            if (tintRuns.Count == 0 && tintTimer != null) tintTimer.Stop();
            if (done) { RefreshViews(); WriteStatus(false); }
        }
        void FinishTint(Monitor m, TintRun r)
        {
            var j = Journal.Current;
            if (r.Remove)
            {
                try { Hw.SetGamma(m, r.Orig ?? NightMath.Identity()); } catch { }
                if (j.Gamma != null) j.Gamma.Remove(m.Id); Journal.Save(); NightStrength.Remove(m.Id); rampSig.Remove(m.Id); TintShown.Remove(m.Id);
                return;
            }
            var mm = m;
            var got = ColourTemp.Apply(x => SetRamp(mm, x), r.To, r.Orig);
            if (got == 0) got = ColourTemp.Apply(x => Hw.SetGamma(mm, x), r.To, r.Orig);   // the clamp may be stale (Windows' mood changes) - one honest try
            NightStrength[m.Id] = got;
            if (got == 0)
            {
                try { Hw.SetGamma(m, r.Orig ?? NightMath.Identity()); } catch { }   // steps on the way were laid: the monitor's own ramp back
                if (j.Gamma != null) j.Gamma.Remove(m.Id); Journal.Save(); rampSig.Remove(m.Id); TintShown.Remove(m.Id);
            }
            else TintShown[m.Id] = TintFade.Effective(r.To, got);
        }
        void StopTints() { tintRuns.Clear(); if (tintTimer != null) tintTimer.Stop(); }
        public void ForgetRampLimits() { refusedDev.Clear(); }
    }
}
