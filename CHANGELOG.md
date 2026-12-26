### New
• Windows: Restore factory defaults button in Settings resets the GPU tuning and erases all settings, profiles and themes, then restarts the app.
• Windows: optional automatic recording of game sessions (Settings), with the last 10 kept as chart reports and a Last session button on the Dashboard.
• Windows: Report a problem now also opens the GitHub issue form, ready for the report file.
• Windows: driver power presets (Power saver, Quiet, Balanced, Turbo, Rage) on the Tuning page, only on GPUs that support them.
• Windows: Smart Access Memory and variable graphics memory options on the Tuning page, only where the driver supports them.
• Windows: video super resolution and video upscaling with sharpness on the Display page, only where supported.
• Linux: GPU power profile selector (3D, video, compute and others) on the Tuning page, shown only when the driver exposes it.

### Fixed
• Windows: the update messages (such as "launch") are now translated in every language, and the installer opens in the app language.
• Windows: the installed app entry shows the name and the version in separate columns instead of repeating the version in the name.
• Windows: Reset software color moved from the Profiles page to the Display page, where the color controls are.
• Windows: a failing recovery dialog can no longer crash the app at startup.
• Linux: shader cache cleaning respects MESA_SHADER_CACHE_DIR and an empty XDG_CACHE_HOME, and covers the RADV builtin shader folders.

### Improved
• Windows: the title bar icon is now a minimal R in the theme accent color.
• Windows: the driver update check now reads the official driver catalog first, picks the channel for each GPU generation, confirms the driver lists your GPU, opens the release notes, and only falls back to the web page when the catalog is unavailable.
• Windows: the installed driver version is also read from the installed software entry when the display class key does not have it.
• Removed unused code and 51 unused texts from every language.
• Linux: reading the driver fan curve from the preset box can no longer throw.
• Linux: the Arch and CachyOS package lists Mesa and Vulkan drivers as optional dependencies.
• Releases only build the Linux packages when Linux files changed.
