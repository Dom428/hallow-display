// Hallow Display 1.1 - smooth brightness fades and brightness presets.
// A fade never sends more than the DDC/CI throttle allows: it only keeps updating the *wish* (an eased value along the way) and the
// coalescing throttle in Ddc.cs sends whatever is newest when the monitor is free (one write per 150 ms per monitor, counted from the
// end of the last write). So a 1-second fade is ~5 writes on a DDC monitor, and the last one is always the target.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowDisplay
{
    public static class FadeMath
    {
        public const int MaxMs = 1000;
        public static int Clamp(int ms) { return Math.Max(0, Math.Min(MaxMs, ms)); }
        public static double Ease(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }   // smoothstep: slow start, slow end
        public static int At(int from, int to, int ms, double elapsedMs)
        {
            if (ms <= 0 || elapsedMs >= ms) return to;
            return (int)Math.Round(from + (to - from) * Ease(elapsedMs / ms));
        }
        // the most distinct values a fade of `ms` can put on a DDC monitor (write time + the throttle gap per step, plus the start)
        public static int MaxWrites(int ms, int gapMs, int writeMs) { return Math.Max(1, ms / Math.Max(1, gapMs + writeMs) + 1); }
    }

    // pure (no threads, injectable clock): which value each monitor should be asked for right now
    public class Fader
    {
        class Run { public int From, To, Ms, Last = int.MinValue; public DateTime Start; }
        readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();
        readonly Func<DateTime> now;
        public Fader(Func<DateTime> clock) { now = clock ?? (() => DateTime.UtcNow); }

        // a new fade for this key replaces a running one and starts from where that one is now (no jump back)
        public void Start(string key, int from, int to, int ms)
        {
            Run r; if (runs.TryGetValue(key, out r)) from = Value(r);
            runs[key] = new Run { From = from, To = to, Ms = FadeMath.Clamp(ms), Start = now() };
        }
        public void Cancel(string key) { runs.Remove(key); }
        public void CancelAll() { runs.Clear(); }
        public bool Active { get { return runs.Count > 0; } }
        public bool Running(string key) { return runs.ContainsKey(key); }
        public int? Target(string key) { Run r; return runs.TryGetValue(key, out r) ? (int?)r.To : null; }
        int Value(Run r) { return FadeMath.At(r.From, r.To, r.Ms, (now() - r.Start).TotalMilliseconds); }

        // values that changed since the last tick; a finished fade hands out its target (once) and is dropped
        public List<KeyValuePair<string, int>> Tick()
        {
            var outv = new List<KeyValuePair<string, int>>();
            foreach (var kv in runs.ToList())
            {
                var r = kv.Value; var v = Value(r);
                if (v != r.Last) { outv.Add(new KeyValuePair<string, int>(kv.Key, v)); r.Last = v; }
                if ((now() - r.Start).TotalMilliseconds >= r.Ms) runs.Remove(kv.Key);
            }
            return outv;
        }
        // quit / flush: every fade straight to its target
        public List<KeyValuePair<string, int>> FinishAll()
        {
            var l = runs.Select(kv => new KeyValuePair<string, int>(kv.Key, kv.Value.To)).ToList(); runs.Clear(); return l;
        }
    }

    // "Day", "Night", "Movie" and your own: one level for every monitor, or a level per monitor (saved from the current levels)
    [DataContract]
    public class BrightnessPreset
    {
        [DataMember] public string Id;                          // "day", "night", "movie", "custom1" ...
        [DataMember] public string Name;
        [DataMember] public int Level = -1;                     // every monitor (-1 = only the per-monitor levels)
        [DataMember] public Dictionary<string, int> Monitors;   // monitor id -> level (wins over Level)
        [OnDeserializing] void D(StreamingContext c) { Level = -1; }
        public bool BuiltIn { get { return Presets.BuiltIns.Contains(Id); } }
        public int For(string monitorId) { int v; if (Monitors != null && monitorId != null && Monitors.TryGetValue(monitorId, out v)) return v; return Level; }
        public string Summary()
        {
            if (Monitors != null && Monitors.Count > 0) return "a level per monitor" + (Level >= 0 ? " (others " + Level + "%)" : "");
            return Level >= 0 ? Level + "% on every monitor" : "changes nothing";
        }
    }

    public static class Presets
    {
        public static readonly string[] BuiltIns = { "day", "night", "movie" };
        public static List<BrightnessPreset> Defaults()
        {
            return new List<BrightnessPreset> {
                new BrightnessPreset { Id = "day", Name = "Day", Level = 80 },
                new BrightnessPreset { Id = "night", Name = "Night", Level = 25 },
                new BrightnessPreset { Id = "movie", Name = "Movie", Level = 50 } };
        }
        // built-ins always there (in front), levels in range, ids unique
        public static List<BrightnessPreset> Fix(List<BrightnessPreset> l)
        {
            var outl = new List<BrightnessPreset>();
            foreach (var d in Defaults()) { var have = l == null ? null : l.FirstOrDefault(p => p != null && p.Id == d.Id); outl.Add(have ?? d); }
            if (l != null) foreach (var p in l) if (p != null && !string.IsNullOrWhiteSpace(p.Id) && !outl.Any(o => o.Id == p.Id)) outl.Add(p);
            foreach (var p in outl)
            {
                if (string.IsNullOrWhiteSpace(p.Name)) p.Name = p.Id;
                p.Level = p.Level < 0 ? -1 : Math.Min(100, p.Level);
                if (p.Monitors != null) foreach (var k in p.Monitors.Keys.ToList()) p.Monitors[k] = Math.Max(0, Math.Min(100, p.Monitors[k]));
                if (p.Level < 0 && (p.Monitors == null || p.Monitors.Count == 0)) p.Level = 50;
            }
            return outl;
        }
        // by id, then name, then the start of a name ("mov")
        public static BrightnessPreset Find(List<BrightnessPreset> l, string sel)
        {
            if (l == null || string.IsNullOrWhiteSpace(sel)) return null; sel = sel.Trim();
            return l.FirstOrDefault(p => string.Equals(p.Id, sel, StringComparison.OrdinalIgnoreCase))
                ?? l.FirstOrDefault(p => string.Equals(p.Name, sel, StringComparison.OrdinalIgnoreCase))
                ?? l.FirstOrDefault(p => p.Name.StartsWith(sel, StringComparison.OrdinalIgnoreCase));
        }
        public static string NewId(List<BrightnessPreset> l) { int i = 1; while (l.Any(p => p.Id == "custom" + i)) i++; return "custom" + i; }
        // a custom preset from the levels the monitors have now
        public static BrightnessPreset FromCurrent(List<BrightnessPreset> l, string name, IEnumerable<Monitor> mons)
        {
            var p = new BrightnessPreset { Id = NewId(l), Name = string.IsNullOrWhiteSpace(name) ? "My preset" : name.Trim(), Monitors = new Dictionary<string, int>() };
            foreach (var m in mons) if (m.CanBrightness && m.Brightness >= 0) p.Monitors[m.Id] = m.Brightness;
            p.Level = p.Monitors.Count == 0 ? 50 : (int)Math.Round(p.Monitors.Values.Average());
            return p;
        }
        // the hotkey / Hub "next preset": the one after the last one used, round and round
        public static BrightnessPreset Next(List<BrightnessPreset> l, string lastId)
        {
            if (l == null || l.Count == 0) return null;
            var i = l.FindIndex(p => p.Id == lastId);
            return l[(i + 1) % l.Count];
        }
    }
}
