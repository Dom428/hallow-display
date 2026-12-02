// Hallow Display 1.5.1 tests: the app's own dialogs instead of Windows' message boxes - none left in src, the card's buttons, focus,
// red for deleting, the dim layer, Esc / Enter, light and dark, narrow, the answers returned unchanged, the live modal window, and
// the Delete profile button still asking first. Same rules as DisplayTests.cs: FAKE monitors only - no real display setting is touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowDisplay.Tests
{
    public static class More151
    {
        static Action<bool, string> Ok;
        public static void All(Action<bool, string> ok)
        {
            Ok = ok;
            NoMessageBoxes(); Card(); Answers(); LiveWindow(); DeleteAsksFirst();
            Ok(HallowDisplay.Program.Version == "1.5.1" && typeof(HallowDisplay.Program).Assembly.GetName().Version.ToString() == "1.5.1.0", "version 1.5.1 (1.5.1.0)");
        }
        static string Src { get { return Path.Combine(Path.GetDirectoryName(typeof(More151).Assembly.Location), "..", "src"); } }
        static void NoMessageBoxes()
        {
            var hits = Directory.GetFiles(Src, "*.cs").SelectMany(f => File.ReadAllLines(f).Select((l, i) => new { f = Path.GetFileName(f), i, l }))
                .Where(x => x.l.Contains("MessageBox.Show") && !x.l.Contains("last-resort")).Select(x => x.f + ":" + (x.i + 1)).ToList();
            Ok(hits.Count == 0, "no MessageBox.Show in src (the app's own dialog instead)" + (hits.Count > 0 ? ": " + string.Join(", ", hits) : ""));
            var mw = File.ReadAllText(Path.Combine(Src, "MainWindow.cs"));
            Ok(mw.Contains("\"Delete profile\", \"Keep it\", AskTone.Danger") && System.Text.RegularExpressions.Regex.Matches(mw, @"Ask\.Fail\(this, ""Couldn't").Count == 9, "Delete profile asks (red); the nine error messages use the app's card");
        }
        static void Card()
        {
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var mode = light ? " (light)" : " (dark)";
                var d = Ask.Build(new AskSpec { Title = "Delete ELDEN RING's profile?", Text = "x", Go = "Delete profile", Stay = "Keep it", Tone = AskTone.Danger }, true);
                Ok(d.Focused == d.StayButton && d.Rings[d.StayButton].BorderBrush != Brushes.Transparent && d.Rings[d.GoButton].BorderBrush == Brushes.Transparent, "deleting: the safe choice is focused" + mode);
                var red = ((SolidColorBrush)d.GoButton.Background).Color; Ok(red.R > 0xB0 && red.G < 0x50 && d.GoButton.Foreground == Brushes.White, "the delete button is red" + mode);
                Ok(((TextBlock)d.GoButton.Content).Text == "Delete profile" && ((TextBlock)d.StayButton.Content).Text == "Keep it", "verb buttons (labels as text, never turned into icons)" + mode);
                Ok(d.Root is Grid && ((SolidColorBrush)((Grid)d.Root).Background).Color.A > 0, "over the window: a dimmed layer with the card in it" + mode);
                Ok(Ask.KeyResult(d, Key.Escape, d.GoButton) == false && Ask.KeyResult(d, Key.Enter, d.StayButton) == false && Ask.KeyResult(d, Key.Enter, d.GoButton) == true && Ask.KeyResult(d, Key.Enter, null) == false && Ask.KeyResult(d, Key.A, null) == null,
                    "Esc = cancel, Enter = the focused button (the safe one when nothing is)" + mode);
                var p = Ask.Build(new AskSpec { Title = "Update Hallow Display", Text = "x", Go = "Install now", Stay = "Not now" }, false);
                Ok(p.Focused == p.GoButton && p.Root == p.Card, "a plain question focuses its action; no window: the card on its own" + mode);
                var n = Ask.Build(new AskSpec { Title = "Couldn't change HDR", Text = "Windows said no.", Go = "Close", Icon = "triangle-exclamation" }, true);
                Ok(n.StayButton == null && n.Focused == n.GoButton && Ask.KeyResult(n, Key.Escape, null) == false, "an error: one Close button, Esc closes" + mode);
                n.Card.Measure(new Size(360, double.PositiveInfinity)); Ok(n.Card.DesiredSize.Width <= 360, "fits a narrow window" + mode);
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
        }
        static void Answers()
        {
            var asked = new List<AskSpec>(); Ask.Answer = s => { asked.Add(s); return s.Go == "Install now"; };
            Ok(Ask.Confirm(null, "t", "x", "Install now", "Not now", AskTone.Plain) && !Ask.Confirm(null, "t", "x", "Delete profile", "Keep it", AskTone.Danger), "Confirm returns the chosen button");
            Ask.Fail(null, "Couldn't change HDR", "x"); Ask.Tell(null, "Suggest free keys", "y");
            Ok(asked.Count == 4 && asked[2].Notice && asked[2].Icon == "triangle-exclamation" && asked[3].Notice && asked[3].Go == "Close", "Fail / Tell: one Close button");
            Ask.Answer = null;
        }
        static void LiveWindow()
        {
            Ask.Opening = (dw, dv) => { dw.Opacity = 0; dw.ShowActivated = false; dw.Loaded += (o, e) => dw.Dispatcher.BeginInvoke(new Action(() => dw.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dw), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }))); };
            var esc = Ask.Confirm(null, "t", "x", "Install now", "Not now", AskTone.Plain);
            Ask.Opening = (dw, dv) => { dw.Opacity = 0; dw.ShowActivated = false; dw.Loaded += (o, e) => dw.Dispatcher.BeginInvoke(new Action(() => dv.GoButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)))); };
            var go = Ask.Confirm(null, "t", "x", "Delete profile", "Keep it", AskTone.Danger);
            Ask.Opening = null;
            Ok(!esc && go, "the live dialog: Esc = cancel, the action button = yes (modal until answered)");
        }
        // the Delete button on a game profile still asks first: "Keep it" keeps it, "Delete profile" deletes it (fake monitors, nothing saved)
        static void DeleteAsksFirst()
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            var c = Snaps.Seeded(); var mw = new MainWindow(c); mw.Go("games");
            Func<Button> del = () => Tree(mw).OfType<Button>().FirstOrDefault(b => (b.ToolTip as string) == "Delete Counter-Strike 2's profile");
            var asked = new List<AskSpec>();
            Ask.Answer = s => { asked.Add(s); return false; };
            var b1 = del(); if (b1 != null) b1.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(b1 != null && asked.Count == 1 && asked[0].Tone == AskTone.Danger && asked[0].Go == "Delete profile" && c.S.Profiles.ContainsKey("cs2"), "Delete profile asks first; Keep it keeps the profile");
            Ask.Answer = s => { asked.Add(s); return true; };
            var b2 = del(); if (b2 != null) b2.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Ok(asked.Count == 2 && !c.S.Profiles.ContainsKey("cs2"), "Delete profile deletes it");
            Ask.Answer = null; mw.CloseForReal();
            Snap.On = false; DisplaySettings.Frozen = false;
        }
        static IEnumerable<DependencyObject> Tree(DependencyObject d)
        {
            yield return d;
            foreach (var x in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var y in Tree(x)) yield return y;
        }
    }
}
