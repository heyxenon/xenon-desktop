<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/media/mark.svg">
  <img src=".github/media/mark-light.svg" width="96" alt="xenon">
</picture>

# xenon for desktop

**[xenon](https://github.com/heyxenon/heyxenon) on Windows and Linux.**

[![checks](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml/badge.svg)](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml)
[![licence: AGPL-3.0](https://img.shields.io/badge/licence-AGPL--3.0-3366e6)](LICENSE)
[![openssf scorecard](https://img.shields.io/ossf-scorecard/github.com/heyxenon/xenon-desktop)](https://scorecard.dev/viewer/?uri=github.com/heyxenon/xenon-desktop)

</div>

<br>

It reads the screen and acts through UI Automation on Windows and accessibility on Linux, lives in the tray, and answers from any of your other devices.

## Get it

The Windows installer, the .deb and the AppImage are on the [releases page](https://github.com/heyxenon/xenon-desktop/releases) and at [heyxenon.com/download](https://heyxenon.com/download/). xenon updates itself from a signed list.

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

Part of [xenon](https://github.com/heyxenon/heyxenon), with [core](https://github.com/heyxenon/xenon-core), [Android](https://github.com/heyxenon/xenon-android) and [Apple](https://github.com/heyxenon/xenon-apple).

## Contributing

Pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Report vulnerabilities privately, as in [SECURITY.md](SECURITY.md).

## Licence

[AGPL-3.0](LICENSE). Third-party licences are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
