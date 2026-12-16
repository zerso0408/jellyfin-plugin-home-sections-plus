<#
.SYNOPSIS
    Builds Jellyfin.Plugin.HomeSectionsPlus and produces an installable ZIP.

.DESCRIPTION
    Runs `dotnet publish -c Release` for net10.0 (needs the .NET 10 SDK), then stages the plugin
    assembly together with a generated meta.json (targetAbi 12.0.0.0) into:

      dist/HomeSectionsPlus_<Version>/          <- copy this folder to the server plugins dir
      dist/home-sections-plus_<Version>.zip     <- meta.json + DLL at the archive root

.EXAMPLE
    ./build/build.ps1
    ./build/build.ps1 -Version 1.0.1.0
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.2.0",
    [string]$Configuration = "Release",
    [string]$TargetAbi = "12.0.0.0"
)

$ErrorActionPreference = "Stop"
$PluginName = "HomeSectionsPlus"
$AssemblyName = "Jellyfin.Plugin.HomeSectionsPlus"
$PluginGuid = "e3048654-6cd3-45d8-81d2-14c304f8e606"

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot "src/$AssemblyName/$AssemblyName.csproj"
$publishDir = Join-Path $repoRoot "artifacts/publish"
$distRoot = Join-Path $repoRoot "dist"
$stageDir = Join-Path $distRoot "${PluginName}_${Version}"
$zipPath = Join-Path $distRoot ("home-sections-plus_{0}.zip" -f $Version)

Write-Host "==> Cleaning" -ForegroundColor Cyan
Remove-Item -Recurse -Force $publishDir, $stageDir, $zipPath -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $publishDir, $stageDir | Out-Null

Write-Host "==> dotnet publish ($Configuration, net10.0, v$Version)" -ForegroundColor Cyan
dotnet publish $project `
    -c $Configuration `
    -f net10.0 `
    -p:Version=$Version `
    -p:AssemblyVersion=$Version `
    -p:FileVersion=$Version `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# Only the plugin assembly ships. Jellyfin.* etc. are provided by the server.
$pluginDll = Join-Path $publishDir "$AssemblyName.dll"
if (-not (Test-Path $pluginDll)) { throw "Expected plugin assembly not found: $pluginDll" }
Copy-Item $pluginDll $stageDir

$pdb = Join-Path $publishDir "$AssemblyName.pdb"
if (Test-Path $pdb) { Copy-Item $pdb $stageDir }

Write-Host "==> Generating meta.json" -ForegroundColor Cyan
$timestamp = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
$meta = [ordered]@{
    category    = "General"
    guid        = $PluginGuid
    name        = "Home Sections Plus"
    description = "Extra Home Screen Sections: Streamystats recommendations, recently added per library and calendar-driven seasonal sections."
    owner       = "you"
    overview    = "Streamystats, recently added per library and seasonal sections for Home Screen Sections."
    targetAbi   = $TargetAbi
    framework   = "net10.0"
    timestamp   = $timestamp
    version     = $Version
    changelog   = ""
    status      = "Active"
    autoUpdate  = $false
}
$metaJson = $meta | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText(
    (Join-Path $stageDir "meta.json"),
    $metaJson,
    (New-Object System.Text.UTF8Encoding($false)))

Write-Host "==> Packing ZIP (files at archive root)" -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -Force

$sha = (Get-FileHash -Algorithm SHA256 $zipPath).Hash.ToLower()
Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  Folder : $stageDir"
Write-Host "  ZIP    : $zipPath"
Write-Host "  SHA256 : $sha"
Write-Host ""
Write-Host "Deploy:" -ForegroundColor Yellow
Write-Host "  scp -r `"$stageDir`" user@server:/mnt/nvme/jellyfin/plugins/"
Write-Host "  ssh user@server 'chown -R jellyfin:plex /mnt/nvme/jellyfin/plugins/${PluginName}_${Version} && systemctl restart jellyfin'"
