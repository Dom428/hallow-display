// Hallow Display - talking to monitors over DDC/CI without making them stutter.
// DDC/CI is a slow I2C link inside the video cable: one write takes ~40-60 ms and many monitors drop or garble commands that come
// faster than every ~50-100 ms. So brightness from a slider is coalesced: each monitor keeps only the newest value asked for, and a
// write goes out at most once per 150 ms per monitor (measured from the end of the previous write). Values already on the monitor
// aren't sent again. What a monitor can do (does it answer at all, contrast, power) is asked once and cached in caps.json -
// asking again is a button ("Check again"), because the capabilities request alone can take a second or two.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowDisplay
{
    [DataContract]
    public class Caps
    {
        [DataMember] public bool Ddc;           // answered a DDC/CI brightness read
        [DataMember] public bool Brightness, Contrast, Power;
        [DataMember] public string PowerValues; // from the capabilities string, e.g. "01 04 05"
        [DataMember] public string Raw;         // 1.1: the whole capabilities string (which VCP codes - input, volume, colour preset - it lists)
        [DataMember] public string Reason;      // why not, in words
        [DataMember] public string Checked;     // yyyy-MM-dd
    }

    public class CapsCache
    {
        readonly string file; readonly object gate = new object();
        Dictionary<string, Caps> map = new Dictionary<string, Caps>();
        public CapsCache(string path) { file = path; Load(); }
        static DataContractJsonSerializer Ser() { return new DataContractJsonSerializer(typeof(Dictionary<string, Caps>), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); }
        void Load()
        {
            try { if (file != null && File.Exists(file)) using (var f = File.OpenRead(file)) map = (Dictionary<string, Caps>)Ser().ReadObject(f) ?? new Dictionary<string, Caps>(); }
            catch { map = new Dictionary<string, Caps>(); }
        }
        public Caps Get(string id) { lock (gate) { Caps c; return id != null && map.TryGetValue(id, out c) ? c : null; } }
        // fresh enough to trust: checked within 30 days
        public Caps Fresh(string id, DateTime now)
        {
            var c = Get(id); DateTime t;
            if (c == null || !DateTime.TryParse(c.Checked, out t)) return null;
            return (now - t).TotalDays <= 30 ? c : null;
        }
        public void Put(string id, Caps c)
        {
            if (id == null || c == null) return;
            if (c.Checked == null) c.Checked = DateTime.Now.ToString("yyyy-MM-dd");
            lock (gate) { map[id] = c; Save(); }
        }
        public void Forget(string id) { lock (gate) { if (map.Remove(id)) Save(); } }
        public int Count { get { lock (gate) return map.Count; } }
        void Save()
        {
            if (file == null || DisplaySettings.Frozen) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var tmp = file + ".tmp";
                using (var f = File.Create(tmp)) Ser().WriteObject(f, map);
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            catch { }
        }

        // MCCS capabilities string: "(prot(monitor)type(lcd)model(S2721DGF)cmds(01 02 03 07 0C E3 F3)vcp(02 04 05 08 10 12 14(05 08 0B) D6(01 04 05) ...)mccs_ver(2.1))"
        public static List<string> VcpCodes(string caps)
        {
            var list = new List<string>();
            var body = Section(caps, "vcp"); if (body == null) return list;
            int depth = 0; var tok = "";
            foreach (var ch in body)
            {
                // real monitors write "60(0F 11 12 13)62" - no space after a value list - so a bracket ends a code too
                if (ch == '(') { if (depth == 0 && tok.Length > 0) { list.Add(tok.ToUpperInvariant()); tok = ""; } depth++; continue; }
                if (ch == ')') { if (depth > 0) depth--; continue; }
                if (depth > 0) continue;
                if (char.IsWhiteSpace(ch)) { if (tok.Length > 0) list.Add(tok.ToUpperInvariant()); tok = ""; } else tok += ch;
            }
            if (tok.Length > 0) list.Add(tok.ToUpperInvariant());
            return list.Where(t => Regex.IsMatch(t, "^[0-9A-F]{2}$")).ToList();
        }
        // the values listed for one VCP code, e.g. D6 -> "01 04 05"
        public static string VcpValues(string caps, string code)
        {
            var body = Section(caps, "vcp"); if (body == null) return null;
            var m = Regex.Match(body, "(?:^|[\\s)])" + code + "\\s*\\(([0-9A-Fa-f ]*)\\)", RegexOptions.IgnoreCase);
            return m.Success ? Regex.Replace(m.Groups[1].Value.Trim().ToUpperInvariant(), "\\s+", " ") : null;
        }
        static string Section(string caps, string name)
        {
            if (string.IsNullOrEmpty(caps)) return null;
            var i = caps.IndexOf(name + "(", StringComparison.OrdinalIgnoreCase); if (i < 0) return null;
            int start = i + name.Length + 1, depth = 1;
            for (int j = start; j < caps.Length; j++)
            {
                if (caps[j] == '(') depth++;
                else if (caps[j] == ')' && --depth == 0) return caps.Substring(start, j - start);
            }
            return caps.Substring(start);
        }
    }

    // The coalescing throttle itself, with no threads and an injectable clock (so tests can drive it exactly).
    public class Coalescer
    {
        public readonly int MinGapMs;
        readonly Func<DateTime> now;
        class Slot { public int Want = -1, OnDevice = -1; public DateTime LastEnd = DateTime.MinValue; public bool Busy; public int Fails; }
        readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>();
        public Coalescer(int minGapMs, Func<DateTime> clock) { MinGapMs = minGapMs; now = clock ?? (() => DateTime.UtcNow); }
        Slot Of(string key) { Slot s; if (!slots.TryGetValue(key, out s)) slots[key] = s = new Slot(); return s; }

        // the newest wish replaces any older one that hasn't gone out yet
        public void Request(string key, int value) { var s = Of(key); s.Want = value; s.Fails = 0; }
        // what the device has now (after a read), so an equal wish isn't sent
        public void Known(string key, int value) { Of(key).OnDevice = value; }
        // 1.8: something else (a game profile) wrote this value in its fixed order: it's on the device and it's the newest wish - without
        // this an older slider value would count as "not sent yet" and go out again
        public void Settled(string key, int value) { var s = Of(key); s.Want = s.OnDevice = value; s.Fails = 0; }
        // 1.8: the device may have changed it by itself (a new picture mode resets things): nothing waiting, nothing known
        public void Unknown(string key) { var s = Of(key); s.Want = s.OnDevice = -1; s.Fails = 0; }
        public int Wanted(string key) { Slot s; return slots.TryGetValue(key, out s) ? s.Want : -1; }

        // writes allowed to start now; each is marked busy until Done()
        public List<KeyValuePair<string, int>> Due()
        {
            var t = now(); var due = new List<KeyValuePair<string, int>>();
            foreach (var kv in slots)
            {
                var s = kv.Value;
                if (s.Busy || s.Want < 0 || s.Want == s.OnDevice || s.Fails >= 3) continue;
                if ((t - s.LastEnd).TotalMilliseconds < MinGapMs) continue;
                s.Busy = true; due.Add(new KeyValuePair<string, int>(kv.Key, s.Want));
            }
            return due;
        }
        // a write finished (ok or not); the gap is measured from here
        public void Done(string key, int value, bool ok)
        {
            var s = Of(key); s.Busy = false; s.LastEnd = now();
            if (ok) { s.OnDevice = value; s.Fails = 0; } else s.Fails++;
        }
        // how long until the next write could start; null = nothing waiting
        public TimeSpan? NextIn()
        {
            var t = now(); TimeSpan? best = null;
            foreach (var s in slots.Values)
            {
                if (s.Busy || s.Want < 0 || s.Want == s.OnDevice || s.Fails >= 3) continue;
                var wait = TimeSpan.FromMilliseconds(Math.Max(0, MinGapMs - (t - s.LastEnd).TotalMilliseconds));
                if (best == null || wait < best) best = wait;
            }
            return best;
        }
        public bool Idle { get { return !slots.Values.Any(s => s.Busy || (s.Want >= 0 && s.Want != s.OnDevice && s.Fails < 3)); } }
    }

    // A background thread that drains the coalescer: "brightness:<id>" / "contrast:<id>" keys -> hardware writes.
    public class ControlPump : IDisposable
    {
        public const int GapMs = 150;
        readonly Coalescer q;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Func<string, int, bool> write;   // (key, value) -> ok
        volatile bool stop; Thread thread;
        public event Action<string, int, bool> Written;   // (key, value, ok) - from the pump thread

        public ControlPump(Func<string, int, bool> writer) { write = writer; q = new Coalescer(GapMs, null); }
        public void Request(string key, int value)
        {
            lock (gate) q.Request(key, value);
            lock (gate) if (thread == null && !stop) { thread = new Thread(Loop) { IsBackground = true, Name = "monitor controls" }; thread.Start(); }
            wake.Set();
        }
        public void Known(string key, int value) { lock (gate) q.Known(key, value); }
        public void Settled(string key, int value) { lock (gate) q.Settled(key, value); }   // 1.8
        public void Unknown(string key) { lock (gate) q.Unknown(key); }
        public bool Idle { get { lock (gate) return q.Idle; } }
        void Loop()
        {
            while (!stop)
            {
                List<KeyValuePair<string, int>> due; TimeSpan? next;
                lock (gate) { due = q.Due(); }
                foreach (var d in due)
                {
                    bool ok = false; try { ok = write(d.Key, d.Value); } catch { }
                    lock (gate) q.Done(d.Key, d.Value, ok);
                    var w = Written; if (w != null) try { w(d.Key, d.Value, ok); } catch { }
                }
                lock (gate) next = q.NextIn();
                if (due.Count > 0 && next.HasValue && next.Value == TimeSpan.Zero) continue;
                wake.WaitOne(next.HasValue ? (int)Math.Max(5, next.Value.TotalMilliseconds) : 2000);
            }
        }
        // waits (up to ms) for the queue to drain - used on exit so the last value isn't lost
        public void Flush(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!Idle && DateTime.UtcNow < end) Thread.Sleep(20); }
        public void Dispose() { stop = true; wake.Set(); }
    }
}
