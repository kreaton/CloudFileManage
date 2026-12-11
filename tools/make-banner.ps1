# Renders the README banner (images/banner.png): the app icon, its name and tagline, and a sample
# file list with the same blue and red clouds the window uses. Run from the repository root:
#   pwsh -STA tools/make-banner.ps1
param([string]$Out = "images/banner.png")

Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$W = 1920; $H = 1000
function Rgb([int]$r, [int]$g, [int]$b) { [System.Windows.Media.Color]::FromRgb($r, $g, $b) }
function Brush($c) { New-Object System.Windows.Media.SolidColorBrush $c }
$culture = [System.Globalization.CultureInfo]::InvariantCulture
$ltr = [System.Windows.FlowDirection]::LeftToRight
function Text([string]$s, [double]$size, $brush, [string]$weight = "Normal") {
    $face = New-Object System.Windows.Media.Typeface (
        (New-Object System.Windows.Media.FontFamily "Segoe UI"), [System.Windows.FontStyles]::Normal,
        ([System.Windows.FontWeights]::$weight), [System.Windows.FontStretches]::Normal)
    New-Object System.Windows.Media.FormattedText $s, $culture, $ltr, $face, $size, $brush, 1.0
}

$visual = New-Object System.Windows.Media.DrawingVisual
$dc = $visual.RenderOpen()

# Background: a soft sky gradient.
$bg = New-Object System.Windows.Media.LinearGradientBrush((Rgb 0xF5 0xFA 0xFF), (Rgb 0xD6 0xE9 0xFB), 90.0)
$dc.DrawRectangle($bg, $null, (New-Object System.Windows.Rect 0, 0, $W, $H))

# Left: icon, name, tagline.
$icon = New-Object System.Windows.Media.Imaging.BitmapImage
$icon.BeginInit()
$icon.UriSource = New-Object System.Uri (Join-Path (Get-Location) "CloudFileManage.Wpf/Assets/CloudFileManage-256.png")
$icon.CacheOption = [System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
$icon.EndInit()
$dc.DrawImage($icon, (New-Object System.Windows.Rect 120, 200, 256, 256))

$dark = Brush (Rgb 0x1A 0x23 0x33)
$grey = Brush (Rgb 0x4A 0x55 0x68)
$dc.DrawText((Text "CloudFileManage" 92 $dark "SemiBold"), (New-Object System.Windows.Point 112, 490))
$lines = "See which cloud files are on this PC,", "free up space, and mirror a cloud", "folder to another disk."
for ($i = 0; $i -lt $lines.Count; $i++) {
    $dc.DrawText((Text $lines[$i] 44 $grey), (New-Object System.Windows.Point 120, (630 + 58 * $i)))
}
$dc.DrawText((Text "OneDrive · Dropbox · any Windows cloud folder" 32 (Brush (Rgb 0x15 0x65 0xC0)) "SemiBold"),
    (New-Object System.Windows.Point 120, 840))

# Right: a sample file list.
$cardX = 1020; $cardY = 150; $cardW = 780; $rowH = 84
$rows = @(
    @("Holiday 2024.mp4", "cloud", "1.8 GB"),
    @("Budget.xlsx", "local", "86 KB"),
    @("Wedding album.zip", "cloud", "4.2 GB"),
    @("Notes.docx", "local", "42 KB"),
    @("Scans 2019.pdf", "cloud", "312 MB"),
    @("IMG_2041.heic", "cloud", "3.1 MB"),
    @("Presentation.pptx", "local", "12 MB")
)
$cardH = 90 + $rowH * $rows.Count
$shadow = Brush ([System.Windows.Media.Color]::FromArgb(40, 0x15, 0x65, 0xC0))
$dc.DrawRoundedRectangle($shadow, $null, (New-Object System.Windows.Rect ($cardX + 10), ($cardY + 14), $cardW, $cardH), 22, 22)
$border = New-Object System.Windows.Media.Pen (Brush (Rgb 0xC8 0xD6 0xE8)), 2
$dc.DrawRoundedRectangle([System.Windows.Media.Brushes]::White, $border, (New-Object System.Windows.Rect $cardX, $cardY, $cardW, $cardH), 22, 22)

$head = Brush (Rgb 0x6B 0x76 0x88)
$dc.DrawText((Text "Name" 26 $head "SemiBold"), (New-Object System.Windows.Point ($cardX + 40), ($cardY + 28)))
$dc.DrawText((Text "State" 26 $head "SemiBold"), (New-Object System.Windows.Point ($cardX + 470), ($cardY + 28)))
$sizeHead = Text "Size" 26 $head "SemiBold"
$dc.DrawText($sizeHead, (New-Object System.Windows.Point ($cardX + $cardW - 40 - $sizeHead.Width), ($cardY + 28)))

$cloud = [System.Windows.Media.Geometry]::Parse("M6,19 A5,5 0 0 1 5.5,9.05 A7,7 0 0 1 18.6,10.1 A4.5,4.5 0 0 1 18.5,19 Z")
$blue = Brush (Rgb 0x1E 0x88 0xE5)
$red = Brush (Rgb 0xE5 0x39 0x35)
$line = New-Object System.Windows.Media.Pen (Brush (Rgb 0xE6 0xEC 0xF4)), 2
for ($i = 0; $i -lt $rows.Count; $i++) {
    $y = $cardY + 80 + $rowH * $i
    $dc.DrawLine($line, (New-Object System.Windows.Point ($cardX + 30), $y), (New-Object System.Windows.Point ($cardX + $cardW - 30), $y))
    $name, $state, $size = $rows[$i]
    $dc.DrawText((Text $name 32 $dark), (New-Object System.Windows.Point ($cardX + 40), ($y + 18)))
    $dc.PushTransform((New-Object System.Windows.Media.TranslateTransform ($cardX + 470), ($y + 8)))
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform 2.9, 2.9))
    $dc.DrawGeometry($(if ($state -eq "cloud") { $blue } else { $red }), $null, $cloud)
    $dc.Pop(); $dc.Pop()
    $sizeText = Text $size 32 $grey
    $dc.DrawText($sizeText, (New-Object System.Windows.Point ($cardX + $cardW - 40 - $sizeText.Width), ($y + 18)))
}

# Legend under the card.
$ly = $cardY + $cardH + 40
$x = $cardX + 40
foreach ($item in @(@($blue, "only in the cloud"), @($red, "on this PC"))) {
    $dc.PushTransform((New-Object System.Windows.Media.TranslateTransform $x, ($ly - 14)))
    $dc.PushTransform((New-Object System.Windows.Media.ScaleTransform 2.2, 2.2))
    $dc.DrawGeometry($item[0], $null, $cloud)
    $dc.Pop(); $dc.Pop()
    $label = Text $item[1] 30 $grey
    $dc.DrawText($label, (New-Object System.Windows.Point ($x + 64), ($ly)))
    $x += 64 + $label.Width + 60
}

$dc.Close()
$bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $W, $H, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($visual)
$encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
$encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$file = [System.IO.File]::Create((Join-Path (Get-Location) $Out))
$encoder.Save($file)
$file.Close()
Write-Host "Wrote $Out"
