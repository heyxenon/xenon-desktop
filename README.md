<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/media/header-dark.svg">
  <img src=".github/media/header-light.svg" width="720" alt="xenon for Windows and Linux">
</picture>

# xenon for Windows and Linux

**[xenon](https://github.com/heyxenon/heyxenon) on Windows and Linux computers.**

[![checks](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml/badge.svg)](https://github.com/heyxenon/xenon-desktop/actions/workflows/checks.yml)
[![licence: AGPL-3.0](https://img.shields.io/badge/licence-AGPL--3.0-3366e6)](LICENSE)
[![openssf scorecard](https://img.shields.io/ossf-scorecard/github.com/heyxenon/xenon-desktop)](https://scorecard.dev/viewer/?uri=github.com/heyxenon/xenon-desktop)
[![openssf best practices](https://www.bestpractices.dev/projects/18393/badge)](https://www.bestpractices.dev/projects/18393)

</div>

This is the xenon app for Windows and Linux computers. New to xenon? Start with the [overview](https://github.com/heyxenon/heyxenon).

## What it does here

xenon uses the computer's apps the way you would: it opens them, reads the screen, clicks, types, drags, scrolls, zooms and handles windows. It runs commands, locks the screen, controls media and sends files. It shows the screen to your other devices, runs plugins, listens for "Hey xenon", and can run a model right on the computer. It sits in the tray, so your other devices can reach it while its window is closed. Press Alt+Shift+Space for the quick-ask panel.

<div align="center">

<a href=".github/media/windows-pancakes.mp4"><img src=".github/media/windows-pancakes.gif" width="640" alt="xenon finds a pancake recipe on the web and saves it in a new Notepad file on Windows"></a>

<sub>On Windows (sped up): "Find a pancake recipe on the web, and write the ingredients and steps into a new Notepad file"</sub>

<br>

<a href=".github/media/phone-to-laptop-calculator.mp4"><img src=".github/media/phone-to-laptop-calculator.gif" width="640" alt="Asked on an Android phone, xenon opens Calculator on a Windows laptop, works out 128 times 3 and answers 384 on the phone"></a>

<sub>From the phone (sped up): "Open Calculator on my Windows laptop and work out 128 times 3"</sub>

</div>

## Get it

| System | Download |
|---|---|
| Windows 10 (version 2004) or later, x64 | installer, from [releases](https://github.com/heyxenon/xenon-desktop/releases) |
| Linux, on Intel or AMD (x86_64) or Arm (arm64) | .deb, from [releases](https://github.com/heyxenon/xenon-desktop/releases) |

Or pick your devices at [heyxenon.com/download](https://heyxenon.com/download/). On other Linux distributions, [build from source](#build). There's no store build for Windows or Linux.

The computer joins your network when you sign in. xenon checks for its own updates; when one is ready, you press Restart to update.

**Before you talk:** turn off "Answer only my voice" on the Model page. It starts on, but teaching xenon your voice doesn't work on Windows or Linux yet, so for now talking needs it off.

Linux desktops run on one of two display systems: X11, or the newer Wayland. Wayland asks you once before an app may see or control the screen.

On Linux, showing your screen needs GStreamer's H.264 encoder, `x264enc`, and seeing another screen needs its H.264 decoder, `avdec_h264`. On Debian and Ubuntu they're in the `gstreamer1.0-plugins-ugly` and `gstreamer1.0-libav` packages. Without the natural voice, xenon speaks through Linux's own speech (`spd-say`).

## What works here

✓ works · S needs a setup or permission from you first · — not built yet (not an OS limit)

| Feature | Windows | Linux |
|---|:-:|:-:|
| Your other devices can act on it | ✓ | ✓ |
| Type to ask | ✓ | ✓ |
| Quick-ask panel | ✓ | ✓¹ |
| Talk | S² | S³ |
| "Hey xenon" | S² | S³ |
| Answer only my voice | —⁴ | —⁴ |
| Natural voice | ✓ | ✓⁵ |
| Model on this device | ✓ | ✓ |
| Use apps | ✓ | S⁶ |
| Open an app | ✓ | S⁷ |
| App windows | ✓ | S⁸ |
| Run commands | ✓ | ✓ |
| Lock the screen | ✓ | ✓ |
| Media | ✓ | ✓ |
| Do Not Disturb | — | ✓⁹ |
| Show this screen | ✓ | S¹⁰ |
| See a screen | ✓ | S¹¹ |
| Take control | ✓ | ✓ |
| Be controlled by your other devices | ✓ | S¹² |
| Be a Bluetooth keyboard | S¹³ | S¹⁴ |
| Ring an iPhone's doorbell | ✓¹⁵ | ✓ |
| Read and answer notifications | — | —¹⁶ |
| Post a notification | ✓ | ✓¹⁷ |
| Plugins | ✓ | ✓ |
| Send files | ✓ | ✓ |
| Starts with the device | S¹⁸ | S¹⁸ |
| Updates itself | ✓¹⁹ | ✓²⁰ |

1. On Wayland, the shortcut works only where Linux lets an app have a shortcut while another app is in front.
2. Turn off "Answer only my voice" first ([before you talk](#get-it)).
3. Same as note 2. Also x86_64 only: voice doesn't work on arm64 yet.
4. Teaching xenon your voice doesn't work here yet. The setting starts on, so turn it off to talk.
5. x86_64 only.
6. Turn on accessibility in your Linux settings. On Wayland, also allow screen and input once, when Linux asks.
7. Turn on accessibility in your Linux settings.
8. Turn on accessibility in your Linux settings. Bringing a window forward on Wayland isn't confirmed yet.
9. GNOME only.
10. Nothing on X11. On Wayland, allow once when Linux asks. Also needs GStreamer's H.264 encoder (see above).
11. Needs GStreamer's H.264 decoder (see above).
12. Nothing on X11. On Wayland, allow once when Linux asks.
13. For Android devices, not for an iPhone ([why](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#why-some-devices-can-do-less)).
14. Pair once in the other device's Bluetooth settings. Not yet tried with an iPhone.
15. This wakes xenon on the iPhone. To act on it, another device still has to be its keyboard.
16. Plugins hear new notifications arrive, but xenon can't read or answer them.
17. A reply box only where Linux supports one.
18. Turn on "Open at login".
19. Installed copies only. You press Restart to update.
20. The installed .deb only. You press Restart to update, and Linux asks for your password.

On both, plugins hear the power and the screen locking; on Linux they also hear notifications arrive. Every device side by side: [what works where](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md).

Your devices trust each other: xenon doesn't ask before one of them runs a command here, or sees or controls this computer ([more](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#ask-here-act-there)).

## Why some things are limited

- **Windows** can't be an iPhone's Bluetooth keyboard ([why](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#why-some-devices-can-do-less)).
- **Reading other apps' notifications**, and teaching xenon your voice, aren't built yet on Windows or Linux.
- **Wayland** asks once before xenon may see or control the screen. It also limits shortcuts that work while another app is in front, and bringing windows forward.
- **Do Not Disturb** is built only for GNOME.
- **Voice on Linux arm64** doesn't work yet: the build ships speech libraries for x86_64 only.

## How it works inside

The app does what only the OS can: the screen, accessibility, screen capture, notifications and Bluetooth. Everything else, from your network to chats, tools, plugins, voice and the model calls, is [xenon-core](https://github.com/heyxenon/xenon-core). On Windows the app loads it as a library. On Linux it runs as a small separate program beside the app ([why](https://github.com/heyxenon/xenon-core#where-it-runs)). How the parts fit together across devices is in [architecture](https://github.com/heyxenon/heyxenon/blob/main/docs/architecture.md).

## Build

```sh
git clone --recurse-submodules https://github.com/heyxenon/xenon-desktop.git
```

`core/` is [xenon-core](https://github.com/heyxenon/xenon-core), pinned to the commit this app was built and tested with. After a pull, run `git submodule update`.

You'll need the .NET 10 SDK, Go 1.27.4 or newer, and Docker, for the model server build. Build on the OS you're targeting.

Linux (you'll also need the GLib, GStreamer and BlueZ libraries):

```sh
core/libxenon/build.sh desktop
cd desktop && dotnet build
```

Windows, from Git Bash or another POSIX shell:

```sh
core/libxenon/build.sh desktop
cd desktop && dotnet build -r win-x64
```

How to package the .deb and the Windows installer is in [`desktop/README.md`](desktop/README.md).

## The code

| Folder | What it is |
|---|---|
| [`desktop/`](desktop/README.md) | the app, one project for both systems; a file ending in `.Windows.cs` or `.Linux.cs` belongs to just one |
| [`desktop/Tools/`](desktop/Tools) | what xenon can do on the computer |
| [`desktop/packaging/`](desktop/packaging) | the .deb |
| [`core/`](https://github.com/heyxenon/xenon-core) | xenon-core: the shared library, and the app's text, icons and look |

The app's text, icons and look are written in from `core/common/` during the build, so that's where you change them.

## Contributing

Pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Please report vulnerabilities privately, as in [SECURITY.md](https://github.com/heyxenon/.github/blob/main/SECURITY.md).

## Licence

Copyright (C) 2026 Gokul Adethya and Indresh P.

[AGPL-3.0](LICENSE). Third-party licences are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
