// Hallow Display 1.6 - input switching from the tray flyout and from hotkeys. Switching a monitor's input (VCP 0x60) makes that
// screen go away, so every switch from here asks first, and the question is shown on a monitor that will STILL show the PC (never on
// the one that's switching, unless it's the only screen - then the question says so). It says how to come back: the monitor's own
// input / source button (the PC no longer reaches it once it's on another input). Hotkeys: one per monitor and input, none set at
// first, stored with the other keys as "input:<monitor id>:<input value in hex>". The pure parts live here (tests check them).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace HallowDisplay
{
    public static class InputSwitch
    {
        public const string Prefix = "input:";
        public static string Action(string monitorId, int value) { return Prefix + monitorId + ":" + value.ToString("X2"); }
        public static bool IsAction(string action) { return action != null && action.StartsWith(Prefix, StringComparison.Ordinal); }
        // "input:DEL-41A8-93be:11" -> DEL-41A8-93be, 0x11
        public static bool Parse(string action, out string monitorId, out int value)
        {
            monitorId = null; value = 0;
            if (!IsAction(action)) return false;
            var rest = action.Substring(Prefix.Length); var i = rest.LastIndexOf(':');
            if (i <= 0 || i == rest.Length - 1) return false;
            int v; if (!int.TryParse(rest.Substring(i + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) || v <= 0 || v > 0xFF) return false;
            monitorId = rest.Substring(0, i); value = v; return true;
        }
        // the input hotkeys that have a key (for registering - none by default)
        public static Dictionary<string, string> Keys(DisplaySettings s)
        {
            var d = new Dictionary<string, string>();
            if (s == null || s.Keys == null) return d;
            foreach (var kv in s.Keys) { string id; int v; if (!string.IsNullOrEmpty(kv.Value) && Parse(kv.Key, out id, out v)) d[kv.Key] = kv.Value; }
            return d;
        }

        // where the question goes: a monitor that keeps showing the PC. Another screen of its own first (the main one first, then in
        // Windows' order), then a duplicate of the same picture; screens blacked out by "Only this screen" only when nothing else is
        // left. null = this is the only screen.
        public static Monitor Host(IList<Monitor> physical, Monitor target, ICollection<string> dark)
        {
            if (physical == null || target == null) return null;
            var others = physical.Where(m => m != null && m != target && m.Id != target.Id).ToList();
            Func<Monitor, bool> lit = m => dark == null || !dark.Contains(m.Id);
            return others.OrderBy(m => lit(m) ? 0 : 1).ThenBy(m => m.Bounds.Same(target.Bounds) ? 1 : 0).ThenBy(m => m.Primary ? 0 : 1).ThenBy(m => m.Index).ThenBy(m => m.PhysIndex).FirstOrDefault();
        }
        // a duplicate (same picture) still shows it, but it's "the same screen" as far as Windows' desktop goes
        public static bool SeparateScreen(Monitor host, Monitor target) { return host != null && target != null && !host.Bounds.Same(target.Bounds); }

        // the question: what happens, where you'll see the PC, how to come back. backKey = the hotkey for the input it's on now (if any)
        public static AskSpec Question(Monitor target, string from, string to, Monitor host, string backKey)
        {
            var name = target == null ? "this monitor" : target.Short;
            var t = name + " goes away: it shows " + to + " - or \"no signal\" if nothing is plugged in there.";
            if (host == null) t += " It's your only screen, so you won't see the PC until you switch it back.";
            else t += " " + host.Short + " keeps showing the PC" + (SeparateScreen(host, target) ? "" : " (it shows the same picture)") + ", so this question is on it. Windows may move your windows there.";
            t += "\n\nTo come back: press the input (or source) button on " + name + " itself and pick " + (from ?? "the input this PC is on") + ".";
            t += " Hallow Display can't switch it back, because the PC no longer reaches it" + (string.IsNullOrEmpty(backKey) ? "." : " - though some monitors still listen on this cable, and then " + backKey + " may work too.");
            return new AskSpec { Title = "Switch " + name + " to " + to + "?", Text = t, Go = "Switch to " + to, Stay = "Cancel", Tone = host == null ? AskTone.Danger : AskTone.Careful, Icon = "triangle-exclamation", On = host ?? target };
        }

        // the card's top-left corner, centred on a monitor (its pixels -> WPF units at `scale` = 96 / DPI), kept inside it
        public static Point CentreOn(PxRect b, double scale, double w, double h)
        {
            double l = b.X * scale, t = b.Y * scale, bw = b.W * scale, bh = b.H * scale;
            var x = l + (bw - w) / 2; var y = t + (bh - h) / 2;
            x = Math.Max(l, Math.Min(x, l + Math.Max(0, bw - w))); y = Math.Max(t, Math.Min(y, t + Math.Max(0, bh - h)));
            return new Point(x, y);
        }
    }

    public partial class Controller
    {
        // ================================================================ 1.6: input switching from the flyout and hotkeys
        bool inputAsking;
        public string InputKeyLabel(string action)
        {
            string id; int v; if (!InputSwitch.Parse(action, out id, out v)) return Hotkeys.Label(action);
            var m = Physical.FirstOrDefault(x => x.Id == id);
            return "Switch " + (m != null ? m.Short : "a monitor that isn't connected") + " to " + Vcp.InputName(v);
        }
        public string KeyLabel(string action) { return InputSwitch.IsAction(action) ? InputKeyLabel(action) : Hotkeys.Label(action); }
        ICollection<string> DarkScreens()
        {
            if (!OnlyOn) return null;
            return new HashSet<string>(Physical.Where(m => (m.CloneOf ?? m).Id != OnlyKeep).Select(m => m.Id));
        }
        public Monitor InputHost(Monitor target) { return InputSwitch.Host(Physical, target, DarkScreens()); }
        // the question for a switch (null = nothing to ask: it can't or needn't switch - why says so)
        public AskSpec InputQuestion(Monitor m, int value, out string why)
        {
            why = null;
            if (m == null || !m.CanInput) { why = (m == null ? "That monitor" : m.Short) + " doesn't list its inputs over DDC/CI"; return null; }
            why = Vcp.WriteRefusal(m.Vcp, Vcp.Input, value); if (why != null) return null;
            if (value == m.Input) { why = m.Short + " is already on " + Vcp.InputName(value); return null; }
            string back = null;
            if (m.Input > 0) { var k = Hotkeys.Effective(S, InputSwitch.Action(m.Id, m.Input)); if (!string.IsNullOrEmpty(k)) back = k; }
            return InputSwitch.Question(m, m.Input > 0 ? Vcp.InputName(m.Input) : null, Vcp.InputName(value), InputHost(m), back);
        }
        // asks (on a screen that stays on), then switches. Returns an error, or null when it switched or you said Cancel.
        public string AskSwitchInput(Window owner, Monitor m, int value)
        {
            string why; var q = InputQuestion(m, value, out why);
            if (q == null) return why;
            if (inputAsking) return null;   // one question at a time (a hotkey pressed twice)
            inputAsking = true;
            bool yes;
            try { yes = Ask.Show(owner, q); } finally { inputAsking = false; }
            if (!yes) return null;
            return SwitchInput(m, value);
        }
        // an input hotkey: never while a game runs (the question would cover it); errors as a short notice
        public void InputHotkey(string action)
        {
            string id; int v; if (!InputSwitch.Parse(action, out id, out v)) return;
            var m = Physical.FirstOrDefault(x => x.Id == id);
            if (m == null) { Flash("display", "That input hotkey's monitor isn't connected", 2.5); return; }
            if (Gaming) { Flash("gamepad", "Input switching waits until the game is closed - the question would cover it", 3); return; }
            var err = AskSwitchInput(null, m, v);
            if (err != null) Flash("triangle-exclamation", err, 3);
        }
    }
}
