# Publish-Release.ps1

# Automates the release process for USBAnywhere



$version = "4.0.1"

$repoRoot = $PSScriptRoot

# Keep the local build folder out of the published binaries
$pathMap = "-p:PathMap=$(Split-Path $repoRoot -Parent)=/_"

$projectPath = Join-Path $repoRoot "src\USBAnywhere"

$linuxProjectPath = Join-Path $repoRoot "..\linux\src\USBAnywhere.Linux\USBAnywhere.Linux.csproj"

$releasePath = Join-Path $repoRoot "release"

$usbIdsPath = Join-Path $projectPath "usb.ids"



# New folder structure (root level)

$portableX64 = "$repoRoot\Portable-X64"

$portableArm64 = "$repoRoot\Portable-ARM64"



# Inno Setup Compiler Path

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"

if (-not (Test-Path $iscc)) { $iscc = "${env:ProgramFiles}\Inno Setup 6\ISCC.exe" }



Write-Host "Starting USBAnywhere v$version Release Build..." -ForegroundColor Cyan



# Clean release folder

if (Test-Path $releasePath) { Remove-Item "$releasePath\*.zip", "$releasePath\*.exe", "$releasePath\*.tar.gz", "$releasePath\SHA256SUMS.txt" -Force -ErrorAction SilentlyContinue }

New-Item -ItemType Directory -Path "$releasePath\temp_x64\Portable" | Out-Null

New-Item -ItemType Directory -Path "$releasePath\temp_arm64\Portable" | Out-Null

New-Item -ItemType Directory -Path "$releasePath\temp_linux" | Out-Null



# ---------------------------------------------------------

# 1. Build Executables

# ---------------------------------------------------------



Write-Host "Building x64..." -ForegroundColor Yellow

dotnet publish "$projectPath\USBAnywhere.csproj" -c Release -r win-x64 --self-contained true $pathMap -p:PublishSingleFile=true -o "$releasePath\temp_x64\Portable" --nologo

if ($LASTEXITCODE -ne 0) { Write-Error "Build x64 failed"; exit 1 }



Write-Host "Building ARM64..." -ForegroundColor Yellow

dotnet publish "$projectPath\USBAnywhere.csproj" -c Release -r win-arm64 --self-contained true $pathMap -p:PublishSingleFile=true -o "$releasePath\temp_arm64\Portable" --nologo

if ($LASTEXITCODE -ne 0) { Write-Error "Build ARM64 failed"; exit 1 }



Write-Host "Building Linux x64..." -ForegroundColor Yellow

dotnet publish "$linuxProjectPath" -c Release -r linux-x64 --self-contained true $pathMap -p:DebugType=none -p:Version="$version" -o "$releasePath\temp_linux" --nologo

if ($LASTEXITCODE -ne 0) { Write-Error "Build Linux x64 failed"; exit 1 }



# ---------------------------------------------------------

# 2. Prepare Assets

# ---------------------------------------------------------



Write-Host "Copying assets..." -ForegroundColor Cyan



# Copy usb.ids

if (Test-Path $usbIdsPath) {

    Copy-Item $usbIdsPath "$releasePath\temp_x64\Portable\usb.ids" -Force

    Copy-Item $usbIdsPath "$releasePath\temp_arm64\Portable\usb.ids" -Force

}

$usbIdsExtraPath = Join-Path $projectPath "usb.ids.extra"

if (Test-Path $usbIdsExtraPath) {

    Copy-Item $usbIdsExtraPath "$releasePath\temp_x64\Portable\usb.ids.extra" -Force

    Copy-Item $usbIdsExtraPath "$releasePath\temp_arm64\Portable\usb.ids.extra" -Force

}



# Helper tools

$helpers = @("CleanDrivers.ps1", "Logo-SnakeFoxU-con-e.ico")

