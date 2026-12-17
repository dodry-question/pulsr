# Colour themes for pulsr (PowerShell port).
# A theme has a name, an optional background, a text colour and gradients of three stops.
# Colours are 0xRRGGBB integers. Port of the original Rust theme.rs.

$script:PulsrSchemes = @(
    @{ Name = 'greyscale'; Background = 0x000000; Text = 0xbbbbbb; Gradients = @(
        @('grey-white', @(0x808080, 0xbbbbbb, 0xffffff)), @('white', @(0xffffff, 0xffffff, 0xffffff)),
        @('white-grey', @(0xffffff, 0xbbbbbb, 0x777777)), @('silver', @(0x999999, 0xaaaaaa, 0xcccccc))) },
    @{ Name = 'catppuccin-macchiato'; Background = 0x24273a; Text = 0xcad3f5; Gradients = @(
        @('blue-pink', @(0x8aadf4, 0xc6a0f6, 0xf5bde6)), @('green-sapphire', @(0xa6da95, 0x8bd5ca, 0x7dc4e4)),
        @('yellow-red', @(0xeed49f, 0xf5a97f, 0xed8796)), @('mauve-peach', @(0xc6a0f6, 0xf5bde6, 0xf5a97f))) },
    @{ Name = 'catppuccin-mocha'; Background = 0x1e1e2e; Text = 0xcdd6f4; Gradients = @(
        @('blue-pink', @(0x89b4fa, 0xcba6f7, 0xf5c2e7)), @('green-sapphire', @(0xa6e3a1, 0x94e2d5, 0x74c7ec)),
        @('yellow-red', @(0xf9e2af, 0xfab387, 0xf38ba8)), @('mauve-peach', @(0xcba6f7, 0xf5c2e7, 0xfab387))) },
    @{ Name = 'catppuccin-frappe'; Background = 0x303446; Text = 0xc6d0f5; Gradients = @(
        @('blue-pink', @(0x8caaee, 0xca9ee6, 0xf4b8e4)), @('green-sapphire', @(0xa6d189, 0x81c8be, 0x85c1dc)),
        @('yellow-red', @(0xe5c890, 0xef9f76, 0xe78284)), @('mauve-peach', @(0xca9ee6, 0xf4b8e4, 0xef9f76))) },
    @{ Name = 'catppuccin-latte'; Background = 0xeff1f5; Text = 0x4c4f69; Gradients = @(
        @('blue-pink', @(0x1e66f5, 0x8839ef, 0xea76cb)), @('green-sapphire', @(0x40a02b, 0x179299, 0x209fb5)),
        @('yellow-red', @(0xdf8e1d, 0xfe640b, 0xd20f39)), @('mauve-peach', @(0x8839ef, 0xea76cb, 0xfe640b))) },
    @{ Name = 'dracula'; Background = 0x282a36; Text = 0xf8f8f2; Gradients = @(
        @('purple-green', @(0xbd93f9, 0x8be9fd, 0x50fa7b)), @('purple-orange', @(0xbd93f9, 0xff79c6, 0xffb86c)),
        @('cyan-pink', @(0x8be9fd, 0xbd93f9, 0xff79c6)), @('yellow-red', @(0xf1fa8c, 0xffb86c, 0xff5555))) },
    @{ Name = 'nord'; Background = 0x2e3440; Text = 0xd8dee9; Gradients = @(
        @('frost', @(0x5e81ac, 0x81a1c1, 0x88c0d0)), @('aurora', @(0xa3be8c, 0xebcb8b, 0xbf616a)),
        @('frost-aurora', @(0x81a1c1, 0xb48ead, 0xbf616a)), @('ice-sun', @(0x88c0d0, 0xa3be8c, 0xebcb8b))) },
    @{ Name = 'nordic'; Background = 0x242933; Text = 0xbbc3d4; Gradients = @(
        @('frost', @(0x5e81ac, 0x81a1c1, 0x88c0d0)), @('aurora', @(0xb1c89d, 0xefd49f, 0xc5727a)),
        @('frost-aurora', @(0x81a1c1, 0xbe9db8, 0xc5727a)), @('ice-sun', @(0x9fc6c5, 0xb1c89d, 0xefd49f))) },
    @{ Name = 'gruvbox'; Background = 0x282828; Text = 0xebdbb2; Gradients = @(
        @('green-red', @(0xb8bb26, 0xfabd2f, 0xfb4934)), @('blue-yellow', @(0x83a598, 0x8ec07c, 0xfabd2f)),
        @('blue-red', @(0x83a598, 0xd3869b, 0xfb4934)), @('yellow-red', @(0xfabd2f, 0xfe8019, 0xfb4934))) },
    @{ Name = 'gruvbox-hard'; Background = 0x1d2021; Text = 0xebdbb2; Gradients = @(
        @('green-red', @(0xb8bb26, 0xfabd2f, 0xfb4934)), @('blue-yellow', @(0x83a598, 0x8ec07c, 0xfabd2f)),
        @('blue-red', @(0x83a598, 0xd3869b, 0xfb4934)), @('yellow-red', @(0xfabd2f, 0xfe8019, 0xfb4934))) },
    @{ Name = 'solarized-dark'; Background = 0x002b36; Text = 0x839496; Gradients = @(
        @('cyan-yellow', @(0x2aa198, 0x859900, 0xb58900)), @('blue-magenta', @(0x268bd2, 0x6c71c4, 0xd33682)),
        @('yellow-red', @(0xb58900, 0xcb4b16, 0xdc322f)), @('blue-green', @(0x268bd2, 0x2aa198, 0x859900))) },
    @{ Name = 'solarized-light'; Background = 0xfdf6e3; Text = 0x657b83; Gradients = @(
        @('cyan-yellow', @(0x2aa198, 0x859900, 0xb58900)), @('blue-magenta', @(0x268bd2, 0x6c71c4, 0xd33682)),
        @('yellow-red', @(0xb58900, 0xcb4b16, 0xdc322f)), @('blue-green', @(0x268bd2, 0x2aa198, 0x859900))) },
    @{ Name = 'tokyo-night'; Background = 0x1a1b26; Text = 0xa9b1d6; Gradients = @(
        @('blue-red', @(0x7aa2f7, 0xbb9af7, 0xf7768e)), @('teal-blue', @(0x73daca, 0x7dcfff, 0x7aa2f7)),
        @('green-orange', @(0x9ece6a, 0xe0af68, 0xff9e64)), @('magenta-orange', @(0xbb9af7, 0xf7768e, 0xff9e64))) },
    @{ Name = 'tokyo-storm'; Background = 0x24283b; Text = 0xa9b1d6; Gradients = @(
        @('blue-red', @(0x7aa2f7, 0xbb9af7, 0xf7768e)), @('teal-blue', @(0x73daca, 0x7dcfff, 0x7aa2f7)),
        @('green-orange', @(0x9ece6a, 0xe0af68, 0xff9e64)), @('magenta-orange', @(0xbb9af7, 0xf7768e, 0xff9e64))) },
    @{ Name = 'gotham'; Background = 0x0c1014; Text = 0x99d1ce; Gradients = @(
        @('cyan-white', @(0x33859e, 0x599cab, 0xd3ebe9)), @('green-orange', @(0x2aa889, 0xedb443, 0xd26937)),
        @('cyan-red', @(0x33859e, 0xedb443, 0xc23127)), @('blue-green', @(0x599cab, 0x2aa889, 0xedb443))) },
    @{ Name = 'rose-pine'; Background = 0x191724; Text = 0xe0def4; Gradients = @(
        @('foam-iris', @(0x9ccfd8, 0xc4a7e7, 0xebbcba)), @('pine-gold', @(0x31748f, 0x9ccfd8, 0xf6c177)),
        @('iris-love', @(0xc4a7e7, 0xebbcba, 0xeb6f92)), @('gold-love', @(0xf6c177, 0xebbcba, 0xeb6f92))) },
    @{ Name = 'rose-pine-moon'; Background = 0x232136; Text = 0xe0def4; Gradients = @(
        @('foam-iris', @(0x9ccfd8, 0xc4a7e7, 0xea9a97)), @('pine-gold', @(0x3e8fb0, 0x9ccfd8, 0xf6c177)),
        @('iris-love', @(0xc4a7e7, 0xea9a97, 0xeb6f92)), @('gold-love', @(0xf6c177, 0xea9a97, 0xeb6f92))) },
    @{ Name = 'rose-pine-dawn'; Background = 0xfaf4ed; Text = 0x464261; Gradients = @(
        @('foam-iris', @(0x56949f, 0x907aa9, 0xd7827e)), @('pine-gold', @(0x286983, 0x56949f, 0xea9d34)),
        @('iris-love', @(0x907aa9, 0xd7827e, 0xb4637a)), @('gold-love', @(0xea9d34, 0xd7827e, 0xb4637a))) },
    @{ Name = 'everforest'; Background = 0x2d353b; Text = 0xd3c6aa; Gradients = @(
        @('green-red', @(0xa7c080, 0xdbbc7f, 0xe67e80)), @('aqua-yellow', @(0x83c092, 0xa7c080, 0xdbbc7f)),
        @('blue-purple', @(0x7fbbb3, 0xd699b6, 0xe67e80)), @('yellow-red', @(0xdbbc7f, 0xe69875, 0xe67e80))) },
    @{ Name = 'kanagawa'; Background = 0x1f1f28; Text = 0xdcd7ba; Gradients = @(
        @('blue-yellow', @(0x7e9cd8, 0x98bb6c, 0xe6c384)), @('violet-pink', @(0x957fb8, 0xd27e99, 0xffa066)),
        @('aqua-red', @(0x7aa89f, 0xe6c384, 0xe46876)), @('yellow-red', @(0xe6c384, 0xffa066, 0xff5d62))) },
    @{ Name = 'kanagawa-dragon'; Background = 0x181616; Text = 0xc5c9c5; Gradients = @(
        @('blue-yellow', @(0x8ba4b0, 0x87a987, 0xc4b28a)), @('violet-pink', @(0x8992a7, 0xa292a3, 0xb6927b)),
        @('aqua-red', @(0x8ea4a2, 0xc4b28a, 0xc4746e)), @('yellow-red', @(0xc4b28a, 0xb6927b, 0xc4746e))) },
    @{ Name = 'one-dark'; Background = 0x282c34; Text = 0xabb2bf; Gradients = @(
        @('blue-purple', @(0x61afef, 0xc678dd, 0xe06c75)), @('cyan-green', @(0x56b6c2, 0x98c379, 0xe5c07b)),
        @('green-red', @(0x98c379, 0xe5c07b, 0xe06c75)), @('blue-yellow', @(0x61afef, 0x56b6c2, 0xe5c07b))) },
    @{ Name = 'ayu'; Background = 0x10141c; Text = 0xbfbdb6; Gradients = @(
        @('blue-purple', @(0x39bae6, 0x59c2ff, 0xd2a6ff)), @('green-orange', @(0xaad94c, 0xffb454, 0xff8f40)),
        @('teal-yellow', @(0x95e6cb, 0xaad94c, 0xffb454)), @('yellow-red', @(0xffb454, 0xff8f40, 0xf07178))) },
    @{ Name = 'ayu-mirage'; Background = 0x242936; Text = 0xcccac2; Gradients = @(
        @('blue-purple', @(0x5ccfe6, 0x73d0ff, 0xdfbfff)), @('green-orange', @(0xd5ff80, 0xffcd66, 0xffa659)),
        @('teal-yellow', @(0x95e6cb, 0xd5ff80, 0xffcd66)), @('yellow-red', @(0xffcd66, 0xffa659, 0xf28779))) }
)

