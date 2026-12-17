# pulsr for Windows PowerShell: a ridge visualiser for whatever the computer is playing.
# PowerShell port of 1337raspberry/pulsr (Rust). The PowerShell side handles options,
# settings, themes, the main loop and keys; src\Pulsr.Engine.cs (compiled with Add-Type)
# provides WASAPI loopback capture, the filter bank, the ridge state and the renderer.

$script:Esc = [char]27
. (Join-Path $PSScriptRoot 'src\Pulsr.Themes.ps1')
. (Join-Path $PSScriptRoot 'src\Pulsr.Config.ps1')
. (Join-Path $PSScriptRoot 'src\Pulsr.Install.ps1')

$script:PulsrUsage = @'
pulsr [options]

Draws what the computer is playing as a ridge, in the terminal.

  -full         take the whole screen, and give it back on quitting (by
                default the ridge is drawn in the lines below the prompt)
  -rising       the front row, which follows the sound as it plays, rises
                from below the bottom edge with the rest instead of standing
                on it
  -settle       in silence the rows settle and stop, instead of
                scrolling on
  -theme NAME   the colours: terminal (the terminal's own text colour
                on its own background, the default) or one of
                greyscale, catppuccin-macchiato, catppuccin-mocha,
                catppuccin-frappe, catppuccin-latte, dracula, nord,
                nordic, gruvbox, gruvbox-hard, solarized-dark,
                solarized-light, tokyo-night, tokyo-storm, gotham,
                rose-pine, rose-pine-moon, rose-pine-dawn, everforest,
                kanagawa, kanagawa-dragon, one-dark, ayu, ayu-mirage
  -gradient NAME
                which of the theme's gradients colours the lines, from the
                flat rows to the peaks: the theme's first by default; each
                theme has its own, and all have text (the theme's text
                colour throughout).
  -mode MODE    the characters the ridge is drawn with:
                  octant      solid dots
                  braille     separated dots (the default; in nearly every
                              font)
                  static      plain ASCII: dashes with gaps that drift
                              along the rows, heavier on the peaks
                  line        plain ASCII: an unbroken line
  -testtone     analyse a synthetic signal instead of the system's audio
  -fps N        frames a second (60 by default)
  -lines N      terminal lines to draw in when not full screen (all but
                one by default)
  -pitch N      dots between rows in octant and braille (5 by default);
                a character cell is 4 dots tall
  -ascii-pitch N
                the same for static and line (10 by default)
  -height N     how far up the lines the stack reaches, as a percentage
                (90 by default)
  -fade N       how far the rows fade toward the back, as a percentage:
                100 fades the back row out altogether, 0 draws every row
                as bright as the front one (80 by default)
  -curve N      the shape of that fade: 1 is even, below 1 keeps the rows
                bright further back, above 1 dims them sooner (0.75 by
                default)
  -seconds N    quit after N seconds
  -stats        on quitting, print what the capture heard and how long the
                frames took
  -install      add this folder to your user PATH, so 'pulsr' starts it from
                any new terminal
  -uninstall    remove this folder from your user PATH again

The settings to start with can be kept in %APPDATA%\pulsr\config (or
$env:PULSR_CONFIG_DIR, $env:XDG_CONFIG_HOME\pulsr, ~\.config\pulsr), as
lines like theme = nord. They are theme, gradient, mode, full, rising and
settle (true or false), fps, lines, pitch, ascii-pitch, height, fade and
curve. What the keys last chose is saved on quitting, in the file state
beside it, and the next run starts from there; of the two files the one
written later is gone by. An option given here wins over both. Themes of
your own go in the same place, one file each: themes\NAME.theme adds a
theme called NAME. A line of each kind:

  background = #0b1410
  text = #c8d6c0
  gradient atomic = #1f6f4a #39d98a #b8fff0

Theme files written while pulsr runs are read again.

Keys: Q quits, F switches full screen on and off, T moves to the next
theme, G to the next gradient, M to the next characters, R lets the
front row rise from below the edge or stand on it, S lets the rows
settle and stop in silence or scroll on. [ and ] move the rows closer
together and further apart, - and + lower and raise the frames a second,
, and . the height of the stack, ; and ' the fade, 9 and 0 its curve.
'@

$script:SettingNames = @('theme', 'gradient', 'mode', 'full', 'rising', 'settle', 'fps', 'lines', 'pitch', 'ascii-pitch', 'height', 'fade', 'curve')
$script:ModeNames = @('octant', 'braille', 'static', 'line')
$script:KeyFps = @(10.0, 15.0, 24.0, 30.0, 45.0, 60.0, 90.0, 120.0, 144.0)

