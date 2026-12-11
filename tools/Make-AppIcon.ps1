<#
.SYNOPSIS
    Draws the app's icon, src\Application\Assets\Platosphere.ico, its XAML logo, src\Application\View\Logo.xaml, and the
    library package's icon, src\Core\icon.png, from the vector logo, src\Application\Assets\Latitudes.svg.

.DESCRIPTION
    Latitudes.svg is read by Read-Logo.ps1 (see there for the form it takes). The icon is drawn from it with
    System.Drawing, antialiased, at each size, in the SVG's colour, Solarized blue, which reads on light and dark
    backgrounds alike. It's one solid shape, so even its thinnest lines hold up at 16 pixels.

    Logo.xaml is written from tools\Logo.xaml.template with the same path; the app colours it from its theme.

    Windows picks an icon size to suit where it's shown and the display's scaling: 16 to 64 pixels for title
    bars, the taskbar, the Start menu and Explorer's lists, and 256 for Explorer's large views. Each size is
    stored as a PNG inside the icon, which Windows has read since Vista.

    Run it again after changing the logo:  pwsh tools\Make-AppIcon.ps1
    Make-GlobeIcons.ps1 uses it for the alternative icons, with -SvgFile, -Icon, -Xaml '' and -Png ''.
#>
[CmdletBinding()]
param(
    [string] $Assets = (Join-Path $PSScriptRoot '..\src\Application\Assets'),
    # The drawing to make the icon from, and where to write it.
    [string] $SvgFile = (Join-Path $Assets 'Latitudes.svg'),
    [string] $Icon = (Join-Path $Assets 'Platosphere.ico'),
    # Where to write the logo's XAML control; empty to skip it.
    [string] $Xaml = (Join-Path $PSScriptRoot '..\src\Application\View\Logo.xaml'),
    # Where to write the library package's icon, a 128-pixel PNG as NuGet asks for; empty to skip it.
    [string] $Png = (Join-Path $PSScriptRoot '..\src\Core\icon.png'),
    [int[]] $Sizes = @(16, 20, 24, 32, 40, 48, 64, 256)
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Read-Logo.ps1')

$logo = Read-Logo $SvgFile
$svg = $logo.Svg
$viewBox = $logo.ViewBox
# Each layer: its colour and its outline as a GraphicsPath, in the SVG's own units.
$layers = $logo.Layers

function ConvertTo-PngBytes([int] $size) {
    # Drawn 4 times larger, then scaled down, for smoother edges than GDI+'s antialiasing gives at the final size.
    $supersample = 4
    $large = New-Object System.Drawing.Bitmap ($size * $supersample), ($size * $supersample), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($large)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $scale = $size * $supersample / [Math]::Max($viewBox[2], $viewBox[3])
        $graphics.ScaleTransform($scale, $scale)
        $graphics.TranslateTransform(-$viewBox[0], -$viewBox[1])
        foreach ($layer in $layers) {
            $brush = New-Object System.Drawing.SolidBrush $layer.Colour
            $graphics.FillPath($brush, $layer.Path)
            $brush.Dispose()
        }
        $graphics.Dispose()
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.DrawImage($large, 0, 0, $size, $size)
        $graphics.Dispose()
        $stream = New-Object IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return $stream.ToArray()
    }
    finally {
        $large.Dispose()
        $bitmap.Dispose()
    }
}

$images = foreach ($size in $Sizes) { , (ConvertTo-PngBytes $size) }

# ICONDIR, then one ICONDIRENTRY per image, then the images. A size of 256 is written as 0.
$output = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $output
$writer.Write([uint16] 0)               # Reserved.
$writer.Write([uint16] 1)               # Type: icon.
$writer.Write([uint16] $Sizes.Count)
$offset = 6 + 16 * $Sizes.Count
for ($n = 0; $n -lt $Sizes.Count; $n++) {
    $edge = if ($Sizes[$n] -ge 256) { 0 } else { $Sizes[$n] }
    $writer.Write([byte] $edge)          # Width.
    $writer.Write([byte] $edge)          # Height.
    $writer.Write([byte] 0)              # No palette.
    $writer.Write([byte] 0)              # Reserved.
    $writer.Write([uint16] 1)            # Colour planes.
    $writer.Write([uint16] 32)           # Bits per pixel.
    $writer.Write([uint32] $images[$n].Length)
    $writer.Write([uint32] $offset)
    $offset += $images[$n].Length
}
foreach ($image in $images) { $writer.Write([byte[]] $image) }
$writer.Flush()

[IO.File]::WriteAllBytes($Icon, $output.ToArray())
Write-Host "Wrote $Icon ($($Sizes -join ', ') pixels)."

if ($Png) {
    [IO.File]::WriteAllBytes($Png, (ConvertTo-PngBytes 128))
    Write-Host "Wrote $Png (128 pixels)."
}

# The app draws the logo itself, in the theme's colour: View\Logo.xaml gets the same path.
if ($Xaml) {
    $template = Get-Content -Raw (Join-Path $PSScriptRoot 'Logo.xaml.template')
    $xamlText = $template.Replace('{{GLOBE}}', @($svg.svg.path)[0].d)
    [IO.File]::WriteAllText($Xaml, $xamlText, (New-Object Text.UTF8Encoding $false))
    Write-Host "Wrote $Xaml."
}
