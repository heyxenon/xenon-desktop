# desktop

The Linux and Windows app, in C# with Avalonia. One project, `Xenon.Desktop.csproj`, builds for both; files ending `.Linux.cs` or `.Windows.cs` belong to one OS.

The Go side ([libxenon](../core/libxenon/README.md)) is a separate `xenon-stdio` process on Linux, which `Go/Bind.Linux.cs` talks to, and a DLL on Windows. Bluetooth is `Radio.Linux.cs` (BlueZ) and `Radio.Windows.cs`, and both run the doorbell.

```sh
../core/libxenon/build.sh desktop
dotnet build
```

Build on the OS you target: the script builds the Windows library on Windows and `xenon-stdio` elsewhere. `dotnet build` generates the look, icons, words, logo and font from [`core/common/`](../core/common/README.md) itself.

Folders are by page, as in the other apps: `Chat`, `Devices`, `Model`, `Plugins`, `Permissions`, and `Tools/` for what the model can do on this device.

## Packaging and updates

`General/` is the General page, with Check for updates. Go fetches the build from the signed list and checks it ([update](../core/libxenon/internal/update/README.md)); on a metered network only the person's own check looks. Then the .deb goes in through `pkexec apt-get`, the AppImage file is replaced, and on Windows [Velopack](https://velopack.io) installs that checked package. Debug builds and builds run from source show only the version.

`-p:Build` is the release commit's time in minutes, which the list compares; `<Version>` is what people see.

```sh
VERSION=0.2.0 packaging/package.sh             # xenon-linux-x86_64.deb
VERSION=0.2.0 ARCH=arm64 packaging/package.sh  # xenon-linux-arm64.deb
```

On Windows, after `../core/libxenon/build.sh desktop`:

```sh
dotnet publish -c Release -r win-x64 --self-contained -p:Version=0.2.0 -p:Build=$(( $(git log -1 --format=%ct) / 60 )) -o publish
vpk pack -u xenon -v 0.2.0 -p publish -e Xenon.Desktop.exe -i Assets/app-icon.ico
cp Releases/xenon-0.2.0-full.nupkg xenon-windows-full.nupkg
```

Put the files in the website's files folder and sign them into the list with `ops/publish-update <xenon checkout> <website files folder> <platforms…>`. The platforms are `linux-x86_64` and `linux-arm64` (.deb), `linux-x86_64-appimage` and `linux-arm64-appimage`, and `windows`.
