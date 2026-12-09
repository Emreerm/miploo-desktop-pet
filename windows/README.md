# Miploo for Windows

The Windows edition of Miploo. `Miploo.Core` is a C# port of `Sources/ScreenPetCore`
with no UI dependency; its tests are ports of `Tests/ScreenPetCoreTests`.

## Layout

- `src/Miploo.Core` - the core library (namespace `Miploo.Core`).
- `src/Miploo.App` - the Avalonia desktop app (assembly `Miploo`, no main window, a tray icon). Win32 calls live
  only in `Platform/Windows`; `Platform/FallbackPlatform` lets the app start on macOS for development.
- `tests/Miploo.Core.Tests` - xUnit tests; `SplitMix64` is the seeded test generator.
- `tests/Miploo.App.Tests` - app tests: shell logic without a window, plus bitmap and drawing read-back tests on
  Avalonia's headless platform with real Skia drawing (`HeadlessApp.cs`).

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

Options: `--root <dir>` (data folder), `--language system|tr|en`, `--size small|medium|large` (pet size, default
medium), `--window-mode auto|layered|region|plain` (how pet windows let clicks through on Windows; `auto` is the
default, see `Platform/Windows/WindowsWindowStyler.cs`), and `--dump-frame <png>` (development: about two seconds
after the first pet shows, write its current frame, drawn at its window's pixel size, to the file and quit).
`--demo-drop <pt>` and `--demo-hover <s>` are parsed but not wired yet.

What runs: at the first start an empty library gets the sample pet Boncuk (cut from the Mac app's `sample-pet.webp`,
embedded in `Miploo.dll`), once only: `settings.json` in the data folder records `samplePetInstalled` (the Mac's
setting name), so deleting every pet does not bring Boncuk back. Then every pet not hidden in `pets.json` (at most five, library order) walks along the bottom of the
primary screen's work area, can be petted by hovering, lifted and dropped with the left button. The library folder is
watched (`Shell/LibraryWatcher.cs`): pets added, removed, hidden or changed by other means (Explorer, the Recycle Bin's
Restore, the import window, another tool) show without a restart, about 0.3 s after the changes settle. The data folder is `%LOCALAPPDATA%\Miploo` on Windows for the zip copy. The copy installed from the MSIX package
(the Store copy) uses its package's own folder, `%LOCALAPPDATA%\Packages\<package family name>\LocalState`: a
real folder Explorer shows, kept across updates and removed when the app is uninstalled. It does not use
`%LOCALAPPDATA%\Miploo`, because Windows 10 1903 and later send a packaged app's new files under AppData to a private
copy Explorer does not show while its edits to existing files reach the real folder, which would split one library
between two places. So pets made with the zip copy do not appear in the Store copy: import them again, or (with both
copies closed) copy the `pets` folder and `pets.json` from `%LOCALAPPDATA%\Miploo` into the LocalState folder by
hand. There is no automatic migration. Whether the app runs packaged is read once at start
(`GetCurrentPackageFamilyName`, `Platform/IPackageInfo.cs`); if it cannot be read the app behaves as the zip copy. On macOS
the app is a development aid only: always pass `--root` with a temporary folder, for example
`dotnet src/Miploo.App/bin/Debug/net11.0/Miploo.dll --root "$(mktemp -d)"` from `windows/`.

`miploo.log` in the data folder records start-up facts (versions, rendering and composition, the pet window's
final styles, the primary work area and scale, one line per started pet with its frame counts and skipped actions, one line per pet window after
its first layout comparing the wanted and the real pixel size (with `GetWindowRect`/`GetClientRect` on Windows),
the sample pet install, and any pet hidden after an error) for checking a PC run; it is capped at 256 KB plus one
older `miploo.1.log`.

One copy runs per data folder, and one per user for the zip and the Store copy together. On Windows it holds a named
mutex (`Local\Miploo-<digest of the folder>`, where the folder is the `--root` folder when given and otherwise always
`%LOCALAPPDATA%\Miploo`, packaged or not, so the two copies meet the same name) and an
exclusively opened `.instance.lock` in the folder; the lock file also catches other spellings of the folder
(junction, subst drive, short name, UNC path) and other sessions. Elsewhere only the lock file is used. A second
copy on the same folder quits at once.

"Start with Windows" in the tray menu: the zip copy writes its own path to the current user's Run key
(`Platform/IStartWithWindows.cs`); the Store copy instead turns the package's startup task `MiplooStartup` on and off
(`Platform/Windows/PackagedStartWithWindows.cs`, reached through raw WinRT activation in `WindowsStartupTask.cs`) and
never touches the Run key. The task is declared disabled; the menu item is checked only when Windows reports it
enabled. If the user turned it off in Task Manager or Settings > Apps > Startup (or a policy did), the app cannot turn
it on: the item is shown unchecked and disabled, and only those settings turn it on again. If a policy keeps it on,
the item is shown checked and disabled. When moving to the Store copy, turn Start with Windows off in the zip copy (or
delete the zip copy): with both on, Windows starts both at sign-in, whichever takes the lock first runs, and its pets
show, so pets seem to come and go.
