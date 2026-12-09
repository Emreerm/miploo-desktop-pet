# Windows edition, part 6: MSIX package, Store texts, final checklist: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every push produces, next to the zip, an MSIX package per architecture that the Microsoft Store accepts once the owner's Store identity is filled in, the app behaves correctly when it runs from that package, and the Store listing texts and the owner's submission steps are written.

**Architecture:** The package is built from the same self-contained publish folder the zip uses: a manifest template and generated tile images under `windows/packaging/`, filled by a small script and packed with the Windows SDK's `makeappx` in CI. The Store identity (package name, publisher, publisher display name) is never committed: it comes from CI variables and falls back to clearly marked placeholders. The app learns whether it runs packaged through one platform interface and switches "Start with Windows" to the package's startup task.

**Tech Stack:** as parts 2 to 5, plus the Windows SDK tools on `windows-latest` (`makeappx.exe`, `makepri.exe` if resources need it) and PowerShell for the packaging script.

**Spec:** `docs/superpowers/specs/2026-12-08-windows-edition-design.md` (sections "Packaging and CI", "App": Platform services; order of work step 7).

## Global Constraints

- Everything in the earlier parts' Global Constraints still holds (work only under `windows/`, `docs/windows/`, `docs/microsoft-store/` and the workflow; no P/Invoke outside `Platform/Windows`; no network; all visible texts from the core's `L10n`; nullable and warnings as errors; tests headless with injected clocks and temp roots; implementers do not commit).
- `AVALONIA_TELEMETRY_OPTOUT=1` for every dotnet command; run dotnet from inside `windows/`. The solution still builds and all tests still pass on macOS.
- No signing certificate, private key, password, Partner Center value or personal detail of the owner enters the repository, the workflow file, a log or an artifact name. The Store signs the package; CI does not sign.
- Store identity comes from repository secrets (not variables: GitHub prints variables unmasked in logs) `MSIX_IDENTITY_NAME`, `MSIX_PUBLISHER`, `MSIX_PUBLISHER_DISPLAY_NAME`; when unset the build uses `Miploo.Placeholder`, `CN=Placeholder`, `Placeholder` and names the artifact `...-msix-unsigned-placeholder` so nobody uploads it by mistake.
- Product name `Miploo`. Package version `1.0.0.0` (fourth part always 0, a Store rule), taken from one place that also sets the assembly version.
- Package targets `Windows.Desktop`, minimum `10.0.19041.0`, capability `runFullTrust` only, languages `en-US` and `tr-TR`, architectures x64 and arm64 as separate packages plus one `.msixbundle`.
- The zip artifacts keep their names and contents; nothing about the unpackaged app changes except what a task names.
- Tests never touch the real registry, clipboard, Recycle Bin or a real package identity; packaged behaviour is reached through an injected interface with a fake.
- Logs never hold window titles, full paths, pet names or raw error messages (exe name and error kind only).

## Review Focus

- The app running from the package: its data root. A packaged app's writes under `%LOCALAPPDATA%` are redirected into the package's own folder and removed on uninstall; the app must use one stable root, say which in the checklist, and never show the user a path that does not exist in Explorer.
- "Start with Windows" in the package: the Run key does nothing there. The menu item must reflect the startup task's real state, including "disabled by the user in Task Manager" (cannot be turned on by the app: show it unchecked and disabled or explain, never pretend).
- An unpackaged copy and the Store copy on the same PC: two tray icons must not appear (single instance holds across both), and they must not fight over the Run key and the startup task.
- A package built with placeholder identity reaching the owner: the file name and the README make it impossible to mistake for the Store upload.
- Update from 1.0.0.0 to a later version: settings and pets survive; nothing in the package folder is written at run time.

---

### Task 1: No raw error text in the log

**Files:** every `Log`/`Warn` call in `windows/src/Miploo.App` that prints `.Message` or `ToString()` of an exception (about 30 lines in 19 files: coordinator, settings, watcher, menu, start entry, platform); tests next to the existing ones for each. Uses `LogText.Failure` from part 5.

- [ ] Tests first: for each area one test that raises an error whose message holds a path and asserts the log line holds the failure kind and not the path.
- [ ] Replace the calls; a log line may add a fixed word for what was being done, never text from the error.
- [ ] A test that scans the app's source for `.Message` inside a logging call and fails with the file and line, so the rule holds for new code.

### Task 2: Knowing the app is packaged; data root; single instance

**Files:** create `windows/src/Miploo.App/Platform/IPackageInfo.cs` (`bool IsPackaged`, `string? FamilyName`), `Platform/Windows/WindowsPackageInfo.cs` (`GetCurrentPackageFamilyName` through P/Invoke; "not packaged" on error 15700 and on any failure), a not-packaged default for other systems; modify `IPlatform`, the data-root choice, the single-instance mutex name; tests with a fake.

- [ ] Decide and write down in the README: the packaged app's data root. Default: the same `%LOCALAPPDATA%\Miploo` call as today, accepting the system's redirection into the package folder; the menu or log never prints the unredirected path as if the user could open it. If reading the Windows documentation shows a better stable choice, the implementer says so before building it.
- [ ] Single instance: one mutex name for packaged and unpackaged copies (check the name is in the global-to-session namespace both can see); the second copy exits quietly as today.
- [ ] Tests: packaged and unpackaged fakes give the documented root and the same mutex name; a failing platform call reads as not packaged.

