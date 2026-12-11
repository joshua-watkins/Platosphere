<#
.SYNOPSIS
    Draws the default worlds' pictures for the recent list, pub\Worlds\Previews\<name>.png, from the worlds in
    pub\Worlds.

.DESCRIPTION
    Each world is opened, generated and drawn as the app's recent list shows it, by the app itself:
    Platosphere.exe --preview <world> <picture>, which shows no window. The pictures use each world's saved camera,
    so to change one, open the world in the app, set the view, save it over the file in pub\Worlds, and run this
    again. The installer puts the pictures beside the worlds, and the app copies them into each user's cache.

    Build the app first (dotnet build Platosphere.slnx -p:Platform=x64), then:  pwsh tools\Make-WorldPreviews.ps1
#>
[CmdletBinding()]
param(
    [string] $Worlds = (Join-Path $PSScriptRoot '..\pub\Worlds'),
    [string] $Platform = 'x64',
    [string] $Configuration = 'Debug'
)
$ErrorActionPreference = 'Stop'

$rid = $Platform -eq 'ARM64' ? 'win-arm64' : 'win-x64'
$exe = Get-ChildItem (Join-Path $PSScriptRoot "..\src\Application\bin\$Platform\$Configuration") -Recurse -Filter Platosphere.exe |
    Where-Object { $_.Directory.Name -eq $rid } | Select-Object -First 1
if (-not $exe) { throw "Platosphere.exe for $Platform $Configuration not found: build the app first." }

$previews = Join-Path $Worlds 'Previews'
New-Item -ItemType Directory -Force $previews | Out-Null
# The app keeps no list or settings here, but in case: a data folder of its own, not yours.
$data = Join-Path ([IO.Path]::GetTempPath()) ("Platosphere-previews-" + [Guid]::NewGuid().ToString('N'))
$env:PLATOSPHERE_DATA_FOLDER = $data
try {
    foreach ($world in Get-ChildItem $Worlds -File | Where-Object Extension -in '.pxw', '.ppw') {
        $picture = Join-Path $previews ($world.BaseName + '.png')
        $process = Start-Process $exe.FullName -ArgumentList '--preview', "`"$($world.FullName)`"", "`"$picture`"" -PassThru -Wait
        if ($process.ExitCode -ne 0) { throw "No picture of $($world.Name) (exit code $($process.ExitCode))." }
        Write-Host "$($world.Name) -> $picture"
    }
}
finally {
    Remove-Item Env:PLATOSPHERE_DATA_FOLDER
    if (Test-Path $data) { Remove-Item -Recurse -Force $data }
}
