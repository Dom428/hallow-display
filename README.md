# Hallow Display

Monitors done right on Windows 11: brightness for every monitor from the tray, per-game display profiles that always put
your settings back, window layouts that come back with your monitor setup, night mode per monitor and "only this screen".
Part of the Hallow family (tray or Hallow Hub's one icon, the family pipe, `status.json`, `theme.json` light / dark + accent,
crash reports on this PC, updates from GitHub that ask first).

## What's new in 1.9

- **A new look: neutral black or clean white, with rounder corners.** The pages are icons in a slim bar on the left (hover for the
  name): Monitors, Brightness, Game profiles, Layouts, Night & colour and HDR at the top, **More** (...) and **Settings** at the
  bottom. The blue stays for the main action, the sliders and what's on. The tray flyout, the dialogs, the profile editor and the
  brightness indicator match.
- Same everything else: every button, hotkey, setting, pipe command, menu id and status.json field is unchanged.

## What's new in 1.8

- **Picture mode and sharpness in game profiles** (Game profiles > Edit...): a profile can also set the monitor's own
  *Picture mode* (VCP 0xDC) and *Sharpness* (0x87) while the game runs. Both are *leave as is* until you pick something, and
  they only show on monitors that report them, with only the picture modes the monitor lists. When the game closes - or on the
  next start after a crash - the values from before go back like the rest of the profile.
- **The picture mode goes first, both ways**, because on some monitors it resets brightness, contrast and sharpness. Those are
  remembered as well whenever a profile changes the picture mode, and put back after it.
