# MSIX package for the Microsoft Store

Miploo for Windows ships in the Microsoft Store as an MSIX package built from the same self-contained publish folder
as the zip. Nothing here changes the zip or the unpackaged app.

| File | What it is |
| --- | --- |
| `AppxManifest.template.xml` | The package manifest with `{{...}}` tokens for identity, version and architecture. |
| `Build-Msix.ps1` | Fills the manifest, adds the images, runs `makepri` and `makeappx`. Windows only (Windows SDK). |
| `images/` | Tile and logo PNGs, generated and committed. Copied into the package as `Assets\`. |
| `PackageImages.cs` | The image generator (compiled into the app tests). |
| `Make-Images.sh` | Writes `images/` again from the Mac icon `assets/app-logo.png`. Runs on macOS, Linux or Git Bash. |

## The package

- Desktop app with full trust: `Miploo.exe`, entry point `Windows.FullTrustApplication`, capability `runFullTrust` only.
- Windows 10 version 2004 (build 19041) or later, x64 and arm64 as two packages, plus one `.msixbundle` holding both.
- Languages `en-US` and `tr-TR`, display name `Miploo`.
- Start with Windows is the startup task `MiplooStartup`, off until the user turns it on (from Miploo's menu or
  Settings > Apps > Startup).
- Not signed: the Store signs a package when it publishes it.
- Data: the packaged copy keeps its pets, settings and log in `%LOCALAPPDATA%\Packages\<package family name>\LocalState`
  (shown in Explorer, kept across updates, removed on uninstall), not in the zip copy's `%LOCALAPPDATA%\Miploo`. Pets
  are not migrated between the two (`windows/README.md`). Zip and packaged copies share one single-instance lock, so
  only one runs at a time. That is not enough when both have Start with Windows on: the zip copy's Run entry and the
  package's startup task are separate, Windows starts both at sign-in, and whichever wins the lock runs, with its own
  pets. A user moving to the Store copy should turn Start with Windows off in the zip copy (or delete the zip copy);
  `docs/microsoft-store/submission.md` and the checklist say so.

## Identity: never in the repository

The Store gives each app three values in Partner Center (Product identity): package name, publisher and publisher
display name. They live only in the repository secrets `MSIX_IDENTITY_NAME`, `MSIX_PUBLISHER` and
`MSIX_PUBLISHER_DISPLAY_NAME` (Settings > Secrets and variables > Actions > Secrets). They are secrets, not
variables, because GitHub prints variables unmasked in the logs (every step lists its environment) and masks
secrets. CI passes them to the script; the script never prints them and masks them in tool output too. Pull requests
from forks get no secrets and so build the placeholder package.

When the secrets are not set, the package gets the placeholder identity `Miploo.Placeholder` /
`CN=Placeholder, OID.2.25.311729368913984317654407730594956997722=1` / `Placeholder`, and both the file and the CI
artifact say so:

- file names end in `PLACEHOLDER-DO-NOT-UPLOAD` (for example `Miploo_x64-PLACEHOLDER-DO-NOT-UPLOAD.msix`),
- artifacts are named `Miploo-windows-<arch>-msix-unsigned-placeholder` and
  `Miploo-windows-msixbundle-unsigned-placeholder` (with the real identity: `Miploo-windows-<arch>-msix` and
  `Miploo-windows-msixbundle`).

A run started by hand (Actions > Windows edition > Run workflow) with "placeholder" ticked builds placeholder packages
even when the secrets are set.

**Never upload a placeholder package to the Store.** Partner Center refuses it anyway (the publisher is not the
account's), but it must not get that far. The placeholder publisher carries the OID Windows 11 asks of an unsigned
package, so a placeholder package can be installed on a test PC from an administrator PowerShell with
`Add-AppxPackage -Path <file> -AllowUnsigned` (see `docs/microsoft-store/submission.md`). A package with the real
identity cannot be installed unsigned; it is for the Store only.

## Version

One property, `<Version>` in `windows/Directory.Build.props`, sets the version of every assembly and of the package.
The script reads it from `Miploo.dll`. Store rules: four parts, each at most 65535, the first not 0, the fourth always
0 (the Store uses it). Raise the first three parts for every Store update, for example `1.0.1.0`. The tests check the
rules and that the assembly carries the property's value.

## Building a package by hand (Windows)

Needs the Windows SDK (it installs `makeappx.exe` and `makepri.exe` under `Windows Kits\10\bin`) and PowerShell 7.

```powershell
cd windows
dotnet publish src/Miploo.App -c Release -r win-x64 --self-contained -o publish/win-x64
pwsh packaging/Build-Msix.ps1 -PublishDir publish/win-x64 -Arch x64 -OutFile msix/Miploo_x64.msix
# the same for arm64, then:
pwsh packaging/Build-Msix.ps1 -Bundle -PackageDir msix -OutFile bundle/Miploo.msixbundle
```

Without `-IdentityName`, `-Publisher` and `-PublisherDisplayName` the placeholder identity is used. Give all three or
none.

## Images

The images are drawn from the Mac app's icon `assets/app-logo.png` (1024 x 1024) by area averaging, which keeps the
cat's face readable down to 16 pixels (picking single pixels, nearest neighbour, loses the eyes at that size). The
small logos (`Square44x44Logo`, its `targetsize-N` variants with the `altform-unplated` and `altform-lightunplated`
forms, and `StoreLogo`) show the icon edge to edge; the medium and wide tiles show it at two thirds of their height
on a transparent background. Sizes follow Microsoft's "Construct your app icon" guidance (scale 100, 200 and 400;
target sizes 16 to 256).

After changing the icon or `PackageImages.cs`, run `windows/packaging/Make-Images.sh` and commit `images/`. The test
`PackageImagesTests.TheCommittedImagesAreTheGeneratorsOutput` fails while the committed images differ from the
generator's output.
