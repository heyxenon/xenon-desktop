# Third-party notices

The Go library, words, icons, font and local-model builds come from [xenon-core](https://github.com/heyxenon/xenon-core); its [THIRD_PARTY_NOTICES.md](https://github.com/heyxenon/xenon-core/blob/main/THIRD_PARTY_NOTICES.md) lists their licences.

## Desktop (NuGet)

| Package | Licence |
|---|---|
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent | MIT |
| Markdig | BSD-2-Clause |
| SharpHook | MIT |
| libuiohook, the native library SharpHook ships | LGPL-3.0-or-later, texts in [`licences/`](licences) |
| Velopack | MIT |
| MessageFormat | MIT |
| GirCore (Gio, Gst, GstApp) | MIT |
| Tmds.DBus.Protocol, Tmds.DBus.Generator | MIT |
| CommunityToolkit.WinUI.Notifications, FlaUI.UIA3, Microsoft.Windows.CsWin32, Microsoft.Win32.SystemEvents, System.Drawing.Common | MIT |

## Shipped with the app

| What | Where it comes from | Licence |
|---|---|---|
| .NET runtime | `dotnet publish --self-contained` | MIT, with the third-party code its [THIRD-PARTY-NOTICES.txt](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) lists |
| SkiaSharp, with Skia | Avalonia's renderer | MIT; Skia BSD-3-Clause |
| HarfBuzzSharp, with HarfBuzz | Avalonia's text shaping | MIT; HarfBuzz "Old MIT" |
