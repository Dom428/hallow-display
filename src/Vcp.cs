// Hallow Display 1.1 - the monitor's own menu over DDC/CI: input source (VCP 0x60), volume (0x62), colour preset (0x14) - and
// contrast (0x12). Only what the monitor LISTS in its MCCS capabilities string is ever offered or written: an input value it doesn't
// list could leave it on a dead input, so the list is the only source of choices. Codes/values come from CapsCache.VcpCodes / VcpValues.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowDisplay
{
    public class VcpInfo
    {
        public readonly List<string> Codes = new List<string>();                        // "10", "12", "60" ...
        public readonly Dictionary<string, List<int>> Values = new Dictionary<string, List<int>>();   // listed values, e.g. 60 -> 0x0F 0x11 0x12
        public bool Has(byte code) { return Codes.Contains(code.ToString("X2")); }
        public List<int> ValuesOf(byte code) { List<int> l; return Values.TryGetValue(code.ToString("X2"), out l) ? l : new List<int>(); }
        public bool Known { get { return Codes.Count > 0; } }
    }

    public static class Vcp
    {
        public const byte Brightness = 0x10, Contrast = 0x12, ColorPreset = 0x14, Input = 0x60, Volume = 0x62, Power = 0xD6;
        public const byte Sharpness = 0x87, PictureMode = 0xDC;   // 1.7: MCCS sharpness (a range) and display application / picture mode (listed values)

        // 1.7: MCCS 2.2 display application (0xDC) - the monitor's picture modes. Values it lists are offered; names only for the standard ones.
        public static string PictureModeName(int v)
        {
            switch (v)
            {
                case 0x00: return "Standard"; case 0x01: return "Productivity"; case 0x02: return "Mixed"; case 0x03: return "Movie";
                case 0x04: return "User"; case 0x05: return "Games"; case 0x06: return "Sports"; case 0x07: return "Professional";
                case 0x08: return "Standard (less power)"; case 0x09: return "Standard (low power)"; case 0x0A: return "Demonstration"; case 0xF0: return "Dynamic contrast";
            }
            return "Mode 0x" + v.ToString("X2");
        }
        // picture modes the monitor lists (0xDC with values; Demonstration is left out - it's the shop-window mode). No values = nothing offered.
        public static List<KeyValuePair<int, string>> PictureModes(VcpInfo v)
        {
            if (v == null || !v.Has(PictureMode)) return new List<KeyValuePair<int, string>>();
            return v.ValuesOf(PictureMode).Where(x => x != 0x0A).Select(x => new KeyValuePair<int, string>(x, PictureModeName(x))).ToList();
        }
        // 1.7: the maker's own codes (0xE0-0xFF) the monitor lists - shown so you know they're there, never written: what they do isn't
        // standard (the same code is low blue light on one monitor and something else on another), so guessing could change the wrong thing
        public static List<string> MakerCodes(VcpInfo v)
        {
            if (v == null) return new List<string>();
            return v.Codes.Where(c => { int n; return int.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) && n >= 0xE0 && n <= 0xFF; }).ToList();
        }
        public static int? ParsePictureMode(string text, VcpInfo v)
        {
            var listed = PictureModes(v); if (listed.Count == 0 || string.IsNullOrWhiteSpace(text)) return null;
            var t = Regex.Replace(text.Trim().ToLowerInvariant(), "[\\s_()-]", "");
            foreach (var kv in listed) if (Regex.Replace(kv.Value.ToLowerInvariant(), "[\\s_()-]", "") == t) return kv.Key;
            if (t == "game") { var g = listed.Where(kv => kv.Key == 0x05).ToList(); if (g.Count > 0) return g[0].Key; }
            var hex = t.StartsWith("0x") ? t.Substring(2) : t; int h;
            if (hex.Length <= 2 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h) && listed.Any(kv => kv.Key == h)) return h;
            return null;
        }

        public static VcpInfo Parse(string caps)
        {
            var v = new VcpInfo();
            foreach (var code in CapsCache.VcpCodes(caps))
            {
                if (v.Codes.Contains(code)) continue;
                v.Codes.Add(code);
                var vals = CapsCache.VcpValues(caps, code);
                if (string.IsNullOrEmpty(vals)) continue;
                var list = new List<int>();
                foreach (var t in vals.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int n; if (t.Length <= 2 && int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) && !list.Contains(n)) list.Add(n);
                }
                v.Values[code] = list;
            }
            return v;
        }

        // MCCS 2.2 input source values
        public static string InputName(int v)
        {
            switch (v)
            {
                case 0x01: return "VGA 1"; case 0x02: return "VGA 2"; case 0x03: return "DVI 1"; case 0x04: return "DVI 2";
                case 0x05: return "Composite 1"; case 0x06: return "Composite 2"; case 0x07: return "S-Video 1"; case 0x08: return "S-Video 2";
                case 0x09: return "Tuner 1"; case 0x0A: return "Tuner 2"; case 0x0B: return "Tuner 3";
                case 0x0C: return "Component 1"; case 0x0D: return "Component 2"; case 0x0E: return "Component 3";
                case 0x0F: return "DisplayPort 1"; case 0x10: return "DisplayPort 2"; case 0x11: return "HDMI 1"; case 0x12: return "HDMI 2";
            }
            return "Input 0x" + v.ToString("X2");   // vendor-specific (USB-C on some monitors) - shown with its number, never guessed
        }
        // MCCS 2.2 colour presets (0x14)
        public static string ColorPresetName(int v)
        {
            switch (v)
            {
                case 0x01: return "sRGB"; case 0x02: return "Native"; case 0x03: return "4000 K"; case 0x04: return "5000 K"; case 0x05: return "6500 K";
                case 0x06: return "7500 K"; case 0x07: return "8200 K"; case 0x08: return "9300 K"; case 0x09: return "10000 K"; case 0x0A: return "11500 K";
                case 0x0B: return "User 1"; case 0x0C: return "User 2"; case 0x0D: return "User 3";
            }
            return "Preset 0x" + v.ToString("X2");
        }

        // inputs the monitor lists (0x60 with values). 0x60 listed WITHOUT values = nothing offered (no guessing).
        public static List<KeyValuePair<int, string>> Inputs(VcpInfo v)
        {
            if (v == null || !v.Has(Input)) return new List<KeyValuePair<int, string>>();
            return v.ValuesOf(Input).Where(x => x > 0).Select(x => new KeyValuePair<int, string>(x, InputName(x))).ToList();
        }
        public static List<KeyValuePair<int, string>> ColorPresets(VcpInfo v)
        {
            if (v == null || !v.Has(ColorPreset)) return new List<KeyValuePair<int, string>>();
            return v.ValuesOf(ColorPreset).Where(x => x > 0).Select(x => new KeyValuePair<int, string>(x, ColorPresetName(x))).ToList();
        }

        // "hdmi2", "HDMI 2", "dp1", "displayport 1", "0x11", "11" (hex) -> a value the monitor lists, or null
        public static int? ParseInput(string text, VcpInfo v)
        {
            var listed = Inputs(v); if (listed.Count == 0 || string.IsNullOrWhiteSpace(text)) return null;
            var t = Regex.Replace(text.Trim().ToLowerInvariant(), "[\\s_-]", "");
            foreach (var kv in listed)
            {
                var n = Regex.Replace(kv.Value.ToLowerInvariant(), "[\\s_-]", "");
                if (t == n || t == n.Replace("displayport", "dp")) return kv.Key;
            }
            var hex = t.StartsWith("0x") ? t.Substring(2) : t; int h;
            if (hex.Length <= 2 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h) && listed.Any(kv => kv.Key == h)) return h;
            return null;
        }

        // shared by the real and the fake monitor: what the OSD extras can do, from the capabilities list plus a read of each value.
        // read(code) -> (current, max) or null when the monitor doesn't answer. Reads only - nothing is written here.
        public static void FillExtras(Monitor m, Func<byte, int[]> read)
        {
            m.CanVolume = m.CanInput = m.CanColorPreset = false; m.Volume = m.Input = m.ColorPreset = -1;
            m.CanSharpness = m.CanPictureMode = false; m.Sharpness = m.PictureMode = -1;
            var v = m.Vcp; if (v == null || !v.Known) return;
            // 1.7: sharpness only when listed AND it answers with a range; picture mode only when listed with values
            if (v.Has(Sharpness)) { var r = Safe(read, Sharpness); if (r != null && r[1] > 0) { m.CanSharpness = true; m.SharpnessMax = r[1]; m.Sharpness = (int)Math.Round(Math.Min(r[0], r[1]) * 100.0 / r[1]); } }
            if (PictureModes(v).Count > 0) { m.CanPictureMode = true; var r = Safe(read, PictureMode); m.PictureMode = r == null ? -1 : r[0] & 0xFF; }
            if (v.Has(Volume)) { var r = Safe(read, Volume); if (r != null && r[1] > 0) { m.CanVolume = true; m.VolumeMax = r[1]; m.Volume = (int)Math.Round(Math.Min(r[0], r[1]) * 100.0 / r[1]); } }
            if (Inputs(v).Count > 0) { m.CanInput = true; var r = Safe(read, Input); m.Input = r == null ? -1 : r[0] & 0xFF; }   // some monitors put junk in the high byte
            if (ColorPresets(v).Count > 0) { m.CanColorPreset = true; var r = Safe(read, ColorPreset); m.ColorPreset = r == null ? -1 : r[0] & 0xFF; }
        }
        static int[] Safe(Func<byte, int[]> read, byte code) { try { return read(code); } catch { return null; } }

        // the one rule every write obeys (real and fake): the code is listed, and for input / colour preset the value is listed too
        public static string WriteRefusal(VcpInfo v, byte code, int value)
        {
            if (v == null || !v.Known) return "the monitor's capabilities aren't known";
            if (!v.Has(code)) return "the monitor doesn't list VCP 0x" + code.ToString("X2");
            if (code == Input && !Inputs(v).Any(kv => kv.Key == value)) return "the monitor doesn't list input 0x" + value.ToString("X2");
            if (code == ColorPreset && !ColorPresets(v).Any(kv => kv.Key == value)) return "the monitor doesn't list colour preset 0x" + value.ToString("X2");
            if (code == PictureMode && !PictureModes(v).Any(kv => kv.Key == value)) return "the monitor doesn't list picture mode 0x" + value.ToString("X2");
            if (code >= 0xE0) return "VCP 0x" + code.ToString("X2") + " is the maker's own - Hallow Display doesn't change those";   // 1.7: never written, only listed
            if (code == Power && v.ValuesOf(Power).Count > 0 && !v.ValuesOf(Power).Contains(value)) return "the monitor doesn't list power value 0x" + value.ToString("X2");
            return null;
        }
        // DDC standby value: 04 when listed, else 05 (some monitors - like the ZOWIE XL2731 - list only 01 05)
        public static int StandbyValue(VcpInfo v)
        {
            if (v == null) return 4;
            var l = v.ValuesOf(Power); return l.Count == 0 || l.Contains(4) ? 4 : l.Contains(5) ? 5 : 4;
        }
    }
}
