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

This repo holds only the Windows and Linux app: the part that touches the screen, input, Bluetooth, notifications and the tray. Everything shared runs in [xenon-core](https://github.com/heyxenon/xenon-core), included here as `core/`. The phone and Mac apps have their own repos, which the overview links.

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
| Windows 10 (version 2004) or later, x64 | installer, or a portable .zip that runs without installing, from [releases](https://github.com/heyxenon/xenon-desktop/releases) |
| Linux, on Intel or AMD (x86_64) or Arm (arm64) | .deb, from [releases](https://github.com/heyxenon/xenon-desktop/releases) |

Or pick your devices at [heyxenon.com/download](https://heyxenon.com/download/). On other Linux distributions, [build from source](#build). There's no store build for Windows or Linux.

Every file on a release page has a `.sigstore.json` signature beside it. [How to check it](https://github.com/heyxenon/heyxenon/blob/main/docs/RELEASING.md#verify-a-download).

The computer joins your network when you sign in. xenon checks for its own updates; when one is ready, you press Restart to update.

**Before you talk:** turn off "Answer only my voice" on the Model page. It starts on, but teaching xenon your voice doesn't work on Windows or Linux yet, so for now talking needs it off.

Linux desktops run on one of two display systems: X11, or the newer Wayland. Wayland asks you before an app may see or control the screen: once on newer desktops, and once each time xenon starts on older ones, such as GNOME 42.

On Linux, showing your screen needs GStreamer's H.264 encoder, `x264enc`, and seeing another screen needs its H.264 decoder, `avdec_h264`. On Wayland, seeing this computer's screen also needs GStreamer's PipeWire plugin. On Debian and Ubuntu, install them all with `sudo apt install gstreamer1.0-plugins-ugly gstreamer1.0-libav gstreamer1.0-pipewire`. Without the natural voice, xenon speaks through Linux's own speech (`spd-say`).

## What works here

✓ works · S needs a setup or permission from you first · — not built yet (not an OS limit) · ? not tried on a real device yet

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
| Use another device's model, or lend this one | ?²¹ | ?²¹ |
| Use apps | ✓ | S⁶ |
| Open an app | ✓ | S⁷ |
| App windows | ✓ | S⁸ |
| Run commands | ✓ | ✓ |
| Lock the screen | ✓ | ✓ |
| Media | ✓ | ✓ |
| Do Not Disturb | — | ✓⁹ |
| Show this screen | ✓ | S¹⁰ |
| See a screen | ✓ | S¹¹ |
| Take control | ✓ | S¹¹ |
| Be controlled by your other devices | ✓ | S¹² |
| Be a Bluetooth keyboard | S¹³ | ?¹⁴ |
| Wake xenon on a nearby iPhone (Bluetooth doorbell) | ?¹⁵ | ?¹⁵ |
| Read and answer notifications | — | —¹⁶ |
| Post a notification | ✓ | ✓¹⁷ |
| Plugins | ✓ | ✓ |
| Send files | ✓ | ✓ |
| Starts with the device | S¹⁸ | S¹⁸ |
| Updates itself | ✓¹⁹ | ✓²⁰ |

1. On Wayland, the shortcut works only where Linux lets an app have a shortcut while another app is in front.
2. See [before you talk](#get-it).
3. See [before you talk](#get-it). On arm64, voice is built in but not confirmed yet.
4. Teaching xenon your voice doesn't work here yet.
5. x86_64 only.
6. Turn on accessibility in your Linux settings. On Wayland, also allow screen and input once, when Linux asks.
7. Turn on accessibility in your Linux settings.
8. Turn on accessibility in your Linux settings. On Wayland, xenon can only ask a window to come forward, and most windows refuse.
9. GNOME only.
10. Nothing on X11. On Wayland, allow once when Linux asks. Also needs GStreamer's H.264 encoder (see above).
11. Needs GStreamer's H.264 decoder (see above), for the other device's screen.
12. Nothing on X11. On Wayland, allow once when Linux asks.
13. For Android devices, not for an iPhone ([why](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#why-some-devices-can-do-less)).
14. Pair once in the other device's Bluetooth settings. Not tried on a real device yet.
15. The doorbell is a short Bluetooth signal that wakes xenon on a nearby iPhone. To act on it, another device still has to be its keyboard.
16. Plugins hear new notifications arrive, but xenon can't read or answer them.
17. A reply box only where Linux supports one.
18. Turn on "Open at login".
19. Installed copies only. You press Restart to update.
20. The installed .deb only. You press Restart to update, and Linux asks for your password.
21. Coming in the next release.

On both, plugins hear the power and the screen locking; on Linux they also hear notifications arrive. Every device side by side: [what works where](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md).

Your devices trust each other: xenon doesn't ask before one of them runs a command here, or sees or controls this computer ([more](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#ask-here-act-there)). It still won't press on a password or permission prompt; those are for you.

## Why some things are limited

- **Windows** can't be an iPhone's Bluetooth keyboard ([why](https://github.com/heyxenon/heyxenon/blob/main/docs/platforms.md#why-some-devices-can-do-less)).
- **Windows** doesn't let xenon use an app that runs as administrator.
- **Windows** shares only the main monitor. While a UAC prompt or the lock screen is up, the others see the last picture.
- **Reading other apps' notifications**, and teaching xenon your voice, aren't built yet on Windows or Linux.
- **Wayland** asks before xenon may see or control the screen. It also limits shortcuts that work while another app is in front, and bringing windows forward.
- **Do Not Disturb** is built only for GNOME.
- **Voice on Linux arm64** is built in, but nobody has confirmed it on an arm64 computer yet.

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

On Linux only, there is a quicker compile-only route that needs no Docker: it leaves out the local model server and the voice libraries, so it is not the full build above, and it is only known to compile and pass the format check — whether the app then starts without those files is unverified.

```sh
mkdir -p desktop/libs
(cd core/libxenon && go build -trimpath -tags=ts_omit_peerapiserver -o ../../desktop/libs/xenon-stdio ./cmd/xenon-stdio)
cd desktop && dotnet build
dotnet format --verify-no-changes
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

## Uninstall

On Windows, remove xenon in Settings > Apps. On Linux, run `sudo apt remove xenon`. To make the computer forget its device and settings, also delete xenon's folder: `%LOCALAPPDATA%\Xenon` on Windows, `~/.local/share/Xenon` on Linux. It holds the network, the model and voice settings, the Wayland permission and, on Windows, the names of Bluetooth devices.

## Contributing

Pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Report a bug or an idea in this repo's [issues](https://github.com/heyxenon/xenon-desktop/issues/new/choose); a problem that isn't only about Windows or Linux goes to the [xenon tracker](https://github.com/heyxenon/heyxenon/issues/new/choose). Please report vulnerabilities privately, as in [SECURITY.md](SECURITY.md).

## Licence

Copyright (C) 2026 Gokul Adethya and Indresh P.

[AGPL-3.0](LICENSE). Third-party licences are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
