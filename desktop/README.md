# desktop

The Linux and Windows app, in C# with Avalonia. One project, `Xenon.Desktop.csproj`, builds for both; files ending `.Linux.cs` or `.Windows.cs` belong to one OS.

The Go side ([libxenon](../shared/libxenon/README.md)) is a separate `xenon-stdio` process on Linux, which `Go/Bind.Linux.cs` talks to, and a DLL on Windows. Bluetooth is `Radio.Linux.cs` (BlueZ) and `Radio.Windows.cs`, and both run the doorbell.

```sh
../shared/libxenon/build.sh desktop
dotnet build
```

Build on the OS you target: the script builds the Windows library on Windows and `xenon-stdio` elsewhere. `dotnet build` generates the look, icons, words, logo and font from [`common/`](../common/README.md) itself.

Folders are by page, as in the other apps: `Chat`, `Devices`, `Model`, `Plugins`, `Permissions`, and `Tools/` for what the model can do on this device.

## Packaging and updates

`General/` is the General page, with Check for updates. Linux builds installed from the .deb or run as an AppImage update themselves: Go fetches and checks the build ([update](../shared/libxenon/internal/update/README.md)), then the .deb goes in through `pkexec apt-get` and the AppImage file is replaced. Windows updates through [Velopack](https://velopack.io), and takes a build only when its full package matches the `windows-x64` entry of the signed list. Debug builds and builds run from source show only the version.

Each release's `-p:Build` is its commit's time in minutes, the number the update list compares; `<Version>` in the project is what people see.

```sh
VERSION=0.2.0 packaging/package.sh             # Linux: xenon-linux-x86_64.deb, through nfpm
VERSION=0.2.0 ARCH=arm64 packaging/package.sh  # xenon-linux-arm64.deb
```

On Windows, after `../shared/libxenon/build.sh desktop`:

```sh
dotnet publish -c Release -r win-x64 --self-contained -p:Version=0.2.0 -p:Build=$(( $(git log -1 --format=%ct) / 60 )) -o publish
vpk pack -u xenon -v 0.2.0 -p publish -e Xenon.Desktop.exe -i Assets/app-icon.ico
cp Releases/xenon-0.2.0-full.nupkg xenon-windows-x64-full.nupkg
```

Put the .deb, `xenon-windows-x64-full.nupkg` and any `xenon-linux-<arch>.AppImage` in the website's files folder, sign them into the update list with `ops/publish-update <xenon checkout> <website files folder> <platforms…>` from the ops repository, and upload `Releases/` to `https://heyxenon.com/files/windows/`. The list's platforms are `linux-x86_64` and `linux-arm64` for the .deb, `linux-x86_64-appimage` and `linux-arm64-appimage` for the AppImage, and `windows-x64`.
