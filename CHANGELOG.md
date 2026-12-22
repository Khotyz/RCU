### New
• Windows: the whole app was rebuilt on Avalonia, the same interface framework used on Linux, so both systems share one design and one set of pages. Every function of the previous version is kept, the colors follow the active theme everywhere, and memory use stays low. The setup, portable ZIP, MSI and MSIX all ship this app.
• Windows: the in game overlays now match the app cards, with a themed border and rounded corners.
• Windows: the tray menu lists profiles in a submenu only when there is more than one, and marks the active one.
• Windows: Windows App SDK is no longer needed. The app is built with Avalonia, SkiaSharp and .NET, which are bundled.
• Sensor recordings now also produce a readable HTML report with summary table and charts, and the CSV opens correctly in spreadsheets of every region.
• Windows: voltage and frequency curve charts, fan curve editor with zero RPM zone and manual points, per-app profiles page and undo with Ctrl+Z.
• Linux: RCU for Linux. The same app with the same pages, themes and look, for AMD Radeon cards on the amdgpu driver (Mesa stack). Live sensors, GPU clocks, voltage offset, VRAM clock, power limit, fan curve with zero RPM, quick presets, profiles, per-app profiles and the history charts all work on Linux. A small root service applies the settings so the app runs as your normal user.
• Linux packages: .deb (installs and starts the service), AppImage, a portable tar.gz, a service-only tar.gz and a PKGBUILD for Arch and CachyOS. Windows files now have "Windows" in their names.
• Linux per-game profiles: games are found by process name, including Windows games through a compatibility layer, with power limit, run on start, run on exit, threaded OpenGL, vertical sync off, anti-lag layer and frame limit options. Games are added from a Steam library scan, a file or a running process, and shader caches can be cleared.
• Linux: the app has a tray icon with profile switching, autostart and the same command line options as Windows, plus `--launch` for launch commands and `--reset`.
• Game search and Keep game list in sync now also cover Battle.net, EA App and Ubisoft Connect.
• Battery profile: an optional setting, shown only on PCs with a battery, that activates a chosen profile on battery and returns to the previous one when plugged in.
• New command line options: `--get-sensors`, `--list-profiles`, `--profile "<name>"`, `--set-tuning '<json>'` and `--diagnose`.
• Windows: import from Adrenalin on the Profiles page reads an AMD Software tuning export (.xml or a .zip with it) into a new profile.
• Linux: the app checks the project releases at startup and shows a banner when a newer version exists, with a button that opens the releases page. It never downloads or installs anything by itself. It can be turned off in Settings, and there is a Check now button.
• Windows: MSI and MSIX packages are now built by the release workflow and attached to the release as RCU-Windows-<version>.msi and .msix. The MSIX is unsigned and prepared for the Microsoft Store.
• Windows: Store ready: inside the MSIX the app starts with Windows through a startup task, the built in updater is turned off because the Store delivers updates, and the rcu.exe command works from any terminal. The MSI and MSIX carry the Visual C++ runtime and the .NET runtime inside, so nothing else has to be installed.

### Improved
• Windows: the AMD driver check now looks up the page of your exact GPU model instead of one fixed card per generation, so a Radeon RX 6750 XT is no longer sent to the 6750 GRE page. When the model page cannot be read it falls back to the generation and links the general driver page.
• Windows: new setting to turn the AMD driver update check on or off. It is independent from the app update check.
• Linux: the GPU name comes from the amdgpu ID list (device and revision), so cards that share a device ID, such as the 6750 XT, 6700 XT and 6750 GRE, are told apart.
• The active profile and the settings are saved through a temporary file, so a crash or power loss while saving can no longer leave a half written file.
• `--launch` waits for the game with events instead of fixed sleeps and checks that the running process is the same executable.
• Windows: "No cache found" in the game editor now has a help icon with a tooltip that explains why.
• Windows: the privacy policy now describes the exact model driver check, and Settings shows a short independence notice about trademarks.
• The update check finds the newest release that has files for your system, so a release made for only one platform no longer hides the other.

### Fixed
• Windows: the AMD driver check ran only when the app update check was on. Each one now has its own switch in Settings, so you can keep only the app check, only the driver check, both or none.
• Windows: a leftover Portuguese line in the instability log is now in English.

### Known
• Windows: the MSI and MSIX packages are new and have not been tested yet. In the MSIX, options that need administrator rights (graphics system settings, FPS tracing) are unavailable because packaged apps cannot be elevated. Use the setup or the portable zip for those.
• Linux: there is no AMD driver update check because the driver is the kernel and Mesa delivered by your distribution.
• Linux: this version has not been tested on a real Linux system yet. It follows the documented kernel interfaces, so some options may behave differently per GPU, kernel or distribution.
• Linux: the Display page, the Overlays page, global hotkeys and the Adrenalin import are not available. Color, scaling and adaptive sync belong to the desktop compositor and overlays have no method that works everywhere.
• Linux: tuning needs `amdgpu.ppfeaturemask=0xffffffff` on most distributions. Without it only sensors work.
• Linux: which tuning options appear depends on the GPU generation and kernel. RDNA 3 and RDNA 4 expose fewer options than RDNA 2.
• Linux: graphics options of a game are applied only when it starts through `rcu --launch %command%`. Process detection applies the power limit and commands only.
• Linux: the AppImage does not include the root service. Install it from the service archive or use the .deb.
• Linux: the tray icon needs an AppIndicator extension on GNOME.
• Linux: only x86_64, and no .rpm package yet.
