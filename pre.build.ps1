dotnet tool install --global GitVersion.Tool
# GitVersion 7 renamed the CLI flag and variables; GitVersion.yml is still in the v6 format.
$env:GITVERSION_CONFIGURATION_VERSION = 'v6'
# Compose MajorMinorPatch with PreReleaseLabelWithDash so prerelease labels like '-beta.1' are preserved
$majorMinorPatch = (dotnet-gitversion --show-variable MajorMinorPatch 2>$null | Out-String).Trim()
$pre = (dotnet-gitversion --show-variable PreReleaseLabelWithDash 2>$null | Out-String).Trim()
$version = "$majorMinorPatch$pre"
if ([string]::IsNullOrWhiteSpace($majorMinorPatch)) { Write-Host "GitVersion returned no version. Exit."; exit 1 }
(Get-Content -path .\Obfuscar.nuspec.txt -Raw) -replace ([regex]::Escape('$(GitVersion_NuGetVersion)')),$version | Set-Content -path '.\Obfuscar.nuspec'