function Format-PulsrNumber {
    param([double]$Value)
    return $Value.ToString([System.Globalization.CultureInfo]::InvariantCulture)
}

function ConvertTo-PulsrDouble {
    param([string]$Text)
    $v = 0.0
    if ([double]::TryParse($Text, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$v)) {
        return $v
    }
    return $null
}

function Set-PulsrOption {
    param($Options, [string]$Key, [string]$Value)

    $parseNumber = {
        $v = ConvertTo-PulsrDouble $Value
        if ($null -eq $v -or [double]::IsNaN($v) -or [double]::IsInfinity($v) -or $v -le 0.0) { return 'needs a positive number' }
        return $v
    }
    $parseSwitch = {
        switch ($Value) {
            'true' { return $true }
            'yes' { return $true }
            'on' { return $true }
            'false' { return $false }
            'no' { return $false }
            'off' { return $false }
            default { return 'needs true or false' }
        }
    }

    switch ($Key) {
        'theme' {
            $t = Find-PulsrTheme $Options.Themes $Value
            if ($null -eq $t) { return "finds no theme $Value; there are: $(Get-PulsrThemeNames $Options.Themes)" }
            $Options.Theme = $t
            return $null
        }
        'gradient' { $Options.Gradient = $Value; return $null }
        'mode' {
            if ($script:ModeNames -notcontains $Value) { return 'needs octant, braille, static or line' }
            $Options.Mode = $Value
            return $null
        }
        'full' {
            $r = & $parseSwitch
            if ($r -is [string]) { return $r }
            $Options.Full = [bool]$r; return $null
        }
        'rising' {
            $r = & $parseSwitch
            if ($r -is [string]) { return $r }
            $Options.Rising = [bool]$r; return $null
        }
        'settle' {
            $r = & $parseSwitch
            if ($r -is [string]) { return $r }
            $Options.Settle = [bool]$r; return $null
        }
        'fps' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            if ($r -lt 5.0) { $r = 5.0 }; if ($r -gt 1000.0) { $r = 1000.0 }
            $Options.Fps = [double]$r; return $null
        }
        'lines' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            $n = [Math]::Floor($r + 0.5)
            if ($n -lt 2.0) { $n = 2.0 }; if ($n -gt 10000.0) { $n = 10000.0 }
            $Options.Lines = [int]$n; return $null
        }
        'pitch' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            if ($r -lt 1.0) { $r = 1.0 }
            $Options.Pitch = [double]$r; return $null
        }
        'ascii-pitch' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            if ($r -lt 1.0) { $r = 1.0 }
            $Options.AsciiPitch = [double]$r; return $null
        }
        'height' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            if ($r -lt 20.0) { $r = 20.0 }; if ($r -gt 100.0) { $r = 100.0 }
            $Options.Height = [double]$r; return $null
        }
        'fade' {
            $v = ConvertTo-PulsrDouble $Value
            if ($null -eq $v -or [double]::IsNaN($v) -or $v -lt 0.0 -or $v -gt 100.0) { return 'needs a number from 0 to 100' }
            $Options.Fade = [double]$v; return $null
        }
        'curve' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            if ($r -lt 0.25) { $r = 0.25 }; if ($r -gt 3.0) { $r = 3.0 }
            $Options.Curve = [double]$r; return $null
        }
        'seconds' {
            $r = & $parseNumber
            if ($r -is [string]) { return $r }
            $Options.Seconds = [double]$r; return $null
        }
        default { return 'is not a setting' }
    }
}

function Get-PulsrGradientProblem {
    param($Options)
    if ($null -eq $Options.Gradient) { return $null }
    $idx = Get-PulsrGradientIndex $Options.Theme $Options.Gradient
    if ($idx -lt 0) {
        return "theme $($Options.Theme.Name) has no gradient $($Options.Gradient); it has: $(Get-PulsrGradientNames $Options.Theme)"
    }
    return $null
}

