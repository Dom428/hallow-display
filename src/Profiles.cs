// Hallow Display - per-game display profiles, the 15-second test, and the restore journal that makes both crash-safe.
// Order matters and is fixed:
//   apply   = write restore.json (the "before" of everything that will change) and flush it -> modes -> HDR -> brightness
//   restore = brightness -> HDR -> modes -> remove that part of restore.json
// If Hallow Display dies in between, the next start finds restore.json and puts everything back before doing anything else.
// Modes: only ones the monitor reports (EnumDisplaySettings), and ChangeDisplaySettingsEx(CDS_TEST) must say yes first.
// Game-profile modes are never written to Windows' saved settings (a reboot puts the normal mode back too); a mode picked in
// the window is only saved after "Keep" in the 15-second test.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowDisplay
{
    [DataContract]
    public class SavedState
    {
        [DataMember] public string MonitorId, Name;
        [DataMember] public int Width, Height, Hz;   // 0 = mode not touched
        [DataMember] public bool? Hdr;               // null = HDR not touched
        [DataMember] public int Brightness = -1;     // -1 = brightness not touched
        [DataMember] public bool Icc;                // 1.4: the colour profile was changed - IccPerUser / IccDefault are the "before"
        [DataMember] public bool IccPerUser;
        [DataMember] public string IccDefault;
        [OnDeserializing] void D(StreamingContext c) { Brightness = -1; }
        public DisplayMode Mode { get { return Width > 0 ? new DisplayMode(Width, Height, Hz) : null; } }
    }

    [DataContract]
    public class Journal
    {
        [DataMember] public string Game, GameName;            // the game whose profile is on
        [DataMember] public List<SavedState> Profile;         // before the profile (null = no profile on)
        [DataMember] public List<SavedState> Trial;           // before a 15-second test (null = none running)
        [DataMember] public Dictionary<string, string> Gamma; // monitor id -> its ramp before night mode (base64, 1536 bytes)
        [DataMember] public List<string> Standby;             // monitors "Only this screen" put in DDC/CI standby
        [DataMember] public string Written;
        public bool Empty { get { return Profile == null && Trial == null && (Gamma == null || Gamma.Count == 0) && (Standby == null || Standby.Count == 0); } }
    }

    public class JournalStore
    {
        public readonly string FilePath;
        public Journal Current = new Journal();
        public Action<string> OnWrite;   // tests: "journal-write" / "journal-delete" into the same log as the hardware calls
        public JournalStore(string path) { FilePath = path; }
        public bool Load() { var j = JsonFile.Read<Journal>(FilePath); Current = j ?? new Journal(); return j != null && !j.Empty; }
        // returns false if the file couldn't be written - then nothing may be changed
        public bool Save()
        {
            if (Current.Empty)
            {
                try { if (System.IO.File.Exists(FilePath)) System.IO.File.Delete(FilePath); } catch { return false; }
                if (OnWrite != null) OnWrite("journal-delete");
                return true;
            }
            Current.Written = DateTime.Now.ToString("s");
            var ok = JsonFile.Write(FilePath, Current);
            if (ok && OnWrite != null) OnWrite("journal-write");
            return ok;
        }
        public static string Pack(ushort[] ramp) { if (ramp == null) return null; var b = new byte[ramp.Length * 2]; Buffer.BlockCopy(ramp, 0, b, 0, b.Length); return Convert.ToBase64String(b); }
        public static ushort[] Unpack(string s)
        {
            try { var b = Convert.FromBase64String(s ?? ""); if (b.Length != 1536) return null; var r = new ushort[768]; Buffer.BlockCopy(b, 0, r, 0, b.Length); return r; }
            catch { return null; }
        }
    }

    // ---- which mode a setting means, and whether it's allowed
    public static class ModeCheck
    {
        // a profile setting on top of the current mode: width/height 0 = keep the size, hz 0 = keep the refresh rate (or the
        // highest one the new size has when the current rate isn't offered there). null + why when the monitor doesn't offer it.
        public static DisplayMode Resolve(List<DisplayMode> offered, DisplayMode current, int width, int height, int hz, out string why)
        {
            why = null;
            if (offered == null || offered.Count == 0) { why = "the monitor reports no modes"; return null; }
            int w = width > 0 ? width : current.Width, h = height > 0 ? height : current.Height;
            var atSize = offered.Where(m => m.Width == w && m.Height == h).ToList();
            if (atSize.Count == 0) { why = w + " x " + h + " isn't offered by this monitor"; return null; }
            if (hz > 0)
            {
                var exact = atSize.FirstOrDefault(m => m.Hz == hz);
                if (exact == null) { why = hz + " Hz isn't offered at " + w + " x " + h; return null; }
                return exact.Copy();
            }
            var keep = atSize.FirstOrDefault(m => m.Hz == current.Hz);
            return (keep ?? atSize.OrderByDescending(m => m.Hz).First()).Copy();
        }
        public static bool Offered(List<DisplayMode> offered, DisplayMode d) { return d != null && offered != null && offered.Any(m => m.Same(d)); }
        // the one way modes are changed: listed by the monitor, CDS_TEST ok, then the change. Returns null or why not.
        public static string Change(IDisplayHardware hw, Monitor m, DisplayMode d, bool persist)
        {
            if (!Offered(hw.Modes(m), d)) return d + " isn't offered by " + m.Short;
            var t = hw.TestMode(m, d);
            if (t != DispChange.Successful) return m.Short + ": " + DispChange.Text(t);
            var r = hw.SetMode(m, d, persist);
            return r == DispChange.Successful ? null : m.Short + ": " + DispChange.Text(r);
        }
    }

    public class ProfileResult
    {
        public bool Ok; public List<string> Done = new List<string>(), Problems = new List<string>();
        public string Summary { get { return Done.Count == 0 && Problems.Count == 0 ? "Nothing to change." : string.Join("; ", Done.Concat(Problems)); } }
    }

    public class ProfileEngine
    {
        readonly IDisplayHardware hw; readonly JournalStore journal;
        public Func<List<Monitor>> Monitors;                  // fresh list (the controller's, with brightness support filled in)
        public Action<Monitor, int> BrightnessWritten;        // keep the slider / throttle in step
        public IColourSystem Colour;                          // 1.4: colour profiles (a 15-second test like modes and HDR)
        public ProfileEngine(IDisplayHardware hardware, JournalStore j, Func<List<Monitor>> monitors) { hw = hardware; journal = j; Monitors = monitors; }
        public Journal J { get { return journal.Current; } }
        public string ActiveGame { get { return J.Profile != null ? J.Game : null; } }
        public string ActiveName { get { return J.Profile != null ? (J.GameName ?? J.Game) : null; } }
        public bool TrialRunning { get { return J.Trial != null; } }

        // ================================================================ game profiles
        public ProfileResult Apply(GameProfile p)
        {
            var res = new ProfileResult();
            if (J.Profile != null) Restore();
            var mons = Monitors();
            var parts = p.Monitors.Where(s => s.ChangesSomething).Select(s => new { S = s, M = mons.FirstOrDefault(m => m.Id == s.MonitorId) }).ToList();
            foreach (var x in parts.Where(x => x.M == null)) res.Problems.Add((x.S.MonitorName ?? "A monitor") + " isn't connected");
            parts = parts.Where(x => x.M != null).ToList();
            if (parts.Count == 0) { res.Ok = true; return res; }

            // 1. what each monitor is like now - only the things this profile changes - on disk first
            var plan = new List<Tuple<Monitor, MonitorSetting, DisplayMode>>();
            var before = new List<SavedState>();
            foreach (var x in parts)
            {
                var st = new SavedState { MonitorId = x.M.Id, Name = x.M.Short };
                DisplayMode target = null;
                if (x.S.Width > 0 || x.S.Hz > 0)
                {
                    string why; target = ModeCheck.Resolve(hw.Modes(x.M), x.M.Mode, x.S.Width, x.S.Height, x.S.Hz, out why);
                    if (target == null) res.Problems.Add(x.M.Short + ": " + why);
                    else if (target.Same(x.M.Mode)) target = null;
                    else { st.Width = x.M.Mode.Width; st.Height = x.M.Mode.Height; st.Hz = x.M.Mode.Hz; }
                }
                if (x.S.Hdr.HasValue && x.M.HdrSupported && x.M.HdrOn != x.S.Hdr.Value) st.Hdr = x.M.HdrOn;
                else if (x.S.Hdr.HasValue && !x.M.HdrSupported) res.Problems.Add(x.M.Short + " has no HDR");
                if (x.S.Brightness >= 0 && x.M.CanBrightness)
                {
                    var b = x.M.Brightness >= 0 ? x.M.Brightness : hw.ReadBrightness(x.M);
                    if (b >= 0 && b != x.S.Brightness) st.Brightness = b;
                }
                else if (x.S.Brightness >= 0) res.Problems.Add(x.M.Short + ": no brightness control");
                before.Add(st); plan.Add(Tuple.Create(x.M, x.S, target));
            }
            J.Game = p.Key; J.GameName = p.Name; J.Profile = before;
            if (!journal.Save()) { J.Profile = null; J.Game = J.GameName = null; res.Problems.Insert(0, "Couldn't write the restore file, so nothing was changed"); return res; }

            // 2. modes
            foreach (var x in plan.Where(x => x.Item3 != null))
            {
                var err = ModeCheck.Change(hw, x.Item1, x.Item3, false);
                if (err == null) { res.Done.Add(x.Item1.Short + " " + x.Item3); x.Item1.Mode = x.Item3.Copy(); }
                else { res.Problems.Add(err); Forget(x.Item1.Id, "mode"); }
            }
            // 3. HDR
            foreach (var x in plan)
            {
                var st = before.First(b => b.MonitorId == x.Item1.Id);
                if (!st.Hdr.HasValue) continue;
                var on = x.Item2.Hdr.Value;
                if (hw.SetHdr(x.Item1, on)) { res.Done.Add(x.Item1.Short + " HDR " + (on ? "on" : "off")); x.Item1.HdrOn = on; }
                else { res.Problems.Add(x.Item1.Short + ": Windows didn't switch HDR " + (on ? "on" : "off")); Forget(x.Item1.Id, "hdr"); }
            }
            // 4. brightness
            foreach (var x in plan)
            {
                var st = before.First(b => b.MonitorId == x.Item1.Id);
                if (st.Brightness < 0) continue;
                if (hw.WriteBrightness(x.Item1, x.Item2.Brightness)) { res.Done.Add(x.Item1.Short + " brightness " + x.Item2.Brightness + "%"); x.Item1.Brightness = x.Item2.Brightness; if (BrightnessWritten != null) BrightnessWritten(x.Item1, x.Item2.Brightness); }
                else { res.Problems.Add(x.Item1.Short + ": the brightness didn't change"); Forget(x.Item1.Id, "brightness"); }
            }
            journal.Save();
            res.Ok = res.Problems.Count == 0;
            return res;
        }
        // a step that failed has nothing to undo
        void Forget(string id, string what)
        {
            var st = J.Profile == null ? null : J.Profile.FirstOrDefault(s => s.MonitorId == id); if (st == null) return;
            if (what == "mode") st.Width = st.Height = st.Hz = 0; else if (what == "hdr") st.Hdr = null; else st.Brightness = -1;
        }

        // brightness -> HDR -> modes, then that part of the journal goes
        public ProfileResult Restore()
        {
            var res = new ProfileResult { Ok = true };
            if (J.Profile == null) return res;
            res = Undo(J.Profile, false);
            J.Profile = null; J.Game = J.GameName = null;
            journal.Save();
            return res;
        }
        ProfileResult Undo(List<SavedState> states, bool persistModes)
        {
            var res = new ProfileResult();
            var mons = Monitors();
            Func<SavedState, Monitor> mon = s => mons.FirstOrDefault(m => m.Id == s.MonitorId);
            foreach (var s in states.Where(s => s.Brightness >= 0))
            {
                var m = mon(s); if (m == null) { res.Problems.Add((s.Name ?? "A monitor") + " isn't connected"); continue; }
                if (hw.WriteBrightness(m, s.Brightness)) { res.Done.Add(m.Short + " brightness " + s.Brightness + "%"); m.Brightness = s.Brightness; if (BrightnessWritten != null) BrightnessWritten(m, s.Brightness); }
                else res.Problems.Add(m.Short + ": brightness not put back");
            }
            foreach (var s in states.Where(s => s.Hdr.HasValue))
            {
                var m = mon(s); if (m == null) continue;
                if (m.HdrOn == s.Hdr.Value) continue;
                if (hw.SetHdr(m, s.Hdr.Value)) { res.Done.Add(m.Short + " HDR " + (s.Hdr.Value ? "on" : "off")); m.HdrOn = s.Hdr.Value; }
                else res.Problems.Add(m.Short + ": HDR not put back");
            }
            foreach (var s in states.Where(s => s.Width > 0))
            {
                var m = mon(s); if (m == null) continue;
                var d = s.Mode; if (d.Same(m.Mode)) continue;
                var err = ModeCheck.Change(hw, m, d, persistModes);
                if (err == null) { res.Done.Add(m.Short + " " + d); m.Mode = d.Copy(); } else res.Problems.Add(err);
            }
            foreach (var s in states.Where(s => s.Icc))   // 1.4: the colour profile
            {
                var m = mon(s); if (m == null) { res.Problems.Add((s.Name ?? "A monitor") + " isn't connected"); continue; }
                if (Colour != null && Colour.Restore(m, new ColourState { PerUser = s.IccPerUser, UserDefault = s.IccDefault })) res.Done.Add(m.Short + " colour profile");
                else res.Problems.Add(m.Short + ": colour profile not put back");
            }
            res.Ok = res.Problems.Count == 0;
            return res;
        }

        // ================================================================ the 15-second test (a mode or HDR change from the window)
        public DateTime TrialStarted; public string TrialText;
        // mode / hdr: null = not changed. Returns null when the test started, or why not.
        public string StartTrial(Monitor m, DisplayMode mode, bool? hdr)
        {
            if (J.Trial != null) return "Another change is waiting for Keep or Go back";
            if (mode != null && mode.Same(m.Mode)) mode = null;
            if (hdr.HasValue && (!m.HdrSupported || hdr.Value == m.HdrOn)) hdr = null;
            if (mode == null && !hdr.HasValue) return "Nothing to change";
            if (mode != null)
            {
                if (!ModeCheck.Offered(hw.Modes(m), mode)) return mode + " isn't offered by " + m.Short;
                var t = hw.TestMode(m, mode);
                if (t != DispChange.Successful) return m.Short + ": " + DispChange.Text(t);
            }
            var st = new SavedState { MonitorId = m.Id, Name = m.Short };
            if (mode != null) { st.Width = m.Mode.Width; st.Height = m.Mode.Height; st.Hz = m.Mode.Hz; }
            if (hdr.HasValue) st.Hdr = m.HdrOn;
            J.Trial = new List<SavedState> { st };
            if (!journal.Save()) { J.Trial = null; return "Couldn't write the restore file, so nothing was changed"; }
            var parts = new List<string>();
            if (mode != null)
            {
                var from = m.Mode.ToString();
                var err = ModeCheck.Change(hw, m, mode, false);
                if (err != null) { J.Trial = null; journal.Save(); return err; }
                m.Mode = mode.Copy(); parts.Add(from + "  ->  " + mode);
            }
            if (hdr.HasValue)
            {
                if (!hw.SetHdr(m, hdr.Value))
                {
                    if (mode != null) { var back = Undo(J.Trial, false); }
                    J.Trial = null; journal.Save(); return m.Short + ": Windows didn't switch HDR " + (hdr.Value ? "on" : "off");
                }
                m.HdrOn = hdr.Value; parts.Add("HDR " + (hdr.Value ? "on" : "off"));
            }
            TrialStarted = DateTime.Now; TrialText = m.Short + ": " + string.Join(", ", parts);
            return null;
        }
        // 1.4: a colour profile for a monitor (file = null: reset to Windows' default, i.e. stop using your own profile for it) -
        // the same 15-second test: the "before" is on disk first, and doing nothing puts it back
        public string StartColourTrial(Monitor m, string file)
        {
            if (J.Trial != null) return "Another change is waiting for Keep or Go back";
            if (Colour == null || m == null) return "Colour profiles aren't available";
            if (file != null && !ColourText.ValidFile(file)) return "That isn't a colour profile";
            var now = Colour.Get(m);
            if (file == null && !now.PerUser) return m.Short + " already uses " + ColourText.DefaultName;
            if (file != null && now.PerUser && ColourText.Same(now.UserDefault, file)) return "Nothing to change";
            J.Trial = new List<SavedState> { new SavedState { MonitorId = m.Id, Name = m.Short, Icc = true, IccPerUser = now.PerUser, IccDefault = now.UserDefault } };
            if (!journal.Save()) { J.Trial = null; return "Couldn't write the restore file, so nothing was changed"; }
            var ok = file == null ? Colour.Restore(m, new ColourState { PerUser = false, UserDefault = now.UserDefault }) : Colour.SetProfile(m, file);
            if (!ok) { J.Trial = null; journal.Save(); return m.Short + ": Windows didn't switch the colour profile"; }
            TrialStarted = DateTime.Now;
            TrialText = m.Short + ": colour profile " + ColourText.Pretty(now.InUse) + "  ->  " + (file == null ? ColourText.DefaultName : ColourText.Pretty(file));
            return null;
        }
        // "Keep": the mode is now saved in Windows' settings like Windows' own dialog does
        public string KeepTrial()
        {
            if (J.Trial == null) return null;
            string err = null;
            var mons = Monitors();
            foreach (var s in J.Trial.Where(s => s.Width > 0))
            {
                var m = mons.FirstOrDefault(x => x.Id == s.MonitorId); if (m == null) continue;
                err = ModeCheck.Change(hw, m, m.Mode, true);
            }
            J.Trial = null; journal.Save(); TrialText = null;
            return err;
        }
        public ProfileResult RevertTrial()
        {
            if (J.Trial == null) return new ProfileResult { Ok = true };
            var r = Undo(J.Trial, false);
            J.Trial = null; journal.Save(); TrialText = null;
            return r;
        }

        // ================================================================ after a crash: everything in restore.json goes back
        public ProfileResult Recover(Action<Monitor, ushort[]> gamma, Action<Monitor> powerOn)
        {
            var res = new ProfileResult { Ok = true };
            if (J.Trial != null) { var r = Undo(J.Trial, false); res.Done.AddRange(r.Done); res.Problems.AddRange(r.Problems); J.Trial = null; }
            if (J.Profile != null) { var r = Undo(J.Profile, false); res.Done.AddRange(r.Done); res.Problems.AddRange(r.Problems); J.Profile = null; J.Game = J.GameName = null; }
            var mons = Monitors();
            if (J.Gamma != null)
                foreach (var kv in J.Gamma.ToList())
                {
                    var m = mons.FirstOrDefault(x => x.Id == kv.Key); var ramp = JournalStore.Unpack(kv.Value);
                    if (m != null && ramp != null && gamma != null) { gamma(m, ramp); res.Done.Add(m.Short + " colours"); }
                    J.Gamma.Remove(kv.Key);
                }
            if (J.Standby != null)
                foreach (var id in J.Standby.ToList())
                {
                    var m = mons.FirstOrDefault(x => x.Id == id);
                    if (m != null && powerOn != null) { powerOn(m); res.Done.Add(m.Short + " on"); }
                    J.Standby.Remove(id);
                }
            journal.Save();
            res.Ok = res.Problems.Count == 0;
            return res;
        }
    }
}
