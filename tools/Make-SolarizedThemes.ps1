<#
.SYNOPSIS
    Writes the WinUI control colours in src\Application\SolarizedDark.xaml and SolarizedLight.xaml: every control's
    brushes in Solarized's palette.

.DESCRIPTION
    WinUI's controls take their colours from about a hundred "base" brushes (TextFillColorPrimaryBrush,
    ControlFillColorDefaultBrush, AccentFillColorDefaultBrush and so on), but not directly. Each control has its
    own keys, such as ButtonBackground and SliderTrackFill, and those are StaticResource aliases of the base
    brushes, resolved when the controls' dictionary loads. So overriding a base brush in the app changes only
    the few templates that look it up themselves. Each control key has to be overridden too, as its own brush.

    This script does that from one table, $Roles below. The table gives each base brush a colour by its role
    (background, highlights, body text...). It reads the controls' theme dictionaries from WinUI's generic.xaml,
    follows each key's aliases back to a base brush or a legacy system colour, and writes a SolidColorBrush for
    it. These go between the "generated" markers in each theme file; the rest of the file is kept.

    Solarized's light and dark themes are mirror images: the roles swap base03 for base3, base02 for base2 and so
    on, and the accents stay the same. See https://ethanschoonover.com/solarized/.

    Run it again after changing the table or updating the Windows App SDK:  pwsh tools\Make-SolarizedThemes.ps1
#>
[CmdletBinding()]
param(
    # WinUI's generic.xaml; found in the NuGet cache from the app's Windows App SDK version if not given.
    [string] $GenericXaml,
    [string] $App = (Join-Path $PSScriptRoot '..\src\Application')
)
$ErrorActionPreference = 'Stop'

# Writes a file, keeping whether it starts with a byte order mark.
function Write-Text([string] $path, [string] $text) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding $bom))
}

if (-not $GenericXaml) {
    [xml] $project = Get-Content -Raw (Join-Path $App 'Application.csproj')
    $version = ($project.Project.ItemGroup.PackageReference | Where-Object Include -eq 'Microsoft.WindowsAppSDK').Version
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $GenericXaml = Get-ChildItem (Join-Path $packages "microsoft.windowsappsdk.winui\$version") -Recurse -Filter generic.xaml |
        Where-Object FullName -match '\\lib\\net' | Select-Object -First 1 -ExpandProperty FullName
    if (-not $GenericXaml) { throw "No generic.xaml for Windows App SDK $version; restore the app first, or pass -GenericXaml." }
}

$Palette = @{
    base03 = '#002b36'; base02 = '#073642'; base01 = '#586e75'; base00 = '#657b83'
    base0 = '#839496'; base1 = '#93a1a1'; base2 = '#eee8d5'; base3 = '#fdf6e3'
    yellow = '#b58900'; orange = '#cb4b16'; red = '#dc322f'; magenta = '#d33682'
    violet = '#6c71c4'; blue = '#268bd2'; cyan = '#2aa198'; green = '#859900'
}

# Each theme's roles, from Solarized's guidelines: the background, the highlighted background (here a control's
# surface), secondary content (comments), body text, emphasized content, and text on the accent (blue).
$Themes = @{
    Dark = @{ File = 'SolarizedDark.xaml'; Theme = 'Default'
              bg = 'base03'; surface = 'base02'; muted = 'base01'; body = 'base0'; strong = 'base1'; onAccent = 'base03' }
    Light = @{ File = 'SolarizedLight.xaml'; Theme = 'Light'
               bg = 'base3'; surface = 'base2'; muted = 'base1'; body = 'base00'; strong = 'base01'; onAccent = 'base3' }
}

function ConvertTo-Rgb([string] $hex) { $hex = $hex.TrimStart('#'); , @(0, 2, 4 | ForEach-Object { [Convert]::ToInt32($hex.Substring($_, 2), 16) }) }
# A colour by role or name, optionally mixed toward another (t = 0 is the first, 1 the second), optionally translucent.
function Get-Colour($theme, [string] $name, [string] $toward, [double] $t = 0, [double] $alpha = 1) {
    $resolve = { param($n) if ($theme.ContainsKey($n)) { $Palette[$theme[$n]] } else { $Palette[$n] } }
    $a = ConvertTo-Rgb (& $resolve $name)
    if ($toward) { $b = ConvertTo-Rgb (& $resolve $toward); $a = 0..2 | ForEach-Object { [int][Math]::Round($a[$_] + ($b[$_] - $a[$_]) * $t) } }
    $hex = ($a | ForEach-Object { $_.ToString('x2') }) -join ''
    if ($alpha -lt 1) { '#' + ([int][Math]::Round(255 * $alpha)).ToString('x2') + $hex } else { '#' + $hex }
}

