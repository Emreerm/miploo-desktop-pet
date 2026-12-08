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

.NET SDK 11.0.100 (target framework `net11.0`, pinned in `global.json` with `latestFeature` roll-forward).
Works on Windows and macOS.

Avalonia's build task sends anonymous build statistics unless `AVALONIA_TELEMETRY_OPTOUT=1` is set; CI sets it,
set it in your shell too.

## Test

```sh
dotnet test windows/Miploo.sln -c Release
```

Tests run through VSTest (`IsTestingPlatformApplication=false`), so no `global.json`
is needed and the command works from any directory.

CI: `.github/workflows/windows.yml` runs the same command on `windows-latest` and
`macos-latest` for changes under `windows/`, then publishes the app self-contained for `win-x64` and `win-arm64`
(artifacts `Miploo-windows-x64` and `Miploo-windows-arm64`, kept 14 days).

## Run

```sh
dotnet publish windows/src/Miploo.App -c Release -r win-x64 --self-contained -o out/win-x64
```

Options: `--root <dir>` (data folder), `--language system|tr|en`, `--size small|medium|large`,
`--demo-drop <pt>`, `--demo-hover <s>` (size and demo options take effect once pets are shown). The data folder is `%LOCALAPPDATA%\Miploo` on Windows. On macOS the app
is a development aid only: always pass `--root` with a temporary folder, for example
`dotnet windows/src/Miploo.App/bin/Debug/net11.0/Miploo.dll --root "$(mktemp -d)"`.

One copy runs per data folder (named mutex `Local\Miploo-<digest of the folder>` on Windows, a locked
`.instance.lock` file elsewhere); a second copy on the same folder quits at once.