foreach ($file in $helpers) {

    $src = "$repoRoot\Portable\$file"

    if (Test-Path $src) {

        Copy-Item $src "$releasePath\temp_x64\Portable\$file" -Force

    } else {

        throw "FATAL: Missing required x64 runtime file: $src. Cannot produce valid x64 package."

    }

    $armSrc = "$portableArm64\$file"

    if (Test-Path $armSrc) {

        Copy-Item $armSrc "$releasePath\temp_arm64\Portable\$file" -Force

    } else {

        throw "FATAL: Missing ARM64 helper binary: $armSrc. Cannot produce valid ARM64 package."

    }

}



# Drivers (Architecture-specific: WHQL certified)

$x64DriversPath = "$repoRoot\Portable\drivers"

if (Test-Path $x64DriversPath) {

    Copy-Item $x64DriversPath "$releasePath\temp_x64\Portable\drivers" -Recurse -Force

} else {

    throw "FATAL: Missing required x64 driver file directory: $x64DriversPath. Cannot produce valid x64 package."

}



$arm64DriversPath = "$portableArm64\drivers"

if (Test-Path $arm64DriversPath) {

    Copy-Item $arm64DriversPath "$releasePath\temp_arm64\Portable\drivers" -Recurse -Force

} else {

    throw "FATAL: Missing ARM64 drivers: $arm64DriversPath. Cannot produce valid ARM64 package."

}



# License and Readme
$licenseFile = if (Test-Path "$repoRoot\LICENSE") { "$repoRoot\LICENSE" } else { "$repoRoot\..\LICENSE" }
$readmeFile = if (Test-Path "$repoRoot\README.md") { "$repoRoot\README.md" } else { "$repoRoot\..\README.md" }

Copy-Item $licenseFile "$releasePath\temp_x64\Portable\LICENSE" -Force

Copy-Item $readmeFile "$releasePath\temp_x64\Portable\README.md" -Force

Copy-Item $licenseFile "$releasePath\temp_arm64\Portable\LICENSE" -Force

Copy-Item $readmeFile "$releasePath\temp_arm64\Portable\README.md" -Force



# ARM64 specific README (test-signed driver warning)

$arm64Readme = "$portableArm64\README_ARM64.md"

if (Test-Path $arm64Readme) {

    Copy-Item $arm64Readme "$releasePath\temp_arm64\Portable\README_ARM64.md" -Force

}



# Wizard images for installer (copy to temp_x64 root for ISCC)

$wizardImages = @("wizard_image.bmp", "wizard_small.bmp")

foreach ($img in $wizardImages) {

    $src = "$repoRoot\_reference\$img"

    if (Test-Path $src) { Copy-Item $src "$releasePath\temp_x64\$img" -Force }

}



# Icon for installer

$iconSrc = "$projectPath\Assets\icon.ico"

if (Test-Path $iconSrc) { Copy-Item $iconSrc "$releasePath\temp_x64\icon.ico" -Force }



# ---------------------------------------------------------

# 3. Clean unnecessary files from Portable folders

# ---------------------------------------------------------



Write-Host "Cleaning unnecessary files..." -ForegroundColor Gray



# Remove .pdb files (debug symbols)

Get-ChildItem "$releasePath\temp_x64\Portable" -Filter "*.pdb" | Remove-Item -Force

Get-ChildItem "$releasePath\temp_arm64\Portable" -Filter "*.pdb" | Remove-Item -Force



# Remove Assets folder (generated by .NET)

$assetsX64 = "$releasePath\temp_x64\Portable\Assets"

$assetsArm64 = "$releasePath\temp_arm64\Portable\Assets"

if (Test-Path $assetsX64) { Remove-Item $assetsX64 -Recurse -Force }

if (Test-Path $assetsArm64) { Remove-Item $assetsArm64 -Recurse -Force }



# ---------------------------------------------------------

# 4. Create ZIP Packages

# ---------------------------------------------------------



Write-Host "Creating ZIP packages..." -ForegroundColor Magenta

$x64Zip = "$releasePath\USBAnywhere-v$version-x64.zip"

$arm64Zip = "$releasePath\USBAnywhere-v$version-arm64.zip"



# Create portable markers for ZIP releases (Hybrid Mode)

New-Item -Path "$releasePath\temp_x64\Portable\.portable" -ItemType File -Force | Out-Null

New-Item -Path "$releasePath\temp_x64\Portable\portable.flag" -ItemType File -Force | Out-Null

