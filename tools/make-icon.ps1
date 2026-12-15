<#
.SYNOPSIS
  Makes the AC EVO GPS icon in every size the three apps need.

.DESCRIPTION
  Without -Source it draws the icon: a dark rounded square, a red-and-white kerb ring as a stylised circuit and a white map pin
  in the middle. No text, no logos. With -Source it uses that picture instead (the middle square of it), so the owner can swap
  in their own artwork. -Crop trims that many source pixels from each edge (a margin around the artwork's own frame) and
  -Round, a fraction of the side, rounds the corners off to transparent.

  Writes:
    src\AcEvoGps.App\Assets\app.ico (16, 24, 32, 48, 64, 128, 256) and icon-512.png
    web\favicon.png (32), web\apple-touch-icon.png (180), web\icon-192.png, web\icon-512.png
    and, with -AndroidRepo, the Android launcher icons (mipmap-*), the adaptive icon's background colour and android\icon-512.png.

.EXAMPLE
  powershell -File tools\make-icon.ps1 -AndroidRepo ..\ACEVO-GPS
.EXAMPLE
  powershell -File tools\make-icon.ps1 -Source "D:\claude\AC EVO GPS Navigator.png" -Crop 24 -Round 0.24 -AndroidRepo ..\ACEVO-GPS
#>
param(
    [string]$AndroidRepo = "",
    [string]$Source = "",
    [int]$Crop = 0,
    [double]$Round = 0
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$bgHex = '#1E2329'
$bg = [System.Drawing.ColorTranslator]::FromHtml($bgHex)
$red = [System.Drawing.ColorTranslator]::FromHtml('#C81E24')

function New-Canvas([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    return @($bmp, $g)
}

function RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); return $p
}

# The circuit as a closed, smooth, irregular loop around (c, c): a kerb (red with white blocks) of width w.
function Draw-Art($g, [float]$size, [float]$scale) {
    $c = $size / 2; $R = $size * 0.33 * $scale
    $pts = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($i = 0; $i -lt 360; $i += 3) {
        $a = $i * [Math]::PI / 180
        $k = 1 + 0.10 * [Math]::Sin(2 * $a + 0.6) + 0.06 * [Math]::Sin(3 * $a + 1.9)
        $pts.Add((New-Object System.Drawing.PointF ([float]($c + $R * $k * [Math]::Cos($a))), ([float]($c + $R * 0.92 * $k * [Math]::Sin($a)))))
    }
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddClosedCurve($pts.ToArray(), 0.5)
    $w = $size * 0.075 * $scale
    $penR = New-Object System.Drawing.Pen $red, $w
    $penR.LineJoin = 'Round'
    $g.DrawPath($penR, $path)
    $penW = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $w
    # blocks that divide the loop evenly, so there is no seam where it closes
    $flat = $path.Clone(); $flat.Flatten(); $fp = $flat.PathPoints; $len = 0.0
    for ($i = 0; $i -lt $fp.Length; $i++) { $q = $fp[($i + 1) % $fp.Length]; $len += [Math]::Sqrt([Math]::Pow($q.X - $fp[$i].X, 2) + [Math]::Pow($q.Y - $fp[$i].Y, 2)) }
    $flat.Dispose()
    $units = $len / $w; $pairs = [Math]::Max(4, [Math]::Round($units / 2)); $dash = [float]($units / (2 * $pairs))
    $penW.DashPattern = [float[]]($dash, $dash)
    $g.DrawPath($penW, $path)
    $penR.Dispose(); $penW.Dispose(); $path.Dispose()

    # the map pin: a white drop pointing down, with a dark hole
    $pw = $size * 0.30 * $scale; $ph = $size * 0.40 * $scale
    $px = $c - $pw / 2; $top = $c - $ph * 0.62
    $pin = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pin.AddArc($px, $top, $pw, $pw, 150, 240)
    $pin.AddLine([float]($c + $pw * 0.43), [float]($top + $pw * 0.75), [float]$c, [float]($top + $ph))
    $pin.CloseFigure()
    $shadow = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 0, 0, 0))
    $m = New-Object System.Drawing.Drawing2D.Matrix
    $m.Translate(0, [float]($size * 0.012 * $scale)); $pin.Transform($m); $g.FillPath($shadow, $pin)
    $m.Reset(); $m.Translate(0, [float](-$size * 0.012 * $scale)); $pin.Transform($m)
    $g.FillPath([System.Drawing.Brushes]::White, $pin)
    $hole = $pw * 0.38
    $hb = New-Object System.Drawing.SolidBrush $bg
    $g.FillEllipse($hb, [float]($c - $hole / 2), [float]($top + $pw / 2 - $hole / 2), [float]$hole, [float]$hole)
    $pin.Dispose(); $shadow.Dispose(); $hb.Dispose()
}

