<#
.SYNOPSIS
    Draws the MSIX / Microsoft Store tile and icon images into eng\msix\Assets.
    Run it again only if the logo changes; the PNGs are committed.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot 'Assets'
New-Item -ItemType Directory -Force $out | Out-Null

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

# The logo: gradient rounded square with white headphones (same geometry as docs/assets/logo.svg).
function Draw-Logo($g, [float]$x, [float]$y, [float]$size) {
    $s = $size / 128.0
    $grad = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.PointF $x, $y), (New-Object Drawing.PointF ($x + $size), ($y + $size)), ([Drawing.Color]::FromArgb(124, 92, 255)), ([Drawing.Color]::FromArgb(34, 211, 238))
    $g.FillPath($grad, (New-RoundRect $x $y $size $size (30 * $s)))
    $pen = New-Object Drawing.Pen ([Drawing.Color]::White), (8 * $s)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $g.DrawLine($pen, $x + 32 * $s, $y + 74 * $s, $x + 32 * $s, $y + 64 * $s)
    $g.DrawLine($pen, $x + 96 * $s, $y + 74 * $s, $x + 96 * $s, $y + 64 * $s)
    $g.DrawArc($pen, $x + 32 * $s, $y + 32 * $s, 64 * $s, 64 * $s, 180, 180)
    $g.DrawPath($pen, (New-RoundRect ($x + 26 * $s) ($y + 70 * $s) (20 * $s) (30 * $s) (8 * $s)))
    $g.DrawPath($pen, (New-RoundRect ($x + 82 * $s) ($y + 70 * $s) (20 * $s) (30 * $s) (8 * $s)))
}

function Save-Image([string]$name, [int]$w, [int]$h, [scriptblock]$draw) {
    $b = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([Drawing.Color]::Transparent)
    & $draw $g $w $h
    $g.Dispose(); $b.Save((Join-Path $out $name), [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}

# Square tiles: logo fills ~66% of the tile, centred (Windows guidance for padding).
foreach ($t in @(@('Square44x44Logo', 44, 0.86), @('Square150x150Logo', 150, 0.6), @('StoreLogo', 50, 1.0))) {
    foreach ($scale in 100, 200) {
        $px = [int]($t[1] * $scale / 100); $logo = $px * $t[2]
        Save-Image "$($t[0]).scale-$scale.png" $px $px { param($g, $w, $h) Draw-Logo $g (($w - $logo) / 2) (($h - $logo) / 2) $logo }
    }
}
# Wide tile: logo centred.
foreach ($scale in 100, 200) {
    $w = 310 * $scale / 100; $h = 150 * $scale / 100; $logo = $h * 0.6
    Save-Image "Wide310x150Logo.scale-$scale.png" $w $h { param($g, $w, $h) Draw-Logo $g (($w - $logo) / 2) (($h - $logo) / 2) $logo }
}
# Taskbar / Start list icons at the sizes Windows asks for (the logo carries its own background,
# so the "unplated" variants are the same image).
foreach ($size in 16, 24, 32, 48, 256) {
    Save-Image "Square44x44Logo.targetsize-$size.png" $size $size { param($g, $w, $h) Draw-Logo $g 0 0 $w }
    Save-Image "Square44x44Logo.targetsize-${size}_altform-unplated.png" $size $size { param($g, $w, $h) Draw-Logo $g 0 0 $w }
}
Get-ChildItem $out | Measure-Object | ForEach-Object { "$($_.Count) images in $out" }
