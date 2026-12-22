# Changelog

## 1.2.0
- Double-click selects everything of that type in view (e.g. all dynamite on screen).
- A box over a road with rubble on it selects the road, not the piles. Shift + drag starting on a pile picks only piles.
- Building Blueprints together with UnPath: dragging a blueprint over paths no longer deletes them.
- Construction priority for a mixed selection (e.g. levees and a sluice on them) also works when finished buildings are among them; a box takes those along when they stand underneath. A changed setting is passed on alone, not together with all the others.
- Power shafts: Ctrl + click on several in a row keeps them visibly selected (the game's colour for the power network hid it), a click takes the one the mouse is on, and letting go of Ctrl a moment early no longer drops the selection.
- Plants marked for removal: with several selected, their priority can be set for all of them at once.
- A click on the ground under a planted tree or crop selects that field tile, so Ctrl+D takes the planting mark away while the plant still stands. Bushes and crops cover their tile: click the plant a second time instead (not so fast that it counts as a double-click).
- Shift + click selects everything from the last clicked building to this one, e.g. a whole stack of vertical power shafts.
- The panel of several workplaces of one type (e.g. two builders' huts) shows the workers of all of them.
- Longer drags: rows of dams, paths, power shafts etc. twice as long as before; platforms and levees up to 40 long and 200 tiles (the game: 10 x 10).
- Turn a building where it stands: open its panel and press the game's rotate key. Finished ones too; materials, stored goods, settings and name go along. Not for paths, district centers, linked buildings or when something stands on top.
- Move construction sites that got no material yet: set a key for it under Settings, Key bindings, Custom Tools (none by default).
- Buildings that aren't unlocked yet can be placed: they wait as blue blueprints. The game's duplicate key on one asks to unlock the building, and then the builders start.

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