New-Item -Path "$releasePath\temp_arm64\Portable\.portable" -ItemType File -Force | Out-Null

New-Item -Path "$releasePath\temp_arm64\Portable\portable.flag" -ItemType File -Force | Out-Null



Compress-Archive -Path "$releasePath\temp_x64\Portable\*" -DestinationPath $x64Zip -Force

Compress-Archive -Path "$releasePath\temp_arm64\Portable\*" -DestinationPath $arm64Zip -Force



# ---------------------------------------------------------

# 4b. Create Linux x64 Tarball

# ---------------------------------------------------------



Write-Host "Creating Linux x64 tarball..." -ForegroundColor Magenta

$linuxStage = "$releasePath\temp_linux"

Get-ChildItem $linuxStage -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue

Copy-Item "$repoRoot\..\scripts\usbanywhere-ctl" "$linuxStage\usbanywhere-ctl" -Force

# Linux expects LF; a Windows checkout may hold these files with CRLF
foreach ($textFile in "usbanywhere.desktop", "com.oscarlosu.usbanywhere.policy") {
    $text = [System.IO.File]::ReadAllText((Join-Path $repoRoot "..\packaging\linux\$textFile")).Replace("`r`n", "`n")
    [System.IO.File]::WriteAllText("$linuxStage\$textFile", $text, [System.Text.UTF8Encoding]::new($false))
}
Copy-Item "$repoRoot\..\packaging\linux\usbanywhere.png" "$linuxStage\usbanywhere.png" -Force

$installDesktop = @'
#!/usr/bin/env bash
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
install -d /opt/usbanywhere /usr/local/bin /usr/share/applications /usr/share/polkit-1/actions /usr/share/icons/hicolor/256x256/apps
cp -a "$HERE"/. /opt/usbanywhere/
chmod 755 /opt/usbanywhere/USBAnywhere.Linux /opt/usbanywhere/usbanywhere-ctl
ln -sf /opt/usbanywhere/USBAnywhere.Linux /usr/bin/usbanywhere
install -m 755 "$HERE/usbanywhere-ctl" /usr/local/bin/usbanywhere-ctl
install -m 644 "$HERE/usbanywhere.desktop" /usr/share/applications/usbanywhere.desktop
install -m 644 "$HERE/usbanywhere.png" /usr/share/icons/hicolor/256x256/apps/usbanywhere.png
install -m 644 "$HERE/com.oscarlosu.usbanywhere.policy" /usr/share/polkit-1/actions/com.oscarlosu.usbanywhere.policy
echo "USBAnywhere Linux desktop integration installed."
'@ -replace "`r`n", "`n"

[System.IO.File]::WriteAllText("$linuxStage\install-desktop.sh", ($installDesktop.TrimEnd("`n") + "`n"), [System.Text.UTF8Encoding]::new($false))

$linuxTar = "$releasePath\USBAnywhere-Linux-v$version.tar.gz"

