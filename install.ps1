# Spondere install script for Windows.
# Downloads the matching archive from a GitHub release and extracts it to ~/.spondere/bin.
# Adds the client and server binaries to PATH.
#
# Usage:
#   irm https://raw.githubusercontent.com/<org>/<repo>/main/Tooling/deployment/install.ps1 | iex
#
# Environment variables:
#   $env:SPONDERE_REPO = "nanush-net/spondere-private"
#   $env:SPONDERE_VERSION = "0.1.0"

$ErrorActionPreference = "Stop"

$Repo = if ($env:SPONDERE_REPO) { $env:SPONDERE_REPO } else { "nanush-net/spondere" }
$ClientInstallDir = Join-Path $env:USERPROFILE ".spondere\bin"
$ServerInstallDir = Join-Path $env:USERPROFILE ".spondere-server\bin"

# --- Detect platform ---
$Arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture

if ($Arch -eq [System.Runtime.InteropServices.Architecture]::X64) {
    $RID = "win-x64"
} else {
    Write-Host "Unsupported architecture: $Arch"
    exit 1
}

Write-Host "=== Spondere installer ==="
Write-Host "Platform: $RID"
Write-Host "Client install: $ClientInstallDir"
Write-Host "Server install: $ServerInstallDir"
Write-Host ""

# --- Resolve version ---
if ($env:SPONDERE_VERSION) {
    $Version = $env:SPONDERE_VERSION
} else {
    $ReleaseApiUrl = "https://api.github.com/repos/$Repo/releases/latest"
    $Release = Invoke-RestMethod -Uri $ReleaseApiUrl -Headers @{ "User-Agent" = "Spondere-Installer" }
    $Version = $Release.tag_name
    if (-not $Version) {
        Write-Host "Could not determine the latest release version."
        Write-Host "Set SPONDERE_VERSION manually: `$env:SPONDERE_VERSION = '0.1.0'; irm ... | iex"
        exit 1
    }
}

# Strip leading v from the tag for the archive name.
$ArchiveVersion = $Version.TrimStart("v")
$ArchiveName = "spondere-$RID.zip"
$DownloadUrl = "https://github.com/$Repo/releases/download/$Version/$ArchiveName"

Write-Host "Version: $Version"
Write-Host "Download: $DownloadUrl"
Write-Host ""

# --- Download ---
$TempDir = New-Item -ItemType Directory -Force -Path (Join-Path $env:TEMP "spondere-install-$(Get-Random)")
$ArchivePath = Join-Path $TempDir.FullName $ArchiveName

Write-Host "Downloading..."
Invoke-WebRequest -Uri $DownloadUrl -OutFile $ArchivePath -UseBasicParsing

# --- Extract ---
New-Item -ItemType Directory -Force -Path $ClientInstallDir | Out-Null
New-Item -ItemType Directory -Force -Path $ServerInstallDir | Out-Null

Write-Host "Extracting..."
Expand-Archive -Path $ArchivePath -DestinationPath $TempDir.FullName -Force

# The archive contains a top-level folder {RID}/ with client/ and server/ subfolders.
$ArchiveRoot = Join-Path $TempDir.FullName $RID

if (-not (Test-Path $ArchiveRoot)) {
    Write-Host "Archive structure is unexpected. Expected top-level folder: $RID"
    exit 1
}

# Copy subfolders into their respective install dirs.
Copy-Item -Path (Join-Path $ArchiveRoot "client") -Destination $ClientInstallDir -Recurse -Force
Copy-Item -Path (Join-Path $ArchiveRoot "server") -Destination $ServerInstallDir -Recurse -Force

# --- Add to PATH ---
$ClientPath = Join-Path $ClientInstallDir "client"
$ServerPath = Join-Path $ServerInstallDir "server"

$CurrentPath = [Environment]::GetEnvironmentVariable("Path", "User")
$PathChanged = $false

if ($CurrentPath -notlike "*$ClientPath*") {
    $NewPath = if ($CurrentPath) { "$ClientPath;$CurrentPath" } else { $ClientPath }
    [Environment]::SetEnvironmentVariable("Path", $NewPath, "User")
    $PathChanged = $true
}

if ($CurrentPath -notlike "*$ServerPath*") {
    $NewPath = if ($CurrentPath) { "$ServerPath;$CurrentPath" } else { $ServerPath }
    [Environment]::SetEnvironmentVariable("Path", $NewPath, "User")
    $PathChanged = $true
}

if ($PathChanged) {
    Write-Host "Added PATH entries to user environment."
} else {
    Write-Host "PATH entries already present."
}

# --- Clean up ---
Remove-Item -Path $TempDir.FullName -Recurse -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "=== Installation complete ==="
Write-Host ""
Write-Host "Next steps:"
Write-Host "  1. Open a new terminal (to reload PATH)."
Write-Host "  2. Start the server:  spondere-server"
Write-Host "  3. Start the client:  spondere-client"
Write-Host "  4. Your browser opens to http://localhost:9191"
