### New
• Switch profiles from the tray icon menu. The active profile is checked.
• Keep game list in sync in Apps: at startup RCU adds new Steam, Epic Games and GOG games, removes uninstalled ones and corrects a wrong executable. Games you remove yourself are not added again.
• Optional shortcut on the Profiles page that activates the next profile on every press.
• Record to CSV on the Dashboard writes every sensor reading with a timestamp until you stop it, even while you are in a game.
• Clear shader cache for a single game in Apps. RCU matches the driver cache id derived from the executable name, finds which cache files the running game holds open and remembers them, removes the files written during its sessions, and also empties the Steam shader cache folder of Steam games.
• The shader cache size is shown next to Clear shader caches in Settings, and the diagnostics list the driver cache values from the registry.

### Improved
• Game settings in Apps use fixed, aligned columns (Vertical Sync no longer sticks out), the shader cache size of the game is shown at the top with its Clear button, and the run commands are collapsed.
• The problem report diagnostics list your per-app profiles, the executable each one uses, whether it is running and its FSR check result.

### Fixed
• The profile overlay at game start now shows the settings of games that use the global profile. It was empty for them, so nothing appeared (for example in games added automatically).
• Dashboard status dots take the theme color on the first start instead of staying red until you change tab.
• FSR messages no longer say "Not supported" when the game simply has no FSR 3.1 DLL for the driver to upgrade. They use an icon, neutral wording and a tooltip that explains games with built in FSR 4.
• The FSR upgrade support is checked when RCU starts, again when a game starts, and every game folder is checked once in the background, whether or not it uses the global profile. The answer is saved and only checked again when the game executable changes, so Apps shows it right away and the scan does not repeat. It no longer says the driver does not support it for every game right after opening: a failed driver check is not remembered, the page says "Checking" until the answer is known, and if the driver does not confirm the message says so instead of blaming the PC.
• The FSR check in Apps now runs for games that use the global profile too. Before, with that box ticked the page read the greyed out option as unavailable and showed "Driver did not confirm" until you unticked it.
• The FSR note next to the option wraps instead of being cut.
• Record to CSV has a tooltip that explains what it saves.
• The shader cache row in Apps no longer cuts the Clear button text.
• FSR no longer shows "not recognized" for big game folders, for example after adding many games at once. The scan is faster and a timeout is not remembered.
• The navigation indicator uses the theme color on the first start, without switching tabs.
• Game search now picks the executable that matches the game name instead of the biggest file, so launchers and helper servers (like ReApplicationServer) are no longer chosen.
• Clear shader caches now also covers DX9Cache, OglpCache and the LocalLow AMD folders.
• A few leftover Portuguese log lines are now in English.
• A build warning (CA2014) about a stack allocation inside a loop in the GPU load code is gone.
