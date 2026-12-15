<#
.SYNOPSIS
  Builds the PalingMD single-file MSI installer (installer\PalingMD-1.0.0-x64.msi).

.DESCRIPTION
  1. Publishes PalingMD as a self-contained, single-file win-x64 exe
     (the .NET runtime is bundled, so no prerequisites on the target PC
     besides the Microsoft Edge WebView2 runtime, which the app handles
     gracefully when missing).
  2. Builds the MSI from PalingMD.wixproj (WiX SDK, includes the standard
     WixUI Welcome -> InstallDir -> Progress -> Finish dialogs).
     Requires network on first build (NuGet restore of the WiX SDK and the
     WixToolset.UI.wixext package). WiX v7 requires explicit OSMF EULA
     acceptance, handled by <AcceptEula>wix7</AcceptEula> in the .wixproj;
     see https://wixtoolset.org/osmf/
#>
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

Write-Host "== Publish single-file exe =="
dotnet publish -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o installer\publish-single --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

Write-Host "== Build MSI (WiX SDK) =="
dotnet build installer\PalingMD.wixproj -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "wixproj build failed" }

$built = Get-ChildItem installer\bin -Recurse -Filter PalingMD-1.0.0-x64.msi |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $built) { throw "built MSI not found under installer\bin" }
Copy-Item $built.FullName installer\PalingMD-1.0.0-x64.msi -Force

Write-Host "Done: installer\PalingMD-1.0.0-x64.msi"
