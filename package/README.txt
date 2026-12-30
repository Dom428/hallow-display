HALLOW DISPLAY 1.9 - monitors done right on Windows 11

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

WHAT'S NEW IN 1.9
- A new look: neutral black or clean white, rounder corners, and the pages as icons in a slim bar on the left (hover for the
  name). More (...) and Settings are at the bottom of the bar. Everything else is where it was.

NEW IN 1.8
- Game profiles can also set the monitor's own picture mode and sharpness while a game runs (Game profiles > Edit...). Both are
  left as they are until you pick something, and only show on monitors that report them, with the picture modes they list.
  When the game closes, the old values go back like the rest of the profile - also on the next start after a crash.
- A picture mode can reset brightness, contrast and sharpness on some monitors, so it goes first and those are put back after it.
  If your monitor doesn't say what a setting is now, Hallow Display leaves that setting alone.
- Not tried on real monitors yet, only on made-up ones. If something looks off after a game, use the monitor's own buttons.
- Fixed: a brightness you set by hand could come back a moment after a game profile had set its own.
- The profile editor fits a narrow window: refresh rate and brightness were cut off on the right.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

NEW IN 1.7
- Per-app rules for programs that aren't open (Layouts page): type the program's name or pick its .exe file. The rule waits
  and puts its window on your monitor the first time it opens. Only the name is kept - nothing is started.
- Sharp on every monitor: windows, the tray flyout and the dialogs are drawn at each monitor's own scale (125 %, 150 % ...),
  and the flyout and questions land in the right spot on setups that mix scales.
- Sharpness and picture mode (Monitors page) on monitors that list them over DDC/CI; hidden on the others. The maker's own
  settings (like low blue light) are named but left to the monitor's own menu.

NEW IN 1.6
- Switch a monitor's input from the tray flyout: each monitor that lists its inputs shows them as chips. Picking one asks
  first, on a screen that will still show the PC, and says how to come back (the monitor's own input / source button).
- Input hotkeys (Settings > Hotkeys, none set at first): one per monitor and input. Every press asks first the same way, and
  they do nothing while a game runs.
- Evening colour per monitor (Night & colour > Colour follows the sun): give a monitor its own evening colour. By default
  every monitor keeps using the shared one, so nothing changes until you pick "Own".

NEW IN 1.5.1
- Hallow's own dialogs instead of Windows' plain message boxes: deleting a game profile, the update prompt and error
  messages appear as a card over the dimmed window, light and dark, with verb buttons ("Delete profile" / "Keep it").
  Deleting is red and the safe choice is focused; Esc cancels. Same questions, same answers.

NEW IN 1.5
- Colour follows the sun (Night & colour page, off until you switch it on): warm in the evening, each monitor's own colour
  by day, using the place you typed for Follow the sun. While a game runs the colour stays where it is.
- Fade (Night & colour page): night mode and colour changes can glide in over 1 second to 1 minute instead of one step.
  If Windows refuses a step on the way, it simply finishes in one step.
- A sun curve per monitor (Brightness page): move a monitor's curve up or down, or give it its own day and night levels.
- Light sensor: on a laptop that has one, brightness can follow the room's light instead of the sun (Brightness page).

NEW IN 1.4
- Colour profiles (Night & colour page): see which colour profile (ICC) each monitor uses, switch to another installed one, or
  reset it to Windows' default. Only your own Windows account's setting changes, and every switch is tried for 15 seconds first -
  do nothing and it goes back.
- HDR page: each monitor's HDR state and the SDR content brightness Windows uses in HDR, HDR on / off (tried for 15 seconds
  first), Windows' HDR settings, and a short calibration guide that opens Windows HDR Calibration (or its Store page if it
  isn't installed - nothing is downloaded).
- Update notices show patch versions in full (v1.4.1).

NEW IN 1.3
- A cleaner, calmer look matching Hallow Hub: tabs along the top, Settings and a "..." More menu on the right, a slim status
  line at the bottom, and your monitors drawn as Windows arranges them (click one to jump to its settings). Light and dark.

NEW IN 1.2
- A small brightness indicator near the tray when a hotkey, scrolling over the icon or a preset changes brightness.
  Never over a full-screen game, never takes focus. Settings > Brightness turns it off.
- Colour temperature per monitor (Night & colour page, or the tray menu): warm, neutral, cool or your own (3000-9300 K).
  Night mode still works on top of it, your calibration stays underneath, and it's all put back when Hallow Display quits.
- Game profiles can set a colour temperature too (while the game runs).
- Hotkeys: "Only this screen" now follows the pointer; new "All screens back", "Save this window layout" and
  "Colour: warm / neutral / cool". "Suggest free keys" (Settings > Hotkeys) fills empty boxes with keys no Hallow app uses.

BRIGHTNESS
- Click the tray icon: a slider for every monitor (named from the monitor itself; "(left)", "(middle)", "(right)" when they
  share a name), plus "All monitors". Scroll over the tray icon to dim or brighten them all.
- Laptop screens use Windows' own brightness control. External monitors use DDC/CI over the video cable - if a monitor is
  greyed out, turn "DDC/CI" on in the monitor's own menu. Some docks, KVM switches, adapters and most TVs block DDC/CI.
- Hotkeys: none at first (Hallow Mixer already uses Ctrl+Alt+PageUp / PageDown). Pick your own in Settings - for example
  Ctrl+Alt+Shift+Up / Down.
- New in 1.1: brightness PRESETS (Day, Night, Movie and your own) for every monitor with one click, in the flyout and the
  tray menu or with a hotkey; changes FADE smoothly (0 to 1 second, Brightness page).
- FOLLOW THE SUN (Brightness page): type your city (or "lat, long") and brightness glides down at sunset and up at sunrise.
  It's worked out on your PC - no location service, nothing online - and it pauses while you play a game.
- The monitor's own menu (Monitors page): input, volume and colour preset - only what your monitor says it supports.
  Switching the input asks first: that screen goes away until you switch it back with the monitor's own buttons.
- Duplicated screens (the same picture on two monitors) each get their own brightness slider.

GAME PROFILES
- Give a game its own resolution, refresh rate, HDR and brightness (and picture mode and sharpness, where the monitor
  reports them). They switch on when the game starts and go back when it
  closes - and on the next start if Hallow Display was closed in between. A profile's modes are never saved in Windows'
  settings, so restarting the PC also puts your normal mode back.
- Changing a resolution, refresh rate or HDR by hand is tried for 15 seconds first, like Windows' own dialog: do nothing and
  it goes back.

WINDOW LAYOUTS
- Where your windows are is remembered for each monitor setup. When a setup comes back (docking, a monitor waking up,
  plugging one back in) the windows go back where they were. Save named layouts too ("Work", "Streaming").
- Never moved: full-screen windows and games, minimized windows, programs running as administrator.
- New in 1.1: "Restore a layout" in the tray menu, and per-app rules ("always put Discord on the left monitor") that place
  an app's window when it opens (Layouts page). Games are never moved, and nothing moves while a game runs.

NIGHT MODE AND ONLY THIS SCREEN
- Night mode: a warm tint, by hand or on a schedule. Windows may limit how warm it can go on some PCs.
- Only this screen: the other screens go black (double-click one to bring it back).

UNINSTALL
Windows Settings > Apps > Hallow Display > Uninstall. Any display change it made is put back first.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
