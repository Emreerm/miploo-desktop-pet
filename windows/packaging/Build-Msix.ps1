<#
.SYNOPSIS
    Builds Miploo's MSIX package from a self-contained publish folder, or bundles the packages into one .msixbundle.

.DESCRIPTION
    Pack (default): copies the publish folder into a fresh package folder, adds the tile images (images\ -> Assets\),
    writes AppxManifest.xml from AppxManifest.template.xml, indexes the images into resources.pri with makepri and
    packs the folder with makeappx. The publish folder itself is not changed.

    Bundle (-Bundle): puts every .msix in -PackageDir into one .msixbundle with the packages' version.

    The package is not signed: the Microsoft Store signs it. The identity comes from -IdentityName, -Publisher and
    -PublisherDisplayName (in CI: the repository secrets MSIX_IDENTITY_NAME, MSIX_PUBLISHER,
    MSIX_PUBLISHER_DISPLAY_NAME). When all three are empty the placeholder identity below is used and the output
    file name says PLACEHOLDER-DO-NOT-UPLOAD. The script never prints an identity value, and tool output is shown with
    the identity values masked.

    Needs the Windows SDK (makeappx.exe and makepri.exe under Windows Kits\10\bin). See README.md.

.EXAMPLE
    ./Build-Msix.ps1 -PublishDir ../publish/win-x64 -Arch x64 -OutFile ../msix/Miploo_x64.msix

.EXAMPLE
    ./Build-Msix.ps1 -Bundle -PackageDir ../msix -OutFile ../bundle/Miploo.msixbundle
#>
[CmdletBinding(DefaultParameterSetName = 'Pack')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Pack')]
    [string] $PublishDir,

    [Parameter(Mandatory = $true, ParameterSetName = 'Pack')]
    [ValidateSet('x64', 'arm64')]
    [string] $Arch,

    [Parameter(Mandatory = $true, ParameterSetName = 'Bundle')]
    [switch] $Bundle,

    [Parameter(Mandatory = $true, ParameterSetName = 'Bundle')]
    [string] $PackageDir,

    # Optional: when given it must equal the version of Miploo.dll (pack) or of the packages (bundle).
    [string] $Version = '',

    [Parameter(ParameterSetName = 'Pack')]
    [AllowEmptyString()]
    [string] $IdentityName = '',

    [Parameter(ParameterSetName = 'Pack')]
    [AllowEmptyString()]
    [string] $Publisher = '',

    [Parameter(ParameterSetName = 'Pack')]
    [AllowEmptyString()]
    [string] $PublisherDisplayName = '',

    [Parameter(Mandatory = $true)]
    [string] $OutFile
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The identity of a package built without the Store values. The OID marks a package Windows 11 installs unsigned
# (Add-AppxPackage -AllowUnsigned), so it can be tried on a PC; the Store rejects it, as its publisher is not the
# account's. Values checked by the app tests (Packaging/ManifestTests.cs).
# BEGIN PLACEHOLDERS
$PlaceholderIdentityName = 'Miploo.Placeholder'
$PlaceholderPublisher = 'CN=Placeholder, OID.2.25.311729368913984317654407730594956997722=1'
$PlaceholderPublisherDisplayName = 'Placeholder'
# END PLACEHOLDERS

$PlaceholderMark = 'PLACEHOLDER-DO-NOT-UPLOAD'
$MachineByArch = @{ 'x64' = 0x8664; 'arm64' = 0xAA64 }
$Here = $PSScriptRoot
$Secrets = New-Object System.Collections.Generic.List[string]

# A full path for a path given relative to PowerShell's current location (which .NET's GetFullPath does not see).
function Resolve-FullPath([string] $Path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
}

function Fail([string] $Message) {
    throw "Build-Msix: $Message"
}

# Registers an identity value for masking, raw and in the XML-escaped form the manifest holds (a display name with
# & is written &amp;), since tool messages may quote either.
function Add-Secret([string] $Value) {
    if ($Value.Length -gt 0) {
        $Secrets.Add($Value)
        $Secrets.Add([System.Security.SecurityElement]::Escape($Value))
    }
}

# Replaces every identity value in tool output with ***.
function Hide([string] $Text) {
    # Longest first, so a value that contains another is masked whole.
    foreach ($secret in @($Secrets | Sort-Object -Property Length -Descending)) {
        if ($secret.Length -gt 0) {
            $Text = $Text.Replace($secret, '***')
        }
    }
    return $Text
}

function Invoke-Tool([string] $Tool, [string[]] $Arguments, [string] $What) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $Tool @Arguments 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
    foreach ($line in @($output)) {
        Write-Host (Hide $line)
    }
    if ($code -ne 0) {
        Fail "$What failed (exit code $code)."
    }
}

