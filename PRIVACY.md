# Privacy

Last updated: 11 December 2026

## Summary

Red Control Utility (RCU) has no telemetry, analytics, crash reporting, identifiers or personal data collection. Everything it saves stays on your PC. The only network activity is two optional checks that you can turn off, and neither sends anything that identifies you or your PC.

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

Other small files (themes, the undervolt test state, report ZIPs) are stored in the same two folders. Nothing in them is sent anywhere. You can delete any of them to reset the app, and uninstalling does not remove them.

## Optional network requests

RCU makes only the two requests below. The **Check for updates** switch in Settings turns off both automatic checks. Clicking a check or download button yourself starts the matching request on demand.

**Update check (GitHub).** At startup, and when you press the check button, RCU asks the GitHub API for the latest release of this repository (`api.github.com`, and `github.com` if the API refuses the request). It sends only the standard HTTP headers, which include a user agent with the RCU version, plus your IP address as part of any web request. It receives the release tag and the download links. Nothing is stored except what is shown in the app. A new version is downloaded only when you press **Download**, from the same GitHub release.

**Driver check (AMD).** At startup, and when you press the check button, RCU reads the latest Adrenalin version from a public AMD driver page (`www.amd.com`). Your GPU model and your installed driver version are not sent. The page requested is a representative card for your GPU family, so AMD can tell the family (for example RX 6000) from the address but not your exact card. The request also carries the standard HTTP headers and your IP address. The result is cached for 24 hours in `driver-check.json`. RCU never downloads or installs drivers.

## Third-party services

Only GitHub and AMD are contacted, as described above. The installer may download the Microsoft Visual C++ runtime from Microsoft (`aka.ms`) if your PC does not have it. The portable zip does not.

## Report a problem

**Report a problem** in Settings builds a ZIP on your PC with the logs and diagnostics, with your user name and personal paths removed. RCU does not send it. If you want help, you attach it to a GitHub issue yourself.

## Children

RCU does not collect data from anyone, including children.

## Changes

Changes to this policy appear in this file and in the repository history.

## Contact

Open an issue at https://github.com/Khotyz/RCU/issues.
