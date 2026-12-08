# Miploo for Windows

The Windows edition of Miploo. `Miploo.Core` is a C# port of `Sources/ScreenPetCore`
with no UI dependency; its tests are ports of `Tests/ScreenPetCoreTests`.

## Layout

- `src/Miploo.Core` - the core library (namespace `Miploo.Core`).
- `tests/Miploo.Core.Tests` - xUnit tests; `SplitMix64` is the seeded test generator.

## Requirements

.NET SDK 11.0.100 (target framework `net11.0`). Works on Windows and macOS.

## Test

```sh
dotnet test windows/Miploo.sln -c Release
```

Tests run through VSTest (`IsTestingPlatformApplication=false`), so no `global.json`
is needed and the command works from any directory.

CI: `.github/workflows/windows.yml` runs the same command on `windows-latest` and
`macos-latest` for changes under `windows/`.
