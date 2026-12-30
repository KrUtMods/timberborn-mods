# Replant Swap (Timberborn mod)

Lets the planting tool mark tiles that already hold a **different tree or crop**. The old plant keeps growing and is
cut/harvested as usual; afterwards foresters and farmers plant the new type there.

Mod id: `Timberborn.KrUt.ReplantSwap` · Requires Harmony.

## How it works
The game stores "what to plant here" per tile, separately from what is growing there, and planters already skip a
marked tile until it's free. The only thing blocking a re-mark is `PlantingAreaValidator.CanPlant`, which accepts a
tile only if it is empty or holds the same plant. This mod adds one Harmony postfix to that method: a tile is also
accepted when everything on it is a plant. Buildings, paths and other objects still block, as before.

A second patch keeps the marks when a save is loaded. The game's `PlantingCoordinatesUnsetter` removes planting marks
for a different plant wherever a block object is placed, and on load every tree and crop is placed again, which wiped
all swap marks. The prefix on `UnsetCoordinatesIntersectingBlockObject` skips that for plants only; buildings, paths
and terrain changes still clear marks. Both patches are applied in `Configure`, before the save is read.

## Beehives
A beehive can also be placed on a tree or crop (not a bush, which stays after picking). A preview-only patch on
`BlockObject.IsValid`/`IsAlmostValid` lets the preview stand on the plant; `BuildingPlacer.Place` then stores an order
instead of building. `BeehiveOrders` saves the orders, and places the construction
site through the game's own placer once `BlockValidator` says the tile is free.

## Similar mods
[Planting Override](https://steamcommunity.com/sharedfiles/filedetails/?id=3343029129) (Scavenger) does the same, including
beehives, but it targets Update 1.0. As of Dec 2026, comments report crashes on 1.1
(`MissingMethodException` from the beehive part) and no update. There is also a request for this feature on the
game's feature-upvote board (suggestion 218195), so it isn't in the base game.

## Files
- `PlantingAreaValidatorPatch.cs`: lets the planting tool mark tiles with other plants.
- `KeepMarksOnLoadPatch.cs`: keeps those marks when a save is loaded.
- `BeehiveGhosts.cs`: the waiting beehive shown as a construction site, its range and clicking it.
- `Pollination.cs`: which crops the bees have boosted (crop panel and outlines).
- `BeehiveOrders.cs`, `BeehivePatches.cs`: beehives ordered on a tree or crop.
- `Configurator.cs`: applies the patches before the save is read and removes them when the game is left.
- `Mod/`: manifest and thumbnail.
- `Workshop/description.txt`: Steam Workshop page text (BBCode).

Build with `..\build.ps1`, or `dotnet build -c Release -p:HarmonyDir="<folder with 0Harmony.dll>"`.

License: [CC0 1.0 Universal](../LICENSE) (public domain). Anyone may copy, change, re-upload or build on this mod for any purpose, without asking and without credit.
