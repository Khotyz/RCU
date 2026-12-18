# Privacy

Last updated: 18 December 2026

## Summary

Red Control Utility (RCU) has no telemetry, analytics, crash reporting, identifiers or personal data collection. Everything it saves stays on your PC. The only network activity is two optional checks that you can turn off, and neither sends anything that identifies you.

## What RCU does not do

- No telemetry or usage statistics.
- No analytics.
- No automatic crash reports.
- No device ID, account, license key or sign-in.
- No ads.
- No third-party SDKs for tracking.
- No reading or uploading of your files, games or settings.

## Data stored locally

RCU keeps its files in your user profile. In portable mode (a `portable.txt` file next to `RedControlUtility.exe`) they live in a `data` folder beside the executable instead.

| File or folder | Location | What it holds |
| --- | --- | --- |
| `settings.json` | `%APPDATA%\RedControlUtility` | App preferences |
| `profile.json` | `%APPDATA%\RedControlUtility` | The active profile |
| `profiles\*.json` | `%APPDATA%\RedControlUtility` | Your saved profiles |
| `driver-baseline.json` | `%APPDATA%\RedControlUtility` | The driver state captured for the reset option |
| `driver-check.json` | `%LOCALAPPDATA%\RedControlUtility` | The cached result of the driver check |
| `applies.log` | `%LOCALAPPDATA%\RedControlUtility` | A history of what RCU applied |
| `logs\*.log` | `%LOCALAPPDATA%\RedControlUtility` | Diagnostic logs |

Other small files (themes, the undervolt test state, report ZIPs) are stored in the same two folders. Nothing in them is sent anywhere. You can delete any of them to reset the app, and uninstalling the setup does not remove them. The Store package keeps them in its own app data, which Windows removes on uninstall.

## Optional network requests

RCU makes only the two requests below. The **Check for updates** switch in Settings turns off both automatic checks, and the **Check for AMD driver updates** switch turns off the driver check on its own. In the Microsoft Store package the update check does not exist, because the Store delivers updates. Clicking a check or download button yourself starts the matching request on demand.

**Update check (GitHub).** At startup, and when you press the check button, RCU asks the GitHub API for the latest release of this repository (`api.github.com`, and `github.com` if the API refuses the request). It sends only the standard HTTP headers, which include a user agent with the RCU version, plus your IP address as part of any web request. It receives the release tag and the download links. Nothing is stored except what is shown in the app. A new version is downloaded only when you press **Download**, from the same GitHub release.

**Driver check (AMD).** At startup, and when you press the check button, RCU reads the latest driver version from the public AMD driver page of your GPU model (`www.amd.com`). The address of that page names your GPU model, so AMD can tell which model was requested. Your installed driver version, your name, your PC name and any identifier are not sent. The request also carries the standard HTTP headers and your IP address. The result is cached for 24 hours in `driver-check.json`. RCU never downloads or installs drivers. You can turn this check off in Settings.

## Third-party services

Only GitHub and AMD are contacted, as described above. The setup may download the Microsoft Visual C++ runtime from Microsoft (`aka.ms`) if your PC does not have it. The portable zip and the Store package do not.

## Report a problem

**Report a problem** in Settings builds a ZIP on your PC with the logs and diagnostics, with your user name and personal paths removed. RCU does not send it. If you want help, you attach it to a GitHub issue yourself.

## Children

RCU does not collect data from anyone, including children.

## Changes

Changes to this policy appear in this file and in the repository history.

## Contact

Open an issue at https://github.com/Khotyz/RCU/issues.