- **If the old value can't be read, that setting isn't changed at all** (it couldn't be put back); the profile's result says so.
  The same goes for a picture mode the monitor doesn't list. A monitor that's unplugged or stops answering doesn't hold up the others.
- Fixed: brightness set with a slider or hotkey could go out again a moment after a game profile had set its own.
- The profile editor fits its narrowest window: refresh rate and brightness were cut off on the right.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.
- **Not tried on real monitors yet**: all of this is tested on made-up monitors only (see *Honest limits*).

## What's new in 1.7

- **Per-app rules for programs that aren't running** (Layouts > Per-app rules): type the program's name (`discord`,
  `Discord.exe`) or **Choose .exe...** to pick its file - it doesn't have to be open. Only the name is kept; the file is never
  opened or started. Shortcuts (`.lnk`), `.bat` / `.msi` files, folders and wildcards are refused with the reason under the
  field. A rule for a program that isn't open says *not open now - waits for it* and works the first time it opens. Programs
  open now are still one click away as quiet chips (*Open now*). Enter in the name box adds the rule. Pipe `rules list`,
  `rules add <program> <monitor> [place]`, `rules remove <program>`.
- **Sharp on every monitor (per-monitor DPI)**: the exe now carries an app manifest (PerMonitorV2) and WPF scales each window
  to the monitor it's on, so the window, the tray flyout, the OSD and the dialogs are drawn at 125 %, 150 %, 200 % ... instead
  of being stretched, and re-scale when moved to a monitor with another scale. The flyout, OSD and notice are placed **in real
  pixels next to the tray** (on the monitor with the taskbar), and the input-switch question and the 15-second test are
  **centred in real pixels on their monitor at its own scale** - on mixed-DPI setups they no longer sit off-centre.
- **Sharpness and picture mode** (Monitors page): a *Sharpness* slider (VCP 0x87) where the monitor lists it and answers with
  its range, and a *Picture mode* list (VCP 0xDC: Standard, Movie, Games ... - only the modes it lists; the shop-window
  *Demonstration* mode is never offered). Hidden on monitors that don't list them. The **maker's own codes** (0xE0-0xFF -
  low blue light and similar settings often live there) are named under the monitor but **never written**: they differ from
  maker to maker. Pipe `sharpness <monitor> <0-100>`, `picture <monitor> [<mode>]`; `caps` adds `sharpness`, `pictureModes`,
  `makerCodes`; status.json per monitor `sharpness`, `sharpnessSupported`, `pictureMode`, `pictureModes`, `makerCodes`.
  `--probe` (read only) lists them too.

## What's new in 1.6

- **Switch a monitor's input from the tray flyout**: under each monitor that lists its inputs over DDC/CI (VCP 0x60) the
  flyout shows them as chips, the one in use marked. Picking another one **asks first** - and the question appears **on a
  monitor that will still show the PC** (another screen of its own, the main one first; a duplicate of the same picture if
  that's all there is; never a screen blacked out by Only this screen unless nothing else is left). It says which screen goes
  away, where you'll still see the PC, and **how to come back**: the monitor's own input / source button and the input it's on
  now (Hallow Display can't switch it back once the PC no longer reaches it). Cancel is focused; when it's your **only screen**
  the question says so and the button is red. The Monitors page's *Switch...* uses the same question now.
- **Input hotkeys** (Settings > Hotkeys > *Switch a monitor's input*, **none set at first**): one per monitor and input it
  lists. Every press asks first, the same way; **not while a game runs** (the question would cover it - a short notice says
  so). Saved with the other keys as `input:<monitor id>:<input in hex>`; status.json lists them under `hotkeys`.
- **Evening colour per monitor** (Night & colour > Colour follows the sun > *Evening per monitor*): give a monitor its *Own*
  evening colour (3000-6500 K) - a warm TV can stop at 5000 K while the desk monitors go to 4000 K. **By default every monitor
  uses the shared evening** as in 1.5, so nothing changes for you, and 1.5 settings files load as they are. A duplicated
  screen follows the picture it shows; a monitor is still never made cooler than its own colour.
- Pipe `tempsun evening <monitor> <3000-6500|shared>`; status.json per monitor `eveningKelvin` and `eveningOwn`
  (`tempSun.eveningKelvin` is still the shared one).

## What's new in 1.5.1

- **Hallow's own dialogs instead of Windows' plain message boxes**: deleting a game profile, the update prompt, "Suggest free
  keys" and every "couldn't change that" message now appear as a card over the dimmed window, in light and dark, with verb
  buttons ("Delete profile" / "Keep it", "Install now" / "Not now", "Close"). Deleting is red and "Keep it" is focused; Esc
  cancels, Enter picks the focused button. Same questions, same answers - nothing about your monitors changes.

## What's new in 1.5

- **Colour temperature follows the sun** (Night & colour page, *off by default*): warm in the evening, each monitor's **own**
  colour temperature by day (neutral unless you set one), gliding around sunset and sunrise with the place and glide from
  Brightness > Follow the sun. Evening colour 3000-6500 K (default 4500 K), never cooler than a monitor's own. It uses the same
  ramp as night mode (restore.json first, night tint on top, put back on quit / after a crash) and, like the brightness
  schedule, **holds still while a game runs** (and while a game profile is on) and catches up afterwards. A game profile's
  colour still wins. Pipe `tempsun on|off` / `tempsun`; Hub menu id `tempsun`.
- **Fade the night tint and colour temperature** (Night & colour > Fade: off, 1, 3, 10, 30 s or 1 minute; default off = one
  step as before): each step is a full ramp on top of the monitor's own, ~16 a second. **Within Windows' gamma limits**: if
  Windows refuses a step on the way, the fade stops and the end is laid in one step with the usual weaker-tint fallback; later
  fades on that monitor never try past a ramp Windows already refused (forgotten after a display change). A fade turned around
  half way glides back from where it is; a 30-second re-lay doesn't cut a fade short; quit / update / crash never fade (every
  ramp goes back at once; restore.json is kept until a fade back has finished).
- **Sun curve per monitor** (Brightness page, *Sun curve per monitor*): move a monitor's curve up or down (-40 to +40 %, both
  ends) or give it **its own day and night levels**. Duplicated screens have their own row. The pause during games, the 5 %-a-
  minute catch-up and the hold after a change by hand work per monitor.
- **Light sensor** (Brightness page, only shown working on PCs that have one): *Follow the room's light instead of the sun* -
  Windows' `Windows.Devices.Sensors.LightSensor`, reached from .NET 4.8's own WinRT support by reflection (no package, no extra
  reference). Read every 5 s only while it's switched on, smoothed, on a log scale (dark room = night level, ~400 lux and more =
  day level), changes under 3 % ignored, 5 % per step; same per-monitor curves; paused during games; a change by hand holds it
  half an hour. No sensor (or no reading): the sun is used. `--probe` reports the sensor (read only).
- status.json: per monitor `sunLevel`, `sunCurve`; `auto.source` (`sun` / `sensor`), `auto.sensorOn`, `auto.sensor`, `auto.lux`;
  `tempSun {on, active, eveningKelvin, pausedForGame}`; `tintFadeS`.

## What's new in 1.4

- **Colour profiles (ICC)** (Night & colour page): each monitor's colour profile in use (yours, or Windows' default), every
  profile installed in Windows' colour folder, **switch** a monitor to another one and **Reset to default**. Only your own Windows
  account's setting changes (Windows' per-user colour settings, `mscms` `Wcs*` calls - no admin; other accounts keep theirs), and
  each switch or reset is a **15-second test** like a new resolution: the profile before goes into `restore.json` first, *Keep
  changes* keeps it, doing nothing / *Go back* / a crash puts it back. Reset = stop using your own profile for that monitor, so
  Windows' system-wide default (or sRGB when there is none) applies again. *Open Windows' Colour Management* for adding or
  removing profiles.