function Add-PulsrSettings {
    param($Options, $Settings)
    $names = @{}
    foreach ($s in $Settings) { $names[$s.Key] = $true }
    if ($names.ContainsKey('theme') -and -not $names.ContainsKey('gradient')) { $Options.Gradient = $null }
    foreach ($s in $Settings) {
        if ($script:SettingNames -contains $s.Key) {
            $problem = Set-PulsrOption $Options $s.Key $s.Value
        }
        else {
            $problem = "is not a setting; the settings are: $($script:SettingNames -join ', ')"
        }
        if ($null -ne $problem) {
            $null = $Options.Warnings.Add("config line $($s.Line): $($s.Key) $problem")
        }
    }
    $gp = Get-PulsrGradientProblem $Options
    if ($null -ne $gp) {
        $null = $Options.Warnings.Add("config: $gp")
        $Options.Gradient = $null
    }
}

function Add-PulsrState {
    param($Options)
    $saved = $Options.State
    if ($saved.ContainsKey('theme')) {
        $t = Find-PulsrTheme $Options.Themes $saved['theme']
        if ($null -ne $t) {
            $g = $null
            if ($saved.ContainsKey('gradient') -and (Get-PulsrGradientIndex $t $saved['gradient']) -ge 0) { $g = $saved['gradient'] }
            $Options.Gradient = $g
            $Options.Theme = $t
        }
    }
    $stateKeys = @('mode', 'full', 'rising', 'settle', 'fps', 'pitch', 'ascii-pitch', 'height', 'fade', 'curve')
    foreach ($key in $stateKeys) {
        if ($saved.ContainsKey($key)) { $null = Set-PulsrOption $Options $key $saved[$key] }
    }
}

function Get-PulsrAutoMode {
    $program = ''
    if (-not [string]::IsNullOrEmpty($env:TERM_PROGRAM)) { $program = $env:TERM_PROGRAM.ToLowerInvariant() }
    $termName = ''
    if (-not [string]::IsNullOrEmpty($env:TERM)) { $termName = $env:TERM.ToLowerInvariant() }
    if ($program -eq 'ghostty' -or $termName.Contains('ghostty') -or $termName.Contains('kitty')) { return 'octant' }
    return 'braille'
}

function Get-PulsrStepped {
    param([double]$Value, [double]$Least, [double]$Most, [double]$Step, [bool]$Up)
    $at = $Value / $Step
    if ($Up) { $next = [Math]::Floor($at + 1e-6) + 1.0 } else { $next = [Math]::Ceiling($at - 1e-6) - 1.0 }
    $v = $next * $Step
    if ($v -lt $Least) { $v = $Least }
    if ($v -gt $Most) { $v = $Most }
    return $v
}

function Get-PulsrSteppedFps {
    param([double]$Fps, [bool]$Up)
    if ($Up) {
        foreach ($step in $script:KeyFps) { if ($step -gt $Fps + 0.5) { return [double]$step } }
    }
    else {
        for ($i = $script:KeyFps.Count - 1; $i -ge 0; $i--) { if ($script:KeyFps[$i] -lt $Fps - 0.5) { return [double]$script:KeyFps[$i] } }
    }
    return $Fps
}

function New-PulsrTimings {
    return @{ Frames = 0.0; Late = 0.0; Ridge = 0.0; Raster = 0.0; Encode = 0.0; Write = 0.0; Bytes = 0.0 }
}

function Get-PulsrTimingLine {
    param($Timings, [string]$ModeName, $Stage, [double]$Elapsed)
    if ($Timings.Frames -le 0.0 -or -not ($Elapsed -gt 0.0)) { return $null }
    $n = [double]$Timings.Frames
    $f = [System.Globalization.CultureInfo]::InvariantCulture
    return [string]::Format($f,
        "{0,-10} {1}x{2}, {3} rows: {4:F1} fps over {5:F1} s, {6} of {7} frames late; per frame: ridge {8:F2} ms, raster {9:F2} ms, encode {10:F2} ms, write {11:F2} ms, {12:F0} KB",
        $ModeName, $Stage.CanvasWidth, $Stage.CanvasHeight, $Stage.RowCount, ($n / $Elapsed), $Elapsed,
        $Timings.Late, $Timings.Frames, ($Timings.Ridge / $n * 1000.0), ($Timings.Raster / $n * 1000.0),
        ($Timings.Encode / $n * 1000.0), ($Timings.Write / $n * 1000.0), ($Timings.Bytes / $n / 1024.0))
}

