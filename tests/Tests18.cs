// Hallow Display 1.8 tests: picture mode (0xDC) and sharpness (0x87) in game profiles - the order (picture mode first, both ways),
// what goes back when the picture mode resets the other controls, the crash-restore file, an old value that can't be read or put
// back, a monitor that's unplugged or stops answering in between, the DDC/CI pauses, files from 1.7, and the profile editor.
// Same rules as DisplayTests.cs: FAKE monitors only, nothing reaches real hardware, nothing is shown.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HallowDisplay.Tests
{
    public static class More18
    {
        static Action<bool, string> Ok;
        const string DellId = "DEL-41A8-93be", LapId = "BOE-0A1F-7c21", TvId = "GSM-7726-0d4f";
        static string Dir { get { return Paths.Dir; } }
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            Order(); OnlyPicture(); OnlySharpness(); ExactSharpness(); FreshValue(); Unreadable(); NotOffered(); ModeFails();
            Unplugged(); Crash(); Pausing(); SliderInStep(); OldFiles(); BadFile(); Editor(); Card(); FullRun(); Source();
        }

        // ---- a desk of three fakes, an engine and its restore file
        class Rig
        {
            public FakeDisplay F = FakeDisplay.Three(); public List<Monitor> Mons; public ProfileEngine E; public string File; public List<int> Slept = new List<int>();
            public DateTime T = new DateTime(2026, 12, 24, 12, 0, 0);
            public FakeMonitorState S { get { return F.State[DellId]; } }
            public Monitor Dell { get { return Mons.First(m => m.Id == DellId); } }
            public List<string> Dc { get { return F.Log.Where(l => l.StartsWith("vcp ") || l.StartsWith("brightness ") || l.StartsWith("contrast ")).ToList(); } }
            public Rig(string name)
            {
                File = Path.Combine(More18.Dir, "restore18-" + name + ".json"); try { System.IO.File.Delete(File); } catch { }
                Probe(); New(new JournalStore(File));
            }
            public void Probe() { Mons = F.Enumerate(); foreach (var m in Mons) F.ProbeControls(m, null, true); }
            public void New(JournalStore j)
            {
                E = new ProfileEngine(F, j, () => Mons);
                E.Pace.Clock = () => T; E.Pace.Sleep = ms => { Slept.Add(ms); T = T.AddMilliseconds(ms); };
            }
            // like some real monitors: a new picture mode brings its own brightness, contrast and sharpness
            public void ModesReset() { F.BeforeChange = w => { if (w.StartsWith("vcp " + DellId + " DC=")) { S.Brightness = 33; S.Contrast = 44; S.Vcp[0x87] = 1; } }; }
            public bool AsBefore { get { return S.Vcp[0xDC] == 5 && S.Vcp[0x87] == 5 && S.Brightness == 65 && S.Contrast == 75; } }
        }
        static GameProfile P(params MonitorSetting[] s) { return new GameProfile { Key = "cs2", Name = "CS2", Monitors = s.ToList() }; }
        static MonitorSetting D(int mode, int sharp, int bright) { return new MonitorSetting { MonitorId = DellId, MonitorName = "DELL", PictureMode = mode, Sharpness = sharp, Brightness = bright }; }
        static string J(IEnumerable<string> l) { return string.Join(" | ", l); }

        static void Order()
        {
            var r = new Rig("order"); r.ModesReset(); string onDisk = null; var reset = r.F.BeforeChange;
            r.F.BeforeChange = w => { if (onDisk == null) onDisk = File.Exists(r.File) ? File.ReadAllText(r.File) : ""; reset(w); };
            var s = D(3, 80, 90); s.Width = 1920; s.Height = 1080; s.Hdr = true;
            var res = r.E.Apply(P(s));
            Ok(res.Ok && res.Summary.Contains("picture mode Movie") && res.Summary.Contains("sharpness 80%"), "1.8 profile applied: " + res.Summary);
            Ok(onDisk.Contains("\"PictureMode\":5") && onDisk.Contains("\"SharpnessRaw\":5") && onDisk.Contains("\"Brightness\":65") && onDisk.Contains("\"Contrast\":75"), "restore.json holds picture mode, sharpness, brightness and contrast before the first change");
            var ch = r.F.Log.Where(l => !l.StartsWith("test ")).ToList();
            Ok(ch.Count == 5 && ch[0].StartsWith("mode ") && ch[1].StartsWith("hdr ") && ch[2].EndsWith(" DC=03") && ch[3].StartsWith("brightness ") && ch[4].EndsWith(" 87=08"), "apply order: mode, HDR, picture mode, brightness, sharpness (" + J(ch) + ")");
            Ok(r.S.Vcp[0xDC] == 3 && r.S.Brightness == 90 && r.S.Vcp[0x87] == 8, "the profile's own brightness and sharpness win over what the picture mode brought");
            Ok(r.Dell.PictureMode == 3 && r.Dell.Sharpness == 80, "the window's values are in step");
            r.F.Log.Clear(); var back = r.E.Restore();
            ch = r.F.Log.Where(l => !l.StartsWith("test ")).ToList();
            Ok(back.Ok && ch.Count == 6 && ch[0].EndsWith(" DC=05") && ch[1] == "brightness " + DellId + " 65" && ch[2] == "contrast " + DellId + " 75" && ch[3].EndsWith(" 87=05") && ch[4].StartsWith("hdr ") && ch[5].StartsWith("mode "),
                "restore order: picture mode, brightness, contrast, sharpness, HDR, mode (" + J(ch) + ")");
            Ok(r.AsBefore && r.Dell.PictureMode == 5 && r.Dell.Sharpness == 50 && !File.Exists(r.File), "everything is as before, restore.json gone");
        }
        static void OnlyPicture()
        {
            var r = new Rig("only"); r.ModesReset();
            var res = r.E.Apply(P(D(3, -1, -1)));
            Ok(res.Ok && r.Dc.Count == 1 && r.S.Brightness == 33, "only a picture mode set: nothing else is written, its own brightness stays while the game runs");
            r.E.Restore(); Ok(r.AsBefore, "...and what it reset is back afterwards (brightness 65, contrast 75, sharpness 5)");
            r.F.Log.Clear(); res = r.E.Apply(P(D(5, -1, -1)));
            Ok(res.Ok && r.Dc.Count == 0, "already in that picture mode: nothing is sent"); r.E.Restore(); Ok(r.Dc.Count == 0, "...and nothing is put back");
            // the picture mode changes and the brightness wanted is the one it has now: still written, the mode may have moved it
            r.E.Apply(P(D(3, 50, 65))); Ok(r.S.Brightness == 65 && r.S.Vcp[0x87] == 5, "brightness / sharpness equal to the old values are set again after the picture mode"); r.E.Restore(); Ok(r.AsBefore, "...and back");
        }
        static void OnlySharpness()
        {
            var r = new Rig("sharp"); var res = r.E.Apply(P(D(-1, 80, -1)));
            Ok(res.Ok && r.Dc.Count == 1 && r.S.Vcp[0x87] == 8, "only sharpness set: one write (8 of 10)");
            r.E.Restore(); Ok(r.Dc.Count == 2 && r.AsBefore, "...one write back, nothing else touched");
            r.F.Log.Clear(); r.E.Apply(P(D(-1, 52, -1))); Ok(r.Dc.Count == 0, "a percent that is the step it's already on: nothing sent"); r.E.Restore();
        }
        static void ExactSharpness()
        {
            var r = new Rig("exact"); r.S.SharpnessMax = 255; r.S.Vcp[0x87] = 101; r.Probe();
            r.E.Apply(P(D(-1, 100, -1))); Ok(r.S.Vcp[0x87] == 255, "100 % of a 0-255 range = 255");
            r.E.Restore(); Ok(r.S.Vcp[0x87] == 101, "the exact old step goes back (101 of 255, which no whole percent gives)");
        }
        static void FreshValue()
        {
            var r = new Rig("fresh"); r.S.Vcp[0xDC] = 0; r.S.Vcp[0x87] = 2; r.S.Brightness = 41;   // changed with the monitor's own buttons after Hallow Display looked
            r.E.Apply(P(D(3, 90, 90))); r.E.Restore();
            Ok(r.S.Vcp[0xDC] == 0 && r.S.Vcp[0x87] == 2 && r.S.Brightness == 41, "values are read right before, so a change made with the monitor's own buttons is what comes back");
        }
        static void Unreadable()
        {
            var r = new Rig("unread"); r.S.Vcp.Remove(0xDC); r.F.Log.Clear();
            var res = r.E.Apply(P(D(3, 80, 90)));
            Ok(!res.Ok && res.Problems.Count == 1 && res.Problems[0].Contains("wasn't changed") && !r.F.Log.Any(l => l.Contains(" DC=")), "old picture mode can't be read: it isn't changed - " + res.Problems[0]);
            Ok(r.S.Brightness == 90 && r.S.Vcp[0x87] == 8, "...the rest of the profile still works");
            r.E.Restore(); Ok(!r.F.Log.Any(l => l.Contains(" DC=")) && r.S.Brightness == 65 && r.S.Vcp[0x87] == 5, "...and goes back; the picture mode is never written");

            r = new Rig("unread2"); r.S.Vcp.Remove(0x87); r.F.Log.Clear(); res = r.E.Apply(P(D(3, 80, -1)));
            Ok(res.Problems.Count == 1 && res.Problems[0].Contains("sharpness") && !r.F.Log.Any(l => l.Contains(" 87=")) && r.S.Vcp[0xDC] == 3, "old sharpness can't be read: only sharpness is left alone - " + J(res.Problems));
            r.E.Restore(); Ok(r.S.Vcp[0xDC] == 5 && !r.F.Log.Any(l => l.Contains(" 87=")), "...the picture mode goes back, sharpness is never written");

            foreach (var odd in new[] { 0x0A, 0x21 })   // Demonstration set in its own menu / a mode it doesn't list
            {
                r = new Rig("odd"); r.S.Vcp[0xDC] = odd; r.F.Log.Clear(); res = r.E.Apply(P(D(3, -1, -1)));
                Ok(r.Dc.Count == 0 && res.Problems.Single().Contains("couldn't be put back"), "in a mode that couldn't be put back (0x" + odd.ToString("X2") + "): not changed"); r.E.Restore(); Ok(r.Dc.Count == 0, "...nor afterwards");
            }
            r = new Rig("junk"); r.S.Vcp[0xDC] = 0x1205; r.E.Apply(P(D(3, -1, -1))); r.E.Restore(); Ok(r.S.Vcp[0xDC] == 5, "junk in the high byte of the answer is ignored");
            r = new Rig("over"); r.S.Vcp[0x87] = 99; r.F.Log.Clear(); res = r.E.Apply(P(D(-1, 80, -1))); Ok(r.Dc.Count == 0 && res.Problems.Count == 1, "a sharpness above the monitor's own range isn't believed: not changed");
        }
        static void NotOffered()
        {
            var r = new Rig("list"); r.F.Log.Clear();
            var res = r.E.Apply(P(D(6, -1, -1)));
            Ok(r.Dc.Count == 0 && res.Problems.Single().Contains("doesn't list the picture mode Sports"), "a picture mode the monitor doesn't list is never sent: " + res.Summary); r.E.Restore();
            res = r.E.Apply(P(D(0x0A, -1, -1))); Ok(r.Dc.Count == 0 && !res.Ok, "Demonstration isn't either"); r.E.Restore();
            res = r.E.Apply(P(new MonitorSetting { MonitorId = LapId, PictureMode = 5, Sharpness = 60 }, new MonitorSetting { MonitorId = TvId, PictureMode = 5 }));
            Ok(r.F.Log.Count == 0 && res.Problems.Count == 3, "monitors without the controls: said, nothing sent (" + res.Summary + ")"); r.E.Restore();
        }
        static void ModeFails()
        {
            // the picture mode write fails (stops answering right then), the rest works: only what really changed goes back
            var r = new Rig("fail"); r.F.Log.Clear(); var caps = r.S.Caps;
            r.S.Caps = "(vcp(10 12 87 DC(00 05)))";   // the monitor itself now refuses Movie; the app still has the old list
            var res = r.E.Apply(P(D(3, 80, 65)));
            Ok(res.Problems.Single().Contains("picture mode didn't change") && r.Dc.Count == 1 && r.S.Vcp[0x87] == 8, "picture mode refused: said, sharpness still set, brightness (already right) not sent - " + J(r.Dc));
            var st = JsonFile.Read<Journal>(r.File).Profile.Single();
            Ok(st.PictureMode == -1 && st.Contrast == -1 && st.Brightness == -1 && st.SharpnessRaw == 5, "restore.json then keeps only the sharpness");
            r.S.Caps = caps; r.F.Log.Clear(); r.E.Restore(); Ok(r.Dc.Count == 1 && r.AsBefore, "...and only that goes back");
        }
        static void Unplugged()
        {
            // gone from the list while the game ran
            var lap = new MonitorSetting { MonitorId = LapId, Brightness = 40 };
            var r = new Rig("gone"); r.E.Apply(P(D(3, 80, 90), lap)); r.Mons.RemoveAll(m => m.Id == DellId); r.F.Log.Clear();
            var back = r.E.Restore();
            Ok(back.Problems.Count == 1 && back.Problems[0].Contains("isn't connected") && r.F.State[LapId].Brightness == 80 && r.E.ActiveGame == null, "monitor unplugged during the game: said once, the other monitor goes back - " + back.Summary);
            // still in the list, but no answer
            r = new Rig("mute"); var tv = new MonitorSetting { MonitorId = TvId, Hz = 50 }; r.E.Apply(P(D(3, 80, 90), lap, tv)); r.S.Ddc = false;
            back = r.E.Restore();
            Ok(back.Problems.Count == 4 && r.F.State[LapId].Brightness == 80 && r.F.Mons.First(m => m.Id == TvId).Mode.Hz == 60, "no answer on the way back: said, the laptop and the TV go back - " + J(back.Problems));
            // the driver throws (the handle is gone)
            r = new Rig("throw"); r.E.Apply(P(D(3, 80, 90), lap)); r.F.State.Remove(DellId); back = null; try { back = r.E.Restore(); } catch { }
            Ok(back != null && r.F.State[LapId].Brightness == 80 && !File.Exists(r.File), "an exception from one monitor doesn't stop the others");
            // unplugged between the read and the writes; and right after the picture mode
            r = new Rig("mid"); r.F.BeforeChange = w => { if (w.StartsWith("mode ")) r.S.Ddc = false; };
            var s = D(3, 80, 90); s.Hz = 144; var res = r.E.Apply(P(s, lap));
            Ok(res.Problems.Count == 3 && r.F.State[LapId].Brightness == 40 && r.Dc.Count == 1, "it stops answering while the profile goes on: three problems in words, the laptop still changes");
            r = new Rig("mid2"); r.F.BeforeChange = w => { if (w.Contains(" DC=03")) { r.S.Brightness = 33; r.S.Ddc = false; } };
            r.E.Apply(P(D(3, 80, 90))); r.F.BeforeChange = null; r.S.Ddc = true; r.E.Restore();
            Ok(r.AsBefore, "it stops right after the picture mode and answers again later: everything still goes back");
        }
        static void Crash()
        {
            var r = new Rig("crash"); r.ModesReset(); r.E.Apply(P(D(3, 80, 90)));
            var j = new JournalStore(r.File); Ok(j.Load(), "after a crash restore.json is there");
            r.Probe(); r.New(j); r.F.Log.Clear();
            var res = r.E.Recover(null, null);
            Ok(res.Ok && r.AsBefore && !File.Exists(r.File), "the next start puts picture mode, brightness, contrast and sharpness back: " + res.Summary);
            Ok(r.Dc.Count == 4 && r.Dc[0].EndsWith(" DC=05"), "...the picture mode first (" + J(r.Dc) + ")");
            // it died halfway: only the picture mode was out yet
            r = new Rig("crash2"); r.ModesReset(); var reset = r.F.BeforeChange; string half = null; r.F.BeforeChange = w => { if (w.StartsWith("brightness ")) half = File.ReadAllText(r.File); reset(w); };
            r.E.Apply(P(D(3, -1, 90))); r.F.BeforeChange = reset; r.S.Brightness = 33; File.WriteAllText(r.File, half); j = new JournalStore(r.File); j.Load(); r.Probe(); r.New(j); r.E.Recover(null, null);
            Ok(r.AsBefore, "a stop halfway: the same values go back");
        }
        static void Pausing()
        {
            var r = new Rig("pace"); r.E.Apply(P(D(3, 80, 90), new MonitorSetting { MonitorId = LapId, Brightness = 40 }));
            Ok(r.Slept.SequenceEqual(new[] { DdcPace.SettleMs, DdcPace.GapMs }) && DdcPace.GapMs == 150, "pauses: " + DdcPace.SettleMs + " ms after the picture mode, 150 ms after brightness (" + string.Join(", ", r.Slept) + ")");
            r.Slept.Clear(); r.E.Restore(); Ok(r.Slept.SequenceEqual(new[] { 150, 800, 150, 150 }), "...and on the way back (" + string.Join(", ", r.Slept) + ")");
            r = new Rig("pace2"); r.E.Apply(P(D(-1, -1, 90), new MonitorSetting { MonitorId = LapId, Brightness = 40 })); r.T = r.T.AddMinutes(5); r.E.Restore();
            Ok(r.Slept.Count == 0, "a profile with only brightness waits for nothing, as before");
            var p = new DdcPace(); var t = new DateTime(2026, 1, 2); var slept = 0; p.Clock = () => t; p.Sleep = ms => slept = ms; p.Wrote(r.Dell, true); t = t.AddDays(-1); p.Wait(r.Dell);
            Ok(slept == DdcPace.SettleMs, "a clock set back never means a long wait");
        }
        // a slider value from before the game must not go out again after the profile wrote its own
        static void SliderInStep()
        {
            var t = new DateTime(2026, 1, 1); var q = new Coalescer(150, () => t);
            q.Request("s:A", 40); q.Done("s:A", q.Due().Single().Value, true); q.Settled("s:A", 80); t = t.AddSeconds(5);
            Ok(q.Due().Count == 0 && q.Idle, "after a profile's write the old slider value isn't sent again");
            q.Request("s:A", 40); Ok(q.Due().Single().Value == 40, "...a new one is"); q.Done("s:A", 40, true);
            q.Unknown("s:A"); t = t.AddSeconds(1); Ok(q.Idle, "nothing known: nothing waiting"); q.Request("s:A", 40); Ok(q.Due().Count == 1, "...and the same value may be sent again");

            var f = FakeDisplay.Three(); var c = new Controller(false, f, new FakeWindows(), new FakeProcesses()); c.PrepareSnap(); c.S.FadeMs = 0;
            var write = typeof(Controller).GetMethod("WriteControl", BindingFlags.NonPublic | BindingFlags.Instance);
            var pump = new ControlPump((k, v) => (bool)write.Invoke(c, new object[] { k, v }));
            typeof(Controller).GetField("pump", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(c, pump);
            var dell = c.Mons.First(m => m.Id == DellId);
            c.SetBrightness(dell, 70); c.SetSharpness(dell, 60); c.SetPictureMode(dell, 0);   // still on their way when the game starts
            c.Engine.Apply(P(D(3, 80, 90))); pump.Request("v:" + DellId, 31); pump.Flush(2000);
            var s = f.State[DellId]; Ok(s.Vcp[0xDC] == 3 && s.Brightness == 90 && s.Vcp[0x87] == 8, "slider changes still on their way go out before the profile, never after it");
            c.Engine.Restore(); pump.Request("v:" + DellId, 32); pump.Flush(2000);
            Ok(s.Vcp[0xDC] == 0 && s.Brightness == 70 && s.Vcp[0x87] == 6, "...and they are what comes back");
            c.StopForTests(); Clean();
        }
        static void OldFiles()
        {
            // written by 1.7: no picture mode / sharpness fields anywhere
            var file = Path.Combine(Dir, "restore18-old.json");
            File.WriteAllText(file, "{\"Game\":\"cs2\",\"GameName\":\"CS2\",\"Gamma\":null,\"Profile\":[{\"Brightness\":65,\"Hdr\":false,\"Height\":1440,\"Hz\":165,\"Icc\":false,\"IccDefault\":null,\"IccPerUser\":false,\"MonitorId\":\"" + DellId + "\",\"Name\":\"DELL\",\"Width\":2560}],\"Standby\":null,\"Trial\":null,\"Written\":\"2026-12-01T10:00:00\"}");
            var r = new Rig("from17"); var dell = r.F.Mons.First(m => m.Id == DellId); dell.Mode = new DisplayMode(1920, 1080, 144); dell.HdrOn = true; r.S.Brightness = 90; r.Probe();
            var j = new JournalStore(file); Ok(j.Load() && j.Current.Profile[0].PictureMode == -1 && j.Current.Profile[0].SharpnessRaw == -1 && j.Current.Profile[0].Contrast == -1, "a 1.7 restore.json loads: the new things count as not touched");
            r.New(j); r.F.Log.Clear(); var res = r.E.Recover(null, null); var ch = r.F.Log.Where(l => !l.StartsWith("test ")).ToList();
            Ok(res.Ok && ch.Count == 3 && ch[0].StartsWith("brightness ") && ch[1].StartsWith("hdr ") && ch[2].StartsWith("mode ") && r.AsBefore && !File.Exists(file), "...and is put back as before: " + J(ch));
            Clean(); File.WriteAllText(Path.Combine(Dir, "settings.json"), "{\"Profiles\":{\"cs2\":{\"Key\":\"cs2\",\"Name\":\"CS2\",\"On\":true,\"Monitors\":[{\"MonitorId\":\"" + DellId + "\",\"Width\":0,\"Height\":0,\"Hz\":0,\"Hdr\":null,\"Brightness\":90,\"Kelvin\":0},{\"MonitorId\":\"" + TvId + "\"}]}}}");
            var m1 = DisplaySettings.Load().Profiles["cs2"].Monitors;
            Ok(m1[0].Brightness == 90 && m1[0].PictureMode == -1 && m1[0].Sharpness == -1 && m1[0].ChangesSomething && !m1[1].ChangesSomething, "a 1.7 profile loads: both new settings are \"leave as is\"");
            r = new Rig("old2"); r.F.Log.Clear(); r.E.Apply(DisplaySettings.Load().Profiles["cs2"]); Ok(J(r.F.Log) == "brightness " + DellId + " 90", "...and does what it did"); r.E.Restore();
            var s = DisplaySettings.Load(); s.Profiles["cs2"].Monitors[0].PictureMode = 0; s.Profiles["cs2"].Monitors[0].Sharpness = 0; s.Save(); m1 = DisplaySettings.Load().Profiles["cs2"].Monitors;
            Ok(m1[0].PictureMode == 0 && m1[0].Sharpness == 0, "Standard (0) and sharpness 0 % are real choices and survive saving"); Clean();
        }
        static void BadFile()
        {
            File.WriteAllText(Path.Combine(Dir, "settings.json"), "{\"Profiles\":{\"cs2\":{\"Monitors\":[{\"MonitorId\":\"" + DellId + "\",\"PictureMode\":700,\"Sharpness\":900},{\"MonitorId\":\"" + TvId + "\",\"PictureMode\":-8,\"Sharpness\":-3}]}}}");
            var m = DisplaySettings.Load().Profiles["cs2"].Monitors;
            Ok(m.Count == 2 && m.All(x => !x.ChangesSomething && x.PictureMode == -1 && x.Sharpness == -1), "nonsense numbers in the settings file mean \"leave as is\""); Clean();
        }

        // ---------------- the editor and the profile card
        static MonitorSetting Saved(ProfileEditor ed, string id)
        {
            var readers = (List<Func<MonitorSetting>>)typeof(ProfileEditor).GetField("readers", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(ed);
            return readers.Select(x => x()).First(x => x.MonitorId == id);
        }
        static string Name(DependencyObject o) { return System.Windows.Automation.AutomationProperties.GetName(o) ?? ""; }
        static void Editor()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded(); var ed = new ProfileEditor(c, new GameProfile { Key = "new", Name = "New" }, true);
            var tree = Tree(ed.Content as DependencyObject);
            var pm = tree.OfType<ComboBox>().Where(x => Name(x).EndsWith("picture mode for this game")).ToList(); var ss = tree.OfType<Slider>().Where(x => Name(x).EndsWith("sharpness for this game")).ToList();
            var sw = tree.OfType<SwitchBox>().Where(x => x.Content is TextBlock && ((TextBlock)x.Content).Text == "Sharpness").ToList();
            Ok(pm.Count == 1 && ss.Count == 1 && sw.Count == 1 && Name(pm[0]).StartsWith("DELL"), "editor: picture mode and sharpness only on the monitor that reports them");
            Ok(pm[0].Items.Cast<string>().SequenceEqual(new[] { "Don't change", "Standard", "Movie", "Games" }) && pm[0].SelectedIndex == 0 && sw[0].IsChecked == false && !ss[0].IsEnabled, "only the modes it lists; both start as \"leave as is\"");
            var s = Saved(ed, DellId); Ok(s.PictureMode == -1 && s.Sharpness == -1 && !s.ChangesSomething, "nothing picked: nothing saved");
            pm[0].SelectedIndex = 1; sw[0].IsChecked = true; sw[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); ss[0].Value = 30; s = Saved(ed, DellId);
            Ok(s.PictureMode == 0 && s.Sharpness == 30 && ss[0].IsEnabled, "Standard and 30 % picked: that's what is saved"); ed.Close();
            ed = new ProfileEditor(c, P(D(5, 0, -1)), false); s = Saved(ed, DellId); Ok(s.PictureMode == 5 && s.Sharpness == 0, "a saved profile opens with its values"); ed.Close();
            var dell = c.Mons.First(m => m.Id == DellId); dell.CanPictureMode = dell.CanSharpness = false;
            ed = new ProfileEditor(c, P(D(5, 70, -1)), false); s = Saved(ed, DellId); tree = Tree(ed.Content as DependencyObject);
            Ok(s.PictureMode == 5 && s.Sharpness == 70 && tree.OfType<TextBlock>().Any(x => x.Text.StartsWith("Kept from before: picture mode Games")) && !tree.OfType<ComboBox>().Any(x => Name(x).Contains("picture mode")), "not reported right now: hidden, but what was saved is kept (and said)"); ed.Close();
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        static void Card()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("games");
            Ok(Tree(mw.Content as DependencyObject).OfType<TextBlock>().Any(x => (x.Text ?? "").Contains("picture mode Movie,  sharpness 70%")), "Game profiles page: the card names both"); mw.CloseForReal();
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        // the whole way: a game starts, the controller applies; it closes, all back
        static void FullRun()
        {
            Clean(); var f = FakeDisplay.Three(); var procs = new FakeProcesses(); var c = new Controller(false, f, new FakeWindows(), procs); c.PrepareSnap(); c.S.FadeMs = 0; c.Engine.Pace.Sleep = ms => { };
            c.S.Profiles["cs2"] = P(D(3, 80, -1)); procs.Procs.Add(new ProcInfo { Pid = 4242, Name = "cs2", Path = @"C:\Made Up\cs2.exe" });
            for (int i = 0; i < 3; i++) c.CheckGame();
            var s = f.State[DellId]; Ok(c.Engine.ActiveGame == "cs2" && s.Vcp[0xDC] == 3 && s.Vcp[0x87] == 8, "the game starts: " + c.LastProfileResult);
            procs.Procs.Clear(); for (int i = 0; i < 5; i++) c.CheckGame();
            Ok(c.Engine.ActiveGame == null && s.Vcp[0xDC] == 5 && s.Vcp[0x87] == 5, "it closes: " + c.LastProfileResult);
            c.StopForTests(); Clean();
        }
        static void Source()
        {
            var src = Path.Combine(Path.GetDirectoryName(typeof(More18).Assembly.Location), "..", "src");
            var s = File.ReadAllText(Path.Combine(src, "ProfilePicture.cs"));
            Ok(!s.Contains("$\"") && !s.Contains("?.") && !s.Contains("nameof(") && !s.Contains("out var "), "ProfilePicture.cs is C# 5");
            foreach (var x in Directory.GetFiles(Dir, "restore18-*")) File.Delete(x);
        }
        static void Clean()
        {
            foreach (var n in new[] { "settings.json", "restore.json", "status.json", "notice.log", "layouts.json", "caps.json" }) try { File.Delete(Path.Combine(Dir, n)); } catch { }
        }
        static List<DependencyObject> Tree(DependencyObject root)
        {
            var l = new List<DependencyObject>(); if (root == null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(root)) { var d = o as DependencyObject; if (d != null) { l.Add(d); l.AddRange(Tree(d)); } }
            return l;
        }
    }
}