- **HDR page** (new tab, pipe `open hdr`): per monitor the HDR state, the **SDR content brightness** Windows uses in HDR (read
  with `DisplayConfigGetDeviceInfo` - shown in nits and as Windows' slider position; *shown, not changed*: there's no supported
  way for another app to set it), an **HDR switch** (the same 15-second test as the Monitors page), *Windows' HDR settings*, and a
  **five-step calibration guide** with *Open Windows HDR Calibration* when it's installed or *Get Windows HDR Calibration* (its
  Microsoft Store page) when it isn't - nothing is downloaded.
- status.json: per monitor `iccProfile` (file name) and `sdrNits` (-1 when HDR is off or unknown).
- Update notices show patch versions in full (v1.4.1 instead of v1.4).

## What's new in 1.3

- **A cleaner, calmer look matching Hallow Hub**: text tabs along the top (Monitors, Brightness, Game profiles, Layouts,
  Night & colour) with the accent underline, Settings and a More menu (save / put back the layout, night mode, stop the game
  profile, check for updates, crash reports, quit) on the right, and a slim status line at the bottom (game profile, 15-second
  test, night mode, follow the sun). The Monitors page opens with your monitors drawn as Windows arranges them - click one to
  jump to its settings. Cards without outlines, quiet buttons for row actions, calm chips, muted section labels, slim scroll
  bars and a calmer notice; light and dark both, and the window still works at its narrowest. Nothing else changed.

## What's new in 1.2

- **Brightness OSD**: when a hotkey, scrolling over the tray icon (or Hub's wheel) or a preset changes brightness, a small
  indicator shows near the tray on the main monitor - one bar when every monitor is at the same level, else a row per monitor
  (up to four), the preset's name as its title - and fades after ~1.6 s. It never takes focus, clicks go through it, and it is
  **never shown while a full-screen game (or any full-screen app) is in front**. Settings > Brightness can turn it off (then the
  1.1 notice is used). Sliders you drag don't show it (you're looking at them).
- **Colour temperature per monitor** (Night & colour page, the tray's *Colour temperature* menu, a hotkey, the pipe, Hub's menu):
  **Warm (5000 K), Neutral (6500 K), Cool (7500 K)** or your own with a slider (3000-9300 K). It's the same gamma ramp as night
  mode: **monitor's own ramp x colour temperature x night tint**, so night mode still works on top and an ICC calibration curve
  stays underneath. Same safety as night mode: the original ramp goes into `restore.json` before the first change, a weaker
  ramp is tried when Windows refuses the full one (and the page says how much it allowed), every ramp goes back on quit and
  after a crash on the next start, and it's re-laid every 30 s (Windows resets ramps on sleep and UAC prompts).
- **Game profiles can set colour temperature**: a "Colour" row per monitor in the profile editor (Don't change / Warm /
  Neutral / Cool / 4000 / 5500 / 8500 K). While the game runs it wins over the monitor's own setting; when the game closes the
  monitor's own colour (and night mode) come back. The profile's summary says what it set.
- **Hotkeys**: 1.1 already had *Only this screen* and *Put windows back* keys (empty by default, like every key here). 1.2 makes
  **Only this screen follow the pointer** (press it on another screen and that one stays on instead; on the kept screen it brings
  every screen back), and adds **All screens back**, **Save this window layout** and **Colour: warm / neutral / cool** (for the
  screen with the pointer). **Suggest free keys** (Settings > Hotkeys, a button - never automatic) fills the *empty* boxes for
  brighter / dimmer / only this screen / all screens back / put windows back with Ctrl+Alt+Shift+Up / Down / O / A / L, skipping
  any key already used, any family key, any that types a character on your keyboard (AltGr) and any another app holds.