function Get-PulsrNotice {
    param([string]$Notice, [int]$Cols, $Theme)
    $room = [Math]::Max($Cols - 1, 0)
    $text = $Notice
    if ($text.Length -gt $room) { $text = $text.Substring(0, $room) }
    $tr = ($Theme.Text -shr 16) -band 255; $tg = ($Theme.Text -shr 8) -band 255; $tb = $Theme.Text -band 255
    $esc = $script:Esc
    $s = "${esc}[0;2;38;2;${tr};${tg};${tb}m"
    if ($null -ne $Theme.Background) {
        $br = ($Theme.Background -shr 16) -band 255; $bg = ($Theme.Background -shr 8) -band 255; $bb = $Theme.Background -band 255
        $s += "${esc}[48;2;${br};${bg};${bb}m"
    }
    return ($s + " $text" + "${esc}[0m`r")
}

$script:PulsrScrFull = $false
$script:PulsrRoom = $false
$script:PulsrMoved = $false
$script:PulsrSizeRows = 0

function Get-PulsrScreenPrefix {
    param($Stage, [bool]$Full, [bool]$Resized)
    $esc = $script:Esc
    $sb = New-Object System.Text.StringBuilder
    if ($Full) {
        if (-not $script:PulsrScrFull) { [void]$sb.Append("${esc}[?1049h") }
        if ($Resized) { $script:PulsrMoved = $true }
        [void]$sb.Append("${esc}[2J${esc}[H")
    }
    else {
        if ($script:PulsrScrFull) { [void]$sb.Append("${esc}[?1049l") }
        if (-not $script:PulsrRoom) {
            $below = [Math]::Max($Stage.Lines - 1, 0)
            if ($below -gt 0) {
                [void]$sb.Append("`n" * $below)
                [void]$sb.Append("${esc}[${below}A")
            }
            [void]$sb.Append("`r")
            $script:PulsrRoom = $true
        }
        elseif ($Resized -or $script:PulsrMoved) {
            $first = $script:PulsrSizeRows - $Stage.Lines + 1
            if ($first -lt 1) { $first = 1 }
            [void]$sb.Append("${esc}[2J${esc}[${first};1H")
        }
        $script:PulsrMoved = $false
        [void]$sb.Append("${esc}[J")
    }
    $script:PulsrScrFull = $Full
    return $sb.ToString()
}

# ------------------------------------------------------------------ options
$configDir = Get-PulsrConfigDir
if ($null -ne $configDir) { $config = Read-PulsrConfig $configDir } else { $config = Read-PulsrConfig $null }

$themes = Get-PulsrBuiltInThemes
foreach ($t in $config.Themes) { Add-PulsrTheme $themes $t }

$options = @{
    Mode = $null
    TestTone = $false
    Fps = 60.0
    Lines = 0
    Pitch = 5.0
    AsciiPitch = 10.0
    Height = 90.0
    Fade = 80.0
    Curve = 0.75
    Seconds = $null
    Stats = $false
    Full = $false
    Rising = $false
    Settle = $false
    Theme = (New-PulsrTerminalTheme)
    Gradient = $null
    Themes = $themes
    Warnings = $config.Warnings
    State = $config.State
    ConfigDir = $config.Dir
}

if ($config.StateIsNewer) {
    Add-PulsrSettings $options $config.Settings
    Add-PulsrState $options
}
else {
    Add-PulsrState $options
    Add-PulsrSettings $options $config.Settings
}

