// Hallow Display 1.1 - per-app rules: "always put Discord on the left monitor". A rule is applied once, when one of the program's
// windows appears (after it has settled for a moment, so the app's own "where was I" placement doesn't undo it) - never to windows
// that were already open, never to games, full-screen windows, admin windows, minimized or other-desktop windows, and nothing at all
// is moved while a game runs (new windows wait until it ends). Only the program name is stored (as for layouts: no titles).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowDisplay
{
    [DataContract]
    public class AppRule
    {
        [DataMember] public string Process;          // exe name, lower case, no ".exe" ("discord")
        [DataMember] public string MonitorId;
        [DataMember] public string MonitorName;      // shown when the monitor isn't connected
        [DataMember] public string Place = "keep";   // keep | max | left | right | top | bottom
        [DataMember] public bool On = true;
        [OnDeserializing] void D(StreamingContext c) { Place = "keep"; On = true; }
    }

    public static class AppRules
    {
        public static readonly string[] Places = { "keep", "max", "left", "right", "top", "bottom" };
        public static string PlaceName(string p)
        {
            switch (p)
            {
                case "max": return "maximized"; case "left": return "left half"; case "right": return "right half";
                case "top": return "top half"; case "bottom": return "bottom half";
            }
            return "same size and spot";
        }
        public static string Key(string process) { return GameWatcher.KeyOf(process ?? "") ?? (process ?? "").Trim().ToLowerInvariant(); }

        // 1.7: a program typed by hand or picked as an .exe file (it doesn't have to be running): "discord", "Discord.exe",
        // "C:\...\Discord.exe" or the same in quotes -> "discord". Only the name is kept - the file is never opened or started.
        public static string ParseProgram(string text, out string error)
        {
            error = null;
            var t = (text ?? "").Trim().Trim('"').Trim();
            if (t.Length == 0) { error = "Type a program's name (like discord or discord.exe) or pick its .exe file"; return null; }
            if (t.IndexOfAny(new[] { '*', '?', '<', '>', '|' }) >= 0) { error = "Just one program's name - no wildcards"; return null; }
            var slash = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
            var name = (slash >= 0 ? t.Substring(slash + 1) : t).Trim();
            if (name.Length == 0) { error = "That's a folder - pick the program's .exe file"; return null; }
            var dot = name.LastIndexOf('.');
            if (dot > 0)
            {
                var ext = name.Substring(dot).ToLowerInvariant();
                if (ext == ".exe") name = name.Substring(0, dot);
                else if (ext == ".lnk" || ext == ".url" || ext == ".bat" || ext == ".cmd" || ext == ".msi" || ext == ".appref-ms") { error = "That's a " + ext + " file - pick the program's .exe (a shortcut's Properties show where it is)"; return null; }
            }
            name = name.Trim().TrimEnd('.');
            if (name.Length == 0) { error = "Type a program's name (like discord or discord.exe) or pick its .exe file"; return null; }
            if (name.Length > 80) { error = "That name is too long for a program"; return null; }
            if (name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) { error = "That isn't a program name Windows allows"; return null; }
            return name.ToLowerInvariant();
        }
        // 1.7: programs that have a window open now (for the "Open now" chips and the "not running now" note on a rule)
        public static List<string> OpenPrograms(List<WinRec> wins)
        {
            if (wins == null) return new List<string>();
            return wins.Where(w => Layouts.Worth(w) && !string.IsNullOrEmpty(w.Process)).Select(w => Key(w.Process)).Where(k => k.Length > 0).Distinct().OrderBy(x => x).ToList();
        }

        // where the window goes on the rule's monitor (normal rectangle) and whether to maximize it there
        public static PxRect Target(AppRule r, WinRec w, Monitor to, List<Monitor> mons, out bool maximize)
        {
            maximize = r.Place == "max";
            var wa = to.Work.IsEmpty ? to.Bounds : to.Work;
            switch (r.Place)
            {
                case "left": return new PxRect(wa.X, wa.Y, wa.W / 2, wa.H);
                case "right": return new PxRect(wa.X + wa.W - wa.W / 2, wa.Y, wa.W / 2, wa.H);
                case "top": return new PxRect(wa.X, wa.Y, wa.W, wa.H / 2);
                case "bottom": return new PxRect(wa.X, wa.Y + wa.H - wa.H / 2, wa.W, wa.H / 2);
            }
            // keep (and max's normal rectangle): the same spot relative to its monitor, same size, kept inside the work area
            var from = Layouts.MonitorOf(w.Normal, mons) ?? to;
            var p = new WinPlace { X = w.Normal.X - from.Bounds.X, Y = w.Normal.Y - from.Bounds.Y, W = w.Normal.W, H = w.Normal.H };
            return Layouts.Target(p, to);
        }

        public static string SkipReason(WinRec w, bool weAreElevated, Func<string, bool> isGame)
        {
            if (w.Own) return "Hallow Display";
            if (w.Tool) return "tool window";
            if (w.Cloaked) return "on another desktop";
            if (w.Fullscreen || w.Game || (isGame != null && isGame(w.Process))) return "game / full screen";
            if (w.Elevated && !weAreElevated) return "run as administrator";
            if (w.Minimized) return "minimized";
            if (w.Normal.IsEmpty) return "no size";
            return null;
        }

        // moves for these windows (the ones that just appeared, or all of them for "Apply rules now")
        public static LayoutPlan Plan(List<AppRule> rules, List<WinRec> wins, List<Monitor> mons, bool weAreElevated, Func<string, bool> isGame)
        {
            var plan = new LayoutPlan();
            if (rules == null) return plan;
            foreach (var w in wins)
            {
                var r = rules.FirstOrDefault(x => x.On && x.Process == Key(w.Process));
                if (r == null) continue;
                var why = SkipReason(w, weAreElevated, isGame);
                if (why != null) { plan.Skipped.Add(new KeyValuePair<string, string>(w.Process, why)); continue; }
                var to = mons.FirstOrDefault(m => m.Id == r.MonitorId);
                if (to == null) { plan.Skipped.Add(new KeyValuePair<string, string>(w.Process, "monitor not connected")); continue; }
                bool max; var target = Target(r, w, to, mons, out max);
                bool there = w.Maximized == max && (max ? Layouts.MonitorOf(w.Rect, mons) == to : w.Rect.Same(target) || (r.Place == "keep" && Layouts.MonitorOf(w.Normal, mons) == to));
                if (there) { plan.AlreadyThere++; continue; }
                plan.Moves.Add(new LayoutMove { Win = w, Target = target, Maximize = max });
            }
            return plan;
        }
    }

    // which windows are new: the first look only remembers what's open; later, a window counts once it has been seen for settleMs
    public class NewWindowWatch
    {
        readonly Dictionary<long, DateTime> firstSeen = new Dictionary<long, DateTime>();
        readonly HashSet<long> handled = new HashSet<long>();
        readonly Func<DateTime> now; readonly int settleMs;
        bool primed;
        public NewWindowWatch(Func<DateTime> clock, int settle) { now = clock ?? (() => DateTime.UtcNow); settleMs = settle; }
        public bool Primed { get { return primed; } }
        public List<WinRec> Due(List<WinRec> all)
        {
            var t = now(); var live = new HashSet<long>(all.Select(w => w.Handle.ToInt64()));
            foreach (var h in handled.Where(h => !live.Contains(h)).ToList()) handled.Remove(h);
            foreach (var h in firstSeen.Keys.Where(h => !live.Contains(h)).ToList()) firstSeen.Remove(h);
            if (!primed) { foreach (var h in live) handled.Add(h); primed = true; return new List<WinRec>(); }
            var due = new List<WinRec>();
            foreach (var w in all)
            {
                var h = w.Handle.ToInt64(); if (handled.Contains(h)) continue;
                DateTime f; if (!firstSeen.TryGetValue(h, out f)) { firstSeen[h] = t; continue; }
                if ((t - f).TotalMilliseconds < settleMs) continue;
                due.Add(w);
            }
            return due;
        }
        public void Done(IEnumerable<WinRec> wins) { foreach (var w in wins) { handled.Add(w.Handle.ToInt64()); firstSeen.Remove(w.Handle.ToInt64()); } }
    }
}