function ConvertTo-PulsrHexColour {
    param([string]$Text)
    if ($null -eq $Text) { return $null }
    $digits = $Text.TrimStart('#')
    if ($digits.Length -ne 6 -or $digits -notmatch '^[0-9a-fA-F]{6}$') { return $null }
    return [Convert]::ToInt32($digits, 16)
}

function Get-PulsrMixColour {
    param([int]$A, [int]$B, [double]$T)
    if ($T -lt 0.0) { $T = 0.0 } elseif ($T -gt 1.0) { $T = 1.0 }
    $ar = ($A -shr 16) -band 255; $ag = ($A -shr 8) -band 255; $ab = $A -band 255
    $br = ($B -shr 16) -band 255; $bg = ($B -shr 8) -band 255; $bb = $B -band 255
    $r = [int][Math]::Floor($ar + ($br - $ar) * $T + 0.5)
    $g = [int][Math]::Floor($ag + ($bg - $ag) * $T + 0.5)
    $bl = [int][Math]::Floor($ab + ($bb - $ab) * $T + 0.5)
    return ($r -shl 16) -bor ($g -shl 8) -bor $bl
}

function New-PulsrTerminalTheme {
    $theme = @{
        Name = 'terminal'; Background = $null; Text = 0xffffff
        Gradients = @(
            @{ Name = 'text'; Stops = @(0xffffff, 0xffffff, 0xffffff) },
            @{ Name = 'palette'; Stops = @(0xffffff, 0xffffff, 0xffffff) }
        )
    }
    return $theme
}

