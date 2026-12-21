# desktop

The Linux and Windows app, in C# with Avalonia. One project, `Xenon.Desktop.csproj`, builds for both; files ending `.Linux.cs` or `.Windows.cs` belong to one OS.

The Go side ([libxenon](https://github.com/heyxenon/xenon-core/blob/main/libxenon/README.md)) is a separate `xenon-stdio` process on Linux, which `Go/Bind.Linux.cs` talks to, and a DLL on Windows. Bluetooth is `Radio.Linux.cs` (BlueZ) and `Radio.Windows.cs`. Both also run the doorbell: a Bluetooth signal that wakes xenon on a nearby iPhone.

```sh
../core/libxenon/build.sh desktop
dotnet build
```

Build on the OS you target: the script builds the Windows library on Windows and `xenon-stdio` elsewhere. `dotnet build` generates the look, icons, words, logo and font from [`core/common/`](https://github.com/heyxenon/xenon-core/blob/main/common/README.md) itself.

Folders are by page, as in the other apps: `Chat`, `Devices`, `Model`, `Plugins`, `Permissions` and `General`. `App` holds start-up and the tray, `Go` the bridge to xenon-core, `Screen` sharing, watching and Bluetooth, `Voice` the voice, `Panel` the quick-ask panel, and `Tools/` what the model can do on this device. `Access` holds what a tool needs the person to grant outside xenon, `DBus` the Linux D-Bus interfaces, and `FirstRun` the splash and joining screens.

## Packaging and updates

`General/` is the General page, with Check for updates. Go downloads the update named in a signed list of releases and checks its signature ([update](https://github.com/heyxenon/xenon-core/blob/main/libxenon/internal/update/README.md)). On a metered network, xenon checks only when you press Check for updates. Then the .deb installs through `pkexec` and `packaging/install-update`, whose polkit action asks for the password as "xenon wants to install an update", and on Windows [Velopack](https://velopack.io) installs the checked package. The update code also handles an AppImage, but nothing here builds one yet. Debug builds, and builds run from source, show only the version.

`-p:Build` is the release commit's time in minutes, which the list compares; `<Version>` is what people see.

```sh
packaging/package.sh             # xenon-linux-x86_64.deb
ARCH=arm64 packaging/package.sh  # xenon-linux-arm64.deb
```

On Windows, after `../core/libxenon/build.sh desktop`:

<!-- x-release-please-start-version -->
```sh
dotnet publish -c Release -r win-x64 --self-contained -p:Version=0.3.0 -p:Build=$(( $(git log -1 --format=%ct) / 60 )) -o publish
vpk pack -u xenon -v 0.3.0 -p publish -e Xenon.Desktop.exe -i Assets/app-icon.ico
cp Releases/xenon-*-full.nupkg xenon-windows-full.nupkg
```
<!-- x-release-please-end -->

Put the files in the website's files folder and sign them into the list with `ops/publish-update <xenon checkout> <website files folder> <platforms…>`, from the release tools (not in this repo). The platforms are `linux-x86_64` and `linux-arm64` (.deb), and `windows`.