# The base brushes (and the legacy system colours older templates still use) by role. Each value is the
# arguments to Get-Colour: a role or colour name, then optionally one to mix toward and how far, then an alpha.
# Translucent fills, as Fluent's are, so that a hover shows on a page and on a menu alike.
$Roles = [ordered]@{
    # Text.
    ApplicationPageBackgroundThemeBrush        = 'bg'
    TextFillColorPrimaryBrush                  = 'body'
    TextFillColorSecondaryBrush                = 'body', 'muted', 0.5
    TextFillColorTertiaryBrush                 = 'muted'
    TextFillColorDisabledBrush                 = 'muted', $null, 0, 0.6
    TextFillColorInverseBrush                  = 'bg'
    AccentTextFillColorPrimaryBrush            = 'blue'
    AccentTextFillColorSecondaryBrush          = 'blue'
    AccentTextFillColorTertiaryBrush           = 'blue'
    AccentTextFillColorDisabledBrush           = 'muted', $null, 0, 0.6
    TextOnAccentFillColorSelectedTextBrush     = 'onAccent'
    TextOnAccentFillColorPrimaryBrush          = 'onAccent'
    TextOnAccentFillColorSecondaryBrush        = 'onAccent', $null, 0, 0.7
    TextOnAccentFillColorDisabledBrush         = 'muted', $null, 0, 0.6
    TextOnAccentFillColorDefaultBrush          = 'onAccent'
    TextOnAccentAAFillColorPrimaryBrush        = 'onAccent'
    TextOnAccentAAFillColorSecondaryBrush      = 'onAccent', $null, 0, 0.7
    TextOnAccentAAFillColorDisabledBrush       = 'muted', $null, 0, 0.6

    # Control fills: buttons, combo boxes, text boxes.
    ControlFillColorDefaultBrush               = 'surface'
    ControlFillColorSecondaryBrush             = 'surface', 'muted', 0.25
    ControlFillColorTertiaryBrush              = 'surface', 'bg', 0.5
    ControlFillColorQuarternaryBrush           = 'surface', 'muted', 0.15
    ControlFillColorDisabledBrush              = 'surface', $null, 0, 0.5
    ControlFillColorInputActiveBrush           = 'bg'
    ControlStrongFillColorDefaultBrush         = 'muted'
    ControlStrongFillColorDisabledBrush        = 'muted', $null, 0, 0.5
    ControlSolidFillColorDefaultBrush          = 'surface'
    SubtleFillColorSecondaryBrush              = 'muted', $null, 0, 0.25
    SubtleFillColorTertiaryBrush               = 'muted', $null, 0, 0.15
    ControlAltFillColorSecondaryBrush          = 'bg', $null, 0, 0.3
    ControlAltFillColorTertiaryBrush           = 'muted', $null, 0, 0.15
    ControlAltFillColorQuarternaryBrush        = 'muted', $null, 0, 0.25

    # The accent: Solarized blue.
    AccentFillColorSelectedTextBackgroundBrush = 'blue'
    AccentFillColorDefaultBrush                = 'blue'
    AccentFillColorSecondaryBrush              = 'blue', $null, 0, 0.9
    AccentFillColorTertiaryBrush               = 'blue', $null, 0, 0.8
    AccentFillColorDisabledBrush               = 'muted', $null, 0, 0.4

    # Strokes. The elevation borders are gradients in Fluent; plain lines here.
    ControlStrokeColorDefaultBrush             = 'muted', $null, 0, 0.35
    ControlStrokeColorSecondaryBrush           = 'muted', $null, 0, 0.5
    ControlStrokeColorOnAccentDefaultBrush     = 'strong', $null, 0, 0.1
    ControlStrokeColorOnAccentSecondaryBrush   = 'bg', $null, 0, 0.35
    ControlStrokeColorOnAccentTertiaryBrush    = 'bg', $null, 0, 0.2
    ControlStrokeColorOnAccentDisabledBrush    = 'bg', $null, 0, 0.2
    ControlElevationBorderBrush                = 'muted', $null, 0, 0.35
    CircleElevationBorderBrush                 = 'muted', $null, 0, 0.35
    AccentControlElevationBorderBrush          = 'bg', $null, 0, 0.3
    ControlStrongStrokeColorDefaultBrush       = 'muted'
    ControlStrongStrokeColorDisabledBrush      = 'muted', $null, 0, 0.5
    CardStrokeColorDefaultBrush                = 'muted', $null, 0, 0.3
    CardStrokeColorDefaultSolidBrush           = 'surface', 'muted', 0.3
    SurfaceStrokeColorDefaultBrush             = 'muted', $null, 0, 0.4
    SurfaceStrokeColorFlyoutBrush              = 'muted', $null, 0, 0.35
    SurfaceStrokeColorInverseBrush             = 'bg', $null, 0, 0.4
    DividerStrokeColorDefaultBrush             = 'muted', $null, 0, 0.3
    FocusStrokeColorOuterBrush                 = 'strong'
    FocusStrokeColorInnerBrush                 = 'bg'

    # Surfaces: cards, flyouts and menus, dialogs.
    CardBackgroundFillColorDefaultBrush        = 'surface'
    CardBackgroundFillColorSecondaryBrush      = 'surface', 'bg', 0.5
    CardBackgroundFillColorTertiaryBrush       = 'surface', 'muted', 0.15
    SmokeFillColorDefaultBrush                 = 'bg', $null, 0, 0.6
    LayerFillColorDefaultBrush                 = 'surface', $null, 0, 0.5
    LayerFillColorAltBrush                     = 'surface', $null, 0, 0.3
    LayerOnAcrylicFillColorDefaultBrush        = 'surface', $null, 0, 0.5
    SolidBackgroundFillColorBaseBrush          = 'bg'
    SolidBackgroundFillColorSecondaryBrush     = 'surface'
    SolidBackgroundFillColorTertiaryBrush      = 'bg'
    SolidBackgroundFillColorQuarternaryBrush   = 'surface'
    SolidBackgroundFillColorQuinaryBrush       = 'surface', 'muted', 0.2
    SolidBackgroundFillColorSenaryBrush        = 'surface', 'muted', 0.35
    SolidBackgroundFillColorBaseAltBrush       = 'bg', 'surface', 0.5
    AcrylicBackgroundFillColorDefaultBrush     = 'surface'
    AcrylicInAppFillColorDefaultBrush          = 'surface'
    AcrylicBackgroundFillColorBaseBrush        = 'bg'
    AcrylicInAppFillColorBaseBrush             = 'bg'
    DesktopAcrylicTransparentBrush             = 'surface'    # Menus: transparent over the system's backdrop.

    # Status.
    SystemFillColorAttentionBrush              = 'blue'
    SystemFillColorSuccessBrush                = 'green'
    SystemFillColorCautionBrush                = 'yellow'
    SystemFillColorCriticalBrush               = 'red'
    SystemFillColorNeutralBrush                = 'muted'
    SystemFillColorSolidNeutralBrush           = 'muted'
    SystemFillColorAttentionBackgroundBrush    = 'bg', 'blue', 0.15
    SystemFillColorSuccessBackgroundBrush      = 'bg', 'green', 0.15
    SystemFillColorCautionBackgroundBrush      = 'bg', 'yellow', 0.15
    SystemFillColorCriticalBackgroundBrush     = 'bg', 'red', 0.15
    SystemFillColorNeutralBackgroundBrush      = 'muted', $null, 0, 0.15
    SystemFillColorSolidAttentionBackgroundBrush = 'bg', 'blue', 0.15
    SystemFillColorSolidNeutralBackgroundBrush = 'bg', 'muted', 0.15

    # Legacy system colours, which some templates' brushes are still made from.
    SystemBaseHighColor                        = 'body'
    SystemBaseMediumHighColor                  = 'body'
    SystemBaseMediumColor                      = 'body', 'muted', 0.5
    SystemBaseMediumLowColor                   = 'muted'
    SystemBaseLowColor                         = 'muted', $null, 0, 0.3
    SystemAltHighColor                         = 'bg'
    SystemAltMediumHighColor                   = 'bg', $null, 0, 0.8
    SystemAltMediumColor                       = 'bg', $null, 0, 0.6
    SystemAltMediumLowColor                    = 'bg', $null, 0, 0.4
    SystemAltLowColor                          = 'bg', $null, 0, 0.2
    SystemChromeLowColor                       = 'surface'
    SystemChromeMediumLowColor                 = 'surface'
    SystemChromeMediumColor                    = 'surface'
    SystemChromeHighColor                      = 'muted'
    SystemChromeAltLowColor                    = 'body'
    SystemChromeBlackHighColor                 = 'bg'
    SystemChromeBlackMediumColor               = 'bg', $null, 0, 0.8
    SystemChromeBlackMediumLowColor            = 'bg', $null, 0, 0.4
    SystemChromeBlackLowColor                  = 'bg', $null, 0, 0.2
    SystemListLowColor                         = 'muted', $null, 0, 0.15
    SystemListMediumColor                      = 'muted', $null, 0, 0.25
    SystemAccentColor                          = 'blue'
    SystemAccentColorLight1                    = 'blue'
    SystemAccentColorLight2                    = 'blue'
    SystemAccentColorLight3                    = 'blue'
    SystemAccentColorDark1                     = 'blue'
    SystemAccentColorDark2                     = 'blue'
    SystemAccentColorDark3                     = 'blue'
}

