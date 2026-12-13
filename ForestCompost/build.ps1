# Builds Forest Compost and installs it into Documents\Timberborn\Mods\ForestCompost.
# Usage (PowerShell, in this folder):  .\build.ps1        or   .\build.ps1 -GameDir "D:\Steam\steamapps\common\Timberborn"
param([string]$GameDir = "")
$ErrorActionPreference = "Stop"

function Find-Timberborn {
    $steam = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
    $libs = @()
    if ($steam) {
        $libs += $steam
        $vdf = Join-Path $steam "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            Select-String -Path $vdf -Pattern '"path"\s+"([^"]+)"' | ForEach-Object { $libs += $_.Matches[0].Groups[1].Value -replace '\\\\','\' }
        }
    }
    $libs += "C:\Program Files (x86)\Steam"
    foreach ($lib in ($libs | Select-Object -Unique)) {
        $candidate = Join-Path $lib "steamapps\common\Timberborn"
        if (Test-Path (Join-Path $candidate "Timberborn_Data\Managed")) { return $candidate }
    }
    throw "Couldn't find Timberborn. Run: .\build.ps1 -GameDir 'path\to\Timberborn'"
}

if (-not $GameDir) { $GameDir = Find-Timberborn }
$managed = Join-Path $GameDir "Timberborn_Data\Managed"
Write-Host "Timberborn: $GameDir"

$root = $PSScriptRoot
# 0Harmony.dll comes from the Harmony mod (Workshop), which Forest Compost requires.
$harmony = Get-ChildItem -Path (Join-Path $GameDir "..\..\workshop\content\1062090") -Filter 0Harmony.dll -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $harmony) { throw "0Harmony.dll not found: subscribe to the Harmony mod on the Workshop." }
dotnet build "$root\src\ForestCompost.csproj" -c Release "-p:GameManaged=$managed" "-p:HarmonyDir=$($harmony.DirectoryName)" "-p:OutDir=$root\out\\"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$target = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Timberborn\Mods\ForestCompost"
if (Test-Path $target) {
    # keep workshop_data.json (written by the game on upload) so updates go to the same Workshop item
    Get-ChildItem $target -Exclude "workshop_data.json" | Remove-Item -Recurse -Force
} else { New-Item -ItemType Directory $target | Out-Null }
Copy-Item "$root\Mod\*" $target -Recurse -Force
Copy-Item "$root\out\ForestCompost.dll" $target -Force
Write-Host "Installed to $target"
