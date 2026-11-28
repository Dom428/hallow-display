# Draws src\hallow.ico (the app / tray icon): a sky-blue monitor with a little sun on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $r = [single]($s * 0.22); $p = New-Object Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $p.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90); $p.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90); $p.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A))), $p)
    $blue = [Drawing.Color]::FromArgb(0x58, 0xA6, 0xFF)
    $pw = [single][Math]::Max(1.4, $s * 0.075)
    $pen = New-Object Drawing.Pen $blue, $pw; $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $x = [single]($s * 0.16); $y = [single]($s * 0.2); $sw = [single]($s * 0.68); $sh = [single]($s * 0.44)
    $g.DrawRectangle($pen, $x, $y, $sw, $sh)
    $cx = [single]($s / 2); $g.DrawLine($pen, $cx, [single]($y + $sh), $cx, [single]($s * 0.76)); $g.DrawLine($pen, [single]($s * 0.34), [single]($s * 0.78), [single]($s * 0.66), [single]($s * 0.78))
    $d = [single]($s * 0.18); $g.FillEllipse((New-Object Drawing.SolidBrush $blue), [single]($cx - $d / 2), [single]($y + $sh / 2 - $d / 2), $d, $d)
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"
