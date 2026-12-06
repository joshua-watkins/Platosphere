<#
.SYNOPSIS
    Builds the app's icon, PlateCarree\Assets\PlateCarree.ico, from the logo's PNGs.

.DESCRIPTION
    Windows picks an icon size to suit where it's shown and the display's scaling: 16 to 64 pixels for title
    bars, the taskbar, the Start menu and Explorer's lists, and 256 for Explorer's large views. The logo comes
    drawn at 16, 24, 32, 48 and 256 pixels (the Square44x44Logo "unplated" PNGs, which have a transparent
    background), and those are used as they are. The sizes in between (20, 40 and 64, for 125%, 250% and 400%
    scaling) are shrunk from the 256-pixel drawing. Each size is stored as a PNG inside the icon, which Windows
    has read since Vista.

    Run it again after changing the logo:  pwsh tools\Make-AppIcon.ps1
#>
[CmdletBinding()]
param(
    [string] $Assets = (Join-Path $PSScriptRoot '..\PlateCarree\Assets')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$drawn = @{
    16  = 'Square44x44Logo.altform-unplated_targetsize-16.png'
    24  = 'Square44x44Logo.targetsize-24_altform-unplated.png'
    32  = 'Square44x44Logo.altform-unplated_targetsize-32.png'
    48  = 'Square44x44Logo.altform-unplated_targetsize-48.png'
    256 = 'Square44x44Logo.altform-unplated_targetsize-256.png'
}
$sizes = 16, 20, 24, 32, 40, 48, 64, 256

function ConvertTo-PngBytes([int] $size) {
    if ($drawn.ContainsKey($size)) {
        return [IO.File]::ReadAllBytes((Join-Path $Assets $drawn[$size]))
    }
    $source = [System.Drawing.Image]::FromFile((Join-Path $Assets $drawn[256]))
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        # Clamping the edges stops the filter fading the outermost pixels into transparency.
        $attributes = New-Object System.Drawing.Imaging.ImageAttributes
        $attributes.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
        $graphics.DrawImage($source, (New-Object System.Drawing.Rectangle 0, 0, $size, $size), 0, 0, $source.Width, $source.Height, [System.Drawing.GraphicsUnit]::Pixel, $attributes)
        $graphics.Dispose()
        $stream = New-Object IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return $stream.ToArray()
    }
    finally {
        $bitmap.Dispose()
        $source.Dispose()
    }
}

$images = foreach ($size in $sizes) { , (ConvertTo-PngBytes $size) }

# ICONDIR, then one ICONDIRENTRY per image, then the images. A size of 256 is written as 0.
$output = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $output
$writer.Write([uint16] 0)               # Reserved.
$writer.Write([uint16] 1)               # Type: icon.
$writer.Write([uint16] $sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $writer.Write([byte] $edge)          # Width.
    $writer.Write([byte] $edge)          # Height.
    $writer.Write([byte] 0)              # No palette.
    $writer.Write([byte] 0)              # Reserved.
    $writer.Write([uint16] 1)            # Colour planes.
    $writer.Write([uint16] 32)           # Bits per pixel.
    $writer.Write([uint32] $images[$i].Length)
    $writer.Write([uint32] $offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]] $image) }
$writer.Flush()

$icon = Join-Path $Assets 'PlateCarree.ico'
[IO.File]::WriteAllBytes($icon, $output.ToArray())
Write-Host "Wrote $icon ($($sizes -join ', ') pixels, $($output.Length) bytes)."
