// Hallow Display - global hotkeys (RegisterHotKey). Every action starts with NO key: the obvious ones are taken by the family
// (Hallow Mixer: Ctrl+Alt+PageUp / PageDown / Up / Down / M / O / 0-9; Hallow Capture: Ctrl+Alt+V, Ctrl+(Alt/Shift)+PrtSc; Hallow
// Clips: Ctrl+Alt+P) - pick your own in Settings (Ctrl+Alt+Shift+Up / Down work well). Win+ keys stay Windows'. In test mode no
// hotkey is ever registered.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace HallowDisplay
{
    public struct Hotkey
    {
        public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;
        public uint Mods, Vk;
        public bool IsNone { get { return Vk == 0; } }
        public Hotkey(uint mods, uint vk) { Mods = mods; Vk = vk; }

        static readonly Dictionary<string, uint> Named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) {
            { "PrtSc", 0x2C }, { "PrintScreen", 0x2C }, { "Pause", 0x13 }, { "Space", 0x20 }, { "PageUp", 0x21 }, { "PageDown", 0x22 }, { "End", 0x23 }, { "Home", 0x24 },
            { "Left", 0x25 }, { "Up", 0x26 }, { "Right", 0x27 }, { "Down", 0x28 }, { "Insert", 0x2D }, { "Delete", 0x2E }, { "ScrollLock", 0x91 }, { "Enter", 0x0D }, { "Tab", 0x09 },
            { "Num0", 0x60 }, { "Num1", 0x61 }, { "Num2", 0x62 }, { "Num3", 0x63 }, { "Num4", 0x64 }, { "Num5", 0x65 }, { "Num6", 0x66 }, { "Num7", 0x67 }, { "Num8", 0x68 }, { "Num9", 0x69 },
        };
        // "Ctrl+Shift+PrtSc" -> hotkey; "" or unknown -> none
        public static Hotkey Parse(string text)
        {
            var h = new Hotkey();
            if (string.IsNullOrWhiteSpace(text)) return h;
            uint mods = 0; string key = null;
            foreach (var raw in text.Split('+'))
            {
                var p = raw.Trim(); if (p.Length == 0) continue;
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= Ctrl;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= Alt;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= Shift;
                else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase)) mods |= Win;
                else if (key == null) key = p; else return new Hotkey();
            }
            var vk = VkOf(key); if (vk == 0) return new Hotkey();
            return new Hotkey(mods, vk);
        }
        public static uint VkOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            uint v; if (Named.TryGetValue(key, out v)) return v;
            if (key.Length == 1) { var c = char.ToUpperInvariant(key[0]); if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c; return 0; }
            int f; if ((key[0] == 'F' || key[0] == 'f') && int.TryParse(key.Substring(1), out f) && f >= 1 && f <= 24) return (uint)(0x6F + f);
            return 0;
        }
        public static string KeyName(uint vk)
        {
            foreach (var kv in Named) if (kv.Value == vk && kv.Key != "PrintScreen") return kv.Key;
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return null;
        }
        public override string ToString()
        {
            if (IsNone) return "";
            var k = KeyName(Vk); if (k == null) return "";
            var sb = new StringBuilder();
            if ((Mods & Ctrl) != 0) sb.Append("Ctrl+"); if ((Mods & Alt) != 0) sb.Append("Alt+"); if ((Mods & Shift) != 0) sb.Append("Shift+"); if ((Mods & Win) != 0) sb.Append("Win+");
            return sb.Append(k).ToString();
        }
        // from a WPF key press (the settings recorder); none for a lone modifier
        public static Hotkey FromKey(Key key, ModifierKeys mods)
        {
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.None) return new Hotkey();
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (KeyName(vk) == null) return new Hotkey();
            uint m = 0;
            if ((mods & ModifierKeys.Control) != 0) m |= Ctrl; if ((mods & ModifierKeys.Alt) != 0) m |= Alt; if ((mods & ModifierKeys.Shift) != 0) m |= Shift; if ((mods & ModifierKeys.Windows) != 0) m |= Win;
            return new Hotkey(m, vk);
        }
        // keys Windows keeps for itself (RegisterHotKey would fail, or worse, steal them): Win+Shift+S, Win+V, Win+PrtSc, Alt+PrtSc
        public static string ReservedReason(Hotkey h)
        {
            if (h.IsNone) return null;
            if (h.Mods == (Win | Shift) && h.Vk == 'S') return "Win+Shift+S is Windows' Snipping Tool";
            if (h.Mods == Win && h.Vk == 'V') return "Win+V is Windows' clipboard history";
            if ((h.Mods & Win) != 0) return "Windows keeps Win+ combinations for itself";
            if (h.Mods == Alt && h.Vk == 0x2C) return "Alt+PrtSc is Windows' copy of the active window";
            if (h.Mods == 0 && h.Vk != 0x2C && (h.Vk < 0x70 || h.Vk > 0x87) && h.Vk != 0x13 && h.Vk != 0x91) return "a key on its own would stop typing it - add Ctrl, Alt or Shift";
            return null;
        }
    }

    public static class Hotkeys
    {
        public static readonly string[] Actions = { "up", "down", "night", "only", "screens-back", "layout", "layout-save", "temp-next", "preset-day", "preset-night", "preset-movie", "preset-next", "auto" };
        public static string Label(string action)
        {
            switch (action)
            {
                case "up": return "Brighter (every monitor)"; case "down": return "Dimmer (every monitor)"; case "night": return "Night mode on / off";
                case "only": return "Only this screen (the one with the pointer)"; case "layout": return "Put windows back (this setup's layout)";
                case "screens-back": return "All screens back"; case "layout-save": return "Save this window layout"; case "temp-next": return "Colour: warm / neutral / cool";
                case "preset-day": return "Brightness preset: Day"; case "preset-night": return "Brightness preset: Night"; case "preset-movie": return "Brightness preset: Movie";
                case "preset-next": return "Next brightness preset"; case "auto": return "Follow the sun on / off";
            }
            string id; int v; if (InputSwitch.Parse(action, out id, out v)) return "Switch input to " + Vcp.InputName(v);   // 1.6 (the window adds the monitor's name)
            return action;
        }
        // every action starts without a key (see the top of this file)
        public static Dictionary<string, string> Defaults() { return Actions.ToDictionary(a => a, a => ""); }
        // keys the sibling apps already use by default - offered as a warning in the recorder, never registered by us by default
        public static readonly Dictionary<string, string> Family = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Ctrl+Alt+PageUp", "Hallow Mixer" }, { "Ctrl+Alt+PageDown", "Hallow Mixer" }, { "Ctrl+Alt+Up", "Hallow Mixer" }, { "Ctrl+Alt+Down", "Hallow Mixer" },
            { "Ctrl+Alt+M", "Hallow Mixer" }, { "Ctrl+Alt+O", "Hallow Mixer" }, { "Ctrl+Alt+V", "Hallow Capture" }, { "Ctrl+PrtSc", "Hallow Capture" },
            { "Ctrl+Shift+PrtSc", "Hallow Capture" }, { "Ctrl+Alt+PrtSc", "Hallow Capture" }, { "Ctrl+Alt+P", "Hallow Clips" } };
        public static string FamilyClash(string key)
        {
            string app; if (Family.TryGetValue(key ?? "", out app)) return key + " is " + app + "'s";
            var h = Hotkey.Parse(key); if (h.Mods == (Hotkey.Ctrl | Hotkey.Alt) && h.Vk >= '0' && h.Vk <= '9') return key + " is Hallow Mixer's (presets)";
            return null;
        }
        // 1.2: "Suggest free keys" (a button - never automatic): Ctrl+Alt+Shift combinations no Hallow app uses, for the actions that have
        // no key yet; skipped when the key is already used here, belongs to the family, types a character (AltGr) or is refused
        public static readonly Dictionary<string, string> Suggested = new Dictionary<string, string> {
            { "up", "Ctrl+Alt+Shift+Up" }, { "down", "Ctrl+Alt+Shift+Down" }, { "only", "Ctrl+Alt+Shift+O" }, { "screens-back", "Ctrl+Alt+Shift+A" }, { "layout", "Ctrl+Alt+Shift+L" } };
        public static Dictionary<string, string> Suggest(Dictionary<string, string> current, Func<string, bool> refused)
        {
            var used = new HashSet<string>(current.Values.Where(v => !string.IsNullOrEmpty(v)), StringComparer.OrdinalIgnoreCase);
            var add = new Dictionary<string, string>();
            foreach (var kv in Suggested)
            {
                string have; if (current.TryGetValue(kv.Key, out have) && !string.IsNullOrEmpty(have)) continue;
                if (used.Contains(kv.Value) || FamilyClash(kv.Value) != null || (refused != null && refused(kv.Value))) continue;
                add[kv.Key] = kv.Value; used.Add(kv.Value);
            }
            return add;
        }
        public static string Effective(DisplaySettings s, string action) { var own = s.Key(action); if (own != null) return own; string d; return Defaults().TryGetValue(action, out d) ? d : ""; }
        // 1.6: plus the input hotkeys that have a key (one per monitor and input - none at first)
        public static Dictionary<string, string> All(DisplaySettings s)
        {
            var d = Actions.ToDictionary(a => a, a => Effective(s, a));
            foreach (var kv in InputSwitch.Keys(s)) d[kv.Key] = kv.Value;
            return d;
        }

        [DllImport("user32.dll")] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr layout);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        // Ctrl+Alt+<key> types a character on some keyboards (AltGr): never take it then
        public static bool TypesSomething(Hotkey h)
        {
            if ((h.Mods & (Hotkey.Ctrl | Hotkey.Alt)) != (Hotkey.Ctrl | Hotkey.Alt) || (h.Mods & Hotkey.Win) != 0) return false;
            try
            {
                var st = new byte[256]; st[0x11] = 0x80; st[0x12] = 0x80; if ((h.Mods & Hotkey.Shift) != 0) st[0x10] = 0x80;
                var sb = new StringBuilder(8);
                return ToUnicodeEx(h.Vk, 0, st, sb, sb.Capacity, 4, GetKeyboardLayout(0)) != 0;
            }
            catch { return false; }
        }
    }

    // registers the hotkeys on a message window; nothing at all in test mode
    public class HotkeyHost : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        readonly HwndSource src;
        readonly Dictionary<int, string> ids = new Dictionary<int, string>();
        public readonly List<string> Taken = new List<string>();   // "Ctrl+Alt+V (clipboard history)"
        public event Action<string> Pressed;
        public HotkeyHost()
        {
            if (Paths.TestMode) return;
            src = new HwndSource(new HwndSourceParameters("HallowDisplayHotkeys") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
            src.AddHook(Hook);
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            string a; if (msg == 0x0312 && ids.TryGetValue(wp.ToInt32(), out a)) { handled = true; var p = Pressed; if (p != null) p(a); }
            return IntPtr.Zero;
        }
        public void Apply(Dictionary<string, string> keys)
        {
            Clear(); Taken.Clear();
            if (src == null) return;
            int id = 1;
            foreach (var kv in keys)
            {
                var hk = Hotkey.Parse(kv.Value); if (hk.IsNone) continue;
                if (Hotkey.ReservedReason(hk) != null || Hotkeys.TypesSomething(hk)) { Taken.Add(hk + " (" + Hotkeys.Label(kv.Key).ToLowerInvariant() + ")"); continue; }
                if (RegisterHotKey(src.Handle, id, hk.Mods | Hotkey.NoRepeat, hk.Vk)) ids[id] = kv.Key;
                else Taken.Add(hk + " (" + Hotkeys.Label(kv.Key).ToLowerInvariant() + ")");
                id++;
            }
        }
        public void Clear() { if (src != null) foreach (var id in ids.Keys) UnregisterHotKey(src.Handle, id); ids.Clear(); }
        public void Dispose() { Clear(); if (src != null) src.Dispose(); }
    }
}