# makeappx.exe and makepri.exe from the newest installed Windows 10/11 SDK, for this machine's architecture.
function Find-SdkTool([string] $Name) {
    $roots = New-Object System.Collections.Generic.List[string]
    $installed = Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots' -ErrorAction SilentlyContinue
    if ($null -ne $installed -and $null -ne $installed.PSObject.Properties['KitsRoot10']) {
        $roots.Add([string] $installed.KitsRoot10)
    }
    $programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
    if ($programFilesX86) {
        $roots.Add((Join-Path $programFilesX86 'Windows Kits\10'))
    }
    $hostArch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    foreach ($root in ($roots | Select-Object -Unique)) {
        $bin = Join-Path $root 'bin'
        if (-not (Test-Path -LiteralPath $bin)) {
            continue
        }
        $versions = Get-ChildItem -LiteralPath $bin -Directory |
            Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
            Sort-Object -Property { [version] $_.Name } -Descending
        foreach ($folder in $versions) {
            foreach ($toolArch in (@($hostArch, 'x64', 'x86') | Select-Object -Unique)) {
                $tool = Join-Path $folder.FullName (Join-Path $toolArch $Name)
                if (Test-Path -LiteralPath $tool) {
                    return $tool
                }
            }
        }
    }
    Fail "$Name was not found. Install the Windows SDK (Windows Kits\10\bin\<version>\<arch>\$Name)."
}

# Store rules: four parts, each 0..65535, the first not 0, the fourth 0.
function Test-PackageVersion([string] $Text) {
    if ($Text -notmatch '^(\d{1,5})\.(\d{1,5})\.(\d{1,5})\.(\d{1,5})$') {
        return $false
    }
    $parts = @([int] $Matches[1], [int] $Matches[2], [int] $Matches[3], [int] $Matches[4])
    if (@($parts | Where-Object { $_ -gt 65535 }).Count -gt 0) {
        return $false
    }
    return ($parts[0] -ne 0 -and $parts[3] -eq 0)
}

# Puts PLACEHOLDER-DO-NOT-UPLOAD into the file name of a package built with the placeholder identity.
function Get-OutputPath([string] $Path, [bool] $IsPlaceholder) {
    $full = Resolve-FullPath $Path
    if ($IsPlaceholder -and ([System.IO.Path]::GetFileName($full) -notmatch $PlaceholderMark)) {
        $folder = [System.IO.Path]::GetDirectoryName($full)
        $name = [System.IO.Path]::GetFileNameWithoutExtension($full) + '-' + $PlaceholderMark + [System.IO.Path]::GetExtension($full)
        $full = Join-Path $folder $name
    }
    $parent = [System.IO.Path]::GetDirectoryName($full)
    if (-not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent | Out-Null
    }
    return $full
}

function Get-PeMachine([string] $Path) {
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $reader = New-Object System.IO.BinaryReader($stream)
        $stream.Position = 0x3C
        $stream.Position = $reader.ReadInt32() + 4
        return [int] $reader.ReadUInt16()
    }
    finally {
        $stream.Dispose()
    }
}

# In GitHub Actions, tells later steps whether the placeholder identity was used (for the artifact name).
function Write-StepOutput([bool] $IsPlaceholder) {
    if ($env:GITHUB_OUTPUT) {
        Add-Content -LiteralPath $env:GITHUB_OUTPUT -Value ('placeholder=' + $IsPlaceholder.ToString().ToLowerInvariant())
    }
}

