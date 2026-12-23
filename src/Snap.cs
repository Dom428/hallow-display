// Hallow Display - developer snapshots: "HallowDisplay.exe --snap <folder>" renders the windows to PNGs without showing them.
// Nothing is changed in this mode: no settings, tray, hotkeys or pipe, and only made-up monitors and windows.
using System;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowDisplay
{
    public static class Snap
    {
        public static bool On;

        public static void Save(Window win, string path, double width, double height) { Save(win, path, width, height, null); }
        // 1.7: drawn at a monitor scale (1.25 = 125 %): the PNG has the real pixels that monitor would show (width x scale), the way
        // WPF draws the window there with per-monitor DPI - text and icons rendered at that size, not a 100 % picture stretched
        public static void SaveScaled(Window win, string path, double width, double height, double scale)
        {
            var c = win.Content as UIElement; win.Content = null;
            var host = new System.Windows.Controls.Border { Background = win.Background, Child = c, Width = width };
            if (height > 0) host.Height = height;
            TextElement.SetForeground(host, win.Foreground); TextElement.SetFontFamily(host, win.FontFamily); TextElement.SetFontSize(host, win.FontSize);
            foreach (var k in win.Resources.Keys) host.Resources[k] = win.Resources[k];
            host.Measure(new Size(width, height > 0 ? height : double.PositiveInfinity));
            if (height <= 0) host.Height = host.DesiredSize.Height;
            host.Arrange(new Rect(0, 0, width, host.Height)); host.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(host.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(host);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = File.Create(path)) enc.Save(f);
            host.Child = null; win.Content = c;
        }
        // v3.26 inspect: looks at the rendered tree before it goes back into the window (the live light / dark test)
        public static void Save(Window win, string path, double width, double height, Action<Visual> inspect)
        {
            var c = win.Content as UIElement; win.Content = null;
            var host = new System.Windows.Controls.Border { Background = win.Background, Child = c, Width = width };
            if (height > 0) host.Height = height;
            TextElement.SetForeground(host, win.Foreground); TextElement.SetFontFamily(host, win.FontFamily); TextElement.SetFontSize(host, win.FontSize);
            foreach (var k in win.Resources.Keys) host.Resources[k] = win.Resources[k];
            host.Measure(new Size(width, height > 0 ? height : double.PositiveInfinity));
            var sz = host.DesiredSize; if (height <= 0) host.Height = sz.Height;
            host.Arrange(new Rect(0, 0, width, host.Height)); host.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(host.Height), 96, 96, PixelFormats.Pbgra32);
            bmp.Render(host);
            if (inspect != null) inspect(host);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var f = File.Create(path)) enc.Save(f);
            host.Child = null; win.Content = c;
        }
    }
}