function New-PulsrThemeFromScheme {
    param($Scheme)
    $gradients = New-Object System.Collections.ArrayList
    foreach ($g in $Scheme.Gradients) {
        $null = $gradients.Add(@{ Name = $g[0]; Stops = @([int]$g[1][0], [int]$g[1][1], [int]$g[1][2]) })
    }
    $null = $gradients.Add(@{ Name = 'text'; Stops = @([int]$Scheme.Text, [int]$Scheme.Text, [int]$Scheme.Text) })
    return @{ Name = $Scheme.Name; Background = [int]$Scheme.Background; Text = [int]$Scheme.Text; Gradients = $gradients.ToArray() }
}

function Get-PulsrBuiltInThemes {
    $list = New-Object System.Collections.ArrayList
    $null = $list.Add((New-PulsrTerminalTheme))
    foreach ($scheme in $script:PulsrSchemes) { $null = $list.Add((New-PulsrThemeFromScheme $scheme)) }
    return $list
}

function Find-PulsrTheme {
    param($Themes, [string]$Name)
    foreach ($t in $Themes) { if ($t.Name -eq $Name) { return $t } }
    return $null
}

function Add-PulsrTheme {
    param($Themes, $Theme)
    for ($i = 0; $i -lt $Themes.Count; $i++) {
        if ($Themes[$i].Name -eq $Theme.Name) { $Themes[$i] = $Theme; return }
    }
    $null = $Themes.Add($Theme)
}

