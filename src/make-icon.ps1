# Draws app.ico: a missile on the teal plate of Missile-Ing. ASCII only.
param([string]$To = (Join-Path $PSScriptRoot 'app.ico'), [string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function Get-Frame([int]$n) {
    $small = $n -le 24
    $plate = 'M 8,8 L 198,8 248,58 248,248 58,248 8,198 Z'
    $v = New-Object Windows.Media.DrawingVisual
    $d = $v.RenderOpen()
    $d.PushTransform((New-Object Windows.Media.ScaleTransform ($n / 256), ($n / 256)))
    $ink = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString('#041614'))
    $brand = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString('#2EE6C8'))
    $d.DrawGeometry($brand, $null, [Windows.Media.Geometry]::Parse($plate))
    if ($small) {
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 168,52 L 196,80 108,168 80,140 Z'))
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 80,140 L 108,168 72,196 52,176 Z'))
        $d.DrawEllipse($brand, $null, (New-Object Windows.Point 148, 108), 10, 10)
    } else {
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 176,48 L 208,80 118,170 86,138 Z'))
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 86,138 L 118,170 96,204 64,172 Z'))
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 78,154 L 102,178 70,210 46,186 Z'))
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 132,100 L 156,124 188,92 164,68 Z'))
        $d.DrawEllipse($brand, $null, (New-Object Windows.Point 156, 108), 12, 12)
        $d.DrawGeometry($ink, $null, [Windows.Media.Geometry]::Parse('M 64,196 L 88,220 52,236 40,212 Z'))
    }
    $d.Close()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $n, $n, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    , $b
}

function Get-Png($b) {
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
    $m = New-Object IO.MemoryStream
    $e.Save($m)
    , $m.ToArray()
}

function Get-Bmp($b) {
    $n = $b.PixelWidth
    $c = New-Object Windows.Media.Imaging.FormatConvertedBitmap $b, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($n * $n * 4)
    $c.CopyPixels($px, $n * 4, 0)
    $m = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter $m
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
    1..6 | ForEach-Object { $w.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { $w.Write($px, $y * $n * 4, $n * 4) }
    $w.Write((New-Object byte[] ([int]([math]::Ceiling($n / 32) * 4) * $n)))
    , $m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$parts = @{}
foreach ($n in $sizes) { $f = Get-Frame $n; $parts[$n] = if ($n -eq 256) { Get-Png $f } else { Get-Bmp $f } }
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
foreach ($n in $sizes) {
    $w.Write([byte]($n % 256)); $w.Write([byte]($n % 256)); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]$parts[$n].Length); $w.Write([int]$at)
    $at += $parts[$n].Length
}
foreach ($n in $sizes) { $w.Write([byte[]]$parts[$n]) }
[IO.File]::WriteAllBytes($To, $out.ToArray())
if ($Preview) { [IO.File]::WriteAllBytes($Preview, (Get-Png (Get-Frame 256))); [IO.File]::WriteAllBytes("$Preview.16.png", (Get-Png (Get-Frame 16))) }
"drew $To"
