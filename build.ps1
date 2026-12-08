# Builds the mods (Select & Delete, Replant Swap) and installs them into Documents\Timberborn\Mods.
# Run from this folder in PowerShell:   .\build.ps1
# If Windows blocks the script:          powershell -ExecutionPolicy Bypass -File .\build.ps1
#
# Finds Timberborn and the Custom Tools Workshop files automatically. To override, pass
#   -GameRoot "D:\SteamLibrary\steamapps\common\Timberborn", -CustomToolsDir "<folder with CustomTools.dll>",
#   -HarmonyDir "<folder with 0Harmony.dll>"

param(
  [string]$GameRoot = "",
  [string]$CustomToolsDir = "",
  [string]$HarmonyDir = "",
  [string]$ModPath = ""
)

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

function Fail($msg) { Write-Host "`nERROR: $msg" -ForegroundColor Red; exit 1 }

# 1. .NET SDK
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
  Fail ".NET SDK not found. Install it with:  winget install Microsoft.DotNet.SDK.8   (then open a new PowerShell window)"
}

# 2. Steam libraries
$libraries = @()
$steamPath = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
if ($steamPath) {
  $vdf = Join-Path $steamPath "steamapps\libraryfolders.vdf"
  if (Test-Path $vdf) {
    foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
      $libraries += ($m.Groups[1].Value -replace '\\\\', '\')
    }
  }
  $libraries += $steamPath
}
$libraries = $libraries | Select-Object -Unique

# 3. Timberborn
if (-not $GameRoot) {
  foreach ($lib in $libraries) {
    $candidate = Join-Path $lib "steamapps\common\Timberborn"
    if (Test-Path (Join-Path $candidate "Timberborn_Data\Managed")) { $GameRoot = $candidate; break }
  }
}
if (-not $GameRoot -or -not (Test-Path (Join-Path $GameRoot "Timberborn_Data\Managed"))) {
  Fail "Timberborn not found. Run again with -GameRoot `"<your Timberborn folder>`"."
}
Write-Host "Timberborn:   $GameRoot"

# 4. Workshop dependencies (Custom Tools, Harmony)
function Find-WorkshopDll($fileName) {
  foreach ($lib in $libraries) {
    $ws = Join-Path $lib "steamapps\workshop\content\1062090"
    if (Test-Path $ws) {
      $dll = Get-ChildItem -Path $ws -Recurse -Filter $fileName -ErrorAction SilentlyContinue |
             Sort-Object LastWriteTime -Descending | Select-Object -First 1
      if ($dll) { return $dll.DirectoryName }
    }
  }
  return ""
}
if (-not $CustomToolsDir) { $CustomToolsDir = Find-WorkshopDll "CustomTools.dll" }
if (-not $CustomToolsDir -or -not (Test-Path (Join-Path $CustomToolsDir "CustomTools.dll"))) {
  Fail "CustomTools.dll not found. Subscribe to Custom Tools on the Workshop, start the game once, then try again."
}
if (-not $HarmonyDir) { $HarmonyDir = Find-WorkshopDll "0Harmony.dll" }
if (-not $HarmonyDir -or -not (Test-Path (Join-Path $HarmonyDir "0Harmony.dll"))) {
  Fail "0Harmony.dll not found. Subscribe to Harmony on the Workshop, start the game once, then try again."
}
Write-Host "Custom Tools: $CustomToolsDir"
Write-Host "Harmony:      $HarmonyDir"

# 5. Mods folder (follows OneDrive-redirected Documents too)
if (-not $ModPath) { $ModPath = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Timberborn\Mods" }
New-Item -ItemType Directory -Force -Path $ModPath | Out-Null
Write-Host "Mods folder:  $ModPath`n"

# 6. Build
$common = @("-c", "Release", "-nologo", "-p:GameRoot=$GameRoot", "-p:ModPath=$ModPath")
dotnet build (Join-Path $here "SelectAndDelete\SelectAndDelete.csproj") @common "-p:CustomToolsDir=$CustomToolsDir" "-p:HarmonyDir=$HarmonyDir"
if ($LASTEXITCODE -ne 0) { Fail "Select & Delete failed to build. Copy the errors above and paste them to Claude." }
dotnet build (Join-Path $here "ReplantSwap\ReplantSwap.csproj") @common "-p:HarmonyDir=$HarmonyDir"
if ($LASTEXITCODE -ne 0) { Fail "Replant Swap failed to build. Copy the errors above and paste them to Claude." }

Write-Host "`nDone. Select & Delete and Replant Swap are installed in $ModPath" -ForegroundColor Green
Write-Host "Start Timberborn, enable 'Select & Delete' (after Custom Tools) and 'Replant Swap' in the mod manager, and test."
