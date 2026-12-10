### New
• OptiScaler detection in the FSR check. Its own FSR files are ignored and the driver swap is still applied.
• Profile import adapts to your GPU. Color, color temperature, Adaptive Sync and the other display settings carry over, and monitors are matched by order when their IDs differ.
• Values tied to another card (clocks, voltage, VRAM, memory timing, fan RPM, FSR upgrade below RDNA 2) are skipped on import and listed in the message.
• FSR label per GPU: FSR 4.1 on RDNA 2 with Adrenalin 26.10.1 or newer, and on RDNA 3 and RDNA 4 with 26.6.2 or newer.
• Vulkan games that ship the newer FSR SDK DLLs count as native.

### Improved
• The FSR check reports a driver older than the minimum for your GPU as not supported, even if it answers the query.
• Export with Display ticked now includes per-game display settings such as color temperature. Apps leaves them out.
• Native FSR is only treated as done when the DLL is already 4.1 or newer, otherwise the driver may still upgrade it.

### Fixed
• Windows color profile and custom gamma changes were not saved to the profile until some other save, so they could be missing from exports.
• The sensor loop stopped for good after a single failed read.
• The display state notification could take the app down if a listener failed.

### Removed
• The GPU power trend warning in Settings, and the daily metrics sampling behind it.

### Known
• Whether the driver upgrades FSR 3.1 under OptiScaler is only confirmed when the game runs.
• FSR 4.1.2 on Vulkan depends on the driver's own game list, which RCU cannot read offline.
