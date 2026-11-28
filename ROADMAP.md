# Hallow Display roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Brightness for every monitor: WMI for laptop panels, DDC/CI (VCP 0x10 / 0x12) for external ones, coalesced and throttled to one write per 150 ms per monitor, capabilities cached, monitors without DDC/CI greyed with the reason. Tray flyout (a slider per monitor named from EDID, "(left)/(middle)/(right)" for repeated names, your own names, All monitors), scroll over the tray icon, hotkeys (none by default - the family's keys are refused). Per-game display profiles (resolution, refresh rate, HDR, brightness; Mixer's game detection and keys) with restore.json written first, apply modes -> HDR -> brightness, restore in reverse, crash recovery on the next start, modes never saved to Windows' settings. 15-second "Keep these display settings?" test for changes from the window (only reported modes, CDS_TEST first). Window layouts per monitor setup (auto every 20 s, WM_DISPLAYCHANGE debounced, put back when a setup returns; named layouts; never moves games, full-screen, minimized, elevated or other-desktop windows; titles only as hashes). Night mode per monitor on gamma ramps (over the calibration ramp, weaker tint when Windows refuses, schedule) and Only this screen (black overlays; DDC standby opt-in). Family: pipe, status.json, Hub's one icon, theme.json, crash reports, updater, `--snap`, `--probe` (read only) |

## Ideas

| Idea | Notes |
|---|---|
| Brightness follows the time of day | A brightness curve next to the night schedule (Twinkle-Tray-style), per monitor |
| Ambient light sensor | Windows' sensor API on laptops that have one; external monitors follow the panel |
| Input switching | VCP 0x60 (input source) from the flyout - risky: a wrong value leaves the monitor on a dead input |
| More VCP controls | Volume (0x62), colour presets (0x14), sharpness - only where the capabilities string lists them |
| Fade brightness / night tint | Small steps over a second instead of a jump (DDC throttle already allows ~6 steps / s) |
| Per-monitor DPI windows | WPF per-monitor DPI needs an app manifest next to the exe |
| Hub wheel forwarding | Hub forwards wheel notches over its icon as `invoke up` / `down` |
| Hub / Setup / Remote integration | See README "What Hub, Setup and Remote need to add later" |