[xml] $generic = Get-Content -Raw $GenericXaml
$dictionaries = $generic.DocumentElement.'ResourceDictionary.ThemeDictionaries'.ResourceDictionary
$brushTypes = 'SolidColorBrush', 'AcrylicBrush', 'LinearGradientBrush'
$generatedKeys = @()

foreach ($name in 'Dark', 'Light') {
    $theme = $Themes[$name]
    $source = $dictionaries | Where-Object Key -eq $theme.Theme
    $byKey = @{}
    foreach ($node in $source.ChildNodes) { if ($node.NodeType -eq 'Element' -and $node.Key) { $byKey[$node.Key] = $node } }

    # A key's colour role, following aliases back to the table: $null if it isn't in it (a literal colour,
    # transparent, or something that isn't a brush).
    $resolve = $null
    $resolve = {
        param([string] $key, [int] $depth)
        if ($depth -gt 16) { return $null }
        if ($Roles.Contains($key)) { return , $Roles[$key] }
        $node = $byKey[$key]
        if (-not $node) { return $null }
        if ($node.LocalName -eq 'StaticResource') { return & $resolve $node.ResourceKey ($depth + 1) }
        if ($node.LocalName -eq 'SolidColorBrush' -and $node.Color -match '^\{(?:Static|Theme)Resource (\w+)\}$') {
            return & $resolve $Matches[1] ($depth + 1)
        }
        return $null
    }
    # Whether a key ends in a brush (not a Color, a Thickness...), following aliases.
    $isBrush = $null
    $isBrush = {
        param([string] $key, [int] $depth)
        $node = $byKey[$key]
        if (-not $node -or $depth -gt 16) { return $key -like '*Brush' }
        if ($node.LocalName -eq 'StaticResource') { return & $isBrush $node.ResourceKey ($depth + 1) }
        return $brushTypes -contains $node.LocalName
    }

    # Keys the file sets by hand, outside the generated block, are left to it.
    $path = Join-Path $App $theme.File
    $text = [IO.File]::ReadAllText($path)
    $pattern = '(?s)    <!-- BEGIN generated .*?<!-- END generated -->'
    $own = [regex]::Matches(($text -replace $pattern, ''), 'x:Key="([^"]+)"') | ForEach-Object { $_.Groups[1].Value }

    $lines = foreach ($key in ($byKey.Keys | Sort-Object)) {
        if ($own -contains $key -or -not (& $isBrush $key 0)) { continue }
        $role = & $resolve $key 0
        if (-not $role) { continue }
        $role = @($role)
        $colour = Get-Colour $theme $role[0] $role[1] ($(if ($role.Count -gt 2) { $role[2] } else { 0 })) ($(if ($role.Count -gt 3) { $role[3] } else { 1 }))
        "    <SolidColorBrush x:Key=""$key"" Color=""$colour""/>"
    }

    $begin = '    <!-- BEGIN generated by tools\Make-SolarizedThemes.ps1: the WinUI controls'' colours. Change the script, not these. -->'
    $end = '    <!-- END generated -->'
    $block = $begin + "`n" + ($lines -join "`n") + "`n" + $end
    $text = if ($text -match $pattern) { [regex]::Replace($text, $pattern, { $block }) }
            else { $text -replace '(\r?\n)?</ResourceDictionary>\s*$', "`n`n$block`n</ResourceDictionary>`n" }
    Write-Text $path $text
    Write-Host "Wrote $($lines.Count) control colours to $path."
    $generatedKeys += @($lines | ForEach-Object { [regex]::Match($_, 'x:Key="([^"]+)"').Groups[1].Value }) + $own
}

