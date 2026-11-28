// Hallow Display - night mode: a warm tint per monitor through the monitor's gamma ramp (SetDeviceGammaRamp), on by hand or on a
// schedule. The tint is laid on top of the ramp the monitor had before (so an ICC calibration's curve stays), and the original ramp
// is written to the restore journal before the first change, so a crash can't leave a monitor orange.
// Windows refuses ramps that stray "too far" from normal (how far depends on the PC and the GdiIcmGammaRange policy) - then a
// weaker tint is tried, step by step, and the page says how much Windows allowed. HDR monitors and some drivers ignore gamma ramps.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowDisplay
{
    public static class NightMath
    {
        public const int Neutral = 6500, Warmest = 2700;
        public static readonly double[] Steps = { 1.0, 0.85, 0.7, 0.55, 0.4, 0.25 };   // tried in this order when Windows says no

        public static ushort[] Identity()
        {
            var r = new ushort[768];
            for (int c = 0; c < 3; c++) for (int i = 0; i < 256; i++) r[c * 256 + i] = (ushort)(i * 257);
            return r;
        }
        public static bool IsIdentity(ushort[] r)
        {
            if (r == null || r.Length != 768) return false;
            for (int c = 0; c < 3; c++) for (int i = 0; i < 256; i++) if (Math.Abs(r[c * 256 + i] - i * 257) > 256) return false;
            return true;
        }

        // colour temperature -> R, G, B multipliers (0..1), 6500 K = exactly 1, 1, 1 (Tanner Helland's fit, normalised to 6500 K)
        public static double[] Rgb(double kelvin)
        {
            var raw = RawRgb(kelvin); var n = RawRgb(Neutral);
            return new[] { Clamp01(raw[0] / n[0]), Clamp01(raw[1] / n[1]), Clamp01(raw[2] / n[2]) };
        }
        static double[] RawRgb(double kelvin)
        {
            var t = Math.Max(1000, Math.Min(40000, kelvin)) / 100.0;
            double r, g, b;
            if (t <= 66) r = 255; else r = 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            if (t <= 66) g = 99.4708025861 * Math.Log(t) - 161.1195681661; else g = 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            if (t >= 66) b = 255; else if (t <= 19) b = 0; else b = 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
            Func<double, double> c = v => Math.Max(0, Math.Min(255, v));
            return new[] { c(r), c(g), c(b) };
        }
        static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        // the temperature actually used for a strength (1 = all the way to `kelvin`, 0 = neutral)
        public static double Effective(int kelvin, double strength) { return Neutral - (Neutral - Math.Max(1000, Math.Min(Neutral, kelvin))) * Clamp01(strength); }

        // the ramp: `based` (the monitor's own ramp, or identity when null) times the tint
        public static ushort[] Ramp(int kelvin, double strength, ushort[] based)
        {
            var b = based != null && based.Length == 768 ? based : Identity();
            var m = Rgb(Effective(kelvin, strength));
            var r = new ushort[768];
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 256; i++)
                {
                    var v = b[c * 256 + i] * m[c];
                    r[c * 256 + i] = (ushort)Math.Max(0, Math.Min(65535, Math.Round(v)));
                }
            // keep every channel non-decreasing (a broken base ramp must not produce a jagged one)
            for (int c = 0; c < 3; c++) for (int i = 1; i < 256; i++) if (r[c * 256 + i] < r[c * 256 + i - 1]) r[c * 256 + i] = r[c * 256 + i - 1];
            return r;
        }

        // how far a ramp pulls any channel below identity (0 = not at all, 1 = to black)
        public static double Deviation(ushort[] r)
        {
            double worst = 0;
            for (int c = 0; c < 3; c++) for (int i = 1; i < 256; i++) worst = Math.Max(worst, (i * 257 - r[c * 256 + i]) / (double)(i * 257));
            return worst;
        }

        // tries the full tint, then weaker ones until Windows takes it. Returns the strength that worked, 0 = none did.
        public static double Apply(Func<ushort[], bool> set, int kelvin, ushort[] based)
        {
            foreach (var s in Steps) { try { if (set(Ramp(kelvin, s, based))) return s; } catch { } }
            return 0;
        }

        // "21:30" -> minutes after midnight; -1 if not a time
        public static int Minutes(string hhmm)
        {
            DateTime t;
            return DateTime.TryParseExact((hhmm ?? "").Trim(), new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.Hour * 60 + t.Minute : -1;
        }
        // is `now` inside from..to (which may wrap past midnight)? from == to = never
        public static bool InWindow(DateTime now, string from, string to)
        {
            int f = Minutes(from), e = Minutes(to); if (f < 0 || e < 0 || f == e) return false;
            int n = now.Hour * 60 + now.Minute;
            return f < e ? n >= f && n < e : n >= f || n < e;
        }
    }
}
