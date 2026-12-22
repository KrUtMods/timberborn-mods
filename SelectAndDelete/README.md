# Select & Delete (Timberborn mod)

Box-select buildings, then act on all of them at once: tear down (Ctrl+D, no confirmation dialog), pause (P), or set them up from one group panel. Add-on for **Custom Tools** by IgorZ.

| Input | Action |
|---|---|
| Drag on the map in normal cursor mode | Select the buildings in the box; no panel opens, keys work right away. Ctrl/Alt + drag or click add/remove, Esc or a plain click drops it |
| Drag over only trees/crops, then pick a planting tool | Marks every selected tile for that plant (needs Replant Swap for occupied tiles) |
| Drag / click | Select buildings (replaces the selection) |
| Ctrl + drag / click | Add to the selection |
| Alt + drag / click | Remove from the selection |
| Shift + drag | Only buildings of the type under the cursor; on the map also without what's underneath (upper row of a levee) |
| **Ctrl+D** or Ctrl+Delete | Delete everything selected, right away (no confirmation dialog). With no selection: delete the building/path picked with a plain click. Also tree stumps (`Cuttable` whose `Yielder.IsYieldRemoved`); living plants are marked for demolition via `Demolishable.Mark/Unmark` (toggle, undoable). The panel's delete button / Delete key delete the whole selection when the building is in it |
| Game's building keys | P pause, V copy settings (hover the source), plus priority/workers/hauling keys if the player bound them, for the whole selection. The mod ships no overrides of game key bindings (that duplicates them and crashes the game) |
| Ctrl+Z (game's undo key) | Own undo stack (30 steps): mass actions, group panel changes, deletions by Ctrl+D, the panel's delete button and the game's demolish tool (`DeletionUndo.cs`: the game's dropped goods are followed via `BuildingGoodsRecoveryService`/`RecoveredGoodStackSpawner`; pile untouched → `ConstructionFactory.CreateAsFinished`, goods taken back, settings via the components' `IDuplicable.DuplicateFrom` on the old components; otherwise `CreateAsUnfinished`). Not for copied settings |
| Esc | Leave the tool (clears the selection) |
| 2+ buildings of one type selected (cursor mode) | Group panel: the normal panel of one of them opens; workers, priorities, pause, hauling and floodgate height follow it every frame (one undo step per change), the other settings are copied with the game's duplicator after each click in the panel (`GroupPanel.cs`, `GroupPanelUpdater.cs`) |

Mod id: `Timberborn.KrUt.SelectAndDelete` · Requires Harmony, Moddable Tool Groups, Custom Tools.

## Files
- `SelectAndDeleteTool.cs`: the tool (extends Custom Tools' `AbstractLockingTool`): selection and deletion.
- `SelectionActions.cs`: the mass actions, driven by the game's own key binding ids, plus a small undo stack of exactly the settings each action changed.
- `CursorDragSelector.cs`: drag-to-select in the game's normal cursor mode (Harmony prefix on `CursorTool.ProcessInput`,
  applied on game load and removed on leave). Clicks pass through; a drag across tiles becomes a selection box (with a minimum distance and time, `IsRealDrag`).
- `GroupPanel.cs`, `GroupPanelUpdater.cs`: the group panel (leader's panel open, values synced to the rest).
- `FieldSelection.cs`: planting marks as selectable tiles.
- `TurnAndMove.cs`: turning a building where it stands and moving construction sites without material.
- `LockedBlueprints.cs`: placing locked buildings as waiting sites until unlocked.
- `LongerDrag.cs`: longer drags when placing rows and areas.
- `GroupWorkers.cs`: the workers of all selected workplaces in the group panel.
- `SkipDeleteConfirmation.cs`: Harmony patch on `DialogBoxShower.Builder` that runs the confirm action of delete prompts directly. Building Blueprints' demolish tool uses its own dialog; `CursorDragSelector` patches `DemolishBlueprintTool.AttemptDelete` by name (skipped when that mod is absent).
- `Configurator.cs`: registers the tool and the services with the game.
- `Mod/`: everything that ships in the mod folder: manifest, blueprints (tool, key bindings), texts, icon, thumbnail.
- `Workshop/description.txt`: Steam Workshop page text (BBCode).

Build with `..\build.ps1`, or `dotnet build -c Release -p:CustomToolsDir="<folder with CustomTools.dll>" -p:HarmonyDir="<folder with 0Harmony.dll>"`.

License: [CC0 1.0 Universal](../LICENSE) (public domain). Anyone may copy, change, re-upload or build on this mod for any purpose, without asking and without credit.
