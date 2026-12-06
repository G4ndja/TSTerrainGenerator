param(
    [string]$Configuration = "Release",
    [string]$GameSlug = "talespire",
    [string]$ProfileName = "ModDevMain",
    [string]$GaleProfileDir = "$env:APPDATA\com.kesomannen.gale\talespire\profiles\ModDevMain",
    [string]$GaleExe = "C:\Program Files\Gale\gale.exe",
    [switch]$NoInstall,
    [switch]$Launch
)

$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csproj = Join-Path $ProjectRoot "TSTerrainGenerator.csproj"
$ManifestPath = Join-Path $ProjectRoot "thunderstore\manifest.json"
$ReadmePath = Join-Path $ProjectRoot "README.md"
$ChangelogPath = Join-Path $ProjectRoot "CHANGELOG.md"
$IconPath = Join-Path $ProjectRoot "thunderstore\icon.png"
$LicensePath = Join-Path $ProjectRoot "LICENSE"
$NoticesPath = Join-Path $ProjectRoot "THIRD-PARTY-NOTICES.md"
$TomlPath = Join-Path $ProjectRoot "thunderstore.toml"

$Manifest = Get-Content $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$Version = $Manifest.version_number
$ModName = $Manifest.name
$DllFileName = "$ModName.dll"
$LegacyFolderName = "LocalDev-$ModName"

$PluginSource = Get-Content (Join-Path $ProjectRoot "src\Plugin.cs") -Raw -Encoding UTF8
$PluginVersion = [regex]::Match($PluginSource, 'public const string PluginVersion = "([^"]+)";').Groups[1].Value
if ($PluginVersion -ne $Version) {
    throw "Version mismatch: Plugin.cs ($PluginVersion) vs manifest.json ($Version)."
}
if (Test-Path $TomlPath) {
    $TomlText = Get-Content $TomlPath -Raw -Encoding UTF8
    $TomlVersion = [regex]::Match($TomlText, 'versionNumber\s*=\s*"([^"]+)"').Groups[1].Value
    if ($TomlVersion -ne $Version) {
        throw "Version mismatch: thunderstore.toml ($TomlVersion) vs manifest.json ($Version)."
    }
}

Write-Host "=== Building $ModName v$Version ($Configuration) ===" -ForegroundColor Cyan
dotnet build $Csproj -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

$DllPath = Join-Path $ProjectRoot "bin\$Configuration\netstandard2.1\$DllFileName"
if (!(Test-Path $DllPath)) {
    throw "Built DLL not found at $DllPath"
}
$BuiltDllLength = (Get-Item $DllPath).Length
$BuiltDllHash = (Get-FileHash -LiteralPath $DllPath -Algorithm SHA256).Hash

# 1. Build Thunderstore/Gale importable zip (explicit forward-slash entry paths)
$DistDir = Join-Path $ProjectRoot "dist"
if (!(Test-Path $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir -Force | Out-Null
}
$ZipPath = Join-Path $DistDir "$ModName-$Version.zip"
if (Test-Path $ZipPath) {
    Remove-Item $ZipPath -Force
}

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($ZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $ManifestPath, "manifest.json") | Out-Null
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $ReadmePath, "README.md") | Out-Null
    if (Test-Path $ChangelogPath) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $ChangelogPath, "CHANGELOG.md") | Out-Null
    }
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $IconPath, "icon.png") | Out-Null
    if (Test-Path $LicensePath) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $LicensePath, "LICENSE") | Out-Null
    }
    if (Test-Path $NoticesPath) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $NoticesPath, "THIRD-PARTY-NOTICES.md") | Out-Null
    }
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $DllPath, "plugins/$DllFileName") | Out-Null
}
finally {
    $archive.Dispose()
}

Write-Host "Created Thunderstore/Gale package zip: $ZipPath" -ForegroundColor Green

if ($NoInstall) {
    return
}

# 2. Remove legacy manual folder if it exists so BepInEx never loads duplicates
$GalePluginsDir = Join-Path $GaleProfileDir "BepInEx\plugins"
$LegacyPluginDir = Join-Path $GalePluginsDir $LegacyFolderName
if (Test-Path $LegacyPluginDir) {
    Remove-Item $LegacyPluginDir -Recurse -Force
    Write-Host "Removed legacy duplicate folder: $LegacyPluginDir" -ForegroundColor Yellow
}

# 3. Auto-import into Gale via Gale CLI
if (!(Test-Path $GaleExe)) {
    throw "Gale executable not found at $GaleExe"
}

$InstalledModDir = Join-Path $GalePluginsDir $ModName
$InstalledManifest = Join-Path $InstalledModDir "manifest.json"
$InstalledDll = Join-Path $InstalledModDir $DllFileName

function Test-GaleInstalledMod {
    param(
        [string]$ManifestFile,
        [string]$DllFile,
        [string]$ExpectedVersion,
        [string]$ExpectedSha256
    )

    if (-not ((Test-Path $ManifestFile) -and (Test-Path $DllFile))) {
        return $false
    }

    try {
        $m = Get-Content $ManifestFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $actualHash = (Get-FileHash -LiteralPath $DllFile -Algorithm SHA256 -ErrorAction Stop).Hash
        return ($m.version_number -eq $ExpectedVersion) -and ($actualHash -eq $ExpectedSha256)
    }
    catch {
        return $false
    }
}

$galeAlreadyRunning = $null -ne (Get-Process -Name "gale" -ErrorAction SilentlyContinue)
$argList = @("--game", $GameSlug, "--profile", "`"$ProfileName`"", "--install", "`"$ZipPath`"")
if (-not $galeAlreadyRunning) {
    $argList += "--no-gui"
}
if ($Launch) {
    $argList += "--launch"
}

Write-Host "=== Importing into Gale ($GameSlug / $ProfileName) ===" -ForegroundColor Cyan
$proc = Start-Process -FilePath $GaleExe -ArgumentList ($argList -join " ") -PassThru -WindowStyle Hidden

# 4. Verify Gale installed the exact built version & SHA-256 DLL into profile
$verified = $false
try {
    if (-not $galeAlreadyRunning) {
        if (-not $proc.WaitForExit(20000)) {
            throw "Gale CLI timed out after 20 seconds."
        }
        if ($proc.ExitCode -ne 0) {
            throw "Gale CLI exited with code $($proc.ExitCode)"
        }
    }

    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        if (Test-GaleInstalledMod -ManifestFile $InstalledManifest -DllFile $InstalledDll -ExpectedVersion $Version -ExpectedSha256 $BuiltDllHash) {
            $verified = $true
            break
        }
        Start-Sleep -Milliseconds 250
    }
}
finally {
    if ($galeAlreadyRunning -and -not $proc.HasExited) {
        Start-Sleep -Milliseconds 400
        try { $proc.Kill() } catch { }
    }
}

if (-not $verified) {
    throw "Gale import completed but '$InstalledDll' did not match v$Version (SHA256=$BuiltDllHash)."
}

Write-Host "Verified Gale profile '$ProfileName' updated to $ModName v$Version ($BuiltDllLength bytes, SHA256=$BuiltDllHash)." -ForegroundColor Green
