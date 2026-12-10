# Renders the CloudFileManage icon (blue cloud, white download arrow, tray below) with WPF and writes
# a multi-size .ico (PNG-compressed entries, 16 to 256 px). Run from the repository root:
#   pwsh tools/make-icon.ps1
param([string]$Out = "CloudFileManage.Wpf/Assets/CloudFileManage.ico")

Add-Type -AssemblyName PresentationCore, WindowsBase

function New-IconPng([int]$size) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $scale = $size / 24.0
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform $scale, $scale))

    # The same cloud as the lists' state icon, a little higher to leave room for the tray.
    $cloud = [System.Windows.Media.Geometry]::Parse("M6,16.5 A5,5 0 0 1 5.5,6.55 A7,7 0 0 1 18.6,7.6 A4.5,4.5 0 0 1 18.5,16.5 Z")
    $gradient = New-Object System.Windows.Media.LinearGradientBrush(
        [System.Windows.Media.Color]::FromRgb(0x42, 0xA5, 0xF5), [System.Windows.Media.Color]::FromRgb(0x15, 0x65, 0xC0), 90.0)
    $dc.DrawGeometry($gradient, $null, $cloud)

    # Download arrow: shaft and head, white.
    $arrow = [System.Windows.Media.Geometry]::Parse("M10.6,6.5 H13.4 V11.6 H16 L12,16 L8,11.6 H10.6 Z")
    $dc.DrawGeometry([System.Windows.Media.Brushes]::White, $null, $arrow)

    # Tray (the local disk) under the cloud.
    $tray = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.Color]::FromRgb(0xE5, 0x39, 0x35))
    $dc.DrawRoundedRectangle($tray, $null, (New-Object System.Windows.Rect 4, 18.5, 16, 3.5), 1.2, 1.2)

    $dc.Pop()
    $dc.Close()

    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object System.IO.MemoryStream
    $encoder.Save($stream)
    return , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (New-IconPng $s) }

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$file = [System.IO.File]::Create((Join-Path (Get-Location) $Out))
$w = New-Object System.IO.BinaryWriter $file
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Close()

# A 256 px PNG of the icon for the README.
[System.IO.File]::WriteAllBytes((Join-Path (Get-Location) (Join-Path (Split-Path $Out) "CloudFileManage-256.png")), $images[-1])
"Wrote $Out ($($sizes -join ', ') px)"
