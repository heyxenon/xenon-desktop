# desktop

The Linux and Windows app, in C# with Avalonia. One project, `Xenon.Desktop.csproj`, builds for both; files ending `.Linux.cs` or `.Windows.cs` belong to one OS.

The Go side ([libxenon](../shared/libxenon/README.md)) is a separate `xenon-stdio` process on Linux, which `Go/Bind.Linux.cs` talks to, and a DLL on Windows. Bluetooth is `Radio.Linux.cs` (BlueZ) and `Radio.Windows.cs`, and both run the doorbell.

```sh
../shared/libxenon/build.sh desktop
dotnet build
```

Build on the OS you target: the script builds the Windows library on Windows and `xenon-stdio` elsewhere. `dotnet build` generates the look, icons, words, logo and font from [`common/`](../common/README.md) itself.

Folders are by page, as in the other apps: `Chat`, `Devices`, `Model`, `Plugins`, `Permissions`, and `Tools/` for what the model can do on this device.
