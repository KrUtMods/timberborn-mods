# Builds Power Pole and installs it into Documents\Timberborn\Mods\PowerPole.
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
dotnet build "$root\src\PowerPole.csproj" -c Release "-p:GameManaged=$managed" "-p:OutDir=$root\out\\"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$target = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "Timberborn\Mods\PowerPole"
if (Test-Path $target) {
    # keep workshop_data.json (written by the game on upload) so updates go to the same Workshop item
    Get-ChildItem $target -Exclude "workshop_data.json" | Remove-Item -Recurse -Force
} else { New-Item -ItemType Directory $target | Out-Null }
Copy-Item "$root\Mod\*" $target -Recurse -Force
Copy-Item "$root\out\PowerPole.dll" $target -Force
Write-Host "Installed to $target"
