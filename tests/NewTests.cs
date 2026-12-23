// Hallow Display 1.1 tests: fades within the DDC throttle, presets, sun maths and the brightness schedule, VCP capability parsing
// (input lists, real monitors' quirky strings), per-app rules, duplicate (clone) monitors. Same rules as DisplayTests.cs: FAKE
// monitors, windows and processes only - nothing real is written, switched or moved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowDisplay.Tests
{
    public static class More
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            FadeAndThrottle(); FaderBasics(); PresetLogic(); SunTimesMath(); PlacesParsing(); ScheduleCurve();
            VcpParsing(); VcpWrites(); RuleLogic(); NewWindows(); CloneMonitors(); NewSettings();
        }

        // ---------------- a fade through the real coalescer, with a clock the test drives and writes that take 50 ms
        class Write { public DateTime Start, End; public int Value; }
        static List<Write> SimulateFade(int from, int to, int fadeMs, int tickMs)
        {
            var t = new DateTime(2026, 1, 1); Func<DateTime> clock = () => t;
            var q = new Coalescer(ControlPump.GapMs, clock); var f = new Fader(clock);
            q.Known("b:A", from);
            f.Start("b:A", from, to, fadeMs);
            var writes = new List<Write>(); Write busy = null;
            for (int ms = 0; ms <= fadeMs + 1500; ms += 5)
            {
                t = new DateTime(2026, 1, 1).AddMilliseconds(ms);
                if (busy != null && t >= busy.Start.AddMilliseconds(50)) { busy.End = t; q.Done("b:A", busy.Value, true); writes.Add(busy); busy = null; }
                if (ms % tickMs == 0) foreach (var kv in f.Tick()) q.Request(kv.Key, kv.Value);
                if (busy == null) foreach (var d in q.Due()) busy = new Write { Start = t, Value = d.Value };
            }
            return writes;
        }
        static void FadeAndThrottle()
        {
            var w = SimulateFade(20, 80, 1000, 30);
            var gaps = w.Zip(w.Skip(1), (a, b) => (b.Start - a.End).TotalMilliseconds).ToList();
            Ok(w.Count > 0 && w.Last().Value == 80, "a 1-second fade ends exactly on the target (80) - " + string.Join(" ", w.Select(x => x.Value)));
            Ok(gaps.All(g => g >= ControlPump.GapMs), "fade writes keep the 150 ms DDC gap, measured from the end of the last write (gaps " + string.Join(", ", gaps.Select(g => (int)g)) + " ms)");
            Ok(w.Count >= 3 && w.Count <= FadeMath.MaxWrites(1000, ControlPump.GapMs, 50) + 1, "a 1-second fade is a handful of writes (" + w.Count + "), not one per tick");
            Ok(w.Zip(w.Skip(1), (a, b) => b.Value >= a.Value).All(x => x), "the levels only go one way (no bouncing)");
            var down = SimulateFade(90, 10, 600, 30);
            Ok(down.Last().Value == 10 && down.Zip(down.Skip(1), (a, b) => b.Value <= a.Value).All(x => x) && down.Count <= FadeMath.MaxWrites(600, 150, 50) + 1, "a 0.6 s fade down: " + string.Join(" ", down.Select(x => x.Value)));
            var none = SimulateFade(30, 70, 0, 30);
            Ok(none.Count == 1 && none[0].Value == 70, "fade time 0 = one write, straight to the level");
            Ok(FadeMath.Clamp(5000) == 1000 && FadeMath.Clamp(-3) == 0, "fade time is kept within 0-1 s");
        }
        static void FaderBasics()
        {
            var t = new DateTime(2026, 1, 1); var f = new Fader(() => t);
            f.Start("x", 0, 100, 1000);
            Ok(f.Tick().Single().Value == 0 && f.Active && f.Target("x") == 100, "a fade starts where the monitor is");
            t = t.AddMilliseconds(500); var mid = f.Tick().Single().Value;
            Ok(mid == 50, "halfway through the time = halfway there (smoothstep is symmetric): " + mid);
            t = t.AddMilliseconds(100); Ok(f.Tick().Single().Value < 70, "slow start / slow end (eased, not linear)");
            f.Start("x", 999, 20, 1000);   // "999" is ignored: a new fade carries on from where the running one is
            var v = f.Tick().Single().Value;
            Ok(v > 50 && v < 70, "a new target mid-fade continues from the current level (" + v + "), no jump back");
            var fin = f.FinishAll();
            Ok(fin.Single().Value == 20 && !f.Active, "finishing (quit / flush) jumps every fade to its target");
            t = t.AddSeconds(5); Ok(f.Tick().Count == 0, "nothing left afterwards");
        }

        // ---------------- presets
        static void PresetLogic()
        {
            var l = Presets.Fix(null);
            Ok(l.Select(p => p.Id).SequenceEqual(new[] { "day", "night", "movie" }) && l.All(p => p.Level >= 0 && p.BuiltIn), "Day, Night and Movie are always there");
            l = Presets.Fix(new List<BrightnessPreset> { new BrightnessPreset { Id = "night", Name = "Night", Level = 140 }, null, new BrightnessPreset { Id = "custom1", Name = "Film", Level = 35 } });
            Ok(l.Count == 4 && l.First(p => p.Id == "night").Level == 100 && l[3].Name == "Film", "a saved list is fixed up: built-ins first, levels in range, own presets kept");
            Ok(Presets.Find(l, "night").Id == "night" && Presets.Find(l, "FILM").Id == "custom1" && Presets.Find(l, "mov").Id == "movie" && Presets.Find(l, "nope") == null, "presets are found by id, name or the start of a name");
            Ok(Presets.Next(l, "day").Id == "night" && Presets.Next(l, "custom1").Id == "day" && Presets.Next(l, null).Id == "day", "next preset goes round");
            List<Monitor> mons; var fd = FakeDisplay.Three(); mons = fd.Enumerate(); foreach (var m in mons) fd.ProbeControls(m, null, true);
            var cur = Presets.FromCurrent(l, "Evening", mons);
            Ok(cur.Id == "custom2" && cur.Monitors.Count == 2 && cur.For("DEL-41A8-93be") == 65 && cur.For("BOE-0A1F-7c21") == 80 && cur.For("GSM-7726-0d4f") == cur.Level, "save current levels: one level per monitor that has brightness (the TV has none)");
            Ok(new BrightnessPreset { Level = 40 }.Summary().Contains("40%") && cur.Summary().Contains("per monitor"), "a preset says what it does");
        }

        // ---------------- sun maths (checked against published sunrise / sunset tables, within a few minutes)
        static bool Near(DateTime? got, int h, int m, int tolMin) { return got.HasValue && Math.Abs((got.Value - got.Value.Date.AddHours(h).AddMinutes(m)).TotalMinutes) <= tolMin; }
        static void SunTimesMath()
        {
            var utc = TimeZoneInfo.Utc;
            var lon = SunMath.Times(new DateTime(2026, 6, 21), 51.507, -0.128, utc);
            Ok(Near(lon.Rise, 3, 43, 4) && Near(lon.Set, 20, 21, 4), "London, 21 June: sunrise 03:43, sunset 20:21 UTC (" + lon.Text() + ")");
            var lonW = SunMath.Times(new DateTime(2026, 12, 21), 51.507, -0.128, utc);
            Ok(Near(lonW.Rise, 8, 4, 4) && Near(lonW.Set, 15, 53, 4), "London, 21 December: 08:04 / 15:53 UTC (" + lonW.Text() + ")");
            var est = TimeZoneInfo.CreateCustomTimeZone("EST", TimeSpan.FromHours(-5), "EST", "EST");
            var ny = SunMath.Times(new DateTime(2026, 12, 21), 40.713, -74.006, est);
            Ok(Near(ny.Rise, 7, 17, 4) && Near(ny.Set, 16, 32, 4), "New York, 21 December: 07:17 / 16:32 local (" + ny.Text() + ")");
            var aedt = TimeZoneInfo.CreateCustomTimeZone("AEDT", TimeSpan.FromHours(11), "AEDT", "AEDT");
            var syd = SunMath.Times(new DateTime(2026, 12, 21), -33.869, 151.209, aedt);
            Ok(Near(syd.Rise, 5, 41, 4) && Near(syd.Set, 20, 5, 4), "Sydney, 21 December (southern summer, UTC+11): 05:41 / 20:05 (" + syd.Text() + ")");
            var tromsoSummer = SunMath.Times(new DateTime(2026, 6, 21), 69.649, 18.956, utc);
            var tromsoWinter = SunMath.Times(new DateTime(2026, 12, 21), 69.649, 18.956, utc);
            Ok(tromsoSummer.AlwaysUp && !tromsoSummer.Rise.HasValue && tromsoWinter.AlwaysDown, "Tromso: midnight sun in June, polar night in December");
            var quito = SunMath.Times(new DateTime(2026, 3, 20), -0.181, -78.468, TimeZoneInfo.CreateCustomTimeZone("ECT", TimeSpan.FromHours(-5), "ECT", "ECT"));
            Ok(Near(quito.Rise, 6, 17, 4) && Near(quito.Set, 18, 23, 4), "Quito on the equator: about 12 hours of day (" + quito.Text() + ")");
            var tokyo = SunMath.Times(new DateTime(2026, 11, 28), 35.676, 139.650, TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "JST", "JST"));
            Ok(tokyo.Rise.Value.Date == new DateTime(2026, 11, 28) && tokyo.Set.Value.Date == new DateTime(2026, 11, 28) && tokyo.Rise < tokyo.Set, "far from UTC, rise and set still land on the asked-for local date (" + tokyo.Text() + ")");
        }
        static void PlacesParsing()
        {
            var p = Places.Parse("london"); Ok(p != null && p.Name == "London, UK" && Math.Abs(p.Lat - 51.507) < 0.01, "a city from the built-in list (any case)");
            Ok(Places.Parse("  São Paulo ") != null && Places.Parse("Tromsø").Name.StartsWith("Tromso"), "accents don't matter");
            Ok(Places.Parse("new york, usa").Lat > 40 && Places.Parse("Amster").Name.StartsWith("Amsterdam"), "full name or the start of it");
            var c = Places.Parse("51.5, -0.12"); Ok(c != null && c.Lat == 51.5 && c.Lon == -0.12, "decimal coordinates");
            var d = Places.Parse("40.7N 74.0W"); Ok(d != null && d.Lat == 40.7 && d.Lon == -74.0, "coordinates with N / S / E / W");
            var e = Places.Parse("33,87 S; 151,21 E"); Ok(e != null && e.Lat == -33.87 && e.Lon == 151.21, "decimal commas and S / E");
            Ok(Places.Parse("95, 10") == null && Places.Parse("Atlantis") == null && Places.Parse("") == null && Places.Parse("ab") == null, "nonsense isn't guessed");
            Ok(Places.All.Count > 100, "the built-in list has " + Places.All.Count + " places (nothing is looked up online)");
        }
        static void ScheduleCurve()
        {
            var day = new DateTime(2026, 11, 28);
            var s = new SunTimes { Rise = day.AddHours(8), Set = day.AddHours(16).AddMinutes(30) };
            Func<int, int, int> at = (h, m) => SunSchedule.LevelAt(day.AddHours(h).AddMinutes(m), s, 80, 30, 60);
            Ok(at(3, 0) == 30 && at(7, 29) == 30, "before the morning glide: the night level (30)");
            Ok(at(8, 0) == 55, "at sunrise: halfway (55) - the glide is centred on it");
            Ok(at(7, 45) > 30 && at(7, 45) < 55 && at(8, 15) > 55 && at(8, 15) < 80, "gliding up through the hour");
            Ok(at(8, 30) == 80 && at(12, 0) == 80 && at(16, 0) == 80, "after it, the day level all day (80)");
            Ok(at(16, 30) == 55 && at(17, 0) == 30 && at(23, 59) == 30, "down again around sunset");
            int prev = at(7, 0); bool smooth = true;
            for (int m = 1; m <= 120; m++) { var v = SunSchedule.LevelAt(day.AddHours(7).AddMinutes(m), s, 80, 30, 60); if (v < prev || v - prev > 3) smooth = false; prev = v; }
            Ok(smooth, "a gentle glide: never more than 3 % a minute with a 60-minute glide");
            Ok(SunSchedule.LevelAt(day, new SunTimes { AlwaysUp = true }, 80, 30, 60) == 80 && SunSchedule.LevelAt(day, new SunTimes { AlwaysDown = true }, 80, 30, 60) == 30, "midnight sun = day level, polar night = night level");
            var tomorrow = new SunTimes { Rise = day.AddDays(1).AddHours(8), Set = day.AddDays(1).AddHours(16).AddMinutes(29) };
            Ok(SunSchedule.NextGlide(day.AddHours(10), s, tomorrow, 60) == day.AddHours(16), "a change by hand at 10:00 holds until the evening glide (16:00)");
            Ok(SunSchedule.NextGlide(day.AddHours(20), s, tomorrow, 60) == day.AddDays(1).AddHours(7).AddMinutes(30), "...at 20:00 it holds until tomorrow's morning glide (07:30)");
            Ok(SunSchedule.StepToward(80, 30, 5) == 75 && SunSchedule.StepToward(32, 30, 5) == 30 && SunSchedule.StepToward(-1, 30, 5) == 30, "after a pause it catches up 5 % a minute");
        }

        // ---------------- VCP capabilities: the strings this PC's three ZOWIE monitors really sent (read-only), and edge cases
        public const string XL2540K = "(prot(monitor) type(LCD)model(XL2540K) cmds(01 02 03 07 0C E3 F3) vcp( 04 08 10 12 14(04 05 08 0B) 4D(00 01 02) 4E 4F 59 5A 5B 5C 5D 5E 60(0F 11 12 13)62 6C 6E 70 72(50 64 78 8C A0) 7A 86(01 02 05 0B 0C 0D 0E 0F 10 11 12 13) 87 89 8A 8D(01 02) 90 9B 9C 9D 9E 9F A0 AC AE B2 B5 B6 C6 C8  CC(01 02 03 04 05 06 07 08 09 0A 0B 0D 0F 11 12 14 1A 1E 1F) CD(00 02) D2 D9(18 19 1A) DC(00 03 15 16 18 19 1A 1B) DF EA(00 01 02 03 04 05) EE(00 01 02) EF(00 01) F0(00 01 02) F3(00 01 02 03 04)  F4(00 01) F5 F6(00 01) F7(00 02) F8(00 0A 14 1E) F9 FA(00 01) FB FD(00 01 02) FE FF) mswhql(1)mccs_ver(2.2))";
        public const string XL2731 = "(prot(monitor) type(LCD)modelXL2731 cmds(01 02 03 07 0C F3) vcp(02 04 05 08 0B 0C 10 12 14(04 05 08 0B) 16 18 19 1A 4D(00 01) 4E 4F 52 60(03 0F 11 12) 62 6C 6E 70 72(50 64 78 8C A0) 7A 7B 86(01 02 05 0B 0C 0D 0E 0F 10 11 12 13) 87 89 8D(01 02) AA(01 02 FF) AC AE B2 B5(00 01) B6 C0 C6 C8 C9 CA(01 02) CC(01 02 03 04 05 06 07 08 09 0A 0B 0D 0F 12 14 1A 1E 1F 20) CD(00 01 02) D5(00 01) D6(01 05) D9(18 19 1A) DA(00 02) DC(00 03 15 16 17 18 19 1A) DF EA(00 01 02 03 04 05) EE(00 01) EF(00 01) F0(00 01 02) F4(00 01) F6 F7(00 02) F8(00 0A 14 1E) FA(00 01) FB FD(00 01 02) FE FF) mccs_ver(2.2)asset_eep(40)mpu(01)mswhql(1))";
        static void VcpParsing()
        {
            var a = Vcp.Parse(XL2540K);
            Ok(a.Has(0x60) && a.Has(0x62), "XL2540K: 60 and 62 are both found even with no space in \"60(0F 11 12 13)62\" (1.0 lost both)");
            Ok(a.Has(0x10) && a.Has(0x12) && a.Has(0x14) && !a.Has(0xD6) && !a.Codes.Contains("0F") && !a.Codes.Contains("13"), "XL2540K: 10 12 14 listed, no D6 power; values (0F, 13) aren't mistaken for codes");
            Ok(Vcp.Inputs(a).Select(i => i.Value).SequenceEqual(new[] { "DisplayPort 1", "HDMI 1", "HDMI 2", "Input 0x13" }), "XL2540K inputs: " + string.Join(", ", Vcp.Inputs(a).Select(i => i.Value)) + " (0x13 isn't standard - shown by number, never guessed)");
            Ok(Vcp.ColorPresets(a).Select(i => i.Value).SequenceEqual(new[] { "5000 K", "6500 K", "9300 K", "User 1" }), "XL2540K colour presets: 5000 K, 6500 K, 9300 K, User 1");
            var b = Vcp.Parse(XL2731);
            Ok(Vcp.Inputs(b).Select(i => i.Key).SequenceEqual(new[] { 0x03, 0x0F, 0x11, 0x12 }) && b.Has(0x62) && b.Has(0xD6), "XL2731 (\"modelXL2731\" without brackets): inputs DVI 1, DP 1, HDMI 1, HDMI 2; 62 and D6 listed");
            Ok(Vcp.StandbyValue(b) == 5 && Vcp.StandbyValue(Vcp.Parse("(vcp(10 D6(01 04 05)))")) == 4, "DDC standby uses 05 when that's all a monitor lists (XL2731: D6(01 05)), else 04");
            Ok(Vcp.ParseInput("hdmi2", a) == 0x12 && Vcp.ParseInput("HDMI 1", a) == 0x11 && Vcp.ParseInput("dp1", a) == 0x0F && Vcp.ParseInput("DisplayPort 1", a) == 0x0F && Vcp.ParseInput("0x13", a) == 0x13, "inputs by name, short name or number");
            Ok(Vcp.ParseInput("dvi1", a) == null && Vcp.ParseInput("dvi1", b) == 0x03 && Vcp.ParseInput("10", a) == null, "an input a monitor doesn't list is never accepted (DVI on the XL2540K, DP 2)");
            var noVals = Vcp.Parse("(vcp(10 12 60 62))");
            Ok(noVals.Has(0x60) && Vcp.Inputs(noVals).Count == 0, "0x60 listed without values: no inputs offered (nothing to guess from)");
            Ok(!Vcp.Parse(null).Known && !Vcp.Parse("garbage((").Known && Vcp.Inputs(null).Count == 0, "missing / broken capabilities: nothing offered, nothing thrown");
            Ok(Vcp.WriteRefusal(a, 0x60, 0x12) == null && Vcp.WriteRefusal(a, 0x60, 0x10) != null && Vcp.WriteRefusal(a, 0xD6, 4) != null && Vcp.WriteRefusal(a, 0x14, 0x01) != null && Vcp.WriteRefusal(null, 0x10, 50) != null,
                "writes: only listed codes, and for input / colour preset only listed values");
            var mon = new Monitor { Vcp = a };
            Vcp.FillExtras(mon, code => code == 0x62 ? new[] { 30, 100 } : code == 0x60 ? new[] { 0x010F, 0xFF } : code == 0x14 ? new[] { 5, 0x0B } : null);
            Ok(mon.CanVolume && mon.Volume == 30 && mon.CanInput && mon.Input == 0x0F && mon.CanColorPreset && mon.ColorPreset == 5, "volume, input (junk high byte masked: 0x010F -> DP 1) and colour preset read from the listed codes");
            var quiet = new Monitor { Vcp = a }; Vcp.FillExtras(quiet, code => null);
            Ok(!quiet.CanVolume && quiet.CanInput && quiet.Input == -1, "a code that doesn't answer a read: volume off; inputs still offered from the list, current one unknown");
        }
        static void VcpWrites()
        {
            var f = FakeDisplay.Three(); var mons = f.Enumerate(); foreach (var m in mons) f.ProbeControls(m, null, true);
            var dell = mons.First(m => m.Id == "DEL-41A8-93be"); var tv = mons.First(m => m.Connection == "HDMI"); var lap = mons.First(m => m.Internal);
            Ok(dell.CanInput && dell.CanVolume && dell.CanColorPreset && dell.Input == 0x0F && dell.Volume == 30, "fake DELL: inputs, volume and colour presets from its capabilities string");
            Ok(!tv.CanInput && !tv.CanVolume && tv.Vcp == null && !lap.CanInput && lap.Vcp == null, "no DDC/CI (TV) or a laptop panel: no monitor-menu controls at all");
            f.Log.Clear();
            Ok(!f.WriteVcp(dell, 0x60, 0x10) && !f.WriteVcp(dell, 0x60, 0x01) && !f.WriteVcp(dell, 0x8A, 50) && f.Log.Count == 0, "unlisted input values / codes are refused before anything is sent (1.7: 0x8A - the fake DELL lists sharpness 0x87 now)");
            Ok(f.WriteVcp(dell, 0x60, 0x11) && f.Log.Single() == "vcp DEL-41A8-93be 60=11", "a listed input is written (to the FAKE)");
        }

        // ---------------- per-app rules
        static void RuleLogic()
        {
            var f = FakeDisplay.Three(); var mons = f.Enumerate();
            var dell = mons.First(m => m.Id == "DEL-41A8-93be"); var tv = mons.First(m => m.Connection == "HDMI");
            var w = FakeWindows.Make(9, "discord", "Chrome_WidgetWin_1", "x", new PxRect(100, 100, 1200, 900));
            bool max;
            var left = AppRules.Target(new AppRule { Place = "left" }, w, dell, mons, out max);
            Ok(left.Same(new PxRect(2560, -160, 1280, 1392)) && !max, "left half of the DELL's work area: " + left);
            var right = AppRules.Target(new AppRule { Place = "right" }, w, dell, mons, out max);
            Ok(right.X == 2560 + 1280 && right.Right == 5120, "right half");
            var bottom = AppRules.Target(new AppRule { Place = "bottom" }, w, tv, mons, out max);
            Ok(bottom.Bottom == tv.Work.Bottom && bottom.H == tv.Work.H / 2, "bottom half of the TV");
            var keep = AppRules.Target(new AppRule { Place = "keep" }, w, dell, mons, out max);
            Ok(keep.X == 2560 + 100 && keep.Y == -160 + 100 && keep.W == 1200 && !max, "keep: same spot relative to the monitor, same size: " + keep);
            AppRules.Target(new AppRule { Place = "max" }, w, dell, mons, out max); Ok(max, "maximized");
            var rules = new List<AppRule> { new AppRule { Process = "discord", MonitorId = dell.Id, Place = "left" }, new AppRule { Process = "spotify", MonitorId = "GONE-0000-0000", Place = "keep" }, new AppRule { Process = "code", MonitorId = dell.Id, On = false } };
            var game = FakeWindows.Make(10, "discord", "X", "y", new PxRect(0, 0, 800, 600)); game.Fullscreen = true;
            var admin = FakeWindows.Make(11, "discord", "X", "z", new PxRect(0, 0, 800, 600)); admin.Elevated = true;
            var sp = FakeWindows.Make(12, "spotify", "X", "z", new PxRect(0, 0, 800, 600));
            var code = FakeWindows.Make(13, "code", "X", "z", new PxRect(0, 0, 800, 600));
            var rk = FakeWindows.Make(14, "eldenring", "X", "z", new PxRect(0, 0, 800, 600));
            var plan = AppRules.Plan(rules.Concat(new[] { new AppRule { Process = "eldenring", MonitorId = dell.Id } }).ToList(), new List<WinRec> { w, game, admin, sp, code, rk }, mons, false, p => p == "eldenring");
            Ok(plan.Moves.Count == 1 && plan.Moves[0].Win.Handle == w.Handle && plan.Moves[0].Target.Same(left), "only the plain Discord window moves");
            Ok(plan.Skipped.Any(s => s.Value == "game / full screen") && plan.Skipped.Any(s => s.Value == "run as administrator") && plan.Skipped.Any(s => s.Value == "monitor not connected"), "skipped: full screen, admin, monitor not connected (" + string.Join("; ", plan.Skipped.Select(s => s.Key + ": " + s.Value)) + ")");
            Ok(plan.Skipped.Count(s => s.Key == "eldenring") == 1 && !plan.Moves.Any(m => m.Win.Process == "code"), "games are never moved, and a rule that's off does nothing");
            var placed = FakeWindows.Make(15, "discord", "X", "q", left);
            Ok(AppRules.Plan(rules, new List<WinRec> { placed }, mons, false, null).AlreadyThere == 1, "a window already where its rule wants it isn't touched");
            Ok(AppRules.Key("Discord.exe") == "discord" && AppRules.PlaceName("left") == "left half", "rules key programs like Mixer does (exe name, lower case)");
        }
        static void NewWindows()
        {
            var t = new DateTime(2026, 1, 1); var nw = new NewWindowWatch(() => t, 1500);
            var a = FakeWindows.Make(1, "a", "X", "", new PxRect(0, 0, 100, 100)); var b = FakeWindows.Make(2, "b", "X", "", new PxRect(0, 0, 100, 100));
            Ok(nw.Due(new List<WinRec> { a }).Count == 0 && nw.Primed, "the first look only remembers what's already open (those are never moved)");
            Ok(nw.Due(new List<WinRec> { a, b }).Count == 0, "a new window isn't due the moment it appears...");
            t = t.AddMilliseconds(1000); Ok(nw.Due(new List<WinRec> { a, b }).Count == 0, "...nor after 1 s");
            t = t.AddMilliseconds(600); var due = nw.Due(new List<WinRec> { a, b });
            Ok(due.Count == 1 && due[0].Handle == b.Handle, "after it has settled (1.5 s) it is");
            nw.Done(due); t = t.AddSeconds(5); Ok(nw.Due(new List<WinRec> { a, b }).Count == 0, "and only once");
            Ok(nw.Due(new List<WinRec> { a }).Count == 0, "closed windows are forgotten");
        }

        // ---------------- duplicate (clone) mode: each physical monitor its own slider
        static void CloneMonitors()
        {
            var f = FakeDisplay.WithClone(); var mons = f.Enumerate();
            var dell = mons.First(m => m.Id == "DEL-41A8-93be");
            Ok(mons.Count == 3 && dell.Clones.Count == 1 && dell.Clones[0].CloneOf == dell && dell.Clones[0].Device == dell.Device, "a duplicated monitor: one Windows monitor, two physical screens");
            var cl = dell.Clones[0]; f.ProbeControls(cl, null, true); f.ProbeControls(dell, null, true);
            Ok(cl.CanBrightness && cl.Brightness == 90 && dell.Brightness == 65, "each physical screen answers DDC/CI for itself (90 % vs 65 %)");
            f.Log.Clear(); f.WriteBrightness(cl, 40);
            Ok(f.State[cl.Id].Brightness == 40 && f.State[dell.Id].Brightness == 65 && f.Log.Single() == "brightness BNQ-7F8F-21aa 40", "brightness for the second screen goes to it alone");
            Ok(Controller.PhysicalOf(mons).Count() == 4 && Layouts.Key(mons).Split('|').Length == 3, "4 brightness sliders, but the layout setup still has 3 monitors (the duplicate shares the picture)");
            Ok(cl.CanInput && Vcp.Inputs(cl.Vcp).Count == 4, "the duplicate has its own monitor menu too");
        }
        static void NewSettings()
        {
            var s = new DisplaySettings(); s.Fix();
            Ok(s.FadeMs == 400 && s.Presets.Count == 3 && !s.AutoBrightness && s.AppRulesOn && s.AppRules.Count == 0 && s.DayLevel == 80 && s.NightLevel == 30, "1.1 defaults: 0.4 s fades, three presets, sun schedule off, no rules");
            s.FadeMs = 9000; s.SunTransition = 3; s.AppRules.Add(new AppRule { Process = "Discord.EXE", Place = "sideways" }); s.AppRules.Add(null); s.Fix();
            Ok(s.FadeMs == 1000 && s.SunTransition == 60 && s.AppRules.Count == 1 && s.AppRules[0].Process == "discord" && s.AppRules[0].Place == "keep", "settings are kept sane (fade <= 1 s, rule keys and places)");
            Ok(Hotkeys.Actions.Contains("preset-next") && Hotkeys.Actions.Contains("preset-day") && Hotkeys.All(s).Values.All(v => v == ""), "preset hotkeys exist and start empty too");
        }
    }
}
