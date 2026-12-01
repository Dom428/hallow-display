// Hallow Display 1.2 - the controller's new parts: colour temperature per monitor (and from a game profile), the brightness OSD, and
// the "only this screen" / "all screens back" / "save this layout" / "next colour temperature" hotkeys.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace HallowDisplay
{
    public partial class Controller
    {
        bool rampsOff;                 // NightOff(): every ramp back for a moment (quit, update)
        BrightnessOsd osd;
        public string LastOsd;         // what the OSD last showed (tests), or why it didn't
        // a full-screen game (or app) in front: no OSD over it - tests replace this
        public Func<bool> FullscreenInFront = () => !Paths.TestMode && GameWatcher.FullscreenOn;
        public Func<Monitor> PointerMonitor;   // the screen with the pointer (tests set it; null = ask Windows)
        Monitor Pointer() { return PointerMonitor != null ? PointerMonitor() : MonitorUnderCursor(); }

        // ---- colour temperature: a running game's profile wins, then the monitor's own setting, else neutral
        public int ProfileTemp(Monitor m)
        {
            GameProfile p; var g = Engine.ActiveGame;
            if (g == null || !S.Profiles.TryGetValue(g, out p) || p == null) return 0;
            var ms = p.For(m.Id); return ms != null && ms.Kelvin > 0 ? ms.Kelvin : 0;
        }
        public int OwnTemp(Monitor m) { int k; return S.ColourTemp != null && S.ColourTemp.TryGetValue(m.Id, out k) && k > 0 ? k : ColourTemp.Neutral; }
        public int TempFor(Monitor m)
        {
            if (rampsOff || m == null) return ColourTemp.Neutral;
            var p = ProfileTemp(m); if (p > 0) return p;
            var s = SunTempOf(m); return s > 0 ? s : OwnTemp(m);   // 1.5: following the sun, the monitor's own colour is its day colour
        }
        public void SetTemp(Monitor m, int kelvin)
        {
            if (m == null) return;
            var k = ColourTemp.Clamp(kelvin);
            if (k == ColourTemp.Neutral) S.ColourTemp.Remove(m.Id); else S.ColourTemp[m.Id] = k;
            S.Save(); UpdateSunTemp(true); ApplyNight(false); RefreshViews(); WriteStatus(false);
        }
        // warm -> neutral -> cool -> warm for one monitor (a custom value goes to neutral)
        public string CycleTemp(Monitor m)
        {
            if (m == null) return "No monitor";
            var k = OwnTemp(m); var next = k == ColourTemp.Warm ? ColourTemp.Neutral : k == ColourTemp.Neutral ? ColourTemp.Cool : k == ColourTemp.Cool ? ColourTemp.Warm : ColourTemp.Neutral;
            SetTemp(m, next);
            return m.Short + ": " + ColourTemp.Text(next) + (ProfileTemp(m) > 0 ? " (the game profile's colour is on now)" : "");
        }
        public string ProfileSummary(ProfileResult r, GameProfile p)
        {
            var parts = new List<string>(); if (r.Done.Count > 0 || r.Problems.Count > 0) parts.Add(r.Summary);
            foreach (var ms in p.Monitors.Where(x => x.Kelvin > 0))
            {
                var m = Mons.FirstOrDefault(x => x.Id == ms.MonitorId); if (m == null) continue;
                parts.Add(m.Short + " colour " + ColourTemp.Text(ms.Kelvin) + (m.HdrOn ? " (no effect in HDR)" : ""));
            }
            return parts.Count == 0 ? "Nothing to change." : string.Join("; ", parts);
        }

        // ---- the "only this screen" hotkey follows the pointer: on another screen it moves there; on the kept one it brings all back
        public void OnlyHotkey()
        {
            var here = Pointer();
            if (OnlyOn && here != null && here.Id != OnlyKeep) { var e = OnlyThis(here); if (e != null) Flash("triangle-exclamation", e, 3); else Flash("display", "Only " + here.Short, 1.5); return; }
            if (OnlyOn) { OnlyOff(); Flash("display", "All screens are back", 1.5); return; }
            var err = OnlyThis(here); Flash(err != null ? "triangle-exclamation" : "display", err ?? "Only " + (here == null ? "this screen" : here.Short) + " - the same key brings the others back", err != null ? 3 : 2);
        }

        // ---- the brightness OSD (hotkeys, scrolling over the icon, Hub's wheel, presets)
        public void ShowOsd(string heading)
        {
            if (SnapMode) return;
            var lines = OsdModel.Lines(Physical, TargetOf);
            if (lines.Count == 0) { LastOsd = "nothing to show"; return; }
            var text = heading + ": " + string.Join(", ", lines.Select(l => l.Name + " " + l.Level + "%"));
            if (FullscreenInFront()) { LastOsd = "skipped (full-screen game in front) - " + text; return; }
            if (!S.Osd)
            {
                LastOsd = "off - " + text;
                Flash("sun", heading == "Brightness" ? "Brightness " + (int)Math.Round(lines.Average(l => l.Level)) + "%" : "Brightness preset: " + heading, 1.2);
                return;
            }
            LastOsd = text;
            if (Paths.TestMode) { if (Notice.Log != null) Notice.Log("osd | " + text); return; }
            if (osd == null) osd = new BrightnessOsd();
            osd.Pop(heading, lines);
        }
        public void CloseOsd() { if (osd != null) { try { osd.Close(); } catch { } osd = null; } }
    }
}
