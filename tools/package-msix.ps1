# FishPaper MSIX packaging script (PowerShell 5.1 compatible)
# Usage:  powershell -ExecutionPolicy Bypass -File tools\package-msix.ps1
# Steps:  dotnet publish (Release win-x64) -> MSIX layout -> makeappx pack -> self-signed sign
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$arch = "x64"
$version = "1.1.0.0"
$buildTools = Get-ChildItem "$env:NUGET_PACKAGES\microsoft.windows.sdk.buildtools" -ErrorAction SilentlyContinue |
              Sort-Object Name -Descending | Select-Object -First 1
if (-not $buildTools) { $buildTools = Get-ChildItem "K:\DevTools\nuget\packages\microsoft.windows.sdk.buildtools" | Sort-Object Name -Descending | Select-Object -First 1 }
$toolsBin = Join-Path $buildTools.FullName "bin\*\$arch"
$makeappx = Get-ChildItem "$toolsBin\makeappx.exe" | Select-Object -First 1
$signtool = Get-ChildItem "$toolsBin\signtool.exe" | Select-Object -First 1
if (-not $makeappx -or -not $signtool) { throw "makeappx.exe / signtool.exe not found under $($buildTools.FullName)" }

Write-Host "== 1. dotnet publish =="
Push-Location $repoRoot
dotnet publish FishPaper.csproj -c Release -r win-x64 -p:Platform=$arch
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "publish failed" }
Pop-Location

$publishDir = Get-ChildItem (Join-Path $repoRoot "bin\$arch\Release") -Recurse -Directory -Filter "publish" -ErrorAction SilentlyContinue |
              Where-Object { $_.FullName -match "win-x64" } |
              Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $publishDir -or -not (Test-Path $publishDir)) { throw "publish output not found under bin\$arch\Release" }
Write-Host "Publish dir: $publishDir"

Write-Host "== 2. build MSIX layout =="
$layout = Join-Path $repoRoot "msix-layout"
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
New-Item -ItemType Directory -Path $layout | Out-Null
Copy-Item "$publishDir\*" $layout -Recurse -Force
# AppxManifest at layout root
Copy-Item (Join-Path $repoRoot "Package.appxmanifest") (Join-Path $layout "AppxManifest.xml") -Force
# Assets referenced by the manifest (scale variants resolve via MRT)
$assetsDst = Join-Path $layout "Assets"
if (-not (Test-Path $assetsDst)) { New-Item -ItemType Directory -Path $assetsDst | Out-Null }
Get-ChildItem (Join-Path $repoRoot "Assets") -File | Copy-Item -Destination $assetsDst -Force
# makeappx validates exact filenames (no MRT scale resolution): provide bare-name
# copies for every logo referenced by the manifest, from their scale variants.
$bareNames = @{
    "StoreLogo.png"        = "StoreLogo.scale-100.png"
    "Square150x150Logo.png" = "Square150x150Logo.scale-200.png"
    "Square44x44Logo.png"  = "Square44x44Logo.scale-200.png"
    "Wide310x150Logo.png"  = "Wide310x150Logo.scale-200.png"
    "SmallTile.png"        = "SmallTile.scale-100.png"
    "LargeTile.png"        = "LargeTile.scale-100.png"
    "SplashScreen.png"     = "SplashScreen.scale-100.png"
}
foreach ($bare in $bareNames.Keys) {
    $src = Join-Path $assetsDst $bareNames[$bare]
    if (Test-Path $src) { Copy-Item $src (Join-Path $assetsDst $bare) -Force }
    else { Write-Warning "missing variant for $bare : $($bareNames[$bare])" }
}

Write-Host "== 3. makeappx pack =="
$msixPath = Join-Path $repoRoot "dist\FishPaper_${version}_$arch.msix"
New-Item -ItemType Directory -Force -Path (Split-Path $msixPath) | Out-Null
& $makeappx.FullName pack /o /d $layout /p $msixPath
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }

Write-Host "== 4. self-signed signing (local test only; Store re-signs on upload) =="
$certSubject = "CN=FishPaperDev"
$existing = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $certSubject } | Sort-Object NotAfter -Descending | Select-Object -First 1
if ($existing) {
    $cert = $existing
} else {
    $cert = New-SelfSignedCertificate -Subject $certSubject -Type CodeSigningCert `
        -KeyUsage DigitalSignature -KeyExportPolicy Exportable `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -NotAfter (Get-Date).AddYears(3)
}
# Signature requires the OS AppX SIP component to be healthy; if it fails
# the unsigned package is still valid for Microsoft Store submission
# (Partner Center re-signs automatically). For sideload testing, rerun
# this script on a normal desktop Windows machine.
& $signtool.FullName sign /fd SHA256 /n "FishPaperDev" $msixPath
if ($LASTEXITCODE -ne 0) {
    Write-Warning "Signing failed (AppX SIP issue on this machine?). Unsigned MSIX kept at: $msixPath"
    Write-Warning "For local sideload testing, run this script on a standard desktop Windows 10/11 machine."
} else {
    Write-Host "MSIX signed and ready: $msixPath"
}
