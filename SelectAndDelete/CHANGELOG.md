# Changelog

## 1.1.1
- Clicking a single building is easier: a small slip of the mouse while clicking no longer starts a selection box. A box starts once the mouse has clearly moved to another tile with the button held (a quick, longer drag still starts it at once).
- Shift + drag (only the type where you start) no longer takes what's underneath: Shift + drag along the upper row of a levee selects just that row.
- A normal box takes everything the selected buildings stand on, down to the ground, so whole stacks can be copied. Before, it only reached one level down, so how much of a tall levee you got depended on where you started.
- A box over a dam whose end stands on a ledge or cliff edge also takes the top levees there.

## 1.1.0
- Copy: a copied building whose spot was taken in the meantime is skipped. Before, it could appear finished without being paid for.
- Fix for Building Blueprints: dragging a blueprint over paths no longer deletes them.
- A box over buildings still to be built leaves the paths out, so their construction priority can be set together.
- Selecting things still to be built of different types (e.g. platforms and the buildings on them) opens the panel of one of them; its construction priority is set for all of them.
- Copy a group: with a selection, the game's duplicate key (B by default, follows your key settings) picks up all selected buildings as they stand to each other. The group follows the mouse as a preview (red where it can't be built); a click puts construction sites for all of them, lowest first (platforms before what stands on them), with the originals' settings. The rotate keys turn the whole group; the tool stays open for more copies, Esc leaves it. One click is one step in the game's own undo.
- Piles of goods on the ground (rubble after demolishing) can be box-selected, and their pick-up priority set for all of them at once in the group panel.

## 1.0.0
First release.
- Drag a box on the map in normal cursor mode to select buildings; no panel opens. Ctrl + drag adds, Ctrl + click adds or (on a selected one) removes, Alt + drag removes, Shift + drag picks only the type where the drag starts, Esc or a plain click drops the selection. Also available as a tool in the Custom Tools group (with Shift + drag for one building type).
- Group panel: select 2+ buildings of the same type and the panel of one of them opens; changes made there apply to all of them.
- Ctrl+D (or Ctrl+Delete) deletes the selection, or the single building/path whose panel is open. Tree stumps (cut trees whose log is gone) can be deleted the same way. Living trees, saplings, bushes and crops are marked for demolition instead (Ctrl+D again unmarks them); logs are left alone.
- The building panel's delete button and the game's Delete key delete the whole selection when that building is part of one, the same as Ctrl+D.
- No delete confirmation dialog anywhere in the game (demolish tools, building panel delete button/key, goods piles), nor in Building Blueprints' demolish tool if that mod is installed (Ctrl+Z rebuilds those buildings too).
- The game's building keys act on the whole selection: P pause, V copy settings, and the priority, workers and hauling keys if the player has bound them. The mod changes none of the game's key bindings.
- Ctrl+Z undoes the last action on the selection, group panel changes, and deletions (also after the game's demolish tool and the panel's delete button): a building comes back finished with its settings and stored goods while its pile of returned materials is untouched, otherwise as a construction site. Own undo stack, since the game has no undo during play.
- Fields where nothing grows yet can be selected (a click takes one field tile, Ctrl + click, or a box over crops) and Ctrl+D or Delete turns them back into plain ground; Ctrl+Z marks them again. Picking a planting tool gives them the new crop. The duplicate key (C) on an empty field picks its planting tool.
- Thorns, canal blockages, natural dams and relics (anything builders demolish that isn't a building) can be selected like plants and marked for demolition with Ctrl+D.
- A box with trees/crops and no buildings selects them (paths in the box are skipped); picking a planting tool then marks all of them for the new plant.
