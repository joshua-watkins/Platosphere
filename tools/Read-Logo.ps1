<#
.SYNOPSIS
    Reads the vector logo, src\PlateCarree\Assets\Logo.svg, for the scripts that draw from it (Make-AppIcon.ps1 and
    Make-InstallerImages.ps1). Dot-source it, then call Read-Logo.

.DESCRIPTION
    Logo.svg is the logo as vector paths: the globe's back lines (id "back"), then its front lines (id "front"),
    each one <path> with a fill colour, an optional fill-opacity, an optional fill-rule (nonzero unless it's
    evenodd, as the alternative globe icons' are) and path data in absolute M, L, C and Z
    commands (the form it was converted to; this reads only that).

    Read-Logo returns the SVG document, its view box (x, y, width, height) and its layers, back first: each a
    System.Drawing GraphicsPath in the SVG's own units, with its colour.
#>
Add-Type -AssemblyName System.Drawing

function Read-Logo([string] $SvgFile) {
    $culture = [Globalization.CultureInfo]::InvariantCulture
    [xml] $svg = Get-Content -Raw $SvgFile
    $viewBox = $svg.svg.viewBox -split '\s+' | ForEach-Object { [double]::Parse($_, $culture) }

    $layers = foreach ($element in $svg.svg.path) {
        $fillMode = if ($element.'fill-rule' -eq 'evenodd') { [System.Drawing.Drawing2D.FillMode]::Alternate } else { [System.Drawing.Drawing2D.FillMode]::Winding }
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath ($fillMode)
        $tokens = [regex]::Matches($element.d, '[MLCZ]|-?[\d.]+') | ForEach-Object Value
        # The position in the tokens, in a hashtable so Next-Point (a scope of its own) can move it on.
        $at = @{ i = 0 }; $command = ''; $start = $null; $point = $null
        function Next-Point { $at.i += 2; New-Object System.Drawing.PointF ([double]::Parse($tokens[$at.i - 2], $culture)), ([double]::Parse($tokens[$at.i - 1], $culture)) }
        while ($at.i -lt $tokens.Count) {
            if ($tokens[$at.i] -match '^[MLCZ]$') { $command = $tokens[$at.i]; $at.i++ }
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
    [pscustomobject]@{ Svg = $svg; ViewBox = $viewBox; Layers = $layers }
}