$fromConfig = $options.Gradient
$options.Gradient = $null
$themeChosen = $false
$pathAction = $null
$usageProblem = $null
$showHelp = $false
$argv = @($args)
$valueOptions = @('-theme', '-gradient', '-mode', '-fps', '-lines', '-pitch', '-ascii-pitch', '-height', '-fade', '-curve', '-seconds')
$i = 0
while ($i -lt $argv.Count) {
    $arg = [string]$argv[$i]; $i++
    if ($arg -eq '-full') { $options.Full = $true }
    elseif ($arg -eq '-rising') { $options.Rising = $true }
    elseif ($arg -eq '-settle') { $options.Settle = $true }
    elseif ($arg -eq '-testtone') { $options.TestTone = $true }
    elseif ($arg -eq '-stats') { $options.Stats = $true }
    elseif ($arg -eq '-install' -or $arg -eq '-uninstall') {
        $action = $arg.Substring(1)
        if ($null -ne $pathAction -and $pathAction -ne $action) { $usageProblem = '-install and -uninstall cannot be used together'; break }
        $pathAction = $action
    }
    elseif ($arg -eq '-h' -or $arg -eq '-help' -or $arg -eq '--help') { $showHelp = $true; break }
    elseif ($valueOptions -contains $arg) {
        if ($i -ge $argv.Count) { $usageProblem = "$arg needs a value"; break }
        $value = [string]$argv[$i]; $i++
        $problem = Set-PulsrOption $options $arg.Substring(1) $value
        if ($null -ne $problem) { $usageProblem = "$arg $problem"; break }
        if ($arg -eq '-theme') { $themeChosen = $true }
    }
    elseif ($arg -eq '') { }
    else { $usageProblem = "unknown option $arg"; break }
}
if (-not $showHelp -and $null -eq $usageProblem) {
    if ($null -eq $options.Gradient -and -not $themeChosen) { $options.Gradient = $fromConfig }
    $gp = Get-PulsrGradientProblem $options
    if ($null -ne $gp) { $usageProblem = $gp }
}
if ($showHelp -or $null -ne $usageProblem) {
    if ($null -ne $usageProblem -and $usageProblem -ne '') {
        [Console]::Error.WriteLine("pulsr: $usageProblem`n")
    }
    [Console]::Error.WriteLine($script:PulsrUsage)
    if ($null -ne $usageProblem -and $usageProblem -ne '') { exit 2 }
    exit 0
}
if ($null -ne $pathAction) {
    exit (Invoke-PulsrPathCommand $pathAction $PSScriptRoot)
}

# ---------------------------------------------------------------------- run
if ([Console]::IsOutputRedirected) {
    [Console]::Error.WriteLine('pulsr: standard output is not a terminal')
    exit 2
}
$cols = 0; $rows = 0
try { $cols = [Console]::WindowWidth; $rows = [Console]::WindowHeight } catch { }
if ($cols -lt 1 -or $rows -lt 1) {
    [Console]::Error.WriteLine('pulsr: standard output is not a terminal')
    exit 2
}

if (-not ('Pulsr.Engine' -as [type])) {
    $enginePath = Join-Path $PSScriptRoot 'src\Pulsr.Engine.cs'
    Add-Type -Path $enginePath -ErrorAction Stop
}
[Pulsr.Engine]::EnableVirtualTerminal()

$captureError = [Pulsr.Engine]::StartCapture([bool]$options.TestTone)
if ($null -ne $captureError) {
    [Console]::Error.WriteLine("pulsr: no capture: $captureError")
    exit 1
}

$oldOutputEncoding = $null
$oldTreatCtrlC = $false
try {
    $oldOutputEncoding = [Console]::OutputEncoding
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $oldTreatCtrlC = [Console]::TreatControlCAsInput
    [Console]::TreatControlCAsInput = $true
}
catch { }

$esc = $script:Esc
$mode = if ($null -ne $options.Mode) { [string]$options.Mode } else { Get-PulsrAutoMode }
$terminalMode = Get-PulsrAutoMode
$cautiousOctants = ($terminalMode -ne 'octant')
$full = [bool]$options.Full
$theme = $options.Theme
$wanted = $options.Gradient
$gradient = 0
if ($null -ne $wanted) { $gi = Get-PulsrGradientIndex $theme $wanted; if ($gi -ge 0) { $gradient = $gi } }
$state = @{}
foreach ($k in $options.State.Keys) { $state[$k] = $options.State[$k] }
$stateChanged = $false
$statusUntil = [double]::NegativeInfinity
$figure = $null
$stateKeysToSave = $null
$report = New-Object System.Collections.ArrayList
$timings = New-PulsrTimings
$period = 1.0 / [double]$options.Fps
$themeStamp = ''
if ($null -ne $options.ConfigDir) { $themeStamp = Get-PulsrThemeStamp $options.ConfigDir }
$coloursChecked = [Pulsr.Engine]::Now()
$stop = $false
$loopCrash = $null
$started = 0.0
$modeStarted = 0.0