### Task 3: Start with Windows in the package

**Files:** create `windows/src/Miploo.App/Platform/Windows/PackagedStartWithWindows.cs` (an `IStartWithWindows` over the package's startup task, task id `MiplooStartup`), choose it in the platform when `IsPackaged`; tests `StartWithWindowsTests` extended with a fake startup task.

**Interfaces:** consumes `IStartWithWindows { StartState State; void Set(bool on); }` (part 4) and `IPackageInfo` (Task 2). Adds to `StartState` only if needed for "disabled by the user", mapped to the existing `Unavailable` otherwise.

- [ ] The implementer first reports, in one message, how the startup task will be reached from a `net11.0` app that must still build on macOS: the WinRT `Windows.ApplicationModel.StartupTask` class through a projection package limited to the Windows build, or through raw activation in `Platform/Windows`. Whichever keeps the macOS build and tests green and adds no network use. If neither is workable, the fallback is: when packaged, the menu item is shown disabled with the existing "unavailable" state, and the checklist tells the owner to use Settings › Apps › Startup; say so and stop for a ruling.
- [ ] Tests first with a fake task: enabled, disabled, disabled by the user (stays off, item disabled), disabled by policy, request refused, the call throwing; `Set(true)` awaits the request without blocking the UI thread and the menu refreshes when it returns.
- [ ] Packaged copies never read or write the Run key; unpackaged copies never touch the startup task.

### Task 4: Package layout, manifest and images

**Files:** create `windows/packaging/AppxManifest.template.xml`, `windows/packaging/Build-Msix.ps1`, `windows/packaging/images/` (generated PNGs, committed), `windows/packaging/Make-Images.*` (the generator, from the app icon source the Mac build already uses), `windows/packaging/README.md`; one version property in `windows/Directory.Build.props`; tests `windows/tests/Miploo.App.Tests/Packaging/ManifestTests.cs`.

- [ ] Manifest: identity and publisher display name as `{{...}}` tokens; `ProcessorArchitecture` token; version token; `TargetDeviceFamily Windows.Desktop` min `10.0.19041.0`; `runFullTrust`; one application, executable `Miploo.exe`, entry point `Windows.FullTrustApplication`; visual elements with display name `Miploo`, a short description, transparent background; resources `en-US`, `tr-TR`; the startup task extension with id `MiplooStartup` (disabled by default, as the Store requires the user to turn it on).
- [ ] Images: every size the Store's package validation asks for (Square44x44 with target sizes 16/24/32/48/256 plus unplated, Square150x150, Wide310x150, StoreLogo 50x50, scale 100 and 200 at least), nearest-neighbour from the pixel-art source so they stay sharp; the generator is deterministic and a test compares its output with the committed files.
- [ ] `Build-Msix.ps1 -PublishDir -Arch -Version -IdentityName -Publisher -PublisherDisplayName -OutFile`: copies the publish folder, writes the filled manifest and images, runs `makeappx pack`; a second mode bundles the two packages. It finds `makeappx` from the installed Windows SDK and fails with a clear message when missing. It prints no identity value.
- [ ] Tests (run everywhere, no Windows tools needed): the template is well-formed XML, every token is filled by the script's substitution table, the version's fourth part is 0, every image the manifest names exists with the right pixel size, no committed file under `packaging/` holds anything but placeholders for identity.

### Task 5: CI builds the packages

**Files:** modify `.github/workflows/windows.yml`.

- [ ] After each publish: run `Build-Msix.ps1` with the repository variables or the placeholders; upload `Miploo-windows-<arch>-msix` (or `...-msix-unsigned-placeholder`).
- [ ] A final job downloads both packages, makes `Miploo.msixbundle` and uploads it; with real identity it also runs the Windows App Certification Kit if it is present on the runner and uploads its report without failing the build on warnings (a failure of the kit's own run is reported, not hidden).
- [ ] The workflow prints no variable value; `permissions` stay `contents: read`; the zip artifacts are unchanged.

### Task 6: Store texts, owner steps, final checklist

**Files:** create `docs/microsoft-store/listing.md` (English and Turkish: name, short description, description, features, search terms, what's new, from `docs/app-store/listing.md` with Windows wording: tray, taskbar, Recycle Bin, Start with Windows), `docs/microsoft-store/privacy.md` (from `docs/app-store/privacy.md`: no data collected, no network), `docs/microsoft-store/submission.md` (in Turkish, for the owner: reserve the name in Partner Center, copy the three identity values into the repository variables, download the bundle artifact, upload, age rating answers, `runFullTrust` justification text, screenshots as a later job); extend `docs/windows/checklist.md` (Turkish) with a "Paketli sürüm" section.

- [ ] Checklist items: install the test package, the app starts from the Start menu with the right icon and name, tray icon appears once, pets and settings live where the README says, Start with Windows through the menu and through Settings › Apps › Startup, the zip copy and the packaged copy do not run together, uninstall removes the app, update keeps pets.
- [ ] `submission.md` says how the owner can install a test package on their own PC without any certificate entering the repository, and that the placeholder package must never be uploaded.
- [ ] No personal detail of the owner in any of these files.
