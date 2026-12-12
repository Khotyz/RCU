# Contributing

Thanks for helping with Red Control Utility. Bug reports, driver findings and pull requests are all welcome.

## Reporting a problem

Open an issue and choose the matching form. The most useful thing you can attach is the ZIP from **Settings → Report a problem**. It holds the logs and diagnostics with your user name and personal paths removed. Nothing is sent automatically.

## Building

See [Building from source](README.md#building-from-source). Visual Studio 2022 with the .NET desktop workload, the Windows App SDK tooling, the Windows SDK and the .NET 8 SDK are required. Build with platform **x64** and configuration **Release**.

## Rules for code

- All code is in English: identifiers, log messages and exceptions.
- The code has no comments.
- UI text lives only in `RedControlUtility/locales/*.json`. There are four files (`pt-BR`, `en-US`, `es-ES`, `zh-CN`) and they must keep exactly the same keys. The Build workflow fails when they differ.
- Use the app's existing terms for the same technology (for example "Adaptive Sync (VRR / FreeSync)") instead of new names.
- Do not change the ADL or ADLX interop unless the change is about the interop itself.
- Keep changes focused. One pull request should do one thing.

## Pull requests

1. Fork the repository and create a branch.
2. Make the change and build it in Release x64.
3. Describe what changed and which GPU and driver you tested on.

Pull requests are checked by the Build workflow. A change to `RedControlUtility.csproj` that raises the version starts a release when it reaches `master`, so version bumps are made by the maintainer.

## License

By contributing you agree that your work is released under the [GPL-3.0](LICENSE.txt).
