<#
.SYNOPSIS
    Builds the MSIX package of DuoListen for the Microsoft Store (or a self-signed one for local testing).

.DESCRIPTION
    1. Fetches Microsoft's packaging tools (Microsoft.Windows.SDK.BuildTools from nuget.org,
       SHA-512 checked against nuget.org's published hash) into vendor\sdk-buildtools.
    2. Publishes DuoListen self-contained into artifacts\msix\layout.
    3. Writes AppxManifest.xml, the tile images and resources.pri, then packs the .msix.
    For the Store, pass the three identity values from Partner Center (Product management >
    Product identity). The Store signs the package itself, so -Sign is only for local testing.

.EXAMPLE
    ./eng/build-msix.ps1 -IdentityName 12345AmrElHennawi.DuoListen -Publisher "CN=..." -PublisherDisplayName "Amr El-Hennawi"
.EXAMPLE
    ./eng/build-msix.ps1 -Sign      # local test build, signed with a self-signed certificate
#>
[CmdletBinding()]
param(
    [string] $IdentityName = 'AmrElHennawi.DuoListen.Test',
    [string] $Publisher = 'CN=DuoListen Test',
    [string] $PublisherDisplayName = 'Amr El-Hennawi',
    [string] $ToolsVersion = '10.0.28000.3231',
    [switch] $Sign
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# --- 1. Packaging tools --------------------------------------------------------------------------
$toolsDir = Join-Path $root "vendor\sdk-buildtools\$ToolsVersion"
$bin = Get-ChildItem "$toolsDir\bin\*\x64" -Directory -ErrorAction SilentlyContinue | Select-Object -Last 1
if (-not $bin) {
    $id = 'microsoft.windows.sdk.buildtools'
    $url = "https://api.nuget.org/v3-flatcontainer/$id/$ToolsVersion/$id.$ToolsVersion.nupkg"
    $nupkg = Join-Path $root "vendor\sdk-buildtools\$id.$ToolsVersion.nupkg"
    New-Item -ItemType Directory -Force (Split-Path $nupkg) | Out-Null
    Write-Host "Downloading $url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest $url -OutFile $nupkg -UseBasicParsing
    # nuget.org publishes each package's SHA-512 in its registration (catalog) entry.
    $reg = Invoke-RestMethod "https://api.nuget.org/v3/registration5-semver1/$id/$($ToolsVersion.ToLower()).json"
    $entry = Invoke-RestMethod $reg.catalogEntry
    $expected = $entry.packageHash
    $sha = [Security.Cryptography.SHA512]::Create()
    $actual = [Convert]::ToBase64String($sha.ComputeHash([IO.File]::ReadAllBytes($nupkg)))
    if ($actual -ne $expected) { Remove-Item $nupkg; throw "SHA-512 mismatch for $id $ToolsVersion; the download was deleted." }
    Write-Host 'SHA-512 matches nuget.org'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $toolsDir)
    Remove-Item $nupkg
    $bin = Get-ChildItem "$toolsDir\bin\*\x64" -Directory | Select-Object -Last 1
}
$makeappx = Join-Path $bin.FullName 'makeappx.exe'
$makepri = Join-Path $bin.FullName 'makepri.exe'
$signtool = Join-Path $bin.FullName 'signtool.exe'

# --- 2. App files --------------------------------------------------------------------------------
& "$root\eng\get-scrcpy.ps1"
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
$msixVersion = "$version.0"   # the Store requires the fourth number to be 0
$work = Join-Path $root 'artifacts\msix'
$layout = Join-Path $work 'layout'
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src\DuoListen\DuoListen.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o $layout
if ($LASTEXITCODE) { throw 'dotnet publish failed' }
Remove-Item "$layout\*.pdb" -ErrorAction SilentlyContinue

# --- 3. Manifest, images, resources.pri, pack -------------------------------------------------------
Copy-Item "$PSScriptRoot\msix\Assets" "$layout\Assets" -Recurse
(Get-Content "$PSScriptRoot\msix\AppxManifest.xml" -Raw).
    Replace('$IDENTITY_NAME$', $IdentityName).Replace('$PUBLISHER$', [Security.SecurityElement]::Escape($Publisher)).
    Replace('$PUBLISHER_DISPLAY_NAME$', [Security.SecurityElement]::Escape($PublisherDisplayName)).Replace('$VERSION$', $msixVersion) |
    Set-Content "$layout\AppxManifest.xml" -Encoding UTF8

& $makepri createconfig /cf "$work\priconfig.xml" /dq en-US /o | Out-Null
# The default config splits scale-200 images etc. into separate resource packages (for bundles).
# This is a single .msix, so keep every image in the main index.
$cfg = [xml](Get-Content "$work\priconfig.xml")
$packaging = $cfg.resources.packaging
if ($packaging) { $packaging.ParentNode.RemoveChild($packaging) | Out-Null; $cfg.Save("$work\priconfig.xml") }
& $makepri new /pr $layout /cf "$work\priconfig.xml" /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri failed' }

New-Item -ItemType Directory -Force "$root\artifacts" | Out-Null
$msix = Join-Path $root "artifacts\DuoListen-$version-x64.msix"
& $makeappx pack /d $layout /p $msix /o | Select-Object -Last 1
if ($LASTEXITCODE) { throw 'makeappx failed' }

# --- 4. Optional self-signing for local testing ------------------------------------------------------
if ($Sign) {
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $Publisher -and $_.HasPrivateKey } | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $Publisher -CertStoreLocation Cert:\CurrentUser\My `
            -KeyUsage DigitalSignature -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') -NotAfter (Get-Date).AddYears(1)
    }
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $msix | Select-Object -Last 1
    if ($LASTEXITCODE) { throw 'signtool failed' }
    Export-Certificate -Cert $cert -FilePath "$root\artifacts\DuoListen-Test.cer" | Out-Null
}

Write-Host "`nDone: $msix ($([math]::Round((Get-Item $msix).Length / 1MB, 1)) MB, version $msixVersion)" -ForegroundColor Green