- Pipe: `temp <monitor|all> <warm|neutral|cool|3000-9300>` and `temp`; Hub menu ids `temp-warm` / `temp-neutral` / `temp-cool`
  and `screens-back` (invoke only); status: per monitor `colourTemp`, and `osd`.

## What's new in 1.1

- **Smooth fades** (Brightness page, 0-1 s, default 0.4 s): presets, hotkeys, Hub and the sun schedule glide to the new level.
  A fade only keeps updating the *wish*; the 150 ms-per-monitor DDC throttle still decides what goes over the cable, so a
  1-second fade is about 5 writes and always ends exactly on the target. Sliders you drag and the tray wheel still move at once.
- **Brightness presets**: Day (80 %), Night (25 %), Movie (50 %) - levels editable - and your own ("Save current levels as a
  preset", one level per monitor). One click in the flyout or the tray menu, hotkeys (Day / Night / Movie / Next), the pipe
  (`preset <name>`) and Hub's menu (`invoke preset-<id>`).
- **Follow the sun**: brightness glides from a night level to a day level around sunrise and back around sunset (30-120
  minute glide, centred on the sun). Sunrise / sunset are worked out on this PC from a **city on a built-in list (131 places)
  or "lat, long" you type** - no location service, nothing goes online. It **pauses while a game runs** (and while a game
  profile is on) and catches up 5 % a minute afterwards; a change by hand holds it until the next glide.
- **The monitor's own menu over DDC/CI**: **input switching** (VCP 0x60), **volume** (0x62), **colour preset** (0x14) and
  contrast - only codes (and, for inputs and presets, only values) the monitor lists in its capabilities string. Switching
  the input always asks first ("this screen goes away"); over the pipe it needs the word `confirm`.
- **Hub's wheel**: `invoke wheel-up` / `invoke wheel-down` (half a hotkey step per notch, at once) and
  `brightness all +5` / `-5` (relative) - see "What Hub ... need to add later".
- **Layouts**: a **Restore a layout** picker in the tray menu (this setup's layout and every named one); **per-app rules**
  ("always put Discord on the left half of the DELL") applied once when the app's window appears - never to games,
  full-screen or admin windows, and nothing moves while a game runs.
- **Duplicate (clone) mode**: each physical monitor showing the same picture gets **its own brightness slider** (and its own
  monitor-menu controls) - DDC/CI per physical monitor.
- Fixes: capabilities strings like `60(0F 11 12 13)62` (no space after a value list - the ZOWIE XL2540K sends this) lost both
  0x60 and 0x62 in 1.0; DDC standby now uses `05` when a monitor lists only `D6(01 05)` (ZOWIE XL2731). `--probe` also prints
  the listed VCP codes, inputs, volume and colour presets (still read only).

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

Per monitor a profile can set **resolution, refresh rate, HDR, brightness** and (1.8, where the monitor reports them) **picture mode and
sharpness** ("Don't change" by default):

1. **restore.json first**: the "before" of everything that will change is written and flushed to disk before any hardware
   call. If it can't be written, nothing is changed.
2. Then **modes** (only modes the monitor reports through `EnumDisplaySettings` - never raw modes - and
   `ChangeDisplaySettingsEx(CDS_TEST)` must say yes first), then **HDR** (`DisplayConfigSetDeviceInfo`), then
   **picture mode, brightness, sharpness** (1.8: the picture mode first, it can reset the others; one command per monitor per
   150 ms, 800 ms after a picture mode).
3. When the game closes: **picture mode, brightness, contrast, sharpness**, then **HDR, modes**, and then that part of `restore.json` goes.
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
| `ping` | `ok {"app":"Display","version":"1.5","look":"dark"}` |
| `status` | `ok <status.json>` |
| `open [monitors\|brightness\|games\|layouts\|night\|hdr\|settings\|flyout]` | `ok` (1.4: `hdr`) |
| `brightness <monitor\|all> <0-100>` (monitor = number, id or part of its name; fades) | `ok {"set":[{"monitor":1,"brightness":40}],"skipped":[{"monitor":3,"reason":"no brightness control"}]}` |
| `brightness <monitor\|all> +n\|-n` (1.1: relative, at once - Hub's wheel) | same as above, with each monitor's new level |
| `preset <name\|next>` / `preset list` / `preset save <name>` (1.1) | `ok {"preset":"Night","set":[...],"skipped":[...]}` / `ok {"presets":[{"id":"day","name":"Day",...}]}` |
| `auto on\|off` / `auto` (1.1: follow the sun) | `ok {"auto":true,"level":62,"text":"Now 62% - London, UK: sunrise 07:41, sunset 15:55"}` |
| `input <monitor>` / `input <monitor> <input> confirm` (1.1) | `ok {"monitor":2,"inputs":[{"value":"0F","name":"DisplayPort 1","current":true},...]}` / `ok {"monitor":2,"input":"HDMI 1"}` - without `confirm`, an error that says why |
| `volume <monitor> <0-100>` / `contrast <monitor> <0-100>` / `colour <monitor> [<preset>]` / `caps <monitor>` (1.1) | `ok {"monitor":2,"volume":45}` ... `caps` = the listed VCP codes, inputs and presets (from the cache, no DDC traffic) |
| `layout list` (1.1) / `rules apply` (1.1) | `ok {"layouts":[{"name":"Work",...}]}` / `ok {"moved":1,"skipped":0,"alreadyThere":2}` |
| `rules list` / `rules add <program> <monitor> [keep\|max\|left\|right\|top\|bottom]` / `rules remove <program>` (1.7; the program doesn't have to be running, a name or an .exe path) | `ok {"rules":[{"program":"obs64","monitor":"LG TV SSCR2","monitorId":"...","place":"max","on":true,"running":false}],"on":true}` / `ok {"program":"obs64","place":"left"}` / `ok {"removed":"obs64"}` |
| `sharpness <monitor> <0-100>` / `picture <monitor> [<mode>]` (1.7, only where listed) | `ok {"monitor":2,"sharpness":60}` / `ok {"monitor":2,"pictureModes":[{"value":"00","name":"Standard","current":false},...]}` / `ok {"monitor":2,"pictureMode":"Movie"}` |
| `profile apply [<game>]` / `profile restore` | `ok {"active":"ELDEN RING","problems":null}` / `ok {"restored":true,...}` |
| `layout save [<name>]` / `layout restore [<name>]` | `ok {"saved":12,"name":null}` / `ok {"moved":9,"skipped":2,"alreadyThere":4,"notOpen":1}` |
| `night on\|off` | `ok {"night":true}` |
| `tempsun on\|off` / `tempsun` (1.5: colour temperature follows the sun) | `ok {"tempSun":true,"active":true,"eveningKelvin":4500,"text":"Now 4500 K - London, UK: ...","temp":[{"monitor":1,"kelvin":4500},...]}` - `on` without a place: an error that says why |
| `tempsun evening <monitor> <3000-6500\|shared>` (1.6) | `ok {"set":{"monitor":3,"eveningKelvin":5000,"own":true},"sharedKelvin":4500}` - `shared` = back to the evening every monitor uses |
| `temp <monitor\|all> <warm\|neutral\|cool\|3000-9300>` / `temp` (1.2) | `ok {"set":[{"monitor":1,"kelvin":5000}]}` / `ok {"temp":[{"monitor":1,"kelvin":6500},...]}` |
| `menu` / `invoke <id>` | Hub's tray menu: `flyout`, `up`, `down`, `night`, `only`, `layout-save`, `layout-restore`, `profile-restore`, `settings`; 1.1: `preset-<id>` (`preset-day`, `preset-night`, `preset-movie`, `preset-custom1` ...), `preset-next`, `auto`, `layout:<name>`, `rules-apply`, and (not in the menu) `wheel-up` / `wheel-down`; 1.2: `temp-warm`, `temp-neutral`, `temp-cool`, and (not in the menu) `screens-back`; 1.5: `tempsun` |
| `quit` | `ok`, then every display change is put back and it exits |

- **status.json** (`%APPDATA%\HallowDisplay`): `monitors` (index, id, name, connection, primary, width, height, refresh, hdr,
  hdrSupported, brightness, brightnessVia, brightnessSupported, night), `profileActive`, `game`, `profilesOn`, `profileCount`,
  `testRunning`, `autoLayouts`, `layoutKnown`, `layoutSetups`, `namedLayouts`, `night {on, scheduled, from, to, kelvin}`,
  `onlyThisScreen`, `hotkeys`, `hotkeysTaken`, `trayHosted`, `look`, `lastCrash`. 1.1 adds per monitor `cloneOf` (the index of
  the monitor a duplicate shows), `contrastSupported`, `volume`, `volumeSupported`, `inputSupported`, `input`, `inputs`,
  `colourPresetSupported`; and `fadeMs`, `wheelStep`, `presets`, `lastPreset`, `auto {on, placeSet, level, dayLevel, nightLevel,
  pausedForGame, heldUntil}`, `appRules` (a count). 1.2 adds per monitor `colourTemp` (kelvin; `night` is now true only for the
  night tint, not for a colour temperature) and `osd`. 1.4 adds per monitor `iccProfile` and `sdrNits`. 1.5 adds per monitor `sunLevel` and `sunCurve`, in `auto` `source`, `sensorOn`, `sensor`
  and `lux`, and `tempSun {on, active, eveningKelvin, pausedForGame}`, `tintFadeS`. 1.6 adds per monitor `eveningKelvin` and `eveningOwn`, and input hotkeys in `hotkeys`. 1.7 adds per monitor `sharpness` (-1 = none), `sharpnessSupported`, `pictureMode`, `pictureModes` and `makerCodes`. **No window titles, programs or hashes** (not even the rules' programs - only the pipe's `rules list` names them, on this PC).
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
  - **Scroll over the icon (ready on Display's side since 1.1)**: scroll-over-icon is off while Hub hosts the icon, so Hub
    should forward each wheel notch over its icon to Display as **`invoke wheel-up`** / **`invoke wheel-down`** (half the
    user's hotkey step - `status.wheelStep` - applied at once, no fade, exactly what scrolling over Display's own icon does).
    `brightness all +5` / `-5` also works for a fixed step. Display coalesces bursts itself (one DDC write per 150 ms per
    monitor), so Hub can send one command per notch without throttling; skip it while a full-screen app is in front, like
    Display does. Hub's own wheel hook should only be on while the pointer is over its icon. Wiring: in Hub's tray wheel
    handler, `Family.Send("Display", delta > 0 ? "invoke wheel-up" : "invoke wheel-down", 1000)` when Display is the app that
    owns the wheel (e.g. a "Wheel over the Hallow icon: Display brightness / Mixer volume" setting).
  - Hub's menu: the `menu` reply now has preset items (`preset-day` ...), `auto` and `layout:<name>` items - shown as they come.
  - `FamilyRestart` restarts it after updates with `--tray` like the others. Before killing it, send `quit` (it puts display
    changes back; a hard kill is still safe because of `restore.json`, but the tint / mode would stay until the next start).
- **Hallow Setup**
  - `src\Setup.cs` - `Apps`: `new HallowApp { Name = "Display", Icon = "display", Desc = "Brightness for every monitor, per-game resolution / refresh / HDR, window layouts per monitor setup, night mode" }`;
    repo `Dom428/hallow-display`; start with Windows = `"<exe>" --tray`.
  - `src\icons\display.png` for the catalogue; `Uninstall.cs` note: "Any display change it made is put back first."
  - Uninstall must call `HallowDisplay.exe --cmd quit` before stopping the process (the package's `Uninstall.ps1` does).
- **1.2 for Hub / Remote**: colour buttons (`temp all warm|neutral|cool`, or `invoke temp-warm` ...) and "All screens back"
  (`invoke screens-back`); `status.monitors[].colourTemp` for a per-monitor display.
- **Hallow Remote** - a "Display" panel: a brightness slider per monitor from `status.monitors` (`brightness <index> <n>`,
  greyed where `brightnessSupported` is false), All, Night mode on / off, Only this screen (`invoke only`), Put windows back
  (`layout restore`, named layouts from `status.namedLayouts`), Stop the game profile (`profile restore`). 1.1: preset buttons
  from `status.presets` (`preset <id>`), Follow the sun on / off (`auto on|off`, greyed while `status.auto.placeSet` is false),
  and duplicate screens are ordinary rows (`cloneOf` says which picture they show). Input switching should stay off Remote (or
  behind its own confirmation) - the screen goes away. Remote never gets window information - there's no command that returns it.

## Honest limits

- **1.5 on real hardware**: the light sensor was **not tried on a PC that has one** (the development PC is a desktop; the tests use
  a fake sensor and never ask Windows' real one) - the reflection path (`Windows.Devices.Sensors.LightSensor, Windows,
  ContentType=WindowsRuntime`, `GetDefault()`, `GetCurrentReading().IlluminanceInLux`) is from Windows' documentation and was only
  checked to resolve on .NET 4.8; treat it as beta. Fades and colour-follows-the-sun were tested on fake gamma ramps with a fake
  "Windows limit", not on real monitors: how smooth a fade looks depends on the driver (each step is a `SetDeviceGammaRamp`;
  some drivers flicker or ignore ramps). The sun / sensor curves move brightness in the same 150 ms-throttled DDC/CI steps as before.
  Colour follows the sun uses one place for every monitor; there's no per-monitor evening colour.

- **Colour profiles and the HDR helper (1.4) were not run on a real monitor during development** (the safety rules forbid changing
  real display settings): the switch / reset / restore logic is tested with a fake colour system, and the Windows calls (per-user
  `WcsSetDefaultColorProfile` / `WcsSetUsePerUserProfiles` on the monitor's device key, `DISPLAYCONFIG_DEVICE_INFO_GET_SDR_WHITE_LEVEL`,
  the HDR Calibration app id and `ms-settings:display-hdr`) are written from Windows' documentation - treat them as beta. A switch
  associates the profile with the monitor for your account; *Go back* restores the default and the per-user switch but leaves that
  (inactive) association. The list is SDR (ICC) profiles; in HDR Windows uses its advanced-colour profile instead. With night mode
  or a colour temperature on, Hallow Display keeps laying its ramp on the curve it saved first - switch them off before moving to a
  calibrated profile. Auto HDR and SDR content brightness stay in Windows' HDR settings (no supported API to change them).

- **Colour temperature (1.2)** has the same limits as night mode: **nothing in HDR** (Windows ignores ramps there), some drivers
  ignore ramps, Windows may allow only part of a strong change (3000 K or 9300 K), and Windows' Night light / f.lux / GPU colour
  settings also use the ramp - use one. "Cool" can't raise blue above full, so it lowers red and green a little instead: the
  picture gets a touch dimmer. Duplicated (clone) screens share one ramp. It isn't calibration - use a colorimeter and an ICC
  profile for accurate colour (Hallow Display keeps that curve underneath).
- **OSD (1.2)** sits next to the tray on the monitor with the taskbar (1.7: placed in pixels at that monitor's own DPI);
  "full screen in front" is Windows' own notification state (busy / Direct3D full screen / presentation mode), so a borderless
  game Windows doesn't report as full screen may still see it.

- **DDC/CI isn't everywhere.** Many monitors ship with DDC/CI off (turn it on in the OSD); TVs rarely support it; USB /
  DisplayLink docks, many KVM switches, some HDMI-to-DP adapters, HDMI splitters and some Thunderbolt docks don't pass it;
  wireless (Miracast) displays never do. Some monitors answer reads but ignore writes, or need a moment after waking up.
- **Duplicate (clone) mode** (1.1): each physical monitor gets its own slider, but Windows' DDC/CI API hands out the physical
  monitors behind one Windows monitor in its own order, with no name attached - Hallow Display assumes it matches the display
  paths' order. If two duplicated monitors' names look swapped, rename them (Monitors page). Modes, HDR, the night tint and
  layouts stay with the shared picture.
- **Input switching** (1.1) takes the screen away: the monitor shows the other input (or "no signal"), the PC can no longer
  reach it over that cable, and only the monitor's own buttons bring it back. Windows may also treat it as unplugged and move
  windows. Inputs are only what the monitor lists; vendor-specific values (the ZOWIE XL2540K lists `0x13`) are shown by number,
  not guessed. Some monitors list inputs they don't have, or ignore 0x60 writes. 1.6's question shows on another screen and
  (1.7) is centred there in pixels at that screen's own DPI.
- **Sharpness / picture mode** (1.7) only where listed; sharpness is a percent of the range the monitor answers with (often
  0-10 or 0-4, so a few positions do the same). Picture modes are the standard MCCS names; a monitor may call them something
  else in its own menu, and changing one may reset its brightness / contrast. The maker's own codes (0xE0-0xFF) are only listed.
- **Picture mode / sharpness in game profiles** (1.8) **have not been tried on a real monitor** (development never changes real
  display settings): the order, the restore and the failures are tested on made-up monitors. Not known yet: how long real monitors
  need after a picture mode change (Hallow Display waits 0.8 s, so a game's start or end can hold its window up for about a second),
  which ones lock the picture mode while HDR is on, and what each mode resets. Settings Hallow Display doesn't read (colour
  preset, the maker's own settings) are not put back if a picture mode changes them. If a monitor is unplugged when the game closes, its
  old values are not put back later - as for the rest of a profile; the result says which monitor.
- **Volume / colour presets** (1.1) only where listed; volume needs speakers or a headphone jack on the monitor. A colour preset
  change may reset the monitor's own brightness / contrast (Hallow Display reads them again on "Check again").
- **Follow the sun** (1.1): the built-in list has 131 cities - for anywhere else type coordinates. Times are computed for
  this PC's time zone (a city in another time zone gives that place's sun at this PC's clock). Accuracy is about a minute.
  1.5 adds a curve per monitor (an offset or its own levels).
- **Per-app rules** (1.1) are applied once per window, ~1.5-3.5 s after it appears (rules are checked every 2 s, only while
  any rule is on). An app that repositions itself later wins; UWP / packaged apps may ignore placement (as for layouts).
  1.7: a rule matches the program's exe name (a launcher that starts a differently named exe needs a rule for that one).
- **Caps cache** (1.1): the first 1.1 start asks each DDC/CI monitor for its capabilities once more (1.0's cache didn't keep the
  whole string) - a second or two per monitor, off the UI thread.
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
- **Only this screen** follows the pointer (1.2): with the keyboard only, the pointer's screen is the one used. Overlays can be covered by other "always on top" windows; the overlay doesn't turn the panel off (an
  OLED still shows black, not off) unless DDC standby is chosen.
- **Per-monitor DPI** (1.7): every window re-scales when it moves to a monitor with another scale. Without the embedded manifest
  (an old copy), Hallow Display still asks Windows for per-monitor v2 at start. The flyout picks the monitor with the taskbar;
  a taskbar that auto-hides or sits on top is handled by Windows' work area, as before.

## Build and test

```powershell
.\build.ps1          # HallowDisplay.exe (Windows' own .NET Framework 4.8 csc, C# 5 - nothing to install)
.\build.ps1 -Tests   # also tests\DisplayTests.exe
tests\DisplayTests.exe
HallowDisplay.exe --snap snaps   # dark + light PNGs of every window from made-up monitors
```

Every hardware call goes through `IDisplayHardware` / `IWindowSystem` / `IProcessSource` (`src\Hardware.cs`). Tests, `--snap`
and test mode (`HALLOW_DISPLAY_TESTDIR` = data folder, its own pipe and mutex, no hotkeys, no tray) use **fake** monitors
(a laptop panel on WMI, a DisplayPort monitor with DDC/CI and HDR, an HDMI TV without DDC/CI; 1.1's tests and `--snap` also
duplicate the DisplayPort monitor onto a second physical screen), fake windows and fake processes - they never change a real
mode, HDR state, gamma ramp, brightness, input, volume, power state or window. Tests delete every file they write.
`tests\NewTests.cs` (1.1) checks fades against the throttle, presets, the sun maths against published tables, the brightness
schedule, VCP parsing (including the capabilities strings real ZOWIE XL2540K / XL2731 monitors send), per-app rules and clone mode.
`tests\Tests14.cs` (1.4) checks colour profile switches / resets as 15-second tests (restore.json first, Keep, Go back, crash restore,
refusals, a 1.3 restore.json), SDR content brightness, the HDR and colour-profile pages, status and the update version text - with
a fake colour system. `tests\Tests15.cs` (1.5) checks per-monitor sun curves, the light-sensor maths and behaviour (a fake sensor), colour that follows
the sun (off by default, restore.json first, held during games), ramp fades (steps, a step Windows refuses, the clamp, quit during a
fade) and older settings files. `tests\Tests12.cs` (1.2) checks the colour-temperature maths and ramps (with night mode on top, restore.json first, crash restore,
game profiles), the OSD (content, placement, never over a full-screen game) and the new hotkeys / pipe / menu / status - on fake
monitors only. `tests\Tests16.cs` (1.6) checks the input-switch question (where it goes - never the screen that switches, red
when it's the only one - and the way back), that nothing switches without a yes or during a game, the flyout's input chips and
the input hotkey rows (none by default), and evening colour per monitor (default = shared, 1.5 settings files, duplicates, pipe,
status, the page) - the question is answered by the test, never shown, and no real hotkey is registered.
`tests\Tests18.cs` (1.8) checks picture mode and sharpness in game profiles: the order both ways, a picture mode that resets the other
controls, crash restore, old values that can't be read or put back, unplugged / silent monitors, the pauses, 1.7 files and the editor.
Icons: `tools\gen-icons.ps1` copies Font Awesome Free path data from the sibling apps' `Icons.g.cs` (nothing downloaded);
`tools\make-icon.ps1` draws `src\hallow.ico`.

Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. - CC BY 4.0 (`FontAwesome-LICENSE.txt`).
