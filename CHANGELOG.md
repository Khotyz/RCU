### New
• Legacy theme: the classic dark look with the system accent color on Windows. It is also available on Linux.
• Linux: RCU for Linux. The same app with the same pages, themes and look, for AMD Radeon cards on the amdgpu driver (Mesa stack). Live sensors, GPU clocks, voltage offset, VRAM clock, power limit, fan curve with zero RPM, quick presets, profiles, per-app profiles and the history charts all work on Linux. A small root service applies the settings so the app runs as your normal user.
• Linux packages: .deb (installs and starts the service), AppImage, a portable tar.gz, a service-only tar.gz and a PKGBUILD for Arch and CachyOS. Windows files now have "Windows" in their names.
• Linux per-game profiles: games are found by process name, including Windows games through a compatibility layer, with power limit, run on start, run on exit, threaded OpenGL, vertical sync off, anti-lag layer and frame limit options. Games are added from a Steam library scan, a file or a running process, and shader caches can be cleared.
• Linux: the app has a tray icon with profile switching, autostart and the same command line options as Windows, plus `--launch` for launch commands and `--reset`.
• Linux: the app checks the project releases at startup and shows a banner when a newer version exists, with a button that opens the releases page. It never downloads or installs anything by itself. It can be turned off in Settings, and there is a Check now button.
• New command line options: `--get-sensors`, `--list-profiles`, `--profile "<name>"`, `--set-tuning '<json>'` and `--diagnose`.

### Improved
• The history charts draw smooth curves with a soft fill.
• Windows: the app is precompiled (ReadyToRun), so it starts noticeably faster, which matters most when it launches with Windows and applies your saved tuning.
• Linux: the GPU name comes from the amdgpu ID list (device and revision), so cards that share a device ID, such as the 6750 XT, 6700 XT and 6750 GRE, are told apart.
• The active profile and the settings are saved through a temporary file, so a crash or power loss while saving can no longer leave a half written file.
• `--launch` waits for the game with events instead of fixed sleeps and checks that the running process is the same executable.
• The update check finds the newest release that has files for your system, so a release made for only one platform no longer hides the other.

### Fixed
• Windows: the MSIX now carries the Microsoft Store publisher identity, so it passes the Store package validation.
• The Settings icon in the side menu is now a gear.
• Windows: the icons of the collapsed side menu are centered.
• Windows: the driver color preset box keeps showing the matching preset after you apply it, or Custom when the values match none.
• Linux: the .deb package builds again (maintainer scripts had the wrong permissions), and the theme list shows its names.

### Known
• Linux: there is no AMD driver update check because the driver is the kernel and Mesa delivered by your distribution.
• Linux: this version has not been tested on a real Linux system yet. It follows the documented kernel interfaces, so some options may behave differently per GPU, kernel or distribution.
• Linux: the Display page, the Overlays page, global hotkeys and the Adrenalin import are not available. Color, scaling and adaptive sync belong to the desktop compositor and overlays have no method that works everywhere.
• Linux: tuning needs `amdgpu.ppfeaturemask=0xffffffff` on most distributions. Without it only sensors work.
• Linux: which tuning options appear depends on the GPU generation and kernel. RDNA 3 and RDNA 4 expose fewer options than RDNA 2.
• Linux: graphics options of a game are applied only when it starts through `rcu --launch %command%`. Process detection applies the power limit and commands only.
• Linux: the AppImage does not include the root service. Install it from the service archive or use the .deb.
• Linux: the tray icon needs an AppIndicator extension on GNOME.
• Linux: only x86_64, and no .rpm package yet.
