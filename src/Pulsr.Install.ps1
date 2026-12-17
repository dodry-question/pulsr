# Adds pulsr's folder to the user's PATH (HKCU\Environment) so `pulsr` works from any
# new terminal, and removes it again. No administrator rights are needed.

function Get-PulsrUserPathRaw {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $false)
    if ($null -eq $key) { return '' }
    try {
        $value = $key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        if ($null -eq $value) { return '' }
        return [string]$value
    }
    finally { $key.Close() }
}

function Send-PulsrEnvironmentChanged {
    try {
        if (-not ('PulsrPathNotify' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class PulsrPathNotify
{
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
    public static void Broadcast()
    {
        IntPtr result;
        SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment", 2, 5000, out result);
    }
}
'@
        }
        [PulsrPathNotify]::Broadcast()
    }
    catch { }
}

function Set-PulsrUserPathRaw {
    param([string]$Value)
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
    if ($null -eq $key) { $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment') }
    try {
        # Keep the value kind the user's PATH already had (usually REG_EXPAND_SZ).
        $kind = [Microsoft.Win32.RegistryValueKind]::ExpandString
        try {
            $existingKind = $key.GetValueKind('Path')
            if ($existingKind -eq [Microsoft.Win32.RegistryValueKind]::String) { $kind = [Microsoft.Win32.RegistryValueKind]::String }
        }
        catch { }
        $key.SetValue('Path', $Value, $kind)
    }
    finally { if ($null -ne $key) { $key.Close() } }
    # Tell Explorer and other listeners that the environment changed, so terminals
    # started afterwards pick up the new PATH without signing out.
    Send-PulsrEnvironmentChanged
}

# Comparison key for a PATH entry: unquoted, environment variables expanded, no
# trailing backslash, case-insensitive.
function ConvertTo-PulsrPathKey {
    param([string]$Entry)
    if ($null -eq $Entry) { return '' }
    $e = $Entry.Trim().Trim('"')
    try { $e = [Environment]::ExpandEnvironmentVariables($e) } catch { }
    return $e.TrimEnd('\').ToLowerInvariant()
}

function Get-PulsrPathEntries {
    param([string]$Raw)
    $entries = New-Object System.Collections.ArrayList
    foreach ($part in ($Raw -split ';')) {
        if ($part.Trim().Length -gt 0) { $null = $entries.Add($part.Trim()) }
    }
    return ,$entries
}

function Test-PulsrPathHasEntry {
    param($Entries, [string]$Dir)
    $want = ConvertTo-PulsrPathKey $Dir
    foreach ($entry in $Entries) {
        if ((ConvertTo-PulsrPathKey $entry) -eq $want) { return $true }
    }
    return $false
}

# Adds -Dir to the user PATH. Returns @{ Changed; Already }.
function Add-PulsrPathEntry {
    param([string]$Dir)
    $dirPath = [System.IO.Path]::GetFullPath($Dir).TrimEnd('\')
    $raw = Get-PulsrUserPathRaw
    $entries = Get-PulsrPathEntries $raw
    if (Test-PulsrPathHasEntry $entries $dirPath) {
        return @{ Changed = $false; Already = $true }
    }
    $null = $entries.Add($dirPath)
    Set-PulsrUserPathRaw (($entries.ToArray()) -join ';')
    return @{ Changed = $true; Already = $false }
}

# Removes -Dir from the user PATH. Returns @{ Changed; Missing }.
function Remove-PulsrPathEntry {
    param([string]$Dir)
    $dirPath = [System.IO.Path]::GetFullPath($Dir).TrimEnd('\')
    $raw = Get-PulsrUserPathRaw
    $entries = Get-PulsrPathEntries $raw
    if (-not (Test-PulsrPathHasEntry $entries $dirPath)) {
        return @{ Changed = $false; Missing = $true }
    }
    $want = ConvertTo-PulsrPathKey $dirPath
    $kept = New-Object System.Collections.ArrayList
    foreach ($entry in $entries) {
        if ((ConvertTo-PulsrPathKey $entry) -ne $want) { $null = $kept.Add($entry) }
    }
    Set-PulsrUserPathRaw (($kept.ToArray()) -join ';')
    return @{ Changed = $true; Missing = $false }
}

# Runs the -install / -uninstall request and returns the process exit code.
function Invoke-PulsrPathCommand {
    param([string]$Action, [string]$Dir)
    $dirPath = [System.IO.Path]::GetFullPath($Dir).TrimEnd('\')
    if ($Action -eq 'install') {
        if (-not (Test-Path -LiteralPath (Join-Path $dirPath 'pulsr.cmd') -PathType Leaf)) {
            [Console]::Error.WriteLine("pulsr: $(Join-Path $dirPath 'pulsr.cmd') is missing; cannot add this folder to PATH")
            return 1
        }
        try {
            $result = Add-PulsrPathEntry $dirPath
        }
        catch {
            [Console]::Error.WriteLine("pulsr: could not update the user PATH: $($_.Exception.Message)")
            return 1
        }
        if ($result.Already) {
            [Console]::Out.WriteLine("pulsr: $dirPath is already on your PATH; run 'pulsr' to start it")
        }
        else {
            [Console]::Out.WriteLine("pulsr: added $dirPath to your user PATH")
            [Console]::Out.WriteLine("pulsr: open a new terminal and run 'pulsr' (in this window run: `$env:Path += ';$dirPath')")
        }
        return 0
    }
    if ($Action -eq 'uninstall') {
        try {
            $result = Remove-PulsrPathEntry $dirPath
        }
        catch {
            [Console]::Error.WriteLine("pulsr: could not update the user PATH: $($_.Exception.Message)")
            return 1
        }
        if ($result.Missing) {
            [Console]::Out.WriteLine("pulsr: $dirPath is not on your PATH; nothing to remove")
        }
        else {
            [Console]::Out.WriteLine("pulsr: removed $dirPath from your user PATH")
            [Console]::Out.WriteLine("pulsr: open a new terminal for the change to apply")
        }
        return 0
    }
    return 2
}
