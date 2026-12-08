# Miploo for Windows

The Windows edition of Miploo. `Miploo.Core` is a C# port of `Sources/ScreenPetCore`
with no UI dependency; its tests are ports of `Tests/ScreenPetCoreTests`.

## Layout

- `src/Miploo.Core` - the core library (namespace `Miploo.Core`).
- `src/Miploo.App` - the Avalonia desktop app (assembly `Miploo`, no main window, a tray icon). Win32 calls live
  only in `Platform/Windows`; `Platform/FallbackPlatform` lets the app start on macOS for development.
- `tests/Miploo.Core.Tests` - xUnit tests; `SplitMix64` is the seeded test generator.
- `tests/Miploo.App.Tests` - app tests that need no window (launch options, data root, single instance).

## Requirements

.NET SDK 11.0.100 (target framework `net11.0`), pinned in `windows/global.json` with `latestFeature` roll-forward.
`dotnet` looks for `global.json` from the current directory, so run every command below from `windows/`
(`dotnet --info` there shows the file under "global.json file"). Works on Windows and macOS.

Avalonia's build task sends anonymous build statistics unless `AVALONIA_TELEMETRY_OPTOUT=1` is set; CI sets it,
set it in your shell too.

## Test

```sh
cd windows
dotnet test Miploo.sln -c Release
```

Tests run through VSTest (`IsTestingPlatformApplication=false`); `global.json` only pins the SDK and does not
switch the test runner.

CI: `.github/workflows/windows.yml` runs the same command in `windows/` on `windows-latest` and
`macos-latest` for changes under `windows/`, then publishes the app self-contained for `win-x64` and `win-arm64`
(artifacts `Miploo-windows-x64` and `Miploo-windows-arm64`, kept 14 days).

## Run

```sh
cd windows
dotnet publish src/Miploo.App -c Release -r win-x64 --self-contained -o publish/win-x64
```

Options: `--root <dir>` (data folder), `--language system|tr|en`, `--size small|medium|large`,
`--demo-drop <pt>`, `--demo-hover <s>` (size and demo options take effect once pets are shown), and
`--window-mode auto|layered|region|plain` (how pet windows let clicks through on Windows; `auto` is the default,
see `Platform/Windows/WindowsWindowStyler.cs`). The data folder is `%LOCALAPPDATA%\Miploo` on Windows. On macOS
the app is a development aid only: always pass `--root` with a temporary folder, for example
`dotnet src/Miploo.App/bin/Debug/net11.0/Miploo.dll --root "$(mktemp -d)"` from `windows/`.

`miploo.log` in the data folder records start-up facts (versions, rendering and composition, the pet window's
final styles) for checking a PC run; it is capped at 256 KB plus one older `miploo.1.log`.

One copy runs per data folder. On Windows it holds a named mutex (`Local\Miploo-<digest of the folder>`) and an
exclusively opened `.instance.lock` in the folder; the lock file also catches other spellings of the folder
(junction, subst drive, short name, UNC path) and other sessions. Elsewhere only the lock file is used. A second
copy on the same folder quits at once.
