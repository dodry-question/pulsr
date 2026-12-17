# pulsr (PowerShell port for Windows)

A terminal ridge visualiser for whatever your computer is playing. This is a
Windows port of [1337raspberry/pulsr](https://github.com/1337raspberry/pulsr)
(originally Rust for macOS and Linux), rewritten as a PowerShell script with an
embedded C# audio/render engine.

![mode](https://img.shields.io/badge/platform-Windows%2010%2F11-blue) ![shell](https://img.shields.io/badge/shell-Windows%20PowerShell%205.1-5391FE)

## How it works here

- **`pulsr.ps1`** - the PowerShell program: command line, settings, themes,
  key handling, state and the paint loop.
- **`src/Pulsr.Engine.cs`** - compiled at run time with `Add-Type` (C# 5, so it
  runs on the built-in Windows PowerShell 5.1). It captures system audio with
  WASAPI loopback from the default playback device, runs the same 64-band
  stereo filter bank, level mapper, spectrum ring, ridge state and layout as
  the original, and rasterises the terminal output.
- **`src/Pulsr.Themes.ps1`** - the 24 built-in colour themes and theme files.
- **`src/Pulsr.Config.ps1`** - settings, saved state and custom theme loading.
- **`src/Pulsr.Install.ps1`** - the `-install` / `-uninstall` commands that add
  and remove the folder from your user PATH.

No Rust toolchain, no WSL and no external modules are needed.

## Requirements

- Windows 10 or 11 with Windows PowerShell 5.1 (included in Windows).
- Windows Terminal is recommended: it draws the Braille and octant characters
  and true-colour output well and keeps up with 60 fps.
- An active default audio output device. pulsr captures whatever that device
  is playing (Spotify, a browser, a game, anything).

## Run

```powershell
# clone your fork
git clone https://github.com/dodry-question/pulsr.git
cd pulsr

# run it
powershell -NoProfile -ExecutionPolicy Bypass -File .\pulsr.ps1
```

or double-click / run `pulsr.cmd` from the repository folder.

Play some music and watch the ridge. Press `Q` to quit.

```powershell
# try it without any sound playing
.\pulsr.cmd -testtone -full -theme nord

# print capture and frame statistics on exit
.\pulsr.cmd -stats -seconds 10
```

## Add to PATH: run `pulsr` from anywhere

pulsr can add its folder to your **user PATH** itself. Run this once from the
repository folder (no administrator rights needed):

```powershell
.\pulsr.cmd -install
# or
powershell -NoProfile -ExecutionPolicy Bypass -File .\pulsr.ps1 -install
```

It adds the full path of the repository folder to `HKCU\Environment\Path`
(leaving every existing entry alone, and doing nothing if the folder is
already there), then broadcasts the environment change. **Open a new terminal**
and start it with just:

```powershell
pulsr
pulsr -full -theme nord
pulsr -testtone
```

Notes:

- Until you open a new terminal, you can refresh the current PowerShell window
  with `$env:Path += ';C:\path\to\pulsr'` (the installer prints the exact line),
  or just keep using `.\pulsr.cmd` / `.\pulsr.ps1`.
- The PATH entry points at the repository folder, so keep the folder where it
  is (or run `-install` again after moving it).
- To undo it:

```powershell
.\pulsr.cmd -uninstall
```

- In PowerShell, `pulsr` resolves to `pulsr.ps1` (or `pulsr.cmd` in cmd.exe).
  If your execution policy blocks local scripts, either run `pulsr.cmd` or use
  the `-ExecutionPolicy Bypass` form shown above.

### Doing it by hand (without `-install`)

1. Press `Win` and type "environment variables", open **Edit environment
   variables for your account** (or "Edit the system environment variables" ->
   **Environment Variables...**).
2. Under **User variables** select `Path` -> **Edit** -> **New** and paste the
   full path of the pulsr folder (the one containing `pulsr.cmd`).
3. Click OK on all dialogs, open a new terminal and run `pulsr`.

Or in PowerShell:

```powershell
[Environment]::SetEnvironmentVariable(
  'Path',
  [Environment]::GetEnvironmentVariable('Path', 'User') + ';C:\full\path\to\pulsr',
  'User')
```

(open a new terminal afterwards).

## Options

```
-full         take the whole screen, and give it back on quitting
-rising       the front row rises from below the bottom edge
-settle       in silence the rows settle and stop instead of scrolling on
-theme NAME   terminal (default) or one of: greyscale, catppuccin-macchiato,
              catppuccin-mocha, catppuccin-frappe, catppuccin-latte, dracula,
              nord, nordic, gruvbox, gruvbox-hard, solarized-dark,
              solarized-light, tokyo-night, tokyo-storm, gotham, rose-pine,
              rose-pine-moon, rose-pine-dawn, everforest, kanagawa,
              kanagawa-dragon, one-dark, ayu, ayu-mirage
-gradient NAME  which gradient of the theme colours the lines
-mode MODE    octant, braille (default), static, line
-testtone     analyse a synthetic signal instead of system audio
-fps N        frames a second (60 by default)
-lines N      terminal lines to draw in when not full screen
-pitch N      dots between rows in octant and braille (5 by default)
-ascii-pitch N  the same for static and line (10 by default)
-height N     how far up the lines the stack reaches, percent (90)
-fade N       how far the rows fade toward the back, percent (80)
-curve N      fade shape: 1 is even, above 1 dims sooner (0.75)
-seconds N    quit after N seconds
-stats        on quitting, print what the capture heard and frame timings
-install      add this folder to your user PATH so `pulsr` starts it from
              any new terminal
-uninstall    remove this folder from your user PATH again
```

## Keys

| Key | Action |
| --- | --- |
| `Q` | quit |
| `F` | full screen on/off |
| `T` | next theme |
| `G` | next gradient |
| `M` | next character mode (octant, braille, static, line) |
| `R` | front row rises from below the edge / stands on it |
| `S` | rows settle in silence / scroll on |
| `[` `]` | fewer / more dots between rows |
| `-` `+` | lower / raise frames per second |
| `,` `.` | lower / raise the height of the stack |
| `;` `'` | fade amount |
| `9` `0` | fade curve |

## Settings and themes

pulsr reads its settings from `%APPDATA%\pulsr\config` (or
`$env:PULSR_CONFIG_DIR`, `$env:XDG_CONFIG_HOME\pulsr`, `~\.config\pulsr`).
The format is the same as the original:

```
theme = nord
gradient = aurora
mode = braille
full = true
fps = 60
pitch = 5
height = 90
fade = 80
curve = 0.75
```

What the keys last chose is written to `state` beside it on quitting and
restored on the next run; an explicit command-line option wins over both.

Custom themes go in `themes\NAME.theme` in the same folder:

```
background = #0b1410
text = #c8d6c0
gradient atomic = #1f6f4a #39d98a #b8fff0
```

Theme files written while pulsr is running are picked up within a second.
Each theme always has a flat `text` gradient; `terminal` uses the terminal's
own background and text colour.

## Differences from the original Rust version

- System audio is captured with WASAPI loopback on Windows (default playback
  device) instead of Core Audio / PulseAudio.
- The terminal colour queries (OSC 10/11/4) are not implemented on Windows, so
  the `terminal` theme uses white text on the terminal background and its
  `palette` gradient is flat.
- Everything else - options, defaults, filter-bank maths, level mapping, ridge
  layout/easing, themes, settings file format, keys and status messages -
  follows the original.

## Credits and licence

Based on [pulsr](https://github.com/1337raspberry/pulsr) by 1337raspberry,
MIT licence. This fork is also MIT licensed; see `LICENSE`.
