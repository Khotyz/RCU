### New
• Game search and Keep game list in sync now also cover Battle.net, EA App and Ubisoft Connect. New games follow the global profile and the same name matching avoids launchers, helpers and crash handlers.
• Battery profile: an optional setting in Settings, shown only on PCs with a battery, that activates a chosen profile when the laptop runs on battery and returns to the previous one when plugged in. A running game profile always wins, and the switch is written to the applies log.
• New command line options: `--get-sensors`, `--list-profiles`, `--profile "<name>"`, `--set-tuning '<json>'` and `--diagnose`. They print to standard output, never open a window and exit with a status code.
• Import from Adrenalin on the Profiles page reads an AMD Software tuning export (.xml or a .zip with it) into a new profile with the GPU clocks, voltage, VRAM clock and fan curve, and shows what was imported.

### Improved
• The active profile and the settings are saved through a temporary file, so a crash or power loss while saving can no longer leave a half written file.
• `--launch` waits for the game with events instead of fixed sleeps, checks that the running process is the same executable, and gives up waiting for a hand off after 30 seconds.
• "No cache found" in the game editor now has a help icon with a tooltip that explains why.

### Fixed
• A leftover Portuguese line in the instability log is now in English.
