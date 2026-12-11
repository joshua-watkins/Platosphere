<#
.SYNOPSIS
    Draws the installer's two images from the vector logo: pub\Assets\Banner.bmp and Dialog.bmp.

.DESCRIPTION
    The installer's dialogs (WiX's WixUI) show two bitmaps, which Windows Installer stretches to fit their place
    in the dialog rather than redrawing. Their places are 493 x 312 and 493 x 58 pixels at 100% display scaling,
    and grow with it, since the installer is DPI-aware (MSIDPIAWARE, in Package.wxs). So each is drawn -Scale
    times larger, three times by default: little or no scaling up at any display scaling up to 300%, and exactly
    half at 150%.
    Layout below is in pixels at 100%.

    - Dialog.bmp: the background of the first and last pages. The page's text is drawn over its right part, from
      about 165 pixels in, so that part stays white. The left part is a panel in Solarized's darkest blue with the
      logo and the app's name.
    - Banner.bmp: the strip along the top of the other pages. Their title and description are drawn over its left
      part, so it's white, with the logo at the right.

    The logo is drawn as Make-AppIcon.ps1 draws the icon: antialiased, from Latitudes.svg, in its own colour,
    which reads on light and dark backgrounds alike.

    Run it again after changing the logo:  pwsh tools\Make-SetupImages.ps1
#>
[CmdletBinding()]
param(
    [string] $Logo = (Join-Path $PSScriptRoot '..\src\Application\Assets\Latitudes.svg'),
    [string] $Output = (Join-Path $PSScriptRoot '..\pub\Assets'),
    # How many times larger than its place at 100% each image is drawn.
    [int] $Scale = 3
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Read-Logo.ps1')
$logoData = Read-Logo $Logo
$viewBox = $logoData.ViewBox

# Solarized: base03 for the panel, base1 for its text.
$panelColour = [System.Drawing.ColorTranslator]::FromHtml('#002b36')
$panelText = [System.Drawing.ColorTranslator]::FromHtml('#93a1a1')

<# Draws the logo into a square of $size pixels at ($x, $y), in the image's own pixels, drawn 4 times larger and scaled down for clean edges. #>
function Draw-Logo([System.Drawing.Graphics] $target, [int] $x, [int] $y, [int] $size) {
    $supersample = 4
    $large = New-Object System.Drawing.Bitmap ($size * $supersample), ($size * $supersample), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($large)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $scale = $size * $supersample / [Math]::Max($viewBox[2], $viewBox[3])
        $graphics.ScaleTransform($scale, $scale)
        $graphics.TranslateTransform(-$viewBox[0], -$viewBox[1])
        foreach ($layer in $logoData.Layers) {
            $brush = New-Object System.Drawing.SolidBrush $layer.Colour
            $graphics.FillPath($brush, $layer.Path)
            $brush.Dispose()
        }
        $graphics.Dispose()
        $target.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $target.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $target.DrawImage($large, $x, $y, $size, $size)
    }
    finally {
        $large.Dispose()
    }
}

<# Saves a 24-bit bitmap: Windows Installer's dialogs show BMPs, and need no alpha. #>
function Save-Bitmap([System.Drawing.Bitmap] $image, [string] $name) {
    $flat = $image.Clone([System.Drawing.Rectangle]::new(0, 0, $image.Width, $image.Height), [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $file = Join-Path $Output $name
    $flat.Save($file, [System.Drawing.Imaging.ImageFormat]::Bmp)
    $flat.Dispose()
    Write-Host "Wrote $file ($($image.Width) x $($image.Height))."
}

New-Item -ItemType Directory -Force $Output | Out-Null

# The first and last pages' background.
$dialog = New-Object System.Drawing.Bitmap (493 * $Scale), (312 * $Scale), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($dialog)
$graphics.Clear([System.Drawing.Color]::White)
$panelWidth = 164
$brush = New-Object System.Drawing.SolidBrush $panelColour
$graphics.FillRectangle($brush, 0, 0, $panelWidth * $Scale, 312 * $Scale)
$brush.Dispose()
$logoSize = 112
Draw-Logo $graphics ([int](($panelWidth - $logoSize) / 2 * $Scale)) (64 * $Scale) ($logoSize * $Scale)
$graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$font = New-Object System.Drawing.Font 'Segoe UI', (13 * $Scale), ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$format = New-Object System.Drawing.StringFormat
$format.Alignment = [System.Drawing.StringAlignment]::Center
$brush = New-Object System.Drawing.SolidBrush $panelText
$graphics.DrawString('Platosphere', $font, $brush, [System.Drawing.RectangleF]::new(0, (64 + $logoSize + 14) * $Scale, $panelWidth * $Scale, 24 * $Scale), $format)
$brush.Dispose(); $font.Dispose(); $format.Dispose(); $graphics.Dispose()
Save-Bitmap $dialog 'Dialog.bmp'
$dialog.Dispose()

# The other pages' top strip: white under the title, with the logo at the right.
$banner = New-Object System.Drawing.Bitmap (493 * $Scale), (58 * $Scale), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [System.Drawing.Graphics]::FromImage($banner)
$graphics.Clear([System.Drawing.Color]::White)
Draw-Logo $graphics ((493 - 48 - 8) * $Scale) (5 * $Scale) (48 * $Scale)
$graphics.Dispose()
Save-Bitmap $banner 'Banner.bmp'
$banner.Dispose()