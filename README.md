<!-- v0.1.0 is a prerelease, so /releases/latest/ 404s; switch the links to /releases/latest/ after the first full release. -->
<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/media/header-dark.svg">
  <img src=".github/media/header-light.svg" width="720" alt="xenon for Windows and Linux">
</picture>

# xenon for desktop

**[xenon](https://github.com/heyxenon/heyxenon) on Windows and Linux.**

[![checks](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml/badge.svg)](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml)
[![licence: AGPL-3.0](https://img.shields.io/badge/licence-AGPL--3.0-3366e6)](LICENSE)
[![openssf scorecard](https://img.shields.io/ossf-scorecard/github.com/heyxenon/xenon-desktop)](https://scorecard.dev/viewer/?uri=github.com/heyxenon/xenon-desktop)
[![openssf best practices](https://www.bestpractices.dev/projects/18393/badge)](https://www.bestpractices.dev/projects/18393)

</div>

xenon reads the screen and acts through UI Automation on Windows and accessibility on Linux. It opens apps and windows, types, runs commands, locks the screen, plays and pauses media, sends files, shares its screen, runs plugins, listens for "Hey xenon" and can run a model on the computer. It lives in the tray and answers from any of your other devices. On Linux it can also act as a Bluetooth keyboard for an iPhone.

## See it

<div align="center">

<a href=".github/media/windows-pancakes.mp4"><img src=".github/media/windows-pancakes.gif" width="640" alt="xenon finds a pancake recipe on the web and saves it in a new Notepad file on Windows"></a>

<sub>On Windows (sped up): "Find a pancake recipe on the web, and write the ingredients and steps into a new Notepad file"</sub>

<br>

<a href=".github/media/phone-to-laptop-calculator.mp4"><img src=".github/media/phone-to-laptop-calculator.gif" width="640" alt="Asked on an Android phone, xenon opens Calculator on a Windows laptop, works out 128 times 3 and answers 384 on the phone"></a>

<sub>From the phone (sped up): "Open Calculator on my Windows laptop and work out 128 times 3"</sub>

</div>

## What it runs on

| System | Download |
|---|---|
| Windows (x64) | [xenon-setup.exe](https://github.com/heyxenon/xenon-desktop/releases/download/v0.1.0/xenon-setup.exe) |
| Linux x86_64 | [xenon-linux-x86_64.deb](https://github.com/heyxenon/xenon-desktop/releases/download/v0.1.0/xenon-linux-x86_64.deb) |
| Linux arm64 | [xenon-linux-arm64.deb](https://github.com/heyxenon/xenon-desktop/releases/download/v0.1.0/xenon-linux-arm64.deb) |

From v0.2.0 on, every download has a `.sigstore.json` signature beside it, made by this repository's `sign-release` workflow. To check one: `cosign verify-blob <file> --bundle <file>.sigstore.json --certificate-oidc-issuer https://token.actions.githubusercontent.com --certificate-identity https://github.com/heyxenon/xenon-desktop/.github/workflows/sign-release.yml@refs/heads/main` ([more](https://github.com/heyxenon/heyxenon/blob/main/docs/RELEASING.md#verify-a-download)).

There is no store listing yet. All builds are on the [releases page](https://github.com/heyxenon/xenon-desktop/releases) and at [heyxenon.com/download](https://heyxenon.com/download/). xenon updates itself from a signed list.

## Build

```sh
git clone --recurse-submodules https://github.com/heyxenon/xenon-desktop.git
```

`core/` is [xenon-core](https://github.com/heyxenon/xenon-core) as a submodule, pinned to the commit this app was built and tested with. After a pull, run `git submodule update` to follow it.

Needs the .NET 10 SDK and Go 1.27.3 or newer. Build on the OS you target.

Linux (also needs the GLib, GStreamer and BlueZ libraries):

```sh
core/libxenon/build.sh desktop
cd desktop && dotnet build
```

Windows, from Git Bash or another POSIX shell:

```sh
core/libxenon/build.sh desktop
cd desktop && dotnet build -r win-x64
```

## The code

| Folder | What it is |
|---|---|
| [`desktop/`](desktop/README.md) | the app, one Avalonia project for both systems |
| [`desktop/Tools/`](desktop/Tools) | what xenon can do on the computer |
| [`desktop/packaging/`](desktop/packaging) | the .deb, AppImage and Windows installer |
| [`core/`](https://github.com/heyxenon/xenon-core) | the shared Go library, words, icons and look |

The look, icons, words, logo and font are generated from `core/common/` during the build. Edit them there.

## Contributing

Pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Report vulnerabilities privately, as in [SECURITY.md](https://github.com/heyxenon/.github/blob/main/SECURITY.md).

## Licence

Copyright (C) 2026 Gokul Adethya and Indresh P.

[AGPL-3.0](LICENSE). Third-party licences are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
