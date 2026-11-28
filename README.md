# Hallow Display

Monitors done right on Windows 11: brightness for every monitor from the tray, per-game display profiles that always put
your settings back, window layouts that come back with your monitor setup, night mode per monitor and "only this screen".
Part of the Hallow family (tray or Hallow Hub's one icon, the family pipe, `status.json`, `theme.json` light / dark + accent,
crash reports on this PC, updates from GitHub that ask first).

## Brightness

- **Tray flyout** (click the icon): one slider per monitor, named from the monitor's EDID ("DELL S2721DGF"). Monitors that share
  a name get "(left)", "(middle)", "(right)" (or "(top)" / "(bottom)"), and you can give any monitor your own name. An
  **All monitors** slider sets every controllable monitor to the same level. Each row has an "only this screen" button.
- **Scroll over the tray icon** to dim / brighten every monitor (half the hotkey step per notch). Windows doesn't send wheel
  messages to tray icons, so a low-level mouse hook is installed **only while the pointer is over the icon** (checked every
  150 ms) and removed as soon as it leaves; never while a full-screen app is in front or while Hub hosts the icon.
- **Hotkeys**: brighter, dimmer, night mode, only this screen, put windows back - **all start empty**, because the obvious
  keys are taken by the family (Hallow Mixer: Ctrl+Alt+PageUp / PageDown / Up / Down / M / O / 0-9; Hallow Capture:
  Ctrl+Alt+V and Ctrl(+Alt/Shift)+PrtSc; Hallow Clips: Ctrl+Alt+P). The recorder refuses those, Win+ keys, and Ctrl+Alt
  combinations that type a character on AltGr keyboards. Ctrl+Alt+Shift+Up / Down are a good free pair.
- The main window's **Monitors** page has brightness and (where offered) contrast sliders, resolution, refresh rate and HDR.

### How DDC/CI works here

DDC/CI is a slow I2C link inside the video cable. Windows exposes it through `dxva2.dll`:
`GetPhysicalMonitorsFromHMONITOR` gives a handle per monitor, `GetVCPFeatureAndVCPFeatureReply` reads a VCP code (0x10
brightness, 0x12 contrast) with its maximum, `SetVCPFeature` writes one, and `CapabilitiesRequestAndCapabilitiesReply`
returns the MCCS capabilities string (`vcp(02 04 10 12 ... D6(01 04 05))`).

- **Throttled and coalesced**: a slider only *asks* for a value. Each monitor keeps just the newest wish; a write goes out at
  most once per **150 ms per monitor**, measured from the *end* of the previous write (a write itself takes ~40-60 ms). A value
  the monitor already has is never re-sent, and a monitor that fails three writes in a row isn't hammered until you move the
  slider again. 101 slider steps in 1.5 s became 9 writes in the tests.
