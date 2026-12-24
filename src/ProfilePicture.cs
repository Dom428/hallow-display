// Hallow Display 1.8 - picture mode (VCP 0xDC) and sharpness (0x87) in game profiles: what may be changed, and how fast.
// The rules (the engine in Profiles.cs follows them):
//   - only on monitors that list the control, and only a picture mode the monitor lists (Vcp.WriteRefusal, like changes by hand)
//   - the old value is read from the monitor right before (its own buttons may have changed it) - no answer, or a mode it doesn't
//     list and so couldn't be put back: that setting isn't changed at all
//   - the picture mode goes first, both ways: it can reset brightness, contrast and sharpness, so those are remembered too
//   - one DDC/CI command per monitor per 150 ms, and a longer pause after a picture mode change
using System;
using System.Collections.Generic;
using System.Threading;

namespace HallowDisplay
{
    // the same gap between two commands to one monitor as the slider throttle (Ddc.cs), for writes that must go out in a fixed order
    public class DdcPace
    {
        public const int GapMs = ControlPump.GapMs;
        public const int SettleMs = 800;   // after a picture mode change: monitors go blank or stop answering for a moment
        public Func<DateTime> Clock = () => DateTime.UtcNow;
        public Action<int> Sleep = ms => Thread.Sleep(ms);
        class Last { public DateTime At; public int Gap; }
        readonly Dictionary<string, Last> last = new Dictionary<string, Last>();
        public void Wait(Monitor m)
        {
            Last l; if (!last.TryGetValue(m.Id, out l)) return;
            var ms = l.Gap - (Clock() - l.At).TotalMilliseconds;
            if (ms > 0) Sleep((int)Math.Ceiling(Math.Min(ms, l.Gap)));   // never longer than the gap, even when the clock is set back
        }
        public void Wrote(Monitor m, bool pictureMode) { last[m.Id] = new Last { At = Clock(), Gap = pictureMode ? SettleMs : GapMs }; }
    }

    public static class PictureStep
    {
        // the picture mode the monitor is in now, or -1 and why the profile's one may not be set
        public static int ReadMode(IDisplayHardware hw, Monitor m, int wanted, out string why)
        {
            why = null;
            if (!m.CanPictureMode) { why = "no picture mode control"; return -1; }
            if (Vcp.WriteRefusal(m.Vcp, Vcp.PictureMode, wanted) != null) { why = "it doesn't list the picture mode " + Vcp.PictureModeName(wanted); return -1; }
            int max, now; try { now = hw.ReadVcp(m, Vcp.PictureMode, out max); } catch { now = -1; }
            if (now < 0) { why = "it didn't say which picture mode it's in, so that wasn't changed"; return -1; }
            now &= 0xFF;   // some monitors put junk in the high byte
            if (Vcp.WriteRefusal(m.Vcp, Vcp.PictureMode, now) != null) { why = "its picture mode now (" + Vcp.PictureModeName(now) + ") couldn't be put back, so it wasn't changed"; return -1; }
            return now;
        }
        // sharpness in the monitor's own steps (0-max), or -1 and why. The raw number is what's put back - a percent could be a step off.
        public static int ReadSharpness(IDisplayHardware hw, Monitor m, out int max, out string why)
        {
            why = null; max = 0;
            if (!m.CanSharpness || Vcp.WriteRefusal(m.Vcp, Vcp.Sharpness, 0) != null) { why = "no sharpness control"; return -1; }
            int now; try { now = hw.ReadVcp(m, Vcp.Sharpness, out max); } catch { now = -1; }
            if (now < 0 || max <= 0 || now > max) { why = "it didn't say its sharpness, so that wasn't changed"; return -1; }
            return now;
        }
        public static int ToRaw(int percent, int max) { return (int)Math.Round(Math.Max(0, Math.Min(100, percent)) * Math.Max(1, max) / 100.0); }
        public static int ToPercent(int raw, int max) { return (int)Math.Round(Math.Max(0, Math.Min(raw, Math.Max(1, max))) * 100.0 / Math.Max(1, max)); }

        // a profile from a settings file: anything out of range means "leave as is"
        public static void Fix(MonitorSetting s)
        {
            if (s.PictureMode < 0 || s.PictureMode > 0xFF) s.PictureMode = -1;
            if (s.Sharpness < 0 || s.Sharpness > 100) s.Sharpness = -1;
        }
        public static string Text(MonitorSetting s)
        {
            var l = new List<string>();
            if (s.PictureMode >= 0) l.Add("picture mode " + Vcp.PictureModeName(s.PictureMode));
            if (s.Sharpness >= 0) l.Add("sharpness " + s.Sharpness + "%");
            return string.Join(",  ", l);
        }
    }
}
