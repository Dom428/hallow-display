// Hallow Display - window layouts per monitor setup. A setup is the set of connected monitors and their resolutions
// ("BNQ7F81-08c5@1920x1080|..."); for each setup the newest layout is kept automatically, plus layouts you name yourself.
// Windows are remembered relative to their monitor (so moving a monitor's position in Windows' settings doesn't break them) by
// program, window class and a hash of the title - the title itself is never stored, shown or sent.
// Restore rules (Plan): never moves Hallow Display's own windows, windows on another virtual desktop, full-screen windows or
// games, windows of programs running as administrator (Windows wouldn't allow it), or minimized windows; a window that was
// maximized is maximized on its old monitor again (even if it's maximized on another one now); everything is kept inside the
// monitor's work area.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace HallowDisplay
{
    [DataContract]
    public class WinPlace
    {
        [DataMember] public string MonitorId;
        [DataMember] public int X, Y, W, H;            // relative to the monitor's top-left corner
        [DataMember] public bool Max, Min;
        [DataMember] public string Process, Class, TitleHash;
        [DataMember] public long Handle;               // only meaningful until the window closes
    }

    [DataContract]
    public class SavedLayout
    {
        [DataMember] public string Name;               // null = the automatic one for this setup
        [DataMember] public string Setup;              // Layouts.Key
        [DataMember] public string SetupLabel;         // "3 monitors: ZOWIE XL LCD, ..."
        [DataMember] public string Saved;              // yyyy-MM-ddTHH:mm:ss
        [DataMember] public List<WinPlace> Windows = new List<WinPlace>();
    }

    [DataContract]
    public class LayoutFile
    {
        [DataMember] public List<SavedLayout> Auto = new List<SavedLayout>();
        [DataMember] public List<SavedLayout> Named = new List<SavedLayout>();
    }

    public class LayoutMove { public WinRec Win; public WinPlace From; public PxRect Target; public bool Maximize; }
    public class LayoutPlan
    {
        public List<LayoutMove> Moves = new List<LayoutMove>();
        public List<KeyValuePair<string, string>> Skipped = new List<KeyValuePair<string, string>>();   // (process, reason)
        public int AlreadyThere, NotOpen, Moved;
        public string Summary(int moved)
        {
            var s = moved + (moved == 1 ? " window" : " windows") + " put back";
            if (AlreadyThere > 0) s += ", " + AlreadyThere + " already in place";
            if (Skipped.Count > 0) s += ", " + Skipped.Count + " left alone (" + string.Join(", ", Skipped.GroupBy(k => k.Value).Select(g => g.Count() + " " + g.Key)) + ")";
            if (NotOpen > 0) s += ", " + NotOpen + " not open now";
            return s + ".";
        }
    }

    public static class Layouts
    {
        public static string Key(IEnumerable<Monitor> mons)
        {
            return string.Join("|", mons.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => m.Id + "@" + m.Mode.Width + "x" + m.Mode.Height));
        }
        public static string Label(IEnumerable<Monitor> mons)
        {
            var l = mons.ToList();
            return l.Count + (l.Count == 1 ? " monitor: " : " monitors: ") + string.Join(", ", l.OrderBy(m => m.Index).Select(m => m.Short + " " + m.Mode.Width + "x" + m.Mode.Height));
        }
        public static string TitleHash(string title)
        {
            if (string.IsNullOrEmpty(title)) return "";
            using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(title))).Replace("-", "").Substring(0, 12).ToLowerInvariant();
        }
        // windows a layout looks at: real app windows only
        public static bool Worth(WinRec w) { return !w.Own && !w.Tool && !w.Cloaked && !w.Fullscreen && !w.Game && !w.Normal.IsEmpty; }

        public static Monitor MonitorOf(PxRect r, List<Monitor> mons)
        {
            Monitor best = null; long area = 0;
            foreach (var m in mons) { var a = r.Intersect(m.Bounds).Area; if (a > area) { area = a; best = m; } }
            return best ?? mons.FirstOrDefault(m => m.Bounds.Contains(r.X + r.W / 2, r.Y + r.H / 2));
        }

        public static SavedLayout Capture(List<WinRec> wins, List<Monitor> mons, string name, DateTime now)
        {
            var l = new SavedLayout { Name = name, Setup = Key(mons), SetupLabel = Label(mons), Saved = now.ToString("s") };
            foreach (var w in wins.Where(Worth))
            {
                var r = w.Normal; var m = MonitorOf(w.Maximized ? w.Rect : r, mons);
                if (m == null) continue;
                l.Windows.Add(new WinPlace { MonitorId = m.Id, X = r.X - m.Bounds.X, Y = r.Y - m.Bounds.Y, W = r.W, H = r.H, Max = w.Maximized, Min = w.Minimized,
                    Process = w.Process, Class = w.Class, TitleHash = w.TitleHash, Handle = w.Handle.ToInt64() });
            }
            return l;
        }

        // the saved rectangle on today's monitor, kept inside its work area
        public static PxRect Target(WinPlace p, Monitor m)
        {
            var wa = m.Work.IsEmpty ? m.Bounds : m.Work;
            int w = Math.Min(Math.Max(p.W, 120), wa.W), h = Math.Min(Math.Max(p.H, 80), wa.H);
            int x = m.Bounds.X + p.X, y = m.Bounds.Y + p.Y;
            x = Math.Max(wa.X, Math.Min(x, wa.Right - w)); y = Math.Max(wa.Y, Math.Min(y, wa.Bottom - h));
            return new PxRect(x, y, w, h);
        }

        public static LayoutPlan Plan(SavedLayout l, List<WinRec> wins, List<Monitor> mons, bool weAreElevated)
        {
            var plan = new LayoutPlan();
            var used = new HashSet<IntPtr>();
            var places = l.Windows.ToList();
            // pass 1: the same window (handle still alive, same program); pass 2: program + class + title hash; pass 3: program + class if it's the only one
            var match = new Dictionary<WinPlace, WinRec>();
            foreach (var p in places)
            {
                var w = wins.FirstOrDefault(x => x.Handle.ToInt64() == p.Handle && x.Process == p.Process && x.Class == p.Class && !used.Contains(x.Handle));
                if (w != null) { match[p] = w; used.Add(w.Handle); }
            }
            foreach (var p in places.Where(p => !match.ContainsKey(p)))
            {
                var w = wins.FirstOrDefault(x => !used.Contains(x.Handle) && x.Process == p.Process && x.Class == p.Class && !string.IsNullOrEmpty(p.TitleHash) && x.TitleHash == p.TitleHash);
                if (w != null) { match[p] = w; used.Add(w.Handle); }
            }
            foreach (var g in places.Where(p => !match.ContainsKey(p)).GroupBy(p => p.Process + "\u0001" + p.Class).ToList())
            {
                var free = wins.Where(x => !used.Contains(x.Handle) && x.Process + "\u0001" + x.Class == g.Key).ToList();
                if (g.Count() == 1 && free.Count == 1) { match[g.First()] = free[0]; used.Add(free[0].Handle); }
            }
            foreach (var p in places)
            {
                WinRec w;
                if (!match.TryGetValue(p, out w)) { plan.NotOpen++; continue; }
                var why = SkipReason(p, w, mons, weAreElevated);
                if (why != null) { plan.Skipped.Add(new KeyValuePair<string, string>(w.Process, why)); continue; }
                var m = mons.First(x => x.Id == p.MonitorId);
                var target = Target(p, m);
                bool there = w.Maximized == p.Max && (p.Max ? MonitorOf(w.Rect, mons) == m && w.Normal.Same(target) : w.Rect.Same(target));
                if (there) { plan.AlreadyThere++; continue; }
                plan.Moves.Add(new LayoutMove { Win = w, From = p, Target = target, Maximize = p.Max });
            }
            return plan;
        }
        public static string SkipReason(WinPlace p, WinRec w, List<Monitor> mons, bool weAreElevated)
        {
            if (w.Own) return "Hallow Display";
            if (w.Cloaked) return "on another desktop";
            if (w.Fullscreen || w.Game) return "full screen / game";
            if (w.Elevated && !weAreElevated) return "run as administrator";
            if (w.Minimized) return "minimized";
            if (p.Min) return "minimized when saved";
            if (!mons.Any(m => m.Id == p.MonitorId)) return "monitor not connected";
            return null;
        }

        // moves the windows; returns how many moved. Failures (a window that closed, or refused) are added to the plan's skips.
        public static int Execute(LayoutPlan plan, IWindowSystem ws)
        {
            int moved = 0;
            foreach (var mv in plan.Moves)
            {
                string err;
                if (ws.Place(mv.Win, mv.Target, mv.Maximize, out err)) moved++;
                else plan.Skipped.Add(new KeyValuePair<string, string>(mv.Win.Process, err != null && err.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0 ? "run as administrator" : "refused"));
            }
            plan.Moved = moved;
            return moved;
        }
    }

    public class LayoutStore
    {
        readonly string file; public LayoutFile Data = new LayoutFile();
        public const int MaxSetups = 24;
        public LayoutStore(string path) { file = path; var d = path == null ? null : JsonFile.Read<LayoutFile>(path); if (d != null) { Data = d; if (Data.Auto == null) Data.Auto = new List<SavedLayout>(); if (Data.Named == null) Data.Named = new List<SavedLayout>(); } }
        public SavedLayout Auto(string setup) { return Data.Auto.FirstOrDefault(a => a.Setup == setup); }
        public SavedLayout Named(string name) { return Data.Named.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)); }
        public void PutAuto(SavedLayout l)
        {
            Data.Auto.RemoveAll(a => a.Setup == l.Setup); Data.Auto.Insert(0, l);
            while (Data.Auto.Count > MaxSetups) Data.Auto.RemoveAt(Data.Auto.Count - 1);
            Save();
        }
        public void PutNamed(SavedLayout l) { Data.Named.RemoveAll(a => string.Equals(a.Name, l.Name, StringComparison.OrdinalIgnoreCase)); Data.Named.Add(l); Save(); }
        public void ForgetAuto(string setup) { Data.Auto.RemoveAll(a => a.Setup == setup); Save(); }
        public void ForgetNamed(string name) { Data.Named.RemoveAll(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)); Save(); }
        public void Save() { if (file != null && !DisplaySettings.Frozen) JsonFile.Write(file, Data); }
    }
}