function Get-PulsrThemeNames {
    param($Themes)
    return (($Themes | ForEach-Object { $_.Name }) -join ', ')
}

function Get-PulsrGradientIndex {
    param($Theme, [string]$Name)
    for ($i = 0; $i -lt $Theme.Gradients.Count; $i++) {
        if ($Theme.Gradients[$i].Name -eq $Name) { return $i }
    }
    return -1
}

function Get-PulsrGradientNames {
    param($Theme)
    return (($Theme.Gradients | ForEach-Object { $_.Name }) -join ', ')
}

function Get-PulsrNextTheme {
    param($Themes, $Theme)
    for ($i = 0; $i -lt $Themes.Count; $i++) {
        if ($Themes[$i].Name -eq $Theme.Name) { return $Themes[($i + 1) % $Themes.Count] }
    }
    return $Themes[0]
}

function Test-PulsrLightBackground {
    param([int]$Background)
    $r = ($Background -shr 16) -band 255
    $g = ($Background -shr 8) -band 255
    $b = $Background -band 255
    return ($r + $g + $b) -gt 382
}

# Parses a theme file's text. Returns @{ Theme = <theme or $null>; Error = <string or $null> }.
function ConvertFrom-PulsrThemeText {
    param([string]$Name, [string]$Text)

    if ([string]::IsNullOrEmpty($Name) -or $Name -match '\s') {
        return @{ Theme = $null; Error = 'its name has to be a single word' }
    }
    if ($Name -eq 'terminal') {
        return @{ Theme = $null; Error = "terminal is the name of the theme that leaves the terminal's colours alone" }
    }

    $background = $null
    $plain = $null
    $gradients = New-Object System.Collections.ArrayList
    $seenGradients = New-Object System.Collections.Generic.HashSet[string]
    $lines = $Text -split "`r?`n"
    for ($li = 0; $li -lt $lines.Count; $li++) {
        $raw = $lines[$li].Trim()
        if ($raw.Length -eq 0 -or $raw.StartsWith('#')) { continue }
        $lineNo = $li + 1
        $eq = $raw.IndexOf('=')
        $key = $null; $value = $null
        if ($eq -ge 0) {
            $key = $raw.Substring(0, $eq).Trim()
            $value = $raw.Substring($eq + 1).Trim()
        }
        if ([string]::IsNullOrEmpty($key) -or [string]::IsNullOrEmpty($value)) {
            return @{ Theme = $null; Error = "line ${lineNo}: expected key = value" }
        }
        $tokens = @($value -split '\s+')
        $colours = New-Object System.Collections.Generic.List[int]
        $coloursOk = $true
        foreach ($tok in $tokens) {
            $c = ConvertTo-PulsrHexColour $tok
            if ($null -eq $c) { $coloursOk = $false; break }
            $colours.Add([int]$c)
        }
        $keyParts = @($key -split '\s+')
        $failSingle = "line ${lineNo}: $key needs one colour, like #24273a"
        if ($keyParts.Count -eq 1 -and $keyParts[0] -eq 'background') {
            if (-not $coloursOk -or $colours.Count -ne 1) { return @{ Theme = $null; Error = $failSingle } }
            $background = $colours[0]
        }
        elseif ($keyParts.Count -eq 1 -and $keyParts[0] -eq 'text') {
            if (-not $coloursOk -or $colours.Count -ne 1) { return @{ Theme = $null; Error = $failSingle } }
            $plain = $colours[0]
        }
        elseif ($keyParts.Count -eq 2 -and $keyParts[0] -eq 'gradient' -and $keyParts[1] -eq 'text') {
            return @{ Theme = $null; Error = "line ${lineNo}: text is the name of the gradient every theme has" }
        }
        elseif ($keyParts.Count -eq 2 -and $keyParts[0] -eq 'gradient') {
            $gname = $keyParts[1]
            if ($seenGradients.Contains($gname)) {
                return @{ Theme = $null; Error = "line ${lineNo}: gradient $gname is there twice" }
            }
            if (-not $coloursOk -or $colours.Count -lt 1 -or $colours.Count -gt 3) {
                return @{ Theme = $null; Error = "line ${lineNo}: gradient $gname needs one to three colours, like #24273a" }
            }
            $stops = $null
            if ($colours.Count -eq 1) { $stops = @($colours[0], $colours[0], $colours[0]) }
            elseif ($colours.Count -eq 2) { $stops = @($colours[0], (Get-PulsrMixColour $colours[0] $colours[1] 0.5), $colours[1]) }
            else { $stops = @($colours[0], $colours[1], $colours[2]) }
            $null = $seenGradients.Add($gname)
            $null = $gradients.Add(@{ Name = $gname; Stops = $stops })
        }
        else {
            return @{ Theme = $null; Error = "line ${lineNo}: $key is not something a theme has" }
        }
    }
    $light = ($null -ne $background) -and (Test-PulsrLightBackground $background)
    $text = if ($null -ne $plain) { $plain } elseif ($light) { 0x000000 } else { 0xffffff }
    $null = $gradients.Add(@{ Name = 'text'; Stops = @($text, $text, $text) })
    $theme = @{ Name = $Name; Background = $background; Text = $text; Gradients = $gradients.ToArray() }
    return @{ Theme = $theme; Error = $null }
}
