// Hallow Display 1.9 tests: the icon bar on the left (Graphite) - every page has an icon, a name and a tooltip, all fit at the smallest
// window, only the open page is marked. FAKE monitors only; the window is drawn to a picture in the test folder and never shown.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace HallowDisplay.Tests
{
    public static class More19
    {
        public static void All(Action<bool, string> Ok)
        {
            Snap.On = true; DisplaySettings.Frozen = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var look = light ? "light" : "dark";
                var mw = new MainWindow(Snaps.Seeded()); mw.Go("monitors"); var file = Path.Combine(Paths.Dir, "rail19-" + look + ".png");
                int pages = 0, icons = 0, named = 0, open = 0; double last = 0, room = 0, bottom = 0, height = 0;
                Snap.Save(mw, file, mw.MinWidth, mw.MinHeight - 40, v =>
                {
                    var rail = Find<Rail>(v); rail.Fit(); rail.UpdateLayout(); height = rail.ActualHeight; room = height - rail.End.ActualHeight;
                    var bs = rail.Pages.Children.OfType<RailButton>().ToList(); var end = rail.End.Children.OfType<RailButton>().ToList(); var all = bs.Concat(end).ToList();
                    pages = bs.Count; icons = all.Count(b => b.Icon != null); named = all.Count(b => !string.IsNullOrEmpty(AutomationProperties.GetName(b)) && b.ToolTip != null);
                    last = bs.Last().TranslatePoint(new Point(0, bs.Last().ActualHeight), rail).Y; bottom = end.Last().TranslatePoint(new Point(0, end.Last().ActualHeight), rail).Y;
                    foreach (var p in MainWindow.PageIds) { mw.Go(p); if (all.Count(b => b.IsChecked == true) == 1 && ((string)all.First(b => b.IsChecked == true).Tag ?? "settings") == p) open++; }
                });
                try { File.Delete(file); } catch { }
                Ok(pages == MainWindow.PageIds.Length - 1 && icons == pages + 2 && named == icons, "1.9 icon bar (" + look + "): every page, More and Settings have an icon, a name and a tooltip");
                Ok(last > 100 && last <= room && bottom <= height, "1.9 icon bar (" + look + "): all fit at the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + ")");
                Ok(open == MainWindow.PageIds.Length, "1.9 icon bar (" + look + "): only the open page is marked");
                mw.CloseForReal();
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current); Snap.On = false; DisplaySettings.Frozen = false;
        }
        static T Find<T>(DependencyObject d) where T : DependencyObject
        {
            if (d is T) return (T)d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var r = Find<T>(VisualTreeHelper.GetChild(d, i)); if (r != null) return r; }
            return null;
        }
    }
}
