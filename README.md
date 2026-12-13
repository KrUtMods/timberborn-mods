# Timberborn mods by Kr.Ut.

Four mods for [Timberborn](https://store.steampowered.com/app/1062090/Timberborn/) (Update 1.1).

| Mod | What it does | Steam Workshop |
|---|---|---|
| **Select & Delete** | Drag a box on the map to select buildings, then tear them down (Ctrl+D, no confirmation), pause them (P) or set up all buildings of one type from a single panel. Ctrl+Z undoes. Add-on for Custom Tools. | [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3853121906) |
| **Replant Swap** | Mark trees and crops for a different plant: the old one keeps growing, and the new type is planted after it's cut or harvested. | [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3853121476) |
| **Forest Compost** | A Compost Heap turns surplus berries into compost; foresters spread it in their spare time, and fertilized trees and bushes grow 60% faster for 3 days. | [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3855851667) |
| **Power Pole** | The road is the wire: a pole on the power network electrifies the workplaces along 20 tiles of road. Workers work 50% faster, builders and haulers move faster. Includes a Power Priority Switch for automation. | [Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3855852678) |

Players: subscribe on the Workshop pages above; the required mods are installed with them.
More detail on each mod: [SelectAndDelete/README.md](SelectAndDelete/README.md), [ReplantSwap/README.md](ReplantSwap/README.md).

## Building

1. Install the .NET 8 SDK: `winget install Microsoft.DotNet.SDK.8`
2. Subscribe to **Harmony** and **Custom Tools** on the Workshop and start the game once.
3. In PowerShell, in this folder: `powershell -ExecutionPolicy Bypass -File .\build.ps1`

The script finds Timberborn and the Workshop mods by itself, builds both mods and installs them into
`Documents\Timberborn\Mods`. Paths can be overridden with `-GameRoot`, `-CustomToolsDir` and `-HarmonyDir`
(see the top of `build.ps1`).

Forest Compost and Power Pole have their own `build.ps1` in their folders (same use; Forest Compost needs Harmony,
Power Pole needs no other mod).

## Layout

- `SelectAndDelete/`, `ReplantSwap/`: C# source. `Mod/` holds the files shipped with each mod (manifest, blueprints,
  sprites, thumbnail). `Workshop/description.txt` is the Workshop page text (Steam BBCode).
- `ForestCompost/`, `PowerPole/`: the same layout (`src/` for C#, `Mod/` shipped files, `WORKSHOP.txt` the Workshop text).
  Their buildings are filled in from the game's own blueprints at load time; the 3D models are made with the Blender
  scripts in `tools/` (Blender + the Timbermesh plugin).
- `Workshop-art/`: Python (Pillow) scripts that draw the Workshop thumbnails.

## License

Public domain ([CC0 1.0](LICENSE)). Copy, change, re-upload, fork or build on these mods for any purpose, without
asking and without credit.