- **Capabilities are cached** in `caps.json` (per monitor, for 30 days): the capabilities request alone takes a second or two.
  "Check again" asks anew (after you turn DDC/CI on in the monitor's menu, or change the cable).
- **Laptop panels** use WMI instead (`root\wmi` `WmiMonitorBrightness` / `WmiMonitorBrightnessMethods.WmiSetBrightness`),
  matched to the panel by its hardware id.
- **No DDC/CI?** The monitor is greyed out with the reason in words; nothing else breaks.
- All DDC work happens off the UI thread; probing at start can take ~2.5 s per monitor.

## Per-game display profiles

A game is found the same way Hallow Mixer finds it: a program started from a game library (Steam libraries from
`libraryfolders.vdf`, XboxGames, Epic, Riot, EA, Ubisoft, `<drive>:\Games`), a game you added, or any exe that has a profile.
Keys are the exe name in lower case (`eldenring`) - the same keys Mixer uses. Launchers and helpers in those folders
(Steam, EA app, anti-cheat services ...) are ignored.

Per monitor a profile can set **resolution, refresh rate, HDR and brightness** ("Don't change" by default):

1. **restore.json first**: the "before" of everything that will change is written and flushed to disk before any hardware
   call. If it can't be written, nothing is changed.
2. Then **modes** (only modes the monitor reports through `EnumDisplaySettings` - never raw modes - and
   `ChangeDisplaySettingsEx(CDS_TEST)` must say yes first), then **HDR** (`DisplayConfigSetDeviceInfo`), then **brightness**.
3. When the game closes: **brightness, HDR, modes** - the reverse - and then that part of `restore.json` goes.
4. **Crash / kill / power loss**: on the next start `restore.json` is found and everything goes back before anything else
   happens. Profile modes are applied without `CDS_UPDATEREGISTRY`, so a reboot also brings your normal mode back.

A step that fails (mode not offered, HDR refused, no brightness control, monitor not connected) is reported in words and
has nothing to undo. Changing a mode or HDR **by hand** uses a **15-second test** like Windows' own dialog: the change is made,
"Keep these display settings?" counts down, and doing nothing (or closing it, or a crash) goes back. Only **Keep** saves the
mode to Windows' settings.

## Window layouts per monitor setup

- A **setup** is the set of connected monitors and their resolutions (`<monitor id>@<w>x<h>|...`). Moving a monitor in
  Windows' arrangement doesn't make a new setup: windows are stored **relative to their monitor**.
- **Automatic**: every 20 s while nothing changes (and no game runs), this setup's layout is saved if it changed.
  `WM_DISPLAYCHANGE` (and work-area changes) are **debounced 2.5 s**; when the settled setup differs and a layout is known for
  it, windows go back 1.5 s later (monitor sleep / wake, docking, unplugging). During a game it waits until the game ends.
- **Manual**: Save layout now, Restore now, and **named layouts** ("Work", "Streaming"), from the tray, the flyout, the pipe or
  a hotkey.
- **Rules**: never moves Hallow Display's own windows, windows on another virtual desktop (cloaked), **full-screen windows and
  the running game**, minimized windows (and windows that were minimized when saved), or **programs running as administrator**
  (Windows wouldn't allow it - checked up front, and an "access denied" at move time is reported, not retried). A window that
  was maximized is maximized on its own monitor again, even if it's maximized on another one now. Everything is kept inside
  the monitor's work area. Windows are matched by handle, then program + window class + a **SHA-1 hash of the title**, then
  program + class when only one fits. **Titles are never stored, shown or sent.** Placement uses `SetWindowPlacement` with
  `WPF_ASYNCWINDOWPLACEMENT`, so a hung program can't hang Hallow Display.

## Night mode and Only this screen

- **Night mode**: a warm tint per monitor through `SetDeviceGammaRamp`, by hand or on a schedule (it may wrap past midnight),
  2700-6500 K. The tint is laid **on top of the monitor's own ramp**, so an ICC calibration curve stays. The original ramp goes
  into `restore.json` before the first change. Windows refuses ramps that stray "too far" from normal (how far depends on the
  PC and the `GdiIcmGammaRange` policy, which Hallow Display never changes); then 85 %, 70 %, 55 %, 40 %, 25 % of the tint are
  tried, and the page says how much Windows allowed. The tint is re-laid every 30 s and after display changes, because Windows
  resets ramps on sleep, UAC prompts and mode changes.
- **Only this screen** uses **black overlay windows** on the other monitors by default. That's the reliable choice: it works
  on every monitor and TV, never takes focus, and Windows keeps the screens connected, so no window moves. DDC/CI power
  (VCP 0xD6 = 04 standby) is an opt-in setting used only when *every* other monitor lists D6 in its capabilities - many
  monitors then drop the link and look unplugged to Windows, which rearranges your windows; a monitor put in standby is
  recorded in `restore.json` and switched back on after a crash.

## Hallow family

- **Pipe** `HallowFamily.Display.<user>` (this Windows user only, never the network); `HallowDisplay.exe --cmd <line>` prints the
  reply (exit 0 ok, 1 error, 2 not running):

| Command | Reply |
|---|---|
| `ping` | `ok {"app":"Display","version":"1.0","look":"dark"}` |
| `status` | `ok <status.json>` |
| `open [monitors\|games\|layouts\|night\|settings\|flyout]` | `ok` |
| `brightness <monitor\|all> <0-100>` (monitor = number, id or part of its name) | `ok {"set":[{"monitor":1,"brightness":40}],"skipped":[{"monitor":3,"reason":"no brightness control"}]}` |
| `profile apply [<game>]` / `profile restore` | `ok {"active":"ELDEN RING","problems":null}` / `ok {"restored":true,...}` |
| `layout save [<name>]` / `layout restore [<name>]` | `ok {"saved":12,"name":null}` / `ok {"moved":9,"skipped":2,"alreadyThere":4,"notOpen":1}` |
| `night on\|off` | `ok {"night":true}` |
| `menu` / `invoke <id>` | Hub's tray menu: `flyout`, `up`, `down`, `night`, `only`, `layout-save`, `layout-restore`, `profile-restore`, `settings` |
| `quit` | `ok`, then every display change is put back and it exits |

- **status.json** (`%APPDATA%\HallowDisplay`): `monitors` (index, id, name, connection, primary, width, height, refresh, hdr,
  hdrSupported, brightness, brightnessVia, brightnessSupported, night), `profileActive`, `game`, `profilesOn`, `profileCount`,
  `testRunning`, `autoLayouts`, `layoutKnown`, `layoutSetups`, `namedLayouts`, `night {on, scheduled, from, to, kelvin}`,
  `onlyThisScreen`, `hotkeys`, `hotkeysTaken`, `trayHosted`, `look`, `lastCrash`. **No window titles, programs or hashes.**
- Hub's one tray icon (`tray-host`, `notify Display\t...`), `theme.json` mode + accent (own accent sky blue `#58A6FF`),
  crash reports in `%APPDATA%\HallowDisplay\crashes` (never sent), updates from `Dom428/hallow-display` releases (SHA-256
  checked, asks first; display changes are put back before installing).
- `HallowDisplay.exe --probe` prints a **read-only** report of the monitors (names, connection, modes, HDR, gamma, DDC/CI
  answers) for bug reports. It changes nothing.

### What Hub, Setup and Remote need to add later (not done here)

- **Hallow Hub**
  - `src\Family.cs` - add `"Display"` to `FamilyTray.Newer` (or `Apps`) so it gets a submenu in a fixed place (the generic pipe
    discovery already works: Display answers `menu` / `invoke`). `Family.DataDir("Display")` is `%APPDATA%\HallowDisplay`
    (roaming, the default branch).
  - `src\FamilyPage.cs` - `FamilyBoard.Layout`: `"Display"` in the "Everyday" group (or "Play" - it's game-aware); `Icon`:
    `"display"`; `Blurb`: "Brightness, game display profiles and window layouts"; privacy filter `Allowed`:
    `{ "Display", new[] { "running b", "profileActive s", "game s", "profileCount n", "layoutKnown b", "testRunning b" } }`
    (plus a monitors summary if the card shows one - names / brightness / refresh / hdr only).
  - Card actions: brightness slider(s) via `brightness all <n>`, Night mode (`night on|off`), "Put windows back"
    (`layout restore`), "Stop the game profile" (`profile restore`).
  - Tray: scroll-over-icon is off while Hub hosts the icon - Hub could forward wheel notches over its icon as `invoke up` /
    `invoke down`.
  - `FamilyRestart` restarts it after updates with `--tray` like the others. Before killing it, send `quit` (it puts display
    changes back; a hard kill is still safe because of `restore.json`, but the tint / mode would stay until the next start).
- **Hallow Setup**
  - `src\Setup.cs` - `Apps`: `new HallowApp { Name = "Display", Icon = "display", Desc = "Brightness for every monitor, per-game resolution / refresh / HDR, window layouts per monitor setup, night mode" }`;
    repo `Dom428/hallow-display`; start with Windows = `"<exe>" --tray`.
  - `src\icons\display.png` for the catalogue; `Uninstall.cs` note: "Any display change it made is put back first."
  - Uninstall must call `HallowDisplay.exe --cmd quit` before stopping the process (the package's `Uninstall.ps1` does).
- **Hallow Remote** - a "Display" panel: a brightness slider per monitor from `status.monitors` (`brightness <index> <n>`,
  greyed where `brightnessSupported` is false), All, Night mode on / off, Only this screen (`invoke only`), Put windows back
  (`layout restore`, named layouts from `status.namedLayouts`), Stop the game profile (`profile restore`). Remote never gets
  window information - there's no command that returns it.

## Honest limits

- **DDC/CI isn't everywhere.** Many monitors ship with DDC/CI off (turn it on in the OSD); TVs rarely support it; USB /
  DisplayLink docks, many KVM switches, some HDMI-to-DP adapters, HDMI splitters and some Thunderbolt docks don't pass it;
  wireless (Miracast) displays never do. Some monitors answer reads but ignore writes, or need a moment after waking up.
  Monitors in **duplicate (clone) mode** share one Windows monitor - only the first one gets a slider.
- **DDC writes wear EEPROM** on some cheap monitors (they save every change); the 150 ms throttle and coalescing keep the count
  low, but holding a hotkey down still makes several writes.
- **Laptop brightness** works only where Windows offers WMI brightness (most laptops; some graphics drivers don't).
- **HDR**: toggling uses `DisplayConfigSetDeviceInfo` - `SET_HDR_STATE` on Windows 11 24H2+, else `SET_ADVANCED_COLOR_STATE`
  (on an SDR display with Auto Color Management that older call may toggle ACM instead of HDR). Windows may refuse HDR at
  some refresh rates / bandwidths (cable, DSC). Games with their own HDR switch may need HDR on *before* they start, so profile
  HDR is applied before the game's first frame only if the game starts slowly enough - toggling HDR while a game is in
  exclusive full screen can make it re-initialise. HDR content ignores gamma ramps, so **night mode does nothing in HDR**.
- **Night mode**: Windows' own Night light, f.lux or GPU control panels also set ramps - use one. Ramps are limited by
  Windows (see above); some drivers ignore them.
- **Modes**: integer refresh rates come from `EnumDisplaySettings` (59 / 119 Hz are the fractional 59.94 / 119.88 Hz modes).
  A mode change makes Windows rearrange windows briefly; the layout feature puts them back when the setup is known.
- **Layouts**: per-monitor-DPI apps may resize themselves after moving to a monitor with a different scale; UWP / packaged
  apps sometimes ignore placement; windows with no title, owned dialogs and tool windows aren't tracked; a maximize may take
  focus (Windows has no "maximize without activating"), which is why it never happens during a game.
- **Only this screen** overlays can be covered by other "always on top" windows; the overlay doesn't turn the panel off (an
  OLED still shows black, not off) unless DDC standby is chosen.
- The main window is WPF at the system DPI (sharp, but not re-scaled when dragged to a monitor with another scale).

## Build and test

```powershell
.\build.ps1          # HallowDisplay.exe (Windows' own .NET Framework 4.8 csc, C# 5 - nothing to install)
.\build.ps1 -Tests   # also tests\DisplayTests.exe
tests\DisplayTests.exe
HallowDisplay.exe --snap snaps   # dark + light PNGs of every window from made-up monitors
```

Every hardware call goes through `IDisplayHardware` / `IWindowSystem` / `IProcessSource` (`src\Hardware.cs`). Tests, `--snap`
and test mode (`HALLOW_DISPLAY_TESTDIR` = data folder, its own pipe and mutex, no hotkeys, no tray) use **fake** monitors
(a laptop panel on WMI, a DisplayPort monitor with DDC/CI and HDR, an HDMI TV without DDC/CI), fake windows and fake processes -
they never change a real mode, HDR state, gamma ramp, brightness, power state or window. Tests delete every file they write.
Icons: `tools\gen-icons.ps1` copies Font Awesome Free path data from the sibling apps' `Icons.g.cs` (nothing downloaded);
`tools\make-icon.ps1` draws `src\hallow.ico`.

Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. - CC BY 4.0 (`FontAwesome-LICENSE.txt`).
