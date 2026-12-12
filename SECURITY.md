# Security policy

## Supported versions

Only the latest release receives fixes. Please update before reporting.

## Reporting a vulnerability

RCU runs with administrator rights and changes GPU driver settings, so security reports matter.

Do not open a public issue for a vulnerability. Use GitHub's private reporting instead: open the **Security** tab of this repository and choose **Report a vulnerability**. If that option is not available, open an issue that says only that you have a security report, without any details, and the maintainer will arrange a private channel.

Include:

- the RCU version and your Windows version;
- what you found and the steps to reproduce it;
- the impact you expect (for example, code running with administrator rights).

You will get an answer as soon as the maintainer can, and the fix goes into the next release.

## Scope

In scope: the RCU application, its installer and its release workflows.

Out of scope: bugs in AMD drivers, Windows or third-party tools such as OptiScaler, and problems that need an attacker who already has administrator rights on your PC.

## Privacy

RCU collects no telemetry. See [PRIVACY.md](PRIVACY.md).
