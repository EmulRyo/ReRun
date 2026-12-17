# Generates src/ReRun/Assets/ReRun.ico (and preview PNGs) by drawing the icon with WPF.
# Design: "chip in a loop" on a 256x256 grid, transparent background, the loop reaching the edges.
# The arrowhead sits on the top-right diagonal (-ArrowAt Diagonal, default), where the square has
# the most room, so the loop can be bigger; -ArrowAt Top puts it at the top with a smaller loop.
# Sizes <= 24 px use a simplified variant (thicker strokes, no pins) so it stays legible.
#   powershell -ExecutionPolicy Bypass -File tools\Build-Icon.ps1 [-ArrowAt Diagonal|Top] [-PreviewDir <dir>] [-NoIco]
param(
    [ValidateSet('Diagonal', 'Top')][string]$ArrowAt = 'Diagonal',
    [string]$PreviewDir,
    [switch]$NoIco
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$root   = Split-Path -Parent $PSScriptRoot
$outIco = Join-Path $root 'src\ReRun\Assets\ReRun.ico'

function New-Brush([string]$hex) {
    $b = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($hex))
    $b.Freeze(); $b
}
$green  = New-Brush '#3EE3A2'
$die    = New-Brush '#1A3A2C'
$amber  = New-Brush '#F5B544'

function New-Pt([double]$x, [double]$y) { New-Object System.Windows.Point($x, $y) }
function New-Rect([double]$x, [double]$y, [double]$w, [double]$h) { New-Object System.Windows.Rect($x, $y, $w, $h) }

# Open arc around (128,128) going clockwise from $startDeg to $endDeg (0 = right, 90 = down),
# with an arrowhead at its end pointing in the direction of travel.
function Add-Loop($dc, [double]$radius, [double]$thickness, [double]$headLen, [double]$headHalf,
                  [double]$startDeg, [double]$endDeg) {
    $rad = [Math]::PI / 180
    $a0 = $startDeg * $rad; $a1 = $endDeg * $rad
    $start = New-Pt (128 + $radius * [Math]::Cos($a0)) (128 + $radius * [Math]::Sin($a0))
    $end   = New-Pt (128 + $radius * [Math]::Cos($a1)) (128 + $radius * [Math]::Sin($a1))

    $fig = New-Object System.Windows.Media.PathFigure
    $fig.StartPoint = $start
    $large = (($endDeg - $startDeg + 360) % 360) -gt 180
    $arc = New-Object System.Windows.Media.ArcSegment($end, (New-Object System.Windows.Size($radius, $radius)), 0, $large,
        [System.Windows.Media.SweepDirection]::Clockwise, $true)
    $fig.Segments.Add($arc)
    $geo = New-Object System.Windows.Media.PathGeometry
    $geo.Figures.Add($fig)

    $pen = New-Object System.Windows.Media.Pen($amber, $thickness)
    $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Flat'
    $dc.DrawGeometry($null, $pen, $geo)

    # Tangent (direction of travel) and outward normal at the end point.
    $dx = -[Math]::Sin($a1); $dy = [Math]::Cos($a1)
    $nx = [Math]::Cos($a1);  $ny = [Math]::Sin($a1)
    $bx = $end.X - 2 * $dx; $by = $end.Y - 2 * $dy
    $head = New-Object System.Windows.Media.StreamGeometry
    $ctx = $head.Open()
    $ctx.BeginFigure((New-Pt ($end.X + $headLen * $dx) ($end.Y + $headLen * $dy)), $true, $true)
    $pts = New-Object 'System.Collections.Generic.List[System.Windows.Point]'
    $pts.Add((New-Pt ($bx + $headHalf * $nx) ($by + $headHalf * $ny)))
    $pts.Add((New-Pt ($bx - $headHalf * $nx) ($by - $headHalf * $ny)))
    $ctx.PolyLineTo($pts, $true, $true)
    $ctx.Close()
    $dc.DrawGeometry($amber, $null, $head)
}

# Loop geometry per variant: radius, thickness, head length, head half-width, start and end angles.
# Diagonal: the outer barb reaches into the empty top-right corner, so the circle can touch the edges.
# Top: the barb would leave the square at the top, so the circle has to shrink to make room for it.
$loops = @{
    'Diagonal' = @{ Full = @(113, 20, 36, 28, -8, 312);  Simple = @(110, 30, 44, 38, -6, 314) }
    'Top'      = @{ Full = @(97, 20, 36, 28, -55, 250);  Simple = @(89, 30, 44, 38, -55, 250) }
}

function Draw-Icon($dc, [bool]$simple) {
    if ($simple) {
        $l = $loops[$ArrowAt].Simple
        Add-Loop $dc $l[0] $l[1] $l[2] $l[3] $l[4] $l[5]
        $dc.DrawRoundedRectangle($green, $null, (New-Rect 60 74 136 108), 12, 12)
        $dc.DrawRoundedRectangle($die, $null, (New-Rect 98 106 60 44), 6, 6)
    } else {
        $l = $loops[$ArrowAt].Full
        Add-Loop $dc $l[0] $l[1] $l[2] $l[3] $l[4] $l[5]
        $k = $l[0] / 113.0   # chip scales with the loop
        $cw = 124 * $k; $ch = 96 * $k; $pw = 11 * $k; $ph = 20 * $k
        $cx = 128 - $cw / 2; $cy = 128 - $ch / 2
        foreach ($i in 0..3) {
            $px = $cx + $cw * (0.14 + 0.24 * $i)
            $dc.DrawRectangle($green, $null, (New-Rect $px ($cy - $ph + 2) $pw $ph))
            $dc.DrawRectangle($green, $null, (New-Rect $px ($cy + $ch - 2) $pw $ph))
        }
        $dc.DrawRoundedRectangle($green, $null, (New-Rect $cx $cy $cw $ch), 10 * $k, 10 * $k)
        $dc.DrawRoundedRectangle($die, $null, (New-Rect (128 - 31 * $k) (128 - 22 * $k) (62 * $k) (44 * $k)), 6 * $k, 6 * $k)
    }
}

function Render-Png([int]$size) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $k = $size / 256.0
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform($k, $k)))
    Draw-Icon $dc ($size -le 24)
    $dc.Pop(); $dc.Close()
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @{}
foreach ($s in $sizes) { $images[$s] = Render-Png $s }

if (-not $NoIco) {
# ICO container with PNG-compressed entries (supported by Windows Vista and later).
New-Item -ItemType Directory -Force (Split-Path $outIco) | Out-Null
$fs = [System.IO.File]::Create($outIco)
$w = New-Object System.IO.BinaryWriter($fs)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$s].Length); $w.Write([uint32]$offset)
    $offset += $images[$s].Length
}
foreach ($s in $sizes) { $w.Write($images[$s]) }
$w.Close()
Write-Output "Wrote $outIco"
}

if ($PreviewDir) {
    New-Item -ItemType Directory -Force $PreviewDir | Out-Null
    foreach ($s in $sizes) { [System.IO.File]::WriteAllBytes((Join-Path $PreviewDir "icon-$s.png"), $images[$s]) }
    Write-Output "Previews in $PreviewDir"
}
