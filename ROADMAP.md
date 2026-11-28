# Hallow Display roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Brightness for every monitor: WMI for laptop panels, DDC/CI (VCP 0x10 / 0x12) for external ones, coalesced and throttled to one write per 150 ms per monitor, capabilities cached, monitors without DDC/CI greyed with the reason. Tray flyout (a slider per monitor named from EDID, "(left)/(middle)/(right)" for repeated names, your own names, All monitors), scroll over the tray icon, hotkeys (none by default - the family's keys are refused). Per-game display profiles (resolution, refresh rate, HDR, brightness; Mixer's game detection and keys) with restore.json written first, apply modes -> HDR -> brightness, restore in reverse, crash recovery on the next start, modes never saved to Windows' settings. 15-second "Keep these display settings?" test for changes from the window (only reported modes, CDS_TEST first). Window layouts per monitor setup (auto every 20 s, WM_DISPLAYCHANGE debounced, put back when a setup returns; named layouts; never moves games, full-screen, minimized, elevated or other-desktop windows; titles only as hashes). Night mode per monitor on gamma ramps (over the calibration ramp, weaker tint when Windows refuses, schedule) and Only this screen (black overlays; DDC standby opt-in). Family: pipe, status.json, Hub's one icon, theme.json, crash reports, updater, `--snap`, `--probe` (read only) |
| **1.1** | Smooth brightness fades (0-1 s, through the same 150 ms DDC throttle - a 1 s fade is ~5 writes, always ending on the target). Brightness presets (Day / Night / Movie + your own, per monitor) from the flyout, tray, hotkeys, pipe and Hub's menu. Follow the sun: sunrise / sunset computed offline from a built-in city list or typed coordinates, a glide around each, paused during games, gentle catch-up, held after a change by hand. The monitor's own menu over DDC/CI: input switching (VCP 0x60, listed inputs only, always confirmed), volume (0x62), colour presets (0x14), contrast - only listed codes / values. Hub's wheel: `invoke wheel-up` / `wheel-down`, `brightness all +n / -n`. Tray "Restore a layout" picker; per-app rules applied when an app's window appears (never games, nothing during games). Duplicate (clone) mode: a slider per physical monitor. Fixes: capabilities strings with no space after a value list (lost 0x60 / 0x62), DDC standby value 05 where 04 isn't listed; `--probe` lists VCP codes |
| **1.2** | Brightness OSD near the tray on the main monitor (hotkeys, wheel, Hub's wheel, presets; one bar or a row per monitor; never over a full-screen game; no focus, click-through; can be turned off). Colour temperature per monitor (warm / neutral / cool / 3000-9300 K) on the gamma ramp under the night tint - restore.json first, weaker ramp when Windows refuses, back on quit / after a crash; tray submenu, hotkey, pipe `temp`, Hub ids `temp-*`. Game profiles set colour temperature too. Hotkeys: Only this screen follows the pointer, All screens back, Save this window layout, colour cycling, "Suggest free keys" button |
| **1.3** | A cleaner, calmer look matching Hallow Hub: text tabs with the accent underline, Settings and a More menu on the right, a slim status line, the monitors drawn as Windows arranges them (click one for its settings), borderless cards, quiet buttons and chips, muted section labels, slim scroll bars, a calmer notice; light and dark, works at the minimum width |

## Ideas

| Idea | Notes |
|---|---|
| Per-monitor sun curves | 1.1 sets every monitor to the same level; an offset or own day / night levels per monitor |
| Ambient light sensor | Windows' sensor API on laptops that have one; external monitors follow the panel |
| Fade the night tint | The night tint (and 1.2's colour temperature) switch in one step; a ramp fade needs care with Windows' gamma limits |
| Colour temperature follows the sun | Warm in the evening, neutral by day - 1.2 has the manual setting and night mode's schedule |
| More VCP controls | Sharpness (0x87), black equalizer / low blue light (vendor codes, e.g. BenQ's) - only where listed, needs per-vendor names |
| Input switching from the flyout / hotkey | 1.1 has it on the Monitors page and the pipe; a hotkey would need its own confirmation |
| Per-app rules for apps not running yet | 1.1 picks from programs with a window open; typing an exe name |
| Per-monitor DPI windows | WPF per-monitor DPI needs an app manifest next to the exe |
| Hub / Setup / Remote integration | See README "What Hub, Setup and Remote need to add later" (Hub's wheel: `invoke wheel-up` / `wheel-down` is ready) |
