<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/media/mark.svg">
  <img src=".github/media/mark-light.svg" width="96" alt="xenon">
</picture>

# xenon for desktop

**[xenon](https://github.com/heyxenon/heyxenon) on Windows and Linux.**

[![checks](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml/badge.svg)](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml)
[![release](https://img.shields.io/github/v/release/heyxenon/xenon-desktop?color=3366e6&label=release)](https://github.com/heyxenon/xenon-desktop/releases)
[![licence: AGPL-3.0](https://img.shields.io/badge/licence-AGPL--3.0-3366e6)](LICENSE)

</div>

<br>

xenon on Windows and Linux. It reads the screen and acts through UI Automation on Windows and accessibility on Linux, lives in the tray, and answers from any of your other devices.

<div align="center"><img src=".github/media/devices.png" width="820" alt="xenon on a Windows laptop, an Android phone and a watch"></div>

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
| [`core/`](https://github.com/heyxenon/xenon-core) | xenon-core: the Go library, words, icons and look, as a submodule |

The look, icons, words, logo and font are generated from `core/common/` during the build and are gitignored.

## The xenon repositories

| Repository | What it is |
|---|---|
| [heyxenon](https://github.com/heyxenon/heyxenon) | start here: what xenon is, install, and links |
| [xenon-core](https://github.com/heyxenon/xenon-core) | the Go library every app runs, plus words, icons, look and local-model builds |
| [xenon-android](https://github.com/heyxenon/xenon-android) | Android phone, TV and Wear OS, in Kotlin and Compose |
| [xenon-apple](https://github.com/heyxenon/xenon-apple) | Mac, iPhone and Apple Watch, in Swift and SwiftUI |
| [xenon-desktop](https://github.com/heyxenon/xenon-desktop) | Windows and Linux, in C# and Avalonia |

## Contributing

Pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md). To report a vulnerability, see [SECURITY.md](SECURITY.md). Everyone here follows the [code of conduct](CODE_OF_CONDUCT.md).

## Licence

Free software under the [GNU Affero General Public License v3.0](LICENSE). The software it builds on, and their licences, are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
