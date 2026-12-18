# Microsoft Store submission notes

Text to paste into Partner Center for the MSIX. Checked against the Microsoft Store Policies (section 10) on 18 December 2026. Only the Partner Center review decides.

## Product

- Name: Red Control Utility
- Category: Utilities and tools
- Privacy policy URL: https://github.com/Khotyz/RCU/blob/master/PRIVACY.md
- Website and support: https://github.com/Khotyz/RCU

## Short description

Lightweight GPU monitoring and tuning utility.

## Description

Red Control Utility is a lightweight tool to monitor and tune your graphics card. It shows live temperature, clocks, power, fan speed and usage, and lets you set clocks, voltage, power limit and the fan curve, save profiles and switch them per game.

Designed for AMD Radeon graphics cards from Polaris to RDNA 4. It uses the public driver interfaces that come with the AMD graphics driver, so the driver must be installed.

No telemetry, no ads, no account. Settings stay on your PC.

Red Control Utility is an independent community project. It is not affiliated with, endorsed by or sponsored by AMD or any other company. All product names and trademarks belong to their respective owners.

## Search terms (7 at most, no other product names)

gpu monitor, gpu tuning, undervolt, fan curve, overclock, graphics utility, power limit

## Certification notes

- The app is a Win32 desktop application and declares runFullTrust. It needs it to load the graphics driver libraries (the AMD display driver) and to read GPU sensors, which cannot be done from the app container.
- Dependency on a non-Microsoft driver (policy 10.2.4): the app reads and tunes the GPU through the AMD graphics driver that the user already has installed. The app does not install, bundle or modify any driver and has no service of its own.
- The app does not request administrator rights. Options that need them are disabled in the Store package.
- The app does not update itself in the Store package. Updates come from the Store.
- The app does not download or run remote code.
- Network use: an optional page request to the AMD driver page to tell the user about a newer driver, off switch in Settings. See the privacy policy.
- Start with Windows uses a startup task that the user enables in Settings.
- To test fully, a PC with an AMD Radeon graphics card and driver is needed.