# A control's default style sets some colours with Setters, such as MenuFlyoutItem's Foreground. A {ThemeResource}
# in a Setter is looked up in WinUI's own dictionaries, not the app's, so the overrides above don't reach them (they
# do reach lookups inside the controls' templates). So App.xaml gets an implicit style for each such control that
# sets them again, where the lookup finds the app's keys. Each is BasedOn the control's default style: without it,
# it would replace that style (WinUI's are implicit styles too) and the control would fall back to an old template.
# That StaticResource resolves only in App.xaml's own dictionary, not in a separate file, hence App.xaml.
$keyed = @{}
foreach ($style in $generic.DocumentElement.ChildNodes) { if ($style.LocalName -eq 'Style' -and $style.Key) { $keyed[$style.Key] = $style } }
# The default style for each type: the implicit style that's BasedOn a keyed one (the only kind that can be based
# on). Where generic.xaml has two for a type, the later counts. Primitives are parts of other controls' templates.
# The "controls:" ones (TabView, MenuBar, InfoBar...) are left alone: their default styles are found another way, in
# which the app's keys already reach their Setters (as the tabs show), and basing a style on theirs crashes the app.
$defaults = [ordered]@{}
foreach ($style in $generic.DocumentElement.ChildNodes) {
    if ($style.LocalName -ne 'Style' -or $style.Key -or $style.TargetType -match '^(primitives|controls):|InkToolbar') { continue }
    $type = $style.TargetType
    $defaults.Remove($type)
    if ($style.BasedOn -match '^\{StaticResource (\w+)\}$' -and $keyed[$Matches[1]]) { $defaults[$type] = $Matches[1] }
}
$styles = foreach ($type in $defaults.Keys) {
    # The setters of the default style and those it's based on; the more derived win.
    $chain = @(); $current = $keyed[$defaults[$type]]
    while ($current) {
        $chain = , $current + $chain
        $current = if ($current.BasedOn -match '^\{StaticResource (\w+)\}$') { $keyed[$Matches[1]] } else { $null }
    }
    $setters = [ordered]@{}
    foreach ($link in $chain) {
        foreach ($setter in $link.Setter) {
            if (-not $setter.Property) { continue }
            $setters.Remove($setter.Property)
            if ($setter.Value -match '^\{ThemeResource (\w+)\}$' -and $generatedKeys -contains $Matches[1]) { $setters[$setter.Property] = $setter.Value }
        }
    }
    if ($setters.Count -eq 0) { continue }
    "            <Style TargetType=""$type"" BasedOn=""{StaticResource $($defaults[$type])}"">"
    foreach ($property in $setters.Keys) { "                <Setter Property=""$property"" Value=""$($setters[$property])""/>" }
    '            </Style>'
}
$appPath = Join-Path $App 'App.xaml'
$appText = [IO.File]::ReadAllText($appPath)
$block = "            <!-- BEGIN generated by tools\Make-SolarizedThemes.ps1: the colours the controls' styles set themselves. -->`n" +
    ($styles -join "`n") + "`n            <!-- END generated -->"
$appPattern = '(?s)            <!-- BEGIN generated .*?<!-- END generated -->'
$appText = if ($appText -match $appPattern) { [regex]::Replace($appText, $appPattern, { $block }) }
           else { $appText.Replace("</ResourceDictionary.MergedDictionaries>`n", "</ResourceDictionary.MergedDictionaries>`n$block`n").Replace("</ResourceDictionary.MergedDictionaries>`r`n", "</ResourceDictionary.MergedDictionaries>`r`n$block`r`n") }
Write-Text $appPath $appText
Write-Host "Wrote $(@($styles | Where-Object { $_ -like '*<Style *' }).Count) control styles to $appPath."