<p align="center">
  <img src="RedControlUtility/Assets/AppIcon.png" alt="Red Control Utility" width="128" height="128">
</p>

<h1 align="center">Red Control Utility (RCU)</h1>

<p align="center">
  A small, open-source control panel for AMD Radeon graphics cards on Windows and Linux.<br>
  Unofficial community project, not affiliated with AMD.
</p>

<p align="center">
  <a href="https://apps.microsoft.com/detail/9NH2FP0K3G9R"><img src="docs/images/microsoft-store-badge.svg" alt="Available on the Microsoft Store" height="56"></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/release-0.4.5-E5252A?style=for-the-badge" alt="release">
  <img src="https://img.shields.io/github/license/Khotyz/RCU?style=for-the-badge&color=E5252A" alt="license">
  <img src="https://img.shields.io/github/downloads/Khotyz/RCU/total?style=for-the-badge&color=E5252A" alt="downloads">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white" alt="Windows">
  <img src="https://img.shields.io/badge/Linux-amdgpu-FCC624?logo=linux&logoColor=black" alt="Linux">
  <img src="https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white" alt=".NET 8">
  <img src="https://img.shields.io/badge/GPUs-Polaris%20to%20RDNA%204-ED1C24" alt="Polaris to RDNA 4">
  <img src="https://img.shields.io/badge/telemetry-none-brightgreen" alt="No telemetry">
  <img src="https://img.shields.io/github/stars/Khotyz/RCU?style=flat&color=gold" alt="stars">
  <img src="https://img.shields.io/github/last-commit/Khotyz/RCU" alt="last commit">
</p>

## What is RCU?

RCU replaces AMD Software (Adrenalin) for everyday use. Install only the AMD graphics driver (a driver-only install, without Adrenalin), install RCU, and you can control your card from one light app that sits in the system tray:

- tune the GPU: clocks, undervolt, power limit, fan curve and VRAM
- set up each monitor: FreeSync, GPU scaling, VSR, color
- turn Radeon features on or off: Anti-Lag, AFMF, FSR upgrade, Chill, Image Sharpening and more
- give each game its own profile, applied when the game opens and undone when it closes
- keep all of it in place after a reboot, after sleep, and when the driver resets things

It works with Radeon cards from Polaris (RX 400/500) to RDNA 4, uses very little memory and CPU, and does not need AMD Software to be installed or running.

> **Status:** version 0.4.5, early release. Not every driver and GPU combination behaves the same. If an option does not respond, **Settings → Diagnostics** shows exactly what the driver answered. See [Troubleshooting](#troubleshooting).

## Screenshots

Generated automatically from the real interface with sample values from a demo GPU (Radeon RX 9070 XT), so they always match the current version.

**Windows**

![Dashboard with live statistics and history](docs/images/shots/win-dark-dashboard.png)

![Tuning page with the voltage and frequency curve](docs/images/shots/win-dark-tuning.png)

![Apps page with the global game profile](docs/images/shots/win-dark-apps.png)

![Display page](docs/images/shots/win-dark-display.png)

**Linux**

![Linux dashboard](docs/images/shots/linux-dark-dashboard.png)

![Linux tuning page](docs/images/shots/linux-dark-tuning.png)

![Linux profiles page](docs/images/shots/linux-dark-profiles.png)

**Themes**: Light, Dracula, Cyber Green, Crimson Carbon and Arc Cobalt.

<p>
  <img src="docs/images/shots/win-light-dashboard.png" width="32%" alt="Light theme">
  <img src="docs/images/shots/win-dracula-dashboard.png" width="32%" alt="Dracula theme">
  <img src="docs/images/shots/win-cybergreen-dashboard.png" width="32%" alt="Cyber Green theme">
</p>
<p>
  <img src="docs/images/shots/win-crimson-dashboard.png" width="32%" alt="Crimson Carbon theme">
  <img src="docs/images/shots/win-cobalt-dashboard.png" width="32%" alt="Arc Cobalt theme">
</p>

## Install

### Windows

1. Install the AMD graphics driver. A driver-only install is enough.
2. Download **`RCU-Windows-Setup-<version>.exe`** from [Releases](https://github.com/Khotyz/RCU/releases) and run it. It asks for administrator rights, installs to `C:\Program Files\RCU` by default, and downloads the Microsoft Visual C++ runtime only if your PC does not have it.
3. Open **Red Control Utility** from the Start menu. During setup you can choose a desktop shortcut and "Start with Windows".

To update, run the new setup over the old one. The old program files are removed first, so nothing from a previous version is left behind, and your settings are kept. A portable ZIP (`RCU-Windows-Portable-<version>.zip`) is attached to each release for testing, but the setup is the supported way to use RCU.

**Requirements:** Windows 10 version 2004 (build 19041) or newer, 64 bit, and an AMD Radeon card with the AMD display driver installed. Nothing else to install: .NET is bundled.

Your settings live in `%APPDATA%\RedControlUtility` and the logs in `%LOCALAPPDATA%\RedControlUtility\logs`. Delete those folders to reset everything.

### Linux

RCU for Linux has the same pages and the same look as the Windows app. It talks to the `amdgpu` kernel driver (Mesa stack) through sysfs, so there is nothing to install besides RCU. A small service (`rcu-helper`) runs as root and writes the settings, so the app itself runs as your normal user.

Pick one from [Releases](https://github.com/Khotyz/RCU/releases):

| File | Use it on | Installs the service |
| --- | --- | --- |
| `RCU-Linux-<version>-amd64.deb` | Debian, Ubuntu, Mint, Pop!_OS and derivatives | yes, automatically |
| `RCU-Linux-<version>-x86_64.AppImage` | any distribution | no, see below |
| `RCU-Linux-Portable-<version>.tar.gz` | any distribution | with `install-helper.sh` |
| `RCU-Linux-Helper-<version>.tar.gz` | only the service, for the AppImage | with `install-helper.sh` |

Install the .deb with `sudo apt install ./RCU-Linux-<version>-amd64.deb`. For the other files, extract the archive and run `sudo ./install-helper.sh` once. It copies the files to `/opt/red-control-utility`, creates the `rcu` group, adds you to it and enables the `rcu-helper` systemd service. Sign out and back in after that. Use `uninstall-helper.sh` to remove it.

#### Arch Linux, CachyOS and other Arch based systems

From a terminal, using the package recipe in this repository (it downloads the release archive and sets up the service and the `rcu` group):

```
git clone https://github.com/Khotyz/RCU.git
cd RCU/linux/packaging/arch
makepkg -si
sudo usermod -aG rcu "$USER"
```

Sign out and back in after that. Or, from the release page, download `RCU-Linux-Portable-<version>.tar.gz`, extract it and run `sudo ./install-helper.sh` inside the folder. To enable tuning, add `options amdgpu ppfeaturemask=0xffffffff` to a file in `/etc/modprobe.d/` and run `sudo mkinitcpio -P`, or add `amdgpu.ppfeaturemask=0xffffffff` to the kernel command line of your boot loader, then reboot.

**Install from a terminal on any distribution:** download the archive from the release page with `curl -LO`, extract it with `tar xf` and run `sudo ./install-helper.sh`.

> **Not tested on Linux yet.** The Linux version follows the documented kernel interfaces and the same methods other Linux GPU tools use, but it has not been run on real hardware so far. Please report what you find.

**Requirements:** a 64 bit distribution with systemd, kernel 5.15 or newer with the `amdgpu` driver, and a Polaris to RDNA 4 card. Sensors work out of the box. Most distributions keep manual tuning disabled, so add `amdgpu.ppfeaturemask=0xffffffff` to the kernel command line and reboot. If the Tuning page says the driver does not expose tuning, that is the reason. **Settings → Show diagnostics** lists what the driver exposes.

Who can use the service is set in `/etc/rcu/helper.conf` (`allowed_groups` and `allowed_users`). By default members of `rcu`, `wheel` and `sudo` can. Settings are in `~/.config/RedControlUtility` and logs in `~/.local/share/RedControlUtility/logs`.

The same command line options work on Linux (`rcu --get-sensors`, `--list-profiles`, `--profile`, `--set-tuning`, `--diagnose`, `--reset`). Games are detected by process name, including Windows games running through a compatibility layer. To also apply the graphics options of a game (threaded OpenGL, vertical sync, anti-lag layer, frame limit), set the launch option of the game to `rcu --launch %command%`.

If the app or the service stops, the fan returns to automatic. After a crash while applying, the saved tuning is skipped on the next start so a bad value cannot lock you out.

On Linux the app only tells you when a newer version is out (a banner and a button to the Releases page, off switch in Settings). Update with your package manager or by installing the new file.

**Not available on Linux:** the Display page (color, scaling and adaptive sync belong to the desktop compositor), the Overlays page, global hotkeys, the Adrenalin import, per-game display settings. The tray icon needs a tray extension on GNOME. RCU is x86_64 only and has no .rpm package yet.

## What it can control

| Area | Options |
| --- | --- |
| GPU tuning | min and max clock, max voltage (undervolt), power limit, VRAM clock and timing, fan curve, Zero RPM, voltage and frequency state list on older cards |
| Display (per monitor) | FreeSync, Virtual Super Resolution, GPU scaling, integer scaling, scaling mode, custom color (hue, saturation, brightness, contrast, temperature) |
| 3D features | Radeon Anti-Lag, AMD Fluid Motion Frames (AFMF), FSR upgrade, Radeon Super Resolution, Image Sharpening, Radeon Boost, Radeon Chill, Enhanced Sync, V-Sync, anisotropic filtering, tessellation |
| Game profiles | any mix of the options above, applied only while the game runs |
| Extras | live sensors and history charts, color profiles, game and live metrics overlays with global shortcuts, tray icon, crash recovery, shader cache cleanup, diagnostics |

An option your card or driver does not offer stays greyed out.

## Getting started

1. **Look at the Dashboard.** It shows your GPU, live usage, clocks, temperature, power and fan, plus charts of the last two minutes.
2. **Try a quick preset.** The Dashboard has one-click presets: Safe undervolt (-25 mV), Quiet, Balanced (factory) and Performance. Their values stay inside the ranges your driver reports.
3. **Add your games.** Open **Apps**, press **Search games** (it scans Steam, Epic Games, GOG, Battle.net, EA App and Ubisoft Connect) or **Add app**, and choose the options each game should use.
4. **Let it sit in the tray.** Turn on **Start with Windows** and **Start minimized** in Settings. RCU then does its work quietly in the background.

## Using the app

### Dashboard

GPU model, architecture, memory, driver version, BIOS, subsystem ID, PCIe link (current and maximum, the current one drops at idle) and live statistics: usage, clocks, temperatures, power, fan speed (and duty when the driver reports it) and VRAM. Four small charts show the last two minutes of usage, hotspot temperature, power and fan speed. They only collect data while the Dashboard is open, so they cost nothing while the app is in the tray. **Record to CSV** in the History card writes every sensor reading (usage, clocks, temperatures, power, fan, VRAM, voltage) with a timestamp to a file you choose until you press **Stop recording**. The recording keeps running when you leave the Dashboard or start a game, which makes it easy to compare two undervolt settings. The Dashboard also shows which game profile is active and offers the quick presets. A **System check** card lists Hardware-Accelerated GPU Scheduling, Multiplane Overlay and Resizable BAR with a glowing dot when each one is active and a dim dot when it is off, so you can see the settings that most often cause stutter or flicker at a glance. It also shows Adaptive Sync (VRR / FreeSync) for each monitor, lit when FreeSync is on and dim when it is off, with the variable refresh range. It follows the monitor by itself: when you turn FreeSync on or off in the monitor's own menu, Windows sees the monitor reconnect and the light changes within a few seconds. On RDNA 2 it adds a short warning under HAGS.

### Apps (game profiles)

1. Press **Add app** (or drag a `.exe` or `.lnk` onto the page) and pick the game.
2. Select it and set each option to **Driver default**, **On** or **Off**, or give it a value. Anything left on Driver default is not touched.
3. Options with a value (frame cap, Chill range, sharpening, Boost resolution, power limit) show a slider with presets once you turn them on.
4. **Quick setup** fills the whole profile in one click: Competitive, 60 FPS cap, Power saver, Image quality, Clear all.
5. **Search games** scans Steam, Epic Games, GOG, Battle.net, EA App and Ubisoft Connect and adds several games at once, as a grid or a list. RCU picks the executable whose name matches the game and avoids launchers and helper servers. **Keep game list in sync** repeats the scan at every start: it adds new games (following the global settings), removes the ones that were uninstalled, corrects a wrong executable, and never adds again a game you removed yourself.
6. **Add running process** lists the programs open right now. Settings only apply when a game starts, so close it and open it again after adding.
7. **Recent activations** lists the last 5 times a profile was applied, with the time, the game and what it changed, so you can see in two seconds which profile is active or was just active.
8. **Global profile** is one set of options shared by every game that has *Use the global profile* ticked. New games start with their own settings.

Each game can also run a program when it starts and another when it closes, for example to start a monitoring tool. The program runs hidden, without a shell. Commands are never imported: a profile loaded from a file has them removed, so a shared profile cannot run anything on your PC.

**Display while the game runs.** Each game profile also has a Display section: color temperature, GPU scaling, Virtual Super Resolution and refresh rate. They apply to the main display only while the game runs and are restored when it closes, for example 7000 K with scaling off for one shooter and 5500 K with VSR on for another game on the same PC. Anything left on Unchanged is not touched, and a game that uses the global profile gets the global profile's display settings. While a game's display settings are active, the settings drift check for the display pauses so it does not undo them.

When a game closes, your previous values are always restored.

**Shader cache** (per game) shows how much cache the game uses, and **Clear shader cache** deletes the driver shader files that belong to that game. While the game runs with its profile active, RCU asks Windows which cache files the game process has open and remembers their ids, so later cleanups work even when the game is closed. The id the driver uses for most games is a hash of the executable name, which RCU also computes, so games that never ran under RCU are matched by name. Files written during the sessions RCU saw are removed as well, and for Steam games RCU also finds the game in your Steam library and empties its own shader cache folder. The game needs to have run at least once with its profile active. **Settings** shows the total size of the shader caches next to **Clear shader caches**, and the diagnostics text lists the driver cache values found in the registry.

### Tuning

Manual GPU tuning, depending on what your driver supports: min and max clock, voltage, power limit, VRAM clock and timing, fan curve or direct RPM, and Zero RPM. Cards with a voltage and frequency state list get an editable list and chart.

- Moving a slider only changes the label. Nothing goes to the driver until you press **Apply**, unless live apply is on. Apply sends only the values you changed.
- **Uniform offset** (-10, -25, -50 mV) lowers the voltage in a straight line from the factory value, like MSI Afterburner.
- **Keep min clock 100 MHz below max** makes the minimum follow the maximum.
- **Reset to factory** restores the default values.

> **Warning:** manual tuning can crash or destabilise the system. Change values in small steps. Safe apply and the stability watchdog (below) are there to help.

### Display

Per-monitor options: FreeSync, Virtual Super Resolution, GPU scaling, integer scaling, scaling mode and custom color, plus saved color profiles. VSR and integer scaling need GPU scaling on, so when you turn VSR on the app enables GPU scaling first. Options your monitor or driver does not support are greyed out. **Turn on FreeSync automatically** (on by default): when you turn on FreeSync in the monitor's own menu, RCU notices within a few seconds and turns it on in the driver too, so you do not have to open AMD Software. It never overrides a choice you made to keep FreeSync off in RCU, and it only acts when the monitor starts reporting FreeSync. The Dashboard and Display pages update by themselves while they are open. The check is a light read of the driver every 3 seconds, only while one of those pages is visible, plus a check when the display settings change or the window gets focus.

### Profiles

Keep as many profiles as you need, for example one per undervolt or overclock experiment. The page lists every profile as a card with its GPU generation, how many apps it covers, when it was last edited, and one readable tag per saved setting, such as GPU range, voltage, power limit, VRAM clock, memory timing and fan settings. The **Active** one is the profile RCU applies at startup and enforces while running.

- **New profile** creates an empty profile for your GPU.
- **Activate** saves the current profile back into the library, makes the chosen one active and applies it right away. A profile with no tuning puts the GPU back to factory values. If the profile was made for another GPU generation, RCU asks before applying it.
- **Duplicate** copies a profile under a new name, which is the quickest way to branch a working undervolt before changing it.
- **Rename**, **Export** and **Delete** work on any profile. **Export** asks what to include: Tuning, Graphics, Display and Apps. Quick buttons pick everything, only Tuning, only Apps, or everything except Apps, and you can tick any mix. Sections you leave out stay empty in the file, and importing always creates a new profile, so nothing you already have is overwritten.
- **Import profile** adds the file to the library as a new profile (the name is made unique if needed) and leaves the active one alone. Commands to run on start or exit are removed from imported apps. A profile from another GPU is adapted on import: color, color temperature, Adaptive Sync and the other display settings carry over (monitors are matched by order when their IDs differ), while values tied to the original card (clocks, voltage, VRAM, memory timing, fan RPM, and FSR upgrade on GPUs older than RDNA 2) are skipped and listed in the message.
- **Import from Adrenalin** reads a tuning export from AMD Software (the `.xml` file, or a `.zip` that contains it) and creates a new profile named after the file with "(Adrenalin import)" added, so the active profile is never touched. It brings over the GPU clock range, voltage, VRAM clock and fan curve when they were enabled in the export, and shows what was imported. A file that does not look like an Adrenalin tuning export is refused with a clear message.

**Switching quickly.** Right-click the tray icon to see all your profiles and pick one, the active one is checked. The Profiles page also has an optional shortcut (off by default) that activates the next profile in alphabetical order on every press. A profile made for another GPU generation is not switched from the tray or the shortcut, you can still activate it from the Profiles page after confirming.

Profiles are stored as JSON files in the `profiles` folder inside the RCU data folder and are included in **Export all** and **Import all**. Capturing the current driver state and resetting software color still work on the active profile.

### Overlays page

Profile overlay, metrics overlay (presets, layouts, metrics, open when a game starts) and their global shortcuts.

### Settings

Language (Brazilian Portuguese, English, Spanish, Simplified Chinese, Italian, Russian), apply mode, advanced mode, confirmation before tuning, live undervolt, auto revert, per-app profiles, start with Windows, start minimized, minimize to tray, backend, GPU selection, sensor interval (low latency 250 ms, balanced 1 s or battery saver 3 s), shader cache cleanup, update check, backup and restore, diagnostics and a history of applied changes.

**Export all and Import all** (Settings, General) save and restore everything in one zip: `profile.json`, `settings.json`, your `themes` folder and the last 7 days of logs (each log is cut to its last 256 KB). Importing asks "Overwrite current configuration?" first, replaces the profile, settings and themes, and offers to restart the app so the new files are the ones in use. Logs in a backup are for reading only and are not restored.

**Advanced.** The Advanced card in Settings holds two tools.

- **Hardware-Accelerated GPU Scheduling** toggle. It writes `HwSchMode` in `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers` (2 is on, 1 is off). It needs administrator rights and a Windows restart. If RCU is not elevated it shows "Run as administrator to change this" and writes nothing. After a change RCU asks **Restart now** or **Later** and keeps showing "restart pending" until Windows has restarted. On a Windows build without HAGS the toggle is disabled and says "Not available on this Windows build".
- **Test undervolt stability.** RCU applies the next voltage step (minus 25 mV from the factory voltage, or 10 mV lower than the undervolt you already have), then runs 10 minutes idle, 5 minutes of light synthetic GPU load and 5 minutes of heavy synthetic GPU load. The load is a small compute shader that RCU runs on your AMD GPU and stops when the test ends. A progress bar shows the phase and the time left, and **Stop** ends the test at any moment. During the test RCU counts driver resets (TDR, event 4101) and critical or error hardware events (WHEA). If anything shows up, the test stops, RCU goes back to your previous settings and says "Voltage too low at -25 mV, reverted". If it finishes clean, RCU reports the result, suggests the next step (-35 mV, -45 mV and so on) and offers to apply the tested voltage through the normal safe apply. The previous settings are restored in every case unless you choose to apply. Closing the app cancels the test and restores your settings. If the PC restarts during the test, the next start shows which voltage was being tested so you can treat it as unstable. The test is not available in safe mode.

**Diagnostics and History** are collapsed sections in Settings, closed by default so the page stays short. Click the title to open them. The Copy, Open logs and Report a problem buttons stay visible even when Diagnostics is collapsed.

**History** (Settings) shows the last 20 lines of `applies.log`, one line per tuning change in the format `<timestamp> | <operation> | <diff> | <result>`. The file lives in `%LOCALAPPDATA%\RedControlUtility` and is trimmed automatically.

**Disable MPO** (Settings, Advanced) writes `OverlayTestMode` = 5 in `HKLM\SOFTWARE\Microsoft\Windows\Dwm` and removes it when you turn the toggle off. It is a workaround for flickering on multi-monitor setups with FreeSync, and the flickering is not caused by RCU. It needs administrator rights and a Windows restart, with the same "Run as administrator to change this" message and the same **Restart now** or **Later** prompt as HAGS. **Settings → Diagnostics** also shows the HAGS and MPO state read from the registry.

**Driver update banner.** Once a day RCU reads the AMD driver page that matches your GPU generation (RDNA 1 to RDNA 4 use the unified Adrenalin driver; Polaris and Vega use their own branch, which can carry a different version number) and, if a newer Adrenalin version than the installed one is listed, shows "Driver update available: <new> (you have <current>)" with an **Open AMD page** button. The answer is cached for 24 hours in `driver-check.json`. RCU never downloads or installs a driver. This is the only network request RCU makes besides the update check, and both follow the **Check for updates** switch. If the installed Adrenalin version cannot be read, the banner stays hidden. **Check driver now** in Settings repeats the lookup immediately and tells you the result, and **Settings → Diagnostics** shows the last driver check status.

The sensor interval has three presets: low latency (250 ms), balanced (1 s) and battery saver (3 s). RCU remembers the window size and position, including on a second monitor, and centers the window on the main screen if the saved spot is no longer visible.

Apply mode: *Instant* sends each change as you make it, *Manual* waits for the Apply button. Fine tuning always uses Apply.

## Your settings stay in place

What you apply is saved and enforced while the app runs, including in the tray. Tuning (clocks, voltage, power limit, VRAM, fan) is reapplied at startup and after sleep, and checked every 45 seconds: if the driver resets a value, RCU puts it back. Display settings (adaptive sync, scaling, color) are kept the same way. Power limits are left alone while a game profile is active.

If the driver changes a saved value behind your back, RCU puts it back and shows a notice for 15 seconds naming what drifted. If that notice keeps coming back, the undervolt is probably unstable.

The tray icon shows the state while the window is closed: a graphite tile for factory settings, a tile in your theme's accent color when saved tuning is applied, and an inverted white tile while a game profile is active. The tray and window icons are drawn at runtime, so they follow the selected theme. The tray menu also lists your profiles.

**Battery profile.** On a laptop (the option only appears when the PC has a battery) you can turn on **Use a profile on battery** in Settings and pick a profile. When the PC switches to battery, RCU activates that profile, and when it is plugged in again it returns to the one that was active before. A profile of a running game always has priority. The switch is remembered only while the app runs, so after a restart the normal active profile is used. Each change is written to the applies log.

After a driver update, RCU notices that the driver version changed and asks "Driver updated from X to Y. Reapply saved profile now?" before the first apply. **Yes** applies the profile immediately. **No** leaves the GPU alone and pauses persistence until the next restart.

If the saved profile was made for another GPU generation than the one installed, a banner offers three choices: **Keep old profile** (saves it as `profile.<architecture>.json` and starts a new one), **Reset tuning** (clears the tuning and keeps your app profiles) or **Apply anyway**. Nothing is applied until you choose.

**Safe mode.** Start RCU with `--safe` to skip the startup apply, tuning persistence and per-app profiles. The app opens on Settings with a banner, so you can use **Reset to factory** to clear a tuning that keeps crashing the driver.

**Portable mode.** Put an empty file named `portable.txt` next to `RedControlUtility.exe` and RCU keeps all its files in a `data` folder beside the executable instead of `%APPDATA%` and `%LOCALAPPDATA%`.

**Reset to factory** clears the saved tuning. If the driver refuses the reset, RCU offers **Restore last known good**: on the first successful tuning read it saves the values the driver reported to `driver-baseline.json` (about 2 KB, refreshed when the GPU or driver version changes).
 If the app crashed during a tuning change, it does not reapply tuning on the next start, so apply it again from the Tuning page.

## Safe apply

After a tuning change is kept, the result bar shows what actually changed in the driver, for example `Voltage: 1100 → 1075 mV · Max clock: 1400 → 1350 MHz`. If the driver clamped a value, it also shows what you asked for. On the Tuning page, **Ctrl+Z** goes back to the previous tuning (the last 3 applies are remembered while the app is open). Ctrl+Z does nothing while you are typing in a field.

When you apply tuning or a preset, a dialog gives you 15 seconds to confirm. If you do not, the previous values come back automatically. You can turn this off in Settings.

If the PC freezes or reboots before you confirm, RCU notices on the next start, does not reapply anything on its own, and tells you what happened.

## Stability watchdog

If the video driver stops responding and recovers while an undervolt or overclock is active, RCU returns the GPU to factory values, clears the saved tuning and shows a notice. It listens to the Windows event log, so it costs almost nothing. You can turn it off in Settings.

## Simple and Advanced mode

RCU starts in Simple mode: Dashboard, Apps, Overlays, Tuning and Settings. Advanced mode also shows Display and Profiles, image quality options, VRAM tuning, the fan curve and the voltage state editor. Advanced fields stay in place and are dimmed, so the window never jumps around.

## Overlays

RCU has two overlays. Both are drawn on top of the game as a separate window. They never take focus, let clicks through and use the colors of the theme you picked. Games in exclusive fullscreen may hide them. RCU does not inject code into games or hook their graphics calls, and the overlay never reads a game's memory.

**Profile overlay.** When a game with a profile starts, a small overlay shows in the corner of its screen listing what the profile turned on or off. It disappears by itself (3 seconds by default). Configure it in the Overlays page.

**Live metrics overlay.** A modular panel you build from the metrics you care about. Everything is off until you turn it on, and the sensors are only read while the panel is visible, so it costs nothing when hidden.

| Group | Metrics |
|---|---|
| GPU | usage, temperature, clock, power, fan speed, VRAM used |
| Game | FPS, frametime, 1% low FPS, frame time graph, game process CPU, game process RAM, graphics API |
| System | CPU usage, CPU clock, RAM used |

**Layouts.** Pick how the overlay looks. All of them follow the active theme.

- *Panel with graphs*: one row per metric with a graph of the last minute under it.
- *List*: the same rows without graphs.
- *Single line*: a thin strip in one row, similar to the one Steam shows.
- *Grid*: rows and columns of small cells, with 2 to 4 columns.

**Presets.** Minimal, Gaming, Performance, Thermals, Full grid and Game process apply a layout and a set of metrics in one click. Change anything and the preset becomes Custom. You also choose the corner of the screen.

**Open when a game starts.** An option shows the metrics overlay when a game with a profile starts and hides it when the game closes. The shortcut still works at any time.

**FPS and frametime.** The FPS value comes from the AMD driver, so nothing is injected into the game. It is a once per second reading, and the **Frametime** item is the average over that reading (1000 divided by FPS). On older GPUs that use the legacy backend (such as Polaris) the driver reports nothing, so RCU uses the method below.

**1% low FPS and the frame time graph.** Both are opt-in items, off until you tick them, and the default presets do not include them. They are measured per frame, not derived from FPS. RCU keeps the time between the last 500 presented frames (about 8 seconds at 60 FPS, 2 KB per game window) from the same Windows frame presentation events described below, on every GPU generation including RDNA. The FPS item can keep coming from the driver at the same time. **1% low** is the average FPS of the slowest 1% of those frames, with the 0.1% low next to it, and both show a dash until 100 frames are collected. The **frame time graph** is a sparkline of the 500 frames, shown in the Panel and List layouts. Because they use the event stream, they need RCU to run as administrator, or your user to be in the Performance Log Users group, and show a dash without it.

**FPS on Polaris and older GPUs.** When RCU needs these events and does not have permission, a bar offers **Allow without administrator**. It asks Windows once (a UAC prompt) to add your account to the built in Performance Log Users group, and after you sign out and back in RCU reads the events as a normal user. This also works in the Microsoft Store version. The bar can still offer to restart as administrator in the setup and portable builds. It only appears when the FPS reading actually fails, never on startup. When the driver does not provide FPS, RCU reads the Windows frame presentation events (the same public event stream PresentMon uses). Nothing is injected into the game. It needs RCU to run as administrator, or your user to be in the Performance Log Users group, and it gives the real average frametime instead of 1000 divided by FPS. Without that permission the FPS items show a dash.

**CPU, RAM and game process.** CPU metrics are deliberately basic and need no driver: total usage, an approximate clock reported by Windows (it can sit below the real boost clock on Ryzen), and RAM in use. The game process is the window you are playing in, and its CPU and RAM use are read with a limited query that does not touch the game's memory.

**Graphics API.** RCU shows the graphics API the game uses (Vulkan, DX12, DX11, DX9 or OpenGL). It reads the libraries the game executable links to, so it is a hint and not a measurement: a game can list an API it supports but is not using, and games that load their graphics library at run time may show a dash.

**Global shortcuts.** Each overlay has its own optional shortcut in the Overlays page. Click the shortcut button and press the keys you want: one, two or three keys all work. The suggestions menu lists a few common reference shortcuts and some extra ones. The defaults are Ctrl+Shift+O for the metrics overlay and Alt+R for the profile overlay. Press the shortcut once to show an overlay and again to hide it, from anywhere, even inside a game. Both are off by default. If another program already uses the combination, the Overlays page tells you so you can pick another.

## Interactive charts

- **Manual editing:** click a point and drag it. On cards with a state list each point moves freely. On cards that take min clock, max clock and one max voltage (such as RDNA 2) the top point is your max clock and max voltage.
- **Linear change:** select several points (click, drag a box, Ctrl to add, Ctrl+A for all, Esc to clear), then drag, use the mouse wheel or the arrow keys. The dashed curve is a ghost of the last applied values.
- The fan curve keeps points coherent: setting a point to 100% raises every later point to 100%.

## Updates

RCU checks this repository's GitHub releases once at startup (you can turn it off in Settings). Nothing is downloaded without your confirmation. When a newer release exists, a bar appears with a **Download** button. Run the new setup to update. The check compares the release tag with your version, for example `0.3.0` is newer than `0.2.8`.

## Privacy

RCU collects no telemetry. Its only network requests are the optional update check (GitHub) and driver check (AMD), and neither sends identifying data. See [PRIVACY.md](PRIVACY.md) for details.

## Game profiles: three ways to use them

AMD offers no public per-game API, so RCU applies the profile itself while the game runs.

1. **Watcher mode (default).** Keep **Enable per app profiles** on. RCU checks running programs once per second and applies the matching profile when a game starts. It can sit in the tray.
2. **Launcher mode.** `RedControlUtility.exe --launch "C:\Games\Game\game.exe"` applies the profile, starts the game, waits for it to exit, restores your values and quits. Use it for games that only read some options (AFMF, FSR) before they start. Nothing stays in memory while you are not playing.
3. **Apply once and exit.** `RedControlUtility.exe --apply "profile.json"` applies a saved profile without opening a window, handy as a scheduled task at logon.

| Argument | What it does |
| --- | --- |
| `--launch "<exe>" [args]` | applies the profile of that app, runs it, restores on exit, then quits |
| `--apply "<profile.json>"` | applies the profile and quits, with no window |
| `--get-sensors` | prints the current sensors as JSON (`usage_pct`, `clock_mhz`, `temp_c`, `hotspot_c`, `power_w`, `fan_rpm`, `fan_pct`, `vram_used_mb`, `vram_total_mb`, `voltage_mv`, with `null` when unavailable) and exits |
| `--list-profiles` | prints the profiles as JSON (id, name, architecture, gpuModel, appCount) and exits |
| `--profile "<name>"` | activates the profile with that name (not case sensitive) and exits, with an error if it is missing or made for another GPU generation |
| `--set-tuning '<json>'` | applies tuning from an inline JSON string with the same fields as the saved tuning, prints the result and exits |
| `--diagnose` | prints the diagnostics text and exits |
| `--startup` | used by the "start with Windows" entry |
| `--minimized` | starts hidden in the tray |

The commands that print (`--get-sensors`, `--list-profiles`, `--profile`, `--set-tuning`, `--diagnose`) never create a window. They write to standard output, send problems to standard error, and exit with code 0 on success and a non-zero code on failure. `--get-sensors` works without ADLX and returns `null` for what it cannot read.

## GPU support: Polaris to RDNA 4

The card is detected from its PCI device ID and name, covering Polaris, Vega, RDNA 1, 2, 3 and 4. What you can control depends on what your driver reports. RCU disables what it cannot confirm, and where a driver wrongly says "not supported" it tries anyway and reports the real answer.

- **RDNA 1 to RDNA 4:** tuning through ADLX for the features the driver reports.
- **Polaris (RX 400/500):** frequency and voltage per performance state for undervolting and overclocking. If ADLX does not expose core tuning or fan control, RCU uses AMD Display Library Overdrive N for the missing controls, with minimum and target fan RPM instead of a curve. Polaris tuning has been tested on real hardware, though not exhaustively across every model and driver version.
- **Other older cards:** ADLX support where available. The sensor fallback is read-only.

## Feature conflicts the driver enforces

The driver answers "OK" and still ignores some combinations, so RCU resolves them before writing and lists every decision in the log:

- AFMF does not run together with Chill, Image Sharpening, RSR or Boost. AFMF wins and the others are reported as not applied.
- Enhanced Sync needs a FreeSync display. Without it, RCU enables FreeSync first.
- VSR and integer scaling need GPU scaling on.

After applying, RCU reads every value back from the driver. A setting the driver silently ignored is reported as a failure, with what the driver answered, instead of a green "OK".

## Capping the frame rate

RCU has no standalone frame rate limit. For a cap, use Radeon Chill with the same minimum and maximum, which is what the **Limit to 60 FPS** quick setting does. Do not combine it with another cap in the game or another tool.

## FSR upgrade

FSR upgrade needs RDNA 2 or newer (RX 6000 and up). On older cards the option is disabled with a note. It works straight in the driver, without AMD Software. The driver reads the setting when a game starts, so RCU sets it as the game opens and restores it afterwards. If the game was already running, restart it. The game must have FSR 3.1 or newer enabled in its own settings, and the driver only upgrades the titles it supports. Vulkan games are not covered.

RCU checks each game offline, the way the driver decides: it looks in the game folder for the signed AMD FSR 3.1 DLL (`amd_fidelityfx_dx12.dll`). The result is shown in the profile overlay when the game starts (for example "FSR 4.1: No driver upgrade for this game") and under the FSR option on the Apps page, with an icon and the reason in a tooltip. A game without the FSR 3.1 DLL is not a problem: it only means the driver has nothing to upgrade, and many games ship FSR 4 built in, selectable in the game's own settings. Possible answers: supported, native (the game ships its own FSR DLL; RCU only skips the driver swap when that DLL is already 4.1 or newer, otherwise the driver may upgrade it), GPU too old, driver too old (RDNA 2 needs Adrenalin 26.10.1, RDNA 3 26.6.2, RDNA 4 25.9.1), OptiScaler (its own FSR files are ignored and the driver swap is still applied), no FSR 3.1 DLL, Vulkan only, older FSR, DLL not signed by AMD, or not checked. The label reads FSR 4.1 when the installed Adrenalin is new enough for your GPU (26.6.2 on RDNA 3 and RDNA 4, 26.10.1 on RDNA 2), otherwise FSR 4. A driver older than the minimum for your GPU is reported as not supported even if it answers the query. Vulkan games that ship the newer FSR SDK DLLs (loader or upscaler) count as built in, while Vulkan games with the older FSR 3.1 DLL are not upgraded by the driver. The check runs only when a profile activates or an app is selected, and results are cached for 10 minutes. The driver also keeps its own list of games that cannot be read offline, so "Supported" means a compatible DLL was found and the final confirmation happens when the game runs. When the game is supported, a **Turn on FSR for this game** button appears next to the option on the Apps page.

## Memory and CPU use

- Daily power statistics (`metrics-daily.json`) cost almost nothing: one sensor read per minute, written to disk once an hour, with at most 30 days kept. If today's average power is well above the previous 7 days, Settings shows a banner suggesting you check for dust or thermal paste.
- Sensors only run while the Dashboard is open.
- When minimized to the tray, the sensors stop, the current page is released and the app trims its memory right away. After that it runs a light cleanup every minute and a full one every five minutes, so memory does not pile up while the app sits in the tray.
- Background checks (settings drift, game detection) are light and skip work when nothing changed. Game detection reads the process list with a single native call and almost no memory churn, so the app's memory stays flat while it sits in the tray.
- The overlay samples only while it is on screen. The frame ring buffer (500 floats per game window) exists only while the frame items are shown and is about 100 KB at most.
- The undervolt stability test uses about 200 KB of managed memory while it runs, plus the GPU buffers of the synthetic load, and nothing when idle. HAGS, MPO and per-game display settings cost nothing between changes.
- A Debug build with the debugger attached uses 2 to 3 times more memory. Measure a Release build started outside Visual Studio.
- `--apply`, `--launch` and the printing commands (`--get-sensors`, `--list-profiles`, `--profile`, `--set-tuning`, `--diagnose`) never create a window.

## Troubleshooting

**An option is greyed out.** The driver did not report it as supported for your GPU or monitor. Open **Settings → Diagnostics**, press **Copy** and read what the driver answered for that feature.

**A setting says OK but nothing changes in the game.** Check the feature conflicts above. Also check whether the game reads the setting only when it launches, in that case use launcher mode.

**The game does not hold the frame rate I set.** Use Chill with the same minimum and maximum, a little below your refresh rate if V-Sync is on.

**VSR does not appear in Windows.** VSR needs GPU scaling on. RCU enables it, but Windows may need to re-detect the display (Win+Ctrl+Shift+B, or disable and enable the monitor) before the new resolutions show up.

**The GPU clock shows 0 or jumps around.** Radeon cards switch parts of the chip off when idle, so a clock of 0 is normal at rest. Setting min and max clock to the same value is the closest thing to a locked clock.

**The app says ADLX is unavailable.** Usually `amdadlx64.dll` is missing, which means the AMD driver is not properly installed. **Settings → Diagnostics** shows whether the file exists, which backend was used and the startup log.

**Is the driver crashing?** **Settings → Diagnostics** shows how many driver crashes (TDR, event 4101) Windows recorded in the last 30 days and the last five with their date, time and which undervolt was active, taken from the applied changes history. Crashes from before this history existed show "tuning state unknown". If crashes line up with an undervolt, raise the voltage or lower the clock, or start with `--safe` and reset to factory.

**Where are the logs?** In `%LOCALAPPDATA%\RedControlUtility\logs` (the `data\local\logs` folder next to the executable in portable mode), or press **Open logs** in Settings. When reporting a problem, press **Report a problem** in Settings and attach the zip. It contains the diagnostics, logs and a `profile.json` with your saved tuning, the values the driver reports right now and the ranges your card supports.

**Drag and drop does not work.** Windows blocks dragging from Explorer into an administrator window. Use the **Add app** button instead.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md) to report a problem or send a change, and [SECURITY.md](SECURITY.md) to report a vulnerability.

## Credits

- [Avalonia](https://avaloniaui.net) for the interface on Windows and Linux, with its Fluent theme and the [Inter](https://rsms.me/inter/) font.
- [SkiaSharp](https://github.com/mono/SkiaSharp) and [HarfBuzz](https://harfbuzz.github.io) (through Avalonia) for drawing and text.
- [.NET](https://dotnet.microsoft.com), bundled with the app.
- The AMD ADLX and ADL public SDKs for the driver calls on Windows, and the `amdgpu` sysfs interface on Linux.
- [Inno Setup](https://jrsoftware.org/isinfo.php) for the Windows setup and [WiX Toolset](https://wixtoolset.org) for the MSI.

## License and disclaimer

GPL-3.0, see [LICENSE.txt](LICENSE.txt).

This is an unofficial community project, **not affiliated with, endorsed by or supported by AMD**. "Radeon", "Adrenalin", "FreeSync", "Anti-Lag", "Fluid Motion Frames", "Radeon Boost", "Radeon Chill" and "Radeon Super Resolution" are trademarks of Advanced Micro Devices, Inc. RCU calls AMD's own public driver APIs, like other open-source tools such as GPU-Z. No AMD code is redistributed.

Manual overclocking, undervolting and firmware-level changes are always at your own risk. The authors are not responsible for damage to hardware, data loss or instability.

---

# For developers

Everything above is for users. The rest of this file is for people who want to build, package or understand the code.

## How RCU talks to the driver

In **Automatic** mode the app tries these backends in order:

1. **AMD's own DLL:** `C:\Windows\System32\amdadlx64.dll`, installed with the display driver. The app asks it for the driver's own ADLX version first, like AMD's official `ADLXHelper`.
2. **Helper DLL:** `RedAdlxHelper.dll` next to the executable (optional fallback).
3. **Fallback without ADLX:** GPU details from the registry and sensors through ADL where supported. On a Polaris adapter, Overdrive N can also provide core and fan tuning. Controls that need ADLX stay unavailable.

You can force a backend in **Settings → Hardware**.

A self-built ADLX helper must **not** be named `amdadlx64.dll`: it calls `LoadLibrary("amdadlx64.dll")` internally and would load itself instead of AMD's real library. Keep it as `RedAdlxHelper.dll`, built in Release x64 (a Debug build needs `VCRUNTIME140D.dll` and `ucrtbased.dll` from Visual Studio), and put it in the `native` folder. It is optional.

GPU scaling uses `ADL2_DFP_GPUScalingEnable_Set` through `atiadlxx.dll` when ADLX reports it unavailable. FSR upgrade uses the ADLX service when the driver exposes it, otherwise the `FsrOverride` value in the driver's `UMD` key through `ADL2_Adapter_RegValueString_Set`, with support checked through `ADL2_DriverMLSRSupport_Get` and the presence of `amdxcffx64.dll`.

## Building from source

The Windows app is described first. For Linux see the end of this section.

Requirements: Visual Studio 2022 with the .NET desktop workload, the Windows SDK and the .NET 8 SDK.

1. Open `RedControlUtility.sln`.
2. Set the configuration to **Release**. Debug works but uses the Visual Studio debug runtime and much more memory.
3. Build, or run from a terminal:

```
dotnet publish windows/RcuWin.App -c Release
```

The `locales` and `native` folders are copied into the output automatically.

The release workflow also builds an MSI and an MSIX (`installer/msi`, `installer/msix`, `installer/build-packages.ps1`). Set the repository variables `MSIX_IDENTITY`, `MSIX_PUBLISHER` and `MSIX_PUBLISHER_DISPLAY` to the values shown in Partner Center before submitting to the Microsoft Store. Publishing from Visual Studio (Release, folder profile) now also writes the MSI and MSIX to `dist`, next to the setup. To build both by hand, run `./installer/build-packages.ps1 -Version 0.4.5 -Publish` in PowerShell from the repository root (needs the .NET 8 SDK and the Windows SDK). The files appear in `dist`. The workflow runs the same script. The MSIX is unsigned. The MSI and MSIX include the Visual C++ runtime and the .NET runtime, so they need nothing else installed. Inside the MSIX the app uses a startup task instead of the registry, turns off its own updater and exposes the `rcu.exe` command; administrator only options stay in the setup and portable builds.

For Linux you only need the .NET 8 SDK. Run `bash linux/packaging/build-linux.sh <version>` on a Linux machine to produce the .deb, the AppImage and the two archives in `dist/`, or build the projects in `linux/` with `dotnet build`. The Linux projects share the models, profile handling and translations with the Windows app.

To preview the Linux interface from Visual Studio on Windows, open `linux/RcuLinux.sln`, set `RcuLinux.App` as the startup project and pick the **RCU demo** launch profile (or run `dotnet run --project linux/RcuLinux.App -- --demo`). Demo mode creates a fake GPU with moving sensor values so every page can be seen. Tuning cannot be applied in this mode because there is no service.

## Installer and releases

A `Build` workflow (`.github/workflows/build.yml`) compiles the project on every push and pull request and checks that the locale files share the same keys.

The installer is an Inno Setup script in `installer/RCU.iss`. It installs to `C:\Program Files\RCU` by default (changeable in the wizard) and offers to remove an old `C:\RCU` install it finds, adds Start menu and optional desktop shortcuts, an optional "start with Windows" entry and a normal uninstaller. When an existing RCU install is found in the folder, its old files are removed before the new version is copied. Settings and logs live in your user profile, so neither updating nor uninstalling touches them.

To build the installer locally:

1. In Visual Studio choose **Release**, right-click the **Red Control Utility** project, choose **Publish** and run the included **FolderProfile**.
2. The publish step trims what the app does not need (unused languages, AI and machine learning components, debug tools) and then compiles `installer/RCU.iss` with **Inno Setup 6.5 or later**. The script also works with Inno Setup 7, and the project looks for version 7 first.
3. The installer reads `Product` and `Version` from the published executable's metadata, which comes from `windows/RcuWin.App/RcuWin.App.csproj`. Nothing needs to be edited in the `.iss`. The output is `dist/RCU-Windows-Setup-<version>.exe`.

The package is self-contained and uses solid LZMA2 compression. It includes only the English, Brazilian Portuguese, Spanish, Simplified Chinese, Italian and Russian resources. The Simplified Chinese setup messages are from [Inno Setup's translation collection](https://github.com/jrsoftware/issrc/blob/is-6_7_4/Files/Languages/Unofficial/ChineseSimplified.isl).

To publish a GitHub release, set `Version` in the project file, then push a matching tag such as `0.2.8` (without a "v"). The release workflow builds only the platforms that changed since the previous release tag. A change under `linux/` (or in a file the Linux build shares with Windows, such as the models and locales) builds the Linux packages. A change in the Windows app or `installer/` builds the Windows files. A version bump alone builds nothing. A release can therefore carry Windows files, Linux files or both, with the same version number, and its notes show a section for each platform. Prefix a line in `CHANGELOG.md` with `Windows:` or `Linux:` to place it in that platform's notes, and leave it unprefixed for changes that apply to both. To add the missing platform to an existing version, run the workflow manually and choose `windows`, `linux` or `all`. Each updater picks the newest release that has files for its own system.

## Project layout

```
RedControlUtility/   code and data shared by Windows and Linux
  Models/            settings and profile models
  Services/          hardware facade
    Adlx/            ADLX interop (vtable calls), sessions for 3D, display and tuning
    Adl/             ADL fallbacks (Overdrive N, GPU scaling, FSR override, sensors)
    *.cs             profiles, sensors, overlay, updates, stability watchdog
  locales/           pt-BR.json, en-US.json, es-ES.json, zh-CN.json
  native/            optional RedAdlxHelper.dll
windows/
  RcuWin.Core/       Windows services and shims around the shared code
  RcuWin.App/        Avalonia app (Dashboard, Display, Apps, Overlays, Tuning, Profiles, Settings)
installer/           Inno Setup script and publish trimming
linux/
  RcuLinux.Core/     sysfs GPU backend, tuning and service protocol (shares code with the Windows app)
  RcuLinux.Helper/   root service that writes the settings
  RcuLinux.App/      Avalonia app with the same pages and look
  packaging/         systemd unit, desktop file, .deb, AppImage, archive scripts and Arch PKGBUILD
```

---

AI tools were used for scaffolding, boilerplate, and documentation drafting. All domain logic, driver interop, and release engineering were reviewed and validated manually.
