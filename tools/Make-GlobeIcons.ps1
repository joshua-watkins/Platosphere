<#
.SYNOPSIS
    Draws the alternative app icons, src\PlateCarree\Assets\Globes\*.ico, from the SVGs beside them.

.DESCRIPTION
    Six views of the Earth, which the app offers in View > App icon instead of its logo. Each is one solid shape
    (land and the globe's rim, with the sea cut out), so it needs none of the logo's outlining at small sizes.

    Run it again after changing a globe:  pwsh tools\Make-GlobeIcons.ps1
#>
[CmdletBinding()]
param([string] $Globes = (Join-Path $PSScriptRoot '..\src\PlateCarree\Assets\Globes'))
$ErrorActionPreference = 'Stop'
foreach ($svg in Get-ChildItem $Globes -Filter *.svg) {
    & (Join-Path $PSScriptRoot 'Make-AppIcon.ps1') -SvgFile $svg.FullName -Icon ([IO.Path]::ChangeExtension($svg.FullName, '.ico')) -Xaml '' -OutlineUpTo 0
}
