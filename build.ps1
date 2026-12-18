<#
.SYNOPSIS
    Builds DuoListen and its installer.

.DESCRIPTION
    1. Fetches scrcpy into vendor\scrcpy (checksum-verified) if it is missing.
    2. Publishes the app self-contained (no .NET install needed on the target PC).
    3. Publishes the single-file installer, which embeds every file of the app.
    Output: artifacts\DuoListen-Setup.exe

.EXAMPLE
    ./build.ps1
.EXAMPLE
    ./build.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',
    [string] $Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Step([string] $title, [scriptblock] $action) {
    Write-Host "`n==> $title" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "$title failed (exit code $LASTEXITCODE)" }
}

$appPublish = 'src\DuoListen\publish'
$artifacts  = 'artifacts'

Invoke-Step 'Fetching scrcpy' { & "$PSScriptRoot\eng\get-scrcpy.ps1" }

Invoke-Step 'Publishing DuoListen (self-contained)' {
    Remove-Item $appPublish -Recurse -Force -ErrorAction SilentlyContinue
    dotnet publish src\DuoListen\DuoListen.csproj -c $Configuration -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o $appPublish
    Remove-Item "$appPublish\*.pdb" -ErrorAction SilentlyContinue
}

Invoke-Step 'Publishing the installer' {
    dotnet publish src\DuoListen.Setup\DuoListen.Setup.csproj -c $Configuration -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o "$artifacts\setup"
}

New-Item -ItemType Directory -Force $artifacts | Out-Null
Copy-Item "$artifacts\setup\DuoListen-Setup.exe" "$artifacts\DuoListen-Setup.exe" -Force
$hash = (Get-FileHash "$artifacts\DuoListen-Setup.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content "$artifacts\DuoListen-Setup.exe.sha256" "$hash  DuoListen-Setup.exe" -NoNewline

Write-Host "`nDone: $artifacts\DuoListen-Setup.exe" -ForegroundColor Green
Write-Host "SHA-256: $hash"