# The full icon at n x n (rounded dark square + art), or the owner's picture.
function Make-Icon([int]$n) {
    $bmp, $g = New-Canvas $n
    if ($Source) {
        $src = [System.Drawing.Image]::FromFile((Resolve-Path $Source))
        $s = [Math]::Min($src.Width, $src.Height) - 2 * $Crop
        $rect = New-Object System.Drawing.Rectangle ([int](($src.Width - $s) / 2)), ([int](($src.Height - $s) / 2)), $s, $s
        if ($Round -gt 0) {
            # scale first, then fill a rounded square with it: a fill is anti-aliased where a clip is not
            $full, $fg = New-Canvas $n
            $fg.DrawImage($src, (New-Object System.Drawing.Rectangle 0, 0, $n, $n), $rect, 'Pixel'); $fg.Dispose()
            $tb = New-Object System.Drawing.TextureBrush $full
            $p = RoundedRect 0 0 $n $n ([float]($n * $Round))
            $g.FillPath($tb, $p); $p.Dispose(); $tb.Dispose(); $full.Dispose()
        } else {
            $g.DrawImage($src, (New-Object System.Drawing.Rectangle 0, 0, $n, $n), $rect, 'Pixel')
        }
        $src.Dispose()
    } else {
        $p = RoundedRect 0 0 $n $n ([float]($n * 0.22))
        $b = New-Object System.Drawing.SolidBrush $bg
        $g.FillPath($b, $p); $b.Dispose(); $p.Dispose()
        Draw-Art $g $n 1.0
    }
    $g.Dispose(); return $bmp
}

# The adaptive-icon foreground: the art on transparent, inside the middle 66 % that every launcher mask keeps.
function Make-Foreground([int]$n) {
    $bmp, $g = New-Canvas $n
    if ($Source) {
        $inner = Make-Icon ([int]($n * 0.66))
        $o = [int](($n - $inner.Width) / 2)
        $g.DrawImage($inner, $o, $o, $inner.Width, $inner.Height); $inner.Dispose()
    } else { Draw-Art $g $n 0.66 }
    $g.Dispose(); return $bmp
}

function Save-Png($bmp, [string]$path) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Host "  $path"
}

function Png-Bytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); return , $ms.ToArray()
}

# An .ico with a PNG image per size (Windows Vista and later read these).
function Save-Ico([int[]]$sizes, [string]$path) {
    $images = @(); foreach ($s in $sizes) { $b = Make-Icon $s; $images += , (Png-Bytes $b); $b.Dispose() }
    New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
    $fs = [System.IO.File]::Create($path); $w = New-Object System.IO.BinaryWriter $fs
    $w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]; $d = if ($s -ge 256) { 0 } else { $s }
        $w.Write([byte]$d); $w.Write([byte]$d); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($img in $images) { $w.Write($img) }
    $w.Close(); Write-Host "  $path"
}

Write-Host "Windows app"
Save-Ico @(16, 24, 32, 48, 64, 128, 256) (Join-Path $root 'src\AcEvoGps.App\Assets\app.ico')
$b = Make-Icon 512; Save-Png $b (Join-Path $root 'src\AcEvoGps.App\Assets\icon-512.png'); $b.Dispose()

Write-Host "Web app"
foreach ($e in @(@('favicon.png', 32), @('apple-touch-icon.png', 180), @('icon-192.png', 192), @('icon-512.png', 512))) {
    $b = Make-Icon $e[1]; Save-Png $b (Join-Path $root "web\$($e[0])"); $b.Dispose()
}

if ($AndroidRepo) {
    Write-Host "Android app"
    $a = Resolve-Path $AndroidRepo
    $res = Join-Path $a 'android\app\src\main\res'
    foreach ($d in @(@('mdpi', 48, 108), @('hdpi', 72, 162), @('xhdpi', 96, 216), @('xxhdpi', 144, 324), @('xxxhdpi', 192, 432))) {
        $b = Make-Icon $d[1]; Save-Png $b (Join-Path $res "mipmap-$($d[0])\ic_launcher.png"); $b.Dispose()
        $b = Make-Foreground $d[2]; Save-Png $b (Join-Path $res "mipmap-$($d[0])\ic_launcher_foreground.png"); $b.Dispose()
    }
    $xml = "<?xml version=`"1.0`" encoding=`"utf-8`"?>`n<resources>`n    <color name=`"ic_launcher_background`">$bgHex</color>`n</resources>`n"
    [System.IO.File]::WriteAllText((Join-Path $res 'values\ic_launcher_background.xml'), $xml, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "  $(Join-Path $res 'values\ic_launcher_background.xml')"
    $b = Make-Icon 512; Save-Png $b (Join-Path $a 'android\icon-512.png'); $b.Dispose()
}
Write-Host "Done."
