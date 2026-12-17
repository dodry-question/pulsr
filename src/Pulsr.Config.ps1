# Settings file, saved state and theme files for pulsr (PowerShell port).
# Lives in %APPDATA%\pulsr (or $env:PULSR_CONFIG_DIR / $env:XDG_CONFIG_HOME\pulsr),
# with the same key = value layout as the original pulsr.

function Get-PulsrConfigDir {
    if (-not [string]::IsNullOrEmpty($env:PULSR_CONFIG_DIR)) { return $env:PULSR_CONFIG_DIR }
    if (-not [string]::IsNullOrEmpty($env:XDG_CONFIG_HOME)) { return (Join-Path $env:XDG_CONFIG_HOME 'pulsr') }
    if (-not [string]::IsNullOrEmpty($env:APPDATA)) { return (Join-Path $env:APPDATA 'pulsr') }
    if (-not [string]::IsNullOrEmpty($env:USERPROFILE)) { return (Join-Path $env:USERPROFILE '.config\pulsr') }
    return $null
}

# Non-blank, non-comment lines as objects: Line, Ok, Key, Value.
function Read-PulsrEntries {
    param([string]$Text)
    $entries = New-Object System.Collections.ArrayList
    $lines = $Text -split "`r?`n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $raw = $lines[$i].Trim()
        if ($raw.Length -eq 0 -or $raw.StartsWith('#')) { continue }
        $eq = $raw.IndexOf('=')
        $ok = $false; $key = $null; $value = $null
        if ($eq -ge 0) {
            $key = $raw.Substring(0, $eq).Trim()
            $value = $raw.Substring($eq + 1).Trim()
            $ok = ($key.Length -gt 0 -and $value.Length -gt 0)
        }
        $null = $entries.Add(@{ Line = $i + 1; Ok = $ok; Key = $key; Value = $value })
    }
    return $entries
}

function Get-PulsrThemeFiles {
    param([string]$Dir)
    $themesDir = Join-Path $Dir 'themes'
    if (-not (Test-Path -LiteralPath $themesDir -PathType Container)) { return @() }
    $files = Get-ChildItem -LiteralPath $themesDir -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Extension -eq '.theme' } | Sort-Object Name
    return @($files)
}

function Read-PulsrThemes {
    param([string]$Dir)
    $themes = New-Object System.Collections.ArrayList
    $warnings = New-Object System.Collections.ArrayList
    foreach ($file in (Get-PulsrThemeFiles $Dir)) {
        $name = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
        $text = $null; $readError = $null
        try { $text = [System.IO.File]::ReadAllText($file.FullName) } catch { $readError = $_.Exception.Message }
        if ($null -ne $readError) {
            $null = $warnings.Add("theme $($file.Name) left out: cannot be read: $readError")
            continue
        }
        $result = ConvertFrom-PulsrThemeText $name $text
        if ($null -ne $result.Error) {
            $null = $warnings.Add("theme $($file.Name) left out: $($result.Error)")
        }
        else {
            $null = $themes.Add($result.Theme)
        }
    }
    return @{ Themes = $themes; Warnings = $warnings }
}

function Get-PulsrThemeStamp {
    param([string]$Dir)
    $parts = New-Object System.Collections.ArrayList
    foreach ($file in (Get-PulsrThemeFiles $Dir)) {
        $null = $parts.Add("$($file.Name)|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)")
    }
    return ($parts -join ';')
}

function Read-PulsrConfig {
    param([string]$Dir)
    $config = @{
        Dir = $Dir
        Settings = New-Object System.Collections.ArrayList
        State = @{}
        StateIsNewer = $false
        Themes = New-Object System.Collections.ArrayList
        Warnings = New-Object System.Collections.ArrayList
    }
    if ($null -eq $Dir) { return $config }

    $statePath = Join-Path $Dir 'state'
    $configPath = Join-Path $Dir 'config'
    if (Test-Path -LiteralPath $statePath -PathType Leaf) {
        try {
            $stateText = [System.IO.File]::ReadAllText($statePath)
            foreach ($entry in (Read-PulsrEntries $stateText)) {
                if ($entry.Ok) { $config.State[$entry.Key] = $entry.Value }
            }
            $stateTime = (Get-Item -LiteralPath $statePath).LastWriteTimeUtc
            $configTime = [DateTime]::MinValue
            if (Test-Path -LiteralPath $configPath -PathType Leaf) {
                $configTime = (Get-Item -LiteralPath $configPath).LastWriteTimeUtc
            }
            $config.StateIsNewer = ($stateTime -ge $configTime)
        }
        catch { }
    }
    if (Test-Path -LiteralPath $configPath -PathType Leaf) {
        try {
            $configText = [System.IO.File]::ReadAllText($configPath)
            foreach ($entry in (Read-PulsrEntries $configText)) {
                if ($entry.Ok) {
                    $null = $config.Settings.Add(@{ Line = $entry.Line; Key = $entry.Key; Value = $entry.Value })
                }
                else {
                    $null = $config.Warnings.Add("config line $($entry.Line): expected key = value")
                }
            }
        }
        catch { }
    }
    $readThemes = Read-PulsrThemes $Dir
    $config.Themes = $readThemes.Themes
    foreach ($w in $readThemes.Warnings) { $null = $config.Warnings.Add($w) }
    return $config
}

function Write-PulsrState {
    param([string]$Dir, $State)
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("# Written by pulsr on quitting: what the keys last chose.`n")
    $keys = @($State.Keys) | Sort-Object -CaseSensitive
    foreach ($key in $keys) { [void]$sb.Append("$key = $($State[$key])`n") }
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) {
        $null = New-Item -ItemType Directory -Path $Dir -Force
    }
    $unfinished = Join-Path $Dir 'state.new'
    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($unfinished, $sb.ToString(), $encoding)
    Move-Item -LiteralPath $unfinished -Destination (Join-Path $Dir 'state') -Force
}