function Write-Utf8([string] $Path, [string] $Text) {
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function New-WorkFolder {
    $path = Join-Path ([System.IO.Path]::GetTempPath()) ('miploo-msix-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $path | Out-Null
    return $path
}

function Invoke-Pack {
    $publish = Resolve-FullPath $PublishDir
    $exe = Join-Path $publish 'Miploo.exe'
    $dll = Join-Path $publish 'Miploo.dll'
    if (-not (Test-Path -LiteralPath $exe) -or -not (Test-Path -LiteralPath $dll)) {
        Fail 'the publish folder has no Miploo.exe and Miploo.dll (run dotnet publish first).'
    }
    foreach ($reserved in @('AppxManifest.xml', 'resources.pri', 'Assets')) {
        if (Test-Path -LiteralPath (Join-Path $publish $reserved)) {
            Fail "the publish folder already holds $reserved, which the package adds itself."
        }
    }
    if ((Get-PeMachine $exe) -ne $MachineByArch[$Arch]) {
        Fail "Miploo.exe in the publish folder is not an $Arch program."
    }

    # The package version is Miploo's own (windows/Directory.Build.props, carried by Miploo.dll).
    $assemblyVersion = [System.Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString()
    if ($Version -ne '' -and $Version -ne $assemblyVersion) {
        Fail "-Version $Version is not the version of Miploo.dll ($assemblyVersion)."
    }
    $Version = $assemblyVersion
    if (-not (Test-PackageVersion $Version)) {
        Fail "version $Version breaks the Store rules (four parts up to 65535, first not 0, fourth 0)."
    }

    $given = @(@($IdentityName, $Publisher, $PublisherDisplayName) | Where-Object { $_ -ne '' }).Count
    $isPlaceholder = $given -eq 0
    if ($isPlaceholder) {
        $IdentityName = $PlaceholderIdentityName
        $Publisher = $PlaceholderPublisher
        $PublisherDisplayName = $PlaceholderPublisherDisplayName
    }
    elseif ($given -ne 3) {
        Fail 'give all three identity values (name, publisher, publisher display name) or none.'
    }
    else {
        Add-Secret $IdentityName
        Add-Secret $Publisher
        Add-Secret $PublisherDisplayName
        if ($IdentityName -notmatch '^[A-Za-z0-9.\-]{3,50}$') {
            Fail 'the identity name must be 3 to 50 letters, digits, dots or dashes (copy it from Partner Center).'
        }
        if (-not $Publisher.StartsWith('CN=', [System.StringComparison]::Ordinal) -or $Publisher.Length -lt 4 -or $Publisher.Length -gt 8192) {
            Fail 'the publisher must start with CN= (copy it from Partner Center).'
        }
        if ($PublisherDisplayName.Trim() -eq '' -or $PublisherDisplayName.Length -gt 256) {
            Fail 'the publisher display name must be 1 to 256 characters.'
        }
    }

    # Every {{Name}} token of the template and the value that fills it (checked by Packaging/ManifestTests.cs).
    # BEGIN TOKENS
    $Tokens = [ordered]@{
        'IdentityName'         = $IdentityName
        'Publisher'            = $Publisher
        'PublisherDisplayName' = $PublisherDisplayName
        'Version'              = $Version
        'Arch'                 = $Arch
    }
    # END TOKENS

    $manifest = [System.IO.File]::ReadAllText((Join-Path $Here 'AppxManifest.template.xml'))
    foreach ($key in $Tokens.Keys) {
        $manifest = $manifest.Replace('{{' + $key + '}}', [System.Security.SecurityElement]::Escape([string] $Tokens[$key]))
    }
    if ($manifest -match '\{\{[A-Za-z]+\}\}') {
        Fail 'the manifest template has a token the script does not fill.'
    }
    try {
        [xml] $manifest | Out-Null
    }
    catch {
        Fail 'the filled manifest is not well-formed XML.'
    }

    $out = Get-OutputPath $OutFile $isPlaceholder
    $makeappx = Find-SdkTool 'makeappx.exe'
    $makepri = Find-SdkTool 'makepri.exe'
    $work = New-WorkFolder
    try {
        $root = Join-Path $work 'package'
        $assets = Join-Path $root 'Assets'
        New-Item -ItemType Directory -Path $assets | Out-Null
        Copy-Item -Path (Join-Path $publish '*') -Destination $root -Recurse -Force
        Copy-Item -Path (Join-Path (Join-Path $Here 'images') '*.png') -Destination $assets
        Write-Utf8 (Join-Path $root 'AppxManifest.xml') $manifest

        # resources.pri lets Windows pick the scale-N and targetsize-N variants of each logo. It indexes only the
        # manifest and Assets\ (a copy of them), not the hundreds of runtime files.
        $priRoot = Join-Path $work 'pri'
        New-Item -ItemType Directory -Path (Join-Path $priRoot 'Assets') | Out-Null
        Copy-Item -Path (Join-Path $assets '*') -Destination (Join-Path $priRoot 'Assets')
        Copy-Item -LiteralPath (Join-Path $root 'AppxManifest.xml') -Destination $priRoot
        $priConfig = Join-Path $work 'priconfig.xml'
        Invoke-Tool $makepri @('createconfig', '/cf', $priConfig, '/dq', 'lang-en-US', '/pv', '10.0.0', '/o') 'makepri createconfig'
        # One resources.pri, no split resource packs: drop the config's <packaging> section.
        $config = New-Object System.Xml.XmlDocument
        $config.Load($priConfig)
        foreach ($node in @($config.SelectNodes('//packaging'))) {
            [void] $node.ParentNode.RemoveChild($node)
        }
        $config.Save($priConfig)
        Invoke-Tool $makepri @('new', '/pr', $priRoot, '/cf', $priConfig, '/mn', (Join-Path $priRoot 'AppxManifest.xml'), '/of', (Join-Path $root 'resources.pri'), '/o') 'makepri new'

        Invoke-Tool $makeappx @('pack', '/d', $root, '/p', $out, '/o') 'makeappx pack'
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    $note = if ($isPlaceholder) { ' (placeholder identity: for trying on a PC, never for the Store)' } else { '' }
    Write-Host "Wrote $([System.IO.Path]::GetFileName($out)), version $Version, $Arch$note."
    Write-StepOutput $isPlaceholder
}

function Read-PackageIdentity([string] $Path) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $zip.GetEntry('AppxManifest.xml')
        if ($null -eq $entry) {
            Fail "$([System.IO.Path]::GetFileName($Path)) has no AppxManifest.xml."
        }
        $reader = New-Object System.IO.StreamReader($entry.Open())
        try {
            [xml] $xml = $reader.ReadToEnd()
        }
        finally {
            $reader.Dispose()
        }
    }
    finally {
        $zip.Dispose()
    }
    $identity = $xml.DocumentElement.ChildNodes | Where-Object { $_.LocalName -eq 'Identity' } | Select-Object -First 1
    if ($null -eq $identity) {
        Fail "$([System.IO.Path]::GetFileName($Path)) has no Identity in its manifest."
    }
    $displayName = $xml.DocumentElement.ChildNodes | Where-Object { $_.LocalName -eq 'Properties' } |
        ForEach-Object { $_.ChildNodes } | Where-Object { $_.LocalName -eq 'PublisherDisplayName' } | Select-Object -First 1
    $displayNameText = ''
    if ($null -ne $displayName) {
        $displayNameText = [string] $displayName.InnerText
    }
    return [pscustomobject]@{
        PublisherDisplayName = $displayNameText
        Name      = $identity.GetAttribute('Name')
        Publisher = $identity.GetAttribute('Publisher')
        Version   = $identity.GetAttribute('Version')
        Arch      = $identity.GetAttribute('ProcessorArchitecture')
    }
}

function Invoke-Bundle {
    $folder = Resolve-FullPath $PackageDir
    $packages = @(Get-ChildItem -LiteralPath $folder -File -Recurse | Where-Object { $_.Extension -eq '.msix' })
    if ($packages.Count -eq 0) {
        Fail 'the package folder holds no .msix file.'
    }
    $identities = @($packages | ForEach-Object { Read-PackageIdentity $_.FullName })
    $first = $identities[0]
    $isPlaceholder = $first.Publisher -eq $PlaceholderPublisher
    if (-not $isPlaceholder) {
        Add-Secret $first.Name
        Add-Secret $first.Publisher
        Add-Secret $first.PublisherDisplayName
    }
    foreach ($identity in $identities) {
        if ($identity.Name -ne $first.Name -or $identity.Publisher -ne $first.Publisher -or $identity.Version -ne $first.Version) {
            Fail 'the packages do not share one identity and version; build them in the same run.'
        }
    }
    $archs = @($identities | ForEach-Object { $_.Arch })
    if (@($archs | Select-Object -Unique).Count -ne $archs.Count) {
        Fail 'two packages are for the same architecture.'
    }
    if ($Version -ne '' -and $Version -ne $first.Version) {
        Fail "-Version $Version is not the packages' version ($($first.Version))."
    }
    if (-not (Test-PackageVersion $first.Version)) {
        Fail "version $($first.Version) breaks the Store rules (four parts up to 65535, first not 0, fourth 0)."
    }

    $out = Get-OutputPath $OutFile $isPlaceholder
    $makeappx = Find-SdkTool 'makeappx.exe'
    $work = New-WorkFolder
    try {
        foreach ($package in $packages) {
            Copy-Item -LiteralPath $package.FullName -Destination $work
        }
        Invoke-Tool $makeappx @('bundle', '/d', $work, '/p', $out, '/bv', $first.Version, '/o') 'makeappx bundle'
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    $note = if ($isPlaceholder) { ' (placeholder identity: for trying on a PC, never for the Store)' } else { '' }
    Write-Host "Wrote $([System.IO.Path]::GetFileName($out)), version $($first.Version), $($archs -join ' + ')$note."
    Write-StepOutput $isPlaceholder
}

if ($PSCmdlet.ParameterSetName -eq 'Bundle') {
    Invoke-Bundle
}
else {
    Invoke-Pack
}