try {
    $now = [Pulsr.Engine]::Now()
    $seedBytes = [BitConverter]::GetBytes([BitConverter]::DoubleToInt64Bits($now))
    $seed = [BitConverter]::ToUInt64($seedBytes, 0)
    $stage = [Pulsr.Session]::new($cols, $rows, [int]$options.Lines, $full, $mode, [double]$options.Pitch, [double]$options.AsciiPitch, [double]$options.Height, [double]$options.Fade, [double]$options.Curve, [bool]$options.Rising, [bool]$options.Settle, $cautiousOctants, $seed)
    $script:PulsrSizeRows = $rows
    $prefix = Get-PulsrScreenPrefix $stage $full $false
    [Console]::Out.Write("${esc}[?25l" + $prefix)

    $started = [Pulsr.Engine]::Now()
    $modeStarted = $started
    $next = $started

    while (-not $stop) {
        $now = [Pulsr.Engine]::Now()
        if ($null -ne $options.Seconds -and ($now - $started) -ge [double]$options.Seconds) { break }

        $restage = $false
        $keys = New-Object System.Collections.Generic.List[char]
        try {
            if (-not [Console]::IsInputRedirected) {
                while ([Console]::KeyAvailable) {
                    $ki = [Console]::ReadKey($true)
                    if ($ki.Key -eq [ConsoleKey]::C -and ($ki.Modifiers -band [ConsoleModifiers]::Control)) { $keys.Add([char]'q') }
                    elseif ($ki.KeyChar -ne [char]0) { $keys.Add([char]::ToLowerInvariant($ki.KeyChar)) }
                }
            }
        }
        catch { }

        foreach ($key in $keys) {
            if ($key -eq 'q') { $stop = $true; continue }
            elseif ($key -eq 'm') {
                $tl = Get-PulsrTimingLine $timings $mode $stage ($now - $modeStarted)
                if ($null -ne $tl) { $null = $report.Add($tl) }
                $at = [Array]::IndexOf($script:ModeNames, $mode)
                if ($at -lt 0) { $at = 0 }
                $nextMode = $script:ModeNames[($at + 1) % $script:ModeNames.Count]
                $nextAscii = ($nextMode -eq 'static' -or $nextMode -eq 'line')
                $curAscii = ($mode -eq 'static' -or $mode -eq 'line')
                if ($nextAscii -ne $curAscii) { $restage = $true }
                $mode = $nextMode
                $state['mode'] = $mode
                $stateChanged = $true
                $timings = New-PulsrTimings
                $modeStarted = $now
            }
            elseif ($key -eq 'f') {
                $full = -not $full
                $state['full'] = $full.ToString().ToLowerInvariant()
                $stateChanged = $true
                $restage = $true
                continue
            }
            elseif ($key -eq 'r') {
                $options.Rising = -not [bool]$options.Rising
                $state['rising'] = ([bool]$options.Rising).ToString().ToLowerInvariant()
                $stateChanged = $true
                $stage.SetRising([bool]$options.Rising)
                if ($options.Rising) { $figure = 'front row rising' } else { $figure = 'front row standing' }
                $statusUntil = $now + 1.5
                continue
            }
            elseif ($key -eq 's') {
                $options.Settle = -not [bool]$options.Settle
                $state['settle'] = ([bool]$options.Settle).ToString().ToLowerInvariant()
                $stateChanged = $true
                $stage.SetKeepMoving(-not [bool]$options.Settle)
                if ($options.Settle) { $figure = 'in silence the rows settle' } else { $figure = 'in silence the rows scroll on' }
                $statusUntil = $now + 1.5
                continue
            }
            elseif ($key -eq 't') {
                $theme = Get-PulsrNextTheme $themes $theme
                $gradient = 0
                $wanted = $null
            }
            elseif ($key -eq 'g') {
                $gradient = ($gradient + 1) % $theme.Gradients.Count
                $wanted = $theme.Gradients[$gradient].Name
            }
            elseif ($key -eq '[' -or $key -eq ']') {
                $stepDir = if ($key -eq ']') { 1.0 } else { -1.0 }
                if ($mode -eq 'static' -or $mode -eq 'line') {
                    $pv = [Math]::Floor([double]$options.AsciiPitch + 0.5) + $stepDir
                    if ($pv -lt 2.0) { $pv = 2.0 }; if ($pv -gt 24.0) { $pv = 24.0 }
                    $options.AsciiPitch = $pv
                    $state['ascii-pitch'] = Format-PulsrNumber $pv
                }
                else {
                    $pv = [Math]::Floor([double]$options.Pitch + 0.5) + $stepDir
                    if ($pv -lt 2.0) { $pv = 2.0 }; if ($pv -gt 24.0) { $pv = 24.0 }
                    $options.Pitch = $pv
                    $state['pitch'] = Format-PulsrNumber $pv
                }
                $stateChanged = $true
                $restage = $true
                $figure = "$(Format-PulsrNumber $pv) dots between rows"
                $statusUntil = $now + 1.5
                continue
            }
            elseif ($key -eq ',' -or $key -eq '<' -or $key -eq '.' -or $key -eq '>') {
                $up = ($key -eq '.' -or $key -eq '>')
                $options.Height = Get-PulsrStepped ([double]$options.Height) 20.0 100.0 5.0 $up
                $state['height'] = Format-PulsrNumber $options.Height
                $stateChanged = $true
                $restage = $true
                $figure = "stack $(Format-PulsrNumber $options.Height)% of the height"
                $statusUntil = $now + 1.5
                continue
            }
            elseif ($key -eq ';' -or $key -eq ':' -or $key -eq '''' -or $key -eq '"' -or $key -eq '9' -or $key -eq '(' -or $key -eq '0' -or $key -eq ')') {
                $up = ($key -eq '''' -or $key -eq '"' -or $key -eq '0' -or $key -eq ')')
                if ($key -eq '9' -or $key -eq '(' -or $key -eq '0' -or $key -eq ')') {
                    $options.Curve = Get-PulsrStepped ([double]$options.Curve) 0.25 3.0 0.25 $up
                    $state['curve'] = Format-PulsrNumber $options.Curve
                    $figure = "fade curve $(Format-PulsrNumber $options.Curve)"
                }
                else {
                    $options.Fade = Get-PulsrStepped ([double]$options.Fade) 0.0 100.0 10.0 $up
                    $state['fade'] = Format-PulsrNumber $options.Fade
                    $figure = "fade $(Format-PulsrNumber $options.Fade)%"
                }
                $stage.SetFade([double]$options.Fade, [double]$options.Curve)
                $stateChanged = $true
                $statusUntil = $now + 1.5
                continue
            }
            elseif ($key -eq '-' -or $key -eq '_' -or $key -eq '+' -or $key -eq '=') {
                $up = ($key -eq '+' -or $key -eq '=')
                $options.Fps = Get-PulsrSteppedFps ([double]$options.Fps) $up
                $period = 1.0 / [double]$options.Fps
                $tl = Get-PulsrTimingLine $timings $mode $stage ($now - $modeStarted)
                if ($null -ne $tl) { $null = $report.Add($tl) }
                $timings = New-PulsrTimings
                $modeStarted = $now
                $state['fps'] = Format-PulsrNumber $options.Fps
                $stateChanged = $true
                $figure = "$(Format-PulsrNumber $options.Fps) frames a second"
                $statusUntil = $now + 1.5
                continue
            }
            else { continue }

            $figure = $null
            if ($key -eq 't' -or $key -eq 'g') {
                $state['theme'] = $theme.Name
                $state['gradient'] = $theme.Gradients[$gradient].Name
                $stateChanged = $true
            }
            $statusUntil = $now + 1.5
        }

        $curCols = $cols; $curRows = $rows
        try { $curCols = [Console]::WindowWidth; $curRows = [Console]::WindowHeight } catch { }
        $resized = ($curCols -ne $cols -or $curRows -ne $rows)
        if ($restage -or $resized) {
            $tl = Get-PulsrTimingLine $timings $mode $stage ($now - $modeStarted)
            if ($null -ne $tl) { $null = $report.Add($tl) }
            if ($resized) { $cols = $curCols; $rows = $curRows; $script:PulsrSizeRows = $rows }
            $seedBytes = [BitConverter]::GetBytes([BitConverter]::DoubleToInt64Bits($now))
            $seed = [BitConverter]::ToUInt64($seedBytes, 0)
            $stage = [Pulsr.Session]::new($cols, $rows, [int]$options.Lines, $full, $mode, [double]$options.Pitch, [double]$options.AsciiPitch, [double]$options.Height, [double]$options.Fade, [double]$options.Curve, [bool]$options.Rising, [bool]$options.Settle, $cautiousOctants, $seed)
            $prefix = Get-PulsrScreenPrefix $stage $full $resized
            [Console]::Out.Write($prefix)
            $timings = New-PulsrTimings
            $modeStarted = [Pulsr.Engine]::Now()
        }

        if ($now - $coloursChecked -ge 1.0) {
            $coloursChecked = $now
            if ($null -ne $options.ConfigDir) {
                $stamp = Get-PulsrThemeStamp $options.ConfigDir
                if ($stamp -ne $themeStamp) {
                    $themeStamp = $stamp
                    $rt = Read-PulsrThemes $options.ConfigDir
                    foreach ($newTheme in $rt.Themes) {
                        if ($newTheme.Name -eq $theme.Name) { $theme = $newTheme }
                        Add-PulsrTheme $themes $newTheme
                        $wantIdx = -1
                        if ($null -ne $wanted) { $wantIdx = Get-PulsrGradientIndex $theme $wanted }
                        if ($wantIdx -ge 0) { $gradient = $wantIdx } else { $gradient = 0 }
                    }
                    if ($rt.Warnings.Count -gt 0) {
                        $figure = [string]$rt.Warnings[0]
                        $statusUntil = $now + 3.0
                    }
                }
            }
        }

        $gradientInfo = $theme.Gradients[$gradient]
        $stops = [int[]]@([int]$gradientInfo.Stops[0], [int]$gradientInfo.Stops[1], [int]$gradientInfo.Stops[2])
        $hasBg = $null -ne $theme.Background
        $bgColour = 0
        if ($hasBg) { $bgColour = [int]$theme.Background }

        $frameStart = [Pulsr.Engine]::Now()
        $frameText = $stage.PaintFrame($now, [double]$options.Fps, $stops, $bgColour, $hasBg, $bgColour, 0.85)
        $built = [Pulsr.Engine]::Now()

        $outSb = New-Object System.Text.StringBuilder
        [void]$outSb.Append("${esc}[?2026h")
        [void]$outSb.Append($frameText)
        if ($now -lt $statusUntil) {
            $statusText = $null
            if ($null -ne $figure) { $statusText = [string]$figure }
            else { $statusText = "$($theme.Name) " + [char]0x00B7 + " $($gradientInfo.Name) " + [char]0x00B7 + " $mode" }
            [void]$outSb.Append((Get-PulsrNotice $statusText $stage.Cols $theme))
        }
        [void]$outSb.Append("${esc}[?2026l")
        $encoded = [Pulsr.Engine]::Now()
        $outText = $outSb.ToString()
        [Console]::Out.Write($outText)
        $written = [Pulsr.Engine]::Now()

        $timings.Frames += 1.0
        $timings.Ridge += ($built - $frameStart)
        $timings.Encode += ($encoded - $built)
        $timings.Write += ($written - $encoded)
        $timings.Bytes += $outText.Length

        $next += $period
        if ($next -gt $written) {
            while ($true) {
                $tNow = [Pulsr.Engine]::Now()
                if ($tNow -ge $next) { break }
                $rem = $next - $tNow
                if ($rem -gt 0.002) { [System.Threading.Thread]::Sleep(1) }
            }
        }
        else {
            $timings.Late += 1.0
            $next = $written
        }
    }
    $tl = Get-PulsrTimingLine $timings $mode $stage (([Pulsr.Engine]::Now()) - $modeStarted)
    if ($null -ne $tl) { $null = $report.Add($tl) }
}
catch {
    $loopCrash = $_
}
finally {
    $cleanup = "${esc}[0m"
    if ($script:PulsrScrFull) { $cleanup += "${esc}[?1049l" }
    $cleanup += "${esc}[J${esc}[?25h"
    try { [Console]::Out.Write($cleanup) } catch { }
    try { if ($oldTreatCtrlC -eq $false) { [Console]::TreatControlCAsInput = $false } } catch { }
    try { if ($null -ne $oldOutputEncoding) { [Console]::OutputEncoding = $oldOutputEncoding } } catch { }
    try { [Pulsr.Engine]::StopCapture() } catch { }
}

if ($null -ne $loopCrash) { throw $loopCrash }

if ($stateChanged -and $null -ne $options.ConfigDir) {
    try { Write-PulsrState $options.ConfigDir $state }
    catch { [Console]::Error.WriteLine("pulsr: what the keys chose was not saved: $($_.Exception.Message)") }
}
foreach ($warning in $options.Warnings) { [Console]::Error.WriteLine("pulsr: $warning") }

if ($options.Stats) {
    $heard = [Pulsr.Engine]::GetStats()
    [Console]::Error.WriteLine("terminal ${cols}x${rows} cells")
    $sig = 'silence'
    if ($heard.HeardSignal) { $sig = 'signal heard' }
    $f = [System.Globalization.CultureInfo]::InvariantCulture
    [Console]::Error.WriteLine([string]::Format($f, "capture: {0} blocks at {1} Hz, peak {2:F4}, {3}", $heard.Blocks, $heard.SampleRate, $heard.Peak, $sig))
    foreach ($line in $report) { [Console]::Error.WriteLine($line) }
}
exit 0
