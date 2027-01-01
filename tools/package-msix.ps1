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

$publishDir = Join-Path $repoRoot "bin\$arch\Release\net8.0-windows10.0.19041.0\win-x64\publish"
if (-not (Test-Path $publishDir)) { throw "publish output not found: $publishDir" }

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

Write-Host "== 3. makeappx pack =="
$msixPath = Join-Path $repoRoot "dist\FishPaper_${version}_$arch.msix"
New-Item -ItemType Directory -Force -Path (Split-Path $msixPath) | Out-Null
& $makeappx.FullName pack /o /d $layout /p $msixPath
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }

Write-Host "== 4. self-signed signing (local test only; Store re-signs on upload) =="
$certSubject = "CN=FishPaper Dev, O=AlphaFishTech"
$existing = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $certSubject } | Sort-Object NotAfter -Descending | Select-Object -First 1
if ($existing) {
    $cert = $existing
} else {
    $cert = New-SelfSignedCertificate -Type Custom -Subject $certSubject `
        -KeyUsage DigitalSignature -FriendlyName "FishPaper Test" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
    $pfx = Join-Path $repoRoot "tools\keys\test_signing.pfx"
    $pwd2 = ConvertTo-SecureString -String "FishPaper" -Force -AsPlainText
    Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $pwd2 | Out-Null
    Write-Host "Self-signed cert exported: $pfx (password: FishPaper)"
}
& $signtool.FullName sign /fd SHA256 /a /f (Join-Path $repoRoot "tools\keys\test_signing.pfx") /p FishPaper $msixPath
if ($LASTEXITCODE -ne 0) { throw "signtool failed" }

Write-Host "MSIX ready: $msixPath"
