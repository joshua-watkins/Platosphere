<#
.SYNOPSIS
    Draws the app's icon, PlateCarree\Assets\PlateCarree.ico, and its XAML logo, PlateCarree\View\Logo.xaml, from
    the vector logo, PlateCarree\Assets\Logo.svg.

.DESCRIPTION
    Logo.svg is the logo as vector paths: the globe's back lines (id "back"), then its front lines (id "front"),
    each one <path> with a fill colour, an optional fill-opacity and nonzero path data in absolute M, L, C and Z
    commands (the form it was converted to; this script reads only that). The icon is drawn from it with
    System.Drawing, antialiased, at each size, in the SVG's colours: Solarized blue in front and a translucent
    grey behind, which read on light and dark backgrounds alike. Up to 64 pixels each line is outlined, 0.4 of a
    pixel wider, or the thinnest would fade away; more fills the grid in.

    Logo.xaml is written from tools\Logo.xaml.template with the same paths; the app colours it from its theme.

    Windows picks an icon size to suit where it's shown and the display's scaling: 16 to 64 pixels for title
    bars, the taskbar, the Start menu and Explorer's lists, and 256 for Explorer's large views. Each size is
    stored as a PNG inside the icon, which Windows has read since Vista.

    Run it again after changing the logo:  pwsh tools\Make-AppIcon.ps1
#>
[CmdletBinding()]
param(
    [string] $Assets = (Join-Path $PSScriptRoot '..\PlateCarree\Assets'),
    # Where to write the logo's XAML control; empty to skip it.
    [string] $Xaml = (Join-Path $PSScriptRoot '..\PlateCarree\View\Logo.xaml'),
    [int[]] $Sizes = @(16, 20, 24, 32, 40, 48, 64, 256)
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$culture = [Globalization.CultureInfo]::InvariantCulture

[xml] $svg = Get-Content -Raw (Join-Path $Assets 'Logo.svg')
$viewBox = $svg.svg.viewBox -split '\s+' | ForEach-Object { [double]::Parse($_, $culture) }

# Each layer: its colour and its outline as a GraphicsPath, in the SVG's own units.
$layers = foreach ($element in $svg.svg.path) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath ([System.Drawing.Drawing2D.FillMode]::Winding)
    $tokens = [regex]::Matches($element.d, '[MLCZ]|-?[\d.]+') | ForEach-Object Value
    $i = 0; $command = ''; $start = $null; $point = $null
    function Next-Point { $script:i += 2; New-Object System.Drawing.PointF ([double]::Parse($tokens[$script:i - 2], $culture)), ([double]::Parse($tokens[$script:i - 1], $culture)) }
    while ($i -lt $tokens.Count) {
        if ($tokens[$i] -match '^[MLCZ]$') { $command = $tokens[$i]; $i++ }
        switch ($command) {
            'M' { $path.StartFigure(); $point = Next-Point; $start = $point }
            'L' { $to = Next-Point; $path.AddLine($point, $to); $point = $to }
            'C' { $c1 = Next-Point; $c2 = Next-Point; $to = Next-Point; $path.AddBezier($point, $c1, $c2, $to); $point = $to }
            'Z' { $path.CloseFigure(); $point = $start }
        }
    }
    $colour = [System.Drawing.ColorTranslator]::FromHtml($element.fill)
    $opacity = if ($element.'fill-opacity') { [double]::Parse($element.'fill-opacity', $culture) } else { 1.0 }
    [pscustomobject]@{ Path = $path; Colour = [System.Drawing.Color]::FromArgb([int][Math]::Round(255 * $opacity), $colour) }
}

function ConvertTo-PngBytes([int] $size) {
    # Drawn 4 times larger, then scaled down: GDI+ draws any line thinner than a device pixel a whole pixel wide,
    # and the small sizes' outlines want a fraction of one.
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
            # At small sizes the lines are thinner than a pixel and fade to nothing; an outline a fraction of a
            # pixel wide keeps them visible without filling the grid in (and adds nothing noticeable above 64).
            if ($size -le 64) {
                $pen = New-Object System.Drawing.Pen $layer.Colour, ([float](0.4 * $supersample / $scale))
                $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
                $graphics.DrawPath($pen, $layer.Path)
                $pen.Dispose()
            }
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

$icon = Join-Path $Assets 'PlateCarree.ico'
[IO.File]::WriteAllBytes($icon, $output.ToArray())
Write-Host "Wrote $icon ($($Sizes -join ', ') pixels)."

# The app draws the logo itself, in the theme's colours: View\Logo.xaml gets the same paths.
if ($Xaml) {
    $paths = @{}
    foreach ($element in $svg.svg.path) { $paths[$element.id] = $element.d }
    $template = Get-Content -Raw (Join-Path $PSScriptRoot 'Logo.xaml.template')
    $xamlText = $template.Replace('{{WIDTH}}', $viewBox[2].ToString($culture)).Replace('{{HEIGHT}}', $viewBox[3].ToString($culture)).
        Replace('{{BACK}}', $paths['back']).Replace('{{FRONT}}', $paths['front'])
    [IO.File]::WriteAllText($Xaml, $xamlText, (New-Object Text.UTF8Encoding $false))
    Write-Host "Wrote $Xaml."
}
