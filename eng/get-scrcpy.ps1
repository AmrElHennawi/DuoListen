<#
.SYNOPSIS
    Downloads scrcpy for Windows into vendor\scrcpy and verifies its SHA-256 checksum.

.DESCRIPTION
    DuoListen ships scrcpy (Apache-2.0, https://github.com/Genymobile/scrcpy) unmodified, to bring an
    Android phone's sound to the PC over a USB cable. The binaries are not committed to git; this script
    fetches the pinned release and refuses to use it if the checksum does not match.
#>
[CmdletBinding()]
param(
    [string] $Version = '5.1',
    [string] $Sha256  = 'c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4',
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
$root   = Split-Path $PSScriptRoot -Parent
$vendor = Join-Path $root 'vendor'
$target = Join-Path $vendor 'scrcpy'
$stamp  = Join-Path $vendor 'scrcpy-dl\.version'

if (-not $Force -and (Test-Path $stamp) -and (Test-Path (Join-Path $target 'scrcpy.exe')) -and (Get-Content $stamp -Raw).Trim() -eq $Version) {
    Write-Host "scrcpy $Version already present in vendor\scrcpy"
    return
}

$name = "scrcpy-win64-v$Version.zip"
$url  = "https://github.com/Genymobile/scrcpy/releases/download/v$Version/$name"
$dl   = Join-Path $vendor 'scrcpy-dl'
$zip  = Join-Path $dl $name
New-Item -ItemType Directory -Force $dl | Out-Null

if (-not (Test-Path $zip)) {
    Write-Host "Downloading $url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest $url -OutFile $zip -UseBasicParsing
}

$actual = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -ne $Sha256.ToLowerInvariant()) {
    Remove-Item $zip -Force
    throw "Checksum mismatch for $name (expected $Sha256, got $actual). The download was deleted."
}
Write-Host "Checksum OK ($actual)"

$tmp = Join-Path $dl 'extract'
Remove-Item $tmp, $target -Recurse -Force -ErrorAction SilentlyContinue
Expand-Archive $zip -DestinationPath $tmp
Move-Item (Get-ChildItem $tmp -Directory | Select-Object -First 1).FullName $target
Remove-Item $tmp -Recurse -Force
Set-Content $stamp $Version -NoNewline
Write-Host "scrcpy $Version ready in vendor\scrcpy"