# Written entry by entry because Windows cannot store the Linux "executable" permission
Add-Type -AssemblyName System.Formats.Tar
$execMode = [System.IO.UnixFileMode]493   # 0755
$fileMode = [System.IO.UnixFileMode]420   # 0644
$gzip = [System.IO.Compression.GZipStream]::new([System.IO.File]::Create($linuxTar), [System.IO.Compression.CompressionLevel]::Optimal)
$tarWriter = [System.Formats.Tar.TarWriter]::new($gzip)
try {
    foreach ($item in Get-ChildItem $linuxStage -Recurse | Sort-Object FullName) {
        $name = "./" + [System.IO.Path]::GetRelativePath($linuxStage, $item.FullName).Replace("\", "/")
        $type = if ($item.PSIsContainer) { [System.Formats.Tar.TarEntryType]::Directory } else { [System.Formats.Tar.TarEntryType]::RegularFile }
        $entry = [System.Formats.Tar.PaxTarEntry]::new($type, $name)
        $entry.ModificationTime = $item.LastWriteTimeUtc
        $isProgram = $name -in "./USBAnywhere.Linux", "./createdump", "./usbanywhere-ctl", "./install-desktop.sh"
        $entry.Mode = if ($item.PSIsContainer -or $isProgram) { $execMode } else { $fileMode }
        if (-not $item.PSIsContainer) { $entry.DataStream = [System.IO.File]::OpenRead($item.FullName) }
        try { $tarWriter.WriteEntry($entry) }
        finally { if ($entry.DataStream) { $entry.DataStream.Dispose() } }
    }
}
finally {
    $tarWriter.Dispose()
    $gzip.Dispose()
}



# ---------------------------------------------------------

# 5. Create Setup Installer (x64 only)

# ---------------------------------------------------------



if (Test-Path $iscc) {

    Write-Host "Compiling Setup (x64)..." -ForegroundColor Yellow

    

    # Remove portable markers for installer (uses AppData instead)

    Remove-Item "$releasePath\temp_x64\Portable\.portable", "$releasePath\temp_x64\Portable\portable.flag" -Force -ErrorAction SilentlyContinue

    

    # Copy LICENSE and README to temp_x64 root for ISCC

    Copy-Item $licenseFile "$releasePath\temp_x64\LICENSE" -Force

    Copy-Item $readmeFile "$releasePath\temp_x64\README.md" -Force

    

    $issSrc = "$repoRoot\installer\USBAnywhere.iss"

    if (-not (Test-Path $issSrc)) { $issSrc = "$repoRoot\installer\USBAnywhere.iss" }

    $issDest = "$releasePath\temp_x64\Setup.iss"

    

    $issContent = Get-Content $issSrc -Raw

    $issContent = $issContent -replace '#define MyAppVersion ".*?"', "#define MyAppVersion ""$version"""

    $issContent = $issContent -replace 'OutputDir=installer', "OutputDir=$releasePath"

    $issContent = $issContent -replace 'LicenseFile=LICENSE', 'LicenseFile=./LICENSE'

    $issContent = $issContent -replace 'WizardImageFile=wizard_image.bmp', 'WizardImageFile=./wizard_image.bmp'

    $issContent = $issContent -replace 'WizardSmallImageFile=wizard_small.bmp', 'WizardSmallImageFile=./wizard_small.bmp'

    

    Set-Content -Path $issDest -Value $issContent

    

    $proc = Start-Process -FilePath $iscc -ArgumentList "`"$issDest`"" -WorkingDirectory "$releasePath\temp_x64" -PassThru -NoNewWindow -Wait

    

    if ($proc.ExitCode -eq 0) { Write-Host "Setup (x64) created successfully" -ForegroundColor Green }

    else { Write-Error "Setup failed (Exit: $($proc.ExitCode))" }

}

else {

    Write-Warning "ISCC.exe not found. Skipping Installer."

}



# Clean temp build directories

Write-Host "Cleaning temporary folders..." -ForegroundColor Gray

Remove-Item "$releasePath\temp_x64", "$releasePath\temp_arm64", "$releasePath\temp_linux" -Recurse -Force -ErrorAction SilentlyContinue



# ---------------------------------------------------------

# 5b. SHA256SUMS (required by the in-app updater, fail-closed)

# ---------------------------------------------------------



Write-Host "Generating SHA256SUMS.txt..." -ForegroundColor Cyan

$sumsFile = "$releasePath\SHA256SUMS.txt"

$sumLines = @(Get-ChildItem $releasePath -File | Where-Object { $_.Extension -in '.zip', '.exe', '.gz' } | ForEach-Object {
    $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $($_.Name)"
})
[System.IO.File]::WriteAllText($sumsFile, (($sumLines -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false))

Get-Content $sumsFile | ForEach-Object { Write-Host "   $_" }



# ---------------------------------------------------------

# 6. Summary

# ---------------------------------------------------------



Write-Host ""

Write-Host "Release Build Complete!" -ForegroundColor Green

Write-Host "   ZIP x64:    $x64Zip"

Write-Host "   ZIP ARM64:  $arm64Zip"

Write-Host "   Setup x64:  $releasePath\USBAnywhere_Setup_v$version.exe"

Write-Host "   Linux x64:  $linuxTar"

