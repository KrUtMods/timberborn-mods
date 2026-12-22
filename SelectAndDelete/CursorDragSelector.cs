// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.AreaSelectionSystem;
using Timberborn.EntitySystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.CursorToolSystem;
using Timberborn.InputSystem;
using Timberborn.Planting;
using Timberborn.PlantingUI;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.TerrainQueryingSystem;
using Timberborn.ToolButtonSystem;
using Timberborn.ToolSystem;
using Timberborn.PathSystem;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SelectAndDelete;

/// <summary>
/// Box selection straight from the game's normal cursor: drag with the left mouse button on the map and the buildings
/// inside the box are selected. The selection lives on in cursor mode, without opening the tool's panel or the tool
/// group, and the delete key and the game's building keys act on it right away.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A plain click is left alone, so the game still opens the building panel as usual (and it drops the
/// selection). Only a drag across tiles becomes a selection box.</item>
/// <item>Ctrl + drag or Ctrl + click adds, Alt + drag or Alt + click removes, like in the tool. While Ctrl or Alt is
/// held, clicks don't open the building panel.</item>
/// <item>With no box selection, the delete key deletes the one building picked with a plain click (its panel is
/// open), the same way as a selection.</item>
/// <item>Esc drops the selection (only then; with nothing selected Esc does what the game normally does).</item>
/// <item>A box with buildings in it selects the buildings. A box with only trees and crops selects those instead;
/// then picking a planting tool (oak, carrot, ...) marks every selected tile for that plant (Replant Swap lets the old
/// plant grow on until it's cut or harvested). The planting tool stays open, so the marks are visible.</item>
/// <item>Entering any other tool drops the selection, except the Select &amp; Delete tool itself, which takes it
/// over.</item>
/// </list>
/// This hooks <see cref="CursorTool"/> with a Harmony prefix that is applied when a game loads and removed when it is
/// left.
/// </remarks>
sealed class CursorDragSelector(
    InputService inputService, EntitySelectionService entitySelectionService, EventBus eventBus, IBlockService blockService,
    PlantingService plantingService, PlantingAreaValidator plantingAreaValidator,
    TerrainPicker terrainPicker, CameraService cameraService, ToolButtonService toolButtonService, ToolService toolService,
    SelectableObjectRaycaster selectableObjectRaycaster,
    AreaBlockObjectPickerFactory areaBlockObjectPickerFactory,
    BlockObjectSelectionDrawerFactory blockObjectSelectionDrawerFactory, EntityRegistry entityRegistry,
    ILevelVisibilityService levelVisibilityService, SelectAndDeleteTool tool)
    : ILoadableSingleton, IUnloadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.CursorDrag";
  const string CancelKey = "Cancel";
  const string DuplicateObjectKey = "DuplicateObject";
  const string RotateClockwiseKey = "RotateClockwise";
  const string RotateCounterclockwiseKey = "RotateCounterclockwise";


  /// <summary>
  /// A box also takes what stands this many levels below the lowest and above the highest corner of the box. The game's
  /// picker alone only sees the level the drag started on, so on uneven ground half of the buildings were missed.
  /// </summary>
  const int ExtraLevels = 1;

  /// <summary>
  /// The game's picker calls it a box as soon as the mouse moves a single pixel (or the camera glides), so clicks became
  /// drags. A drag must move this far from where the button was pressed, in pixels on a 1080p screen...
  /// </summary>
  const float MinDragPixels = 10f;

  /// <summary>...and the button must have been held this long...</summary>
  const float MinDragSeconds = 0.15f;

  /// <summary>...unless the mouse moved so far that it can't be a click (a quick flick over a few buildings).</summary>
  const float QuickDragPixels = 40f;

  /// <summary>Two plain clicks on the same object within this time are a double-click.</summary>
  const float DoubleClickSeconds = 0.4f;

  static CursorDragSelector _instance;

  BlockObject _clickedOnce;
  float _clickedOnceTime;

  SelectAndDeleteTool Tool => tool;

  Harmony _harmony;
  AreaBlockObjectPicker _picker;
  BlockObjectSelectionDrawer _drawer;

  bool _dragging;
  Vector2 _pressPosition;
  float _pressTime;
  bool _pressCtrl;
  bool _pressAlt;

  /// <summary>The building or plant whose panel was open when the button was pressed (the game selects on the press).</summary>
  BlockObject _pressSelected;
  bool _addMode;
  bool _removeMode;
  BlockObject _hoverForType;
  List<Vector3Int> _dragFieldTiles;
  string _onlyType;

  /// <summary>The building last added with a click: Shift + click selects from here.</summary>
  BlockObject _lastClicked;

  /// <summary>Set while a Shift + click is going on: the building it selects from.</summary>
  BlockObject _rangeAnchor;

  public void Load() {
    _picker = areaBlockObjectPickerFactory.CreatePickingUpwards();
    _drawer = blockObjectSelectionDrawerFactory.Create(
        SelectAndDeleteTool.SelectionColor, SelectAndDeleteTool.FrameColor, SelectAndDeleteTool.FrameColor);
    _instance = this;
    eventBus.Register(this);
    if (!Harmony.HasAnyPatches(HarmonyId)) {
      _harmony = new Harmony(HarmonyId);
      _harmony.Patch(AccessTools.Method(typeof(CursorTool), nameof(CursorTool.ProcessInput)),
                     prefix: new HarmonyMethod(typeof(CursorDragSelector), nameof(CursorToolPrefix)));
      // The delete button / key in the building panel: remember the building so Ctrl+Z can rebuild it.
      var deleteBuilding = AccessTools.Method("Timberborn.BuildingsUI.DeleteBuildingFragment:DeleteBuilding");
      if (deleteBuilding != null) {
        _harmony.Patch(deleteBuilding,
                       prefix: new HarmonyMethod(typeof(CursorDragSelector), nameof(DeleteBuildingPrefix)));
      }
      // The game's demolish tool: remember what it deletes so Ctrl+Z can rebuild it.
      var toolType = AccessTools.TypeByName("Timberborn.BlockObjectTools.BlockObjectDeletionTool`1");
      var entityComponent = AccessTools.TypeByName("Timberborn.EntitySystem.EntityComponent");
      if (toolType != null && entityComponent != null) {
        var deleteObjects = AccessTools.Method(toolType.MakeGenericType(entityComponent), "DeleteBlockObjects");
        if (deleteObjects != null) {
          _harmony.Patch(deleteObjects,
                         prefix: new HarmonyMethod(typeof(CursorDragSelector), nameof(DeletionToolPrefix)));
        }
      }
      // Building Blueprints (optional, another mod): its "Demolish Blueprint Buildings" tool asks before deleting. Found
      // by name, so nothing happens when that mod isn't installed.
      var blueprintDemolish = AccessTools.TypeByName("BuildingBlueprints.Tools.DemolishBlueprintTool");
      var attemptDelete = blueprintDemolish != null ? AccessTools.Method(blueprintDemolish, "AttemptDelete") : null;
      if (attemptDelete != null) {
        _harmony.Patch(attemptDelete,
                       prefix: new HarmonyMethod(typeof(CursorDragSelector), nameof(BlueprintDemolishPrefix)));
        Debug.Log("[SelectAndDelete] Building Blueprints found: its demolish tool deletes without asking.");
      }
      // The building panel's buttons get their keys before the cursor tool. With the group panel open they'd change only
      // the one building whose panel it is, so they let the mod's mass actions take those keys.
      foreach (var typeName in new[] { "Timberborn.InputSystemUI.BindableToggle", "Timberborn.InputSystemUI.BindableButton" }) {
        var processInput = AccessTools.Method(AccessTools.TypeByName(typeName), "ProcessInput");
        if (processInput != null) {
          _harmony.Patch(processInput,
                         prefix: new HarmonyMethod(typeof(CursorDragSelector), nameof(PanelButtonPrefix)));
        }
      }
      // The camera keys also fire with Ctrl held, so Ctrl+D would also move the camera right (D). While the delete
      // key is held, the camera ignores its keys.
      foreach (var axisKey in new[] { "AxisKeyRight", "AxisKeyLeft", "AxisKeyUp", "AxisKeyDown" }) {
        var getter = AccessTools.PropertyGetter(AccessTools.TypeByName("Timberborn.CameraSystem.CameraMovementInput"), axisKey);
        if (getter != null) {
          _harmony.Patch(getter, postfix: new HarmonyMethod(typeof(CursorDragSelector), nameof(CameraAxisKeyPostfix)));
        }
      }
    }
    Debug.Log("[SelectAndDelete] Drag on the map to select buildings is enabled.");
  }

  public void Unload() {
    _harmony?.UnpatchAll(HarmonyId);
    _harmony = null;
    _instance = null;
  }

  /// <summary>Any tool other than the cursor or Select &amp; Delete drops the cursor-mode selection.</summary>
  [OnEvent]
  public void OnToolEntered(ToolEnteredEvent toolEnteredEvent) {
    if (toolEnteredEvent.Tool is CursorTool || toolEnteredEvent.Tool == tool) {
      return;
    }
    StopDrag();
    if (toolEnteredEvent.Tool is PlantingTool plantingTool) {
      MarkSelectedPlantsFor(plantingTool.PlantableSpec);
    }
    tool.ClearSelection();
  }

  /// <summary>Marks the tiles of the selected trees/crops for the new plant, where the game allows it.</summary>
  void MarkSelectedPlantsFor(PlantableSpec plantableSpec) {
    var plants = tool.SelectedPlants;
    var fieldTiles = tool.SelectedFieldTiles;
    if ((plants.Count == 0 && fieldTiles.Count == 0) || plantableSpec == null) {
      return;
    }
    var templateName = plantableSpec.TemplateName;
    var marked = 0;
    foreach (var coordinates in plants.Select(x => x.Coordinates).Concat(fieldTiles).Distinct()) {
      if (plantingAreaValidator.CanPlant(coordinates, templateName)) {
        plantingService.SetPlantingCoordinates(coordinates, templateName);
        marked++;
      }
    }
    Debug.Log($"[SelectAndDelete] Marked {marked} of {plants.Count} selected plants for {templateName}.");
  }

  static bool PanelButtonPrefix(string ____bindingKey, ref bool __result) {
    if (_instance == null || (!_instance.Tool.GroupLeader && _instance.Tool.SelectionCount == 0) || ____bindingKey == null
        || !SelectAndDeleteTool.MassActionKeys.Contains(____bindingKey)) {
      return true;
    }
    __result = false;
    return false;
  }

  static void CameraAxisKeyPostfix(ref bool __result) {
    if (__result && _instance != null && _instance.IsDeleteKeyHeld) {
      __result = false;
    }
  }

  void UnselectPanel() => entitySelectionService.Unselect();

  bool IsDeleteKeyHeld => inputService.IsKeyHeld(SelectAndDeleteTool.DeleteSelectionKeyId);

  /// <summary>
  /// The panel's delete button / Delete key. When the building is part of a selection of several, the whole selection
  /// goes, like with Ctrl+D. Otherwise only that building, remembered so Ctrl+Z can rebuild it.
  /// </summary>
  static bool DeleteBuildingPrefix(BlockObject ____selectedBlockObject) {
    if (_instance == null || !____selectedBlockObject) {
      return true;
    }
    if (!____selectedBlockObject.CanDelete()) {
      return true; // The game refuses it too (something on top).
    }
    if (_instance.Tool.DeleteSelectionContaining(____selectedBlockObject)) {
      _instance.UnselectPanel();
      return false;
    }
    _instance.Tool.RecordDeletion([____selectedBlockObject]);
    return true;
  }

  static void DeletionToolPrefix(List<BlockObject> ____temporaryBlockObjects) {
    if (_instance != null && ____temporaryBlockObjects != null) {
      _instance.Tool.RecordDeletion(____temporaryBlockObjects.Where(x => x).ToList());
    }
  }

  /// <summary>
  /// Building Blueprints' demolish tool: does what its "Yes" button does (DestroyEntities) without the dialog, and
  /// remembers the buildings so Ctrl+Z can rebuild them. On any surprise the mod's own code runs as usual.
  /// </summary>
  static bool BlueprintDemolishPrefix(object __instance, object __0) {
    try {
      var service = Traverse.Create(__instance).Field("<destructionService>P").GetValue();
      var destroy = service != null ? AccessTools.Method(service.GetType(), "DestroyEntities") : null;
      if (destroy == null || __0 == null) {
        return true;
      }
      if (_instance != null && Traverse.Create(__0).Property("BlockObjects").GetValue() is System.Collections.IEnumerable objects) {
        _instance.Tool.RecordDeletion(objects.OfType<BlockObject>().Where(x => x)
                                          .OrderByDescending(x => x.Transform.position.y).ToList());
      }
      destroy.Invoke(service, [__0]);
      return false;
    } catch (System.Exception e) {
      Debug.LogWarning($"[SelectAndDelete] Building Blueprints demolish without dialog failed, showing it instead: {e.Message}");
      return true;
    }
  }

  /// <summary>Runs before the cursor tool. Returning <c>false</c> skips it (the input is ours).</summary>
  static bool CursorToolPrefix(ref bool __result) {
    if (_instance == null || !_instance.ProcessInput()) {
      return true;
    }
    __result = true;
    return false;
  }

  /// <returns><c>true</c> if the input was consumed.</returns>
  /// <remarks>
  /// The game's area picker runs every frame, exactly as in the selection tools. Until <see cref="IsRealDrag"/> says
  /// otherwise a press is a click and the cursor tool gets the input as usual; after that it's a drag and the input is
  /// ours until the button is released.
  /// </remarks>
  bool ProcessInput() {
    if (inputService.MainMouseButtonDown) {
      _pressPosition = inputService.MousePosition;
      _pressTime = Time.unscaledTime;
      // The modifiers count from the press: letting go of Ctrl a moment before the button made it a plain click, which
      // drops the selection.
      _pressCtrl = IsCtrlHeld;
      _pressAlt = IsAltHeld;
      _pressSelected = entitySelectionService.IsAnythingSelected
          ? entitySelectionService.SelectedObject.GetComponent<BlockObject>() : null;
      _rangeAnchor = IsShiftHeld && !_pressCtrl && !_pressAlt && !inputService.MouseOverUI ? FindRangeAnchor() : null;
    }
    tool.DrawFieldTiles(_dragging ? _dragFieldTiles : null);
    if (!_dragging && tool.ProcessUndoKey()) {
      return true;
    }
    if (!_dragging && inputService.IsKeyDown(DuplicateObjectKey) && PickPlantingToolOfField()) {
      return true;
    }
    if (!_dragging && (ProcessRotateKeys() || ProcessMoveKey())) {
      return true;
    }
    if (!_dragging && tool.SelectionCount > 0) {
      if (inputService.IsKeyDown(CancelKey)) {
        var hadGroup = tool.GroupLeader;
        tool.ClearSelection();
        if (hadGroup) {
          entitySelectionService.Unselect();
        }
        return true;
      }
      if (tool.ProcessSelectionKeys()) {
        if (tool.HasNaturalSelected) {
          // Plants were marked for removal (or unmarked): they have a priority now (or not any more).
          UpdateGroupPanel();
        }
        return true;
      }
    }
    if (!_dragging && tool.SelectionCount == 0 && entitySelectionService.IsAnythingSelected) {
      // One building picked with a plain click: the delete key works on it too.
      var selected = entitySelectionService.SelectedObject;
      var blockObject = selected ? selected.GetComponent<BlockObject>() : null;
      if (blockObject && tool.ProcessDeleteSingle(blockObject)) {
        entitySelectionService.Unselect();
        return true;
      }
    }
    var wasDragging = _dragging;
    // With Ctrl/Alt held, mouse clicks on the map are ours (add/remove), so the game doesn't open a building panel. The
    // same goes for Shift + click when there is a building to select from.
    var modifierClick = (IsCtrlHeld || IsAltHeld || _pressCtrl || _pressAlt || _rangeAnchor) && !inputService.MouseOverUI
        && (inputService.MainMouseButtonDown || inputService.MainMouseButtonHeld || inputService.MainMouseButtonUp);
    // The game's box picker remembers a camera rotation that started before the mouse was pressed, and forgets it only
    // when it sees the rotate button released. Released while the picker wasn't running (another tool, a panel key), it
    // stayed stuck and no box could start any more. With no button held, nothing can be in progress: start clean.
    if (!_dragging && !inputService.MainMouseButtonHeld && !inputService.MainMouseButtonUp && !inputService.RotateButtonHeld) {
      _picker.Reset();
    }
    _picker.PickBlockObjects<BlockObject>(Preview, Action, StopDrag, CanPick);
    return wasDragging || _dragging || modifierClick;
  }

  /// <summary>The one building the keys for a single building act on: the only selected one, or the one whose panel is open.</summary>
  BlockObject SingleBuilding() {
    var blockObject = tool.OnlySelected;
    if (!blockObject && tool.SelectionCount == 0 && entitySelectionService.IsAnythingSelected) {
      blockObject = entitySelectionService.SelectedObject.GetComponent<BlockObject>();
    }
    return blockObject && tool.CanSelect(blockObject) ? blockObject : null;
  }

  /// <summary>The game's rotate keys turn the building whose panel is open, where it stands.</summary>
  bool ProcessRotateKeys() {
    var clockwise = inputService.IsKeyDown(RotateClockwiseKey);
    if (!clockwise && !inputService.IsKeyDown(RotateCounterclockwiseKey)) {
      return false;
    }
    var building = SingleBuilding();
    if (!building) {
      return false;
    }
    var turned = tool.TurnInPlace(building, clockwise);
    if (turned) {
      tool.ClearSelection();
      entitySelectionService.Select(turned);
    }
    return true;
  }

  /// <summary>The move key (unbound until the player picks one) picks up construction sites that got no material yet.</summary>
  bool ProcessMoveKey() {
    if (!tool.MoveKeyDown) {
      return false;
    }
    var building = SingleBuilding();
    if (!tool.StartMove(building ? [building] : [])) {
      return false;
    }
    entitySelectionService.Unselect();
    return true;
  }

  /// <summary>
  /// The game's "duplicate" key (C) on a field where nothing grows yet: picks the planting tool for that plant, as the key
  /// does on a plant that stands. The game itself only finds things that stand, so an empty field did nothing. The field
  /// under the mouse counts, otherwise selected field tiles of one plant.
  /// </summary>
  /// <returns><c>true</c> if a planting tool was picked.</returns>
  bool PickPlantingToolOfField() {
    var tile = HoveredEmptyField();
    var resource = tile.HasValue ? plantingService.GetResourceAt(tile.Value) : null;
    if (resource == null && tool.SelectionCount == tool.SelectedFieldTiles.Count) {
      var resources = tool.SelectedFieldTiles.Select(plantingService.GetResourceAt).Distinct().ToList();
      resource = resources.Count == 1 ? resources[0] : null;
    }
    if (resource == null) {
      return false;
    }
    var plantingTool = toolButtonService.ToolButtons.Where(x => x.ToolEnabled).Select(x => x.Tool).OfType<PlantingTool>()
        .FirstOrDefault(x => x.PlantableSpec.TemplateName == resource);
    if (plantingTool == null) {
      return false;
    }
    tool.ClearSelection();
    entitySelectionService.Unselect();
    toolService.SwitchTool(plantingTool);
    Debug.Log($"[SelectAndDelete] Duplicate key on an empty {resource} field: its planting tool is picked.");
    return true;
  }

  /// <summary>The field tile under the mouse (empty, or the ground under a plant), or null.</summary>
  List<Vector3Int> HoveredFieldPatch() {
    if (inputService.MouseOverUI) {
      return null;
    }
    var tile = HoveredField(tool.IsField);
    return tile.HasValue ? tool.FieldPatch(tile.Value) : null;
  }

  /// <summary>
  /// Empty field tiles in a box: taken along with plants, or alone, but not when the box picks buildings or only one
  /// type (Shift).
  /// </summary>
  List<Vector3Int> DragFieldTiles(List<BlockObject> targets, Vector3Int start, Vector3Int end) {
    var result = new List<Vector3Int>();
    if (_onlyType != null || targets.Any(x => !SelectAndDeleteTool.IsNatural(x) && x.GetComponent<PathSpec>() == null
                                                && !SelectAndDeleteTool.IsGoodPile(x))) {
      return result;
    }
    var size = blockService.Size;
    var minX = Mathf.Max(0, Mathf.Min(start.x, end.x));
    var maxX = Mathf.Min(size.x - 1, Mathf.Max(start.x, end.x));
    var minY = Mathf.Max(0, Mathf.Min(start.y, end.y));
    var maxY = Mathf.Min(size.y - 1, Mathf.Max(start.y, end.y));
    var minZ = Mathf.Max(0, Mathf.Min(start.z, end.z) - ExtraLevels);
    var maxZ = Mathf.Min(size.z - 1, Mathf.Max(start.z, end.z) + ExtraLevels + 1);
    for (var x = minX; x <= maxX; x++) {
      for (var y = minY; y <= maxY; y++) {
        for (var z = minZ; z <= maxZ; z++) {
          var tile = new Vector3Int(x, y, z);
          if (tool.IsEmptyField(tile)) {
            result.Add(tile);
          }
        }
      }
    }
    return result;
  }

  /// <summary>The marked, still empty planting tile under the mouse, if any.</summary>
  Vector3Int? HoveredEmptyField() => HoveredField(tool.IsEmptyField);

  Vector3Int? HoveredField(System.Func<Vector3Int, bool> isField) {
    var hit = terrainPicker.PickTerrainCoordinates(cameraService.ScreenPointToRayInGridSpace(inputService.MousePosition));
    if (!hit.HasValue) {
      return null;
    }
    var ground = hit.Value.Coordinates;
    // The mark sits on the tile above the ground voxel; check the hit tile too, in case the picker returns that one.
    foreach (var tile in new[] { ground + Vector3Int.forward, ground }) {
      if (isField(tile)) {
        return tile;
      }
    }
    return null;
  }

  /// <summary>Tells a drag from a click where the mouse slipped a little: it has to reach another tile, too.</summary>
  bool IsRealDrag(Vector3Int start, Vector3Int end) {
    if (start.x == end.x && start.y == end.y) {
      return false;
    }
    var scale = Mathf.Max(1f, Screen.height / 1080f);
    var distance = Vector2.Distance(inputService.MousePosition, _pressPosition) / scale;
    return distance >= QuickDragPixels
        || distance >= MinDragPixels && Time.unscaledTime - _pressTime >= MinDragSeconds;
  }

  void Preview(IEnumerable<BlockObject> blockObjects, Vector3Int start, Vector3Int end,
               bool selectionStarted, bool selectingArea) {
    if (!selectionStarted || !selectingArea) {
      // Just hovering (or pressed without moving yet): remember the building under the mouse for copy settings.
      tool.CursorHoverObject = blockObjects.FirstOrDefault(tool.CanSelect);
      _hoverForType = blockObjects.FirstOrDefault(CanPick);
      _drawer.StopDrawing();
      return;
    }
    if (!_dragging && !IsRealDrag(start, end)) {
      return; // Still a click. The object under the mouse stays the one that was pressed.
    }
    if (!_dragging) {
      // It's a drag, not a click: close the panel the press may have opened. Modifiers count from here on.
      _dragging = true;
      _addMode = IsCtrlHeld || _pressCtrl;
      _removeMode = IsAltHeld || _pressAlt;
      // Shift + drag: only the type of building (or plant) where the drag started.
      _onlyType = IsShiftHeld && _hoverForType ? SelectAndDeleteTool.TypeKey(_hoverForType) : null;
      entitySelectionService.Unselect();
    }
    var targets = DragTargets(blockObjects, start, end);
    _dragFieldTiles = DragFieldTiles(targets, start, end);
    _drawer.Draw(targets, start, end, true);
  }

  void Action(IEnumerable<BlockObject> blockObjects, Vector3Int start, Vector3Int end,
              bool selectionStarted, bool selectingArea) {
    var wasDragging = _dragging;
    StopDrag();
    if (!wasDragging || !selectingArea) {
      if (selectingArea) {
        // A click where the mouse slipped: the game's picker made it a box, but only what was pressed counts.
        blockObjects = _hoverForType ? [_hoverForType] : [];
      }
      var hitsObject = selectableObjectRaycaster.TryHitSelectableObjectIncludeTerrainStump(out var hit);
      var hitObject = hitsObject ? hit.GetComponent<BlockObject>() : null;
      if (hitObject && !CanPick(hitObject)) {
        hitObject = null;
      }
      if (_rangeAnchor) {
        var target = hitObject ? hitObject : Targets(blockObjects).FirstOrDefault();
        if (target && tool.CanSelect(target)) {
          SelectRange(_rangeAnchor, target);
        }
        return;
      }
      var ctrl = IsCtrlHeld || _pressCtrl;
      var alt = IsAltHeld || _pressAlt;
      if (ctrl || alt) {
        // Ctrl + click toggles the building, plant or field tile under the mouse: added if it isn't selected, taken
        // away if it is (like Ctrl + click in Windows). Alt + click only takes away.
        // What the mouse is on counts first, as for the game's own click: the box picker goes by tiles, and next to thin
        // things like power shafts it found the neighbour, which was selected already and got taken away.
        var clicked = hitObject ? [hitObject] : Targets(blockObjects).Take(1).ToList();
        var field = !hitsObject && clicked.All(SelectAndDeleteTool.IsPlant) ? HoveredFieldPatch() : null;
        if (field != null) {
          clicked.Clear(); // The ground under a plant, not the plant.
        }
        if (ctrl && tool.SelectionCount == 0 && entitySelectionService.IsAnythingSelected) {
          // A building picked with a plain click first (its panel is open) joins the selection too.
          var picked = entitySelectionService.SelectedObject.GetComponent<BlockObject>();
          if (picked && CanPick(picked)) {
            tool.ApplyDrag([picked], add: true, remove: false);
            clicked.Remove(picked);
          }
        }
        var remove = alt && !ctrl
            || clicked.Count > 0 && tool.IsSelected(clicked[0])
            || clicked.Count == 0 && field is { Count: > 0 } && field.All(tool.IsFieldSelected);
        tool.ApplyDrag(clicked, add: !remove, remove: remove, field);
        if (!remove && clicked.Count > 0) {
          _lastClicked = clicked[0];
        }
        UpdateGroupPanel();
        return;
      }
      // A plain click: the game handles it (opens the building panel). It also ends a mass selection. On an empty
      // field (marked, nothing growing yet), or on the ground under a planted tree, it selects that field instead.
      tool.ClearSelection();
      var doubleClick = hitObject && hitObject == _clickedOnce
          && Time.unscaledTime - _clickedOnceTime <= DoubleClickSeconds;
      _clickedOnce = doubleClick ? null : hitObject;
      _clickedOnceTime = Time.unscaledTime;
      if (doubleClick) {
        SelectAllInView(hitObject);
        return;
      }
      if (!hitsObject && blockObjects.All(SelectAndDeleteTool.IsPlant)) {
        var patch = HoveredFieldPatch();
        if (patch != null) {
          tool.ApplyDrag([], add: false, remove: false, patch);
        }
      } else if (SelectAndDeleteTool.IsPlant(hitObject) && hitObject == _pressSelected
                 && tool.IsField(hitObject.Coordinates)) {
        // Bushes and crops cover their whole tile, so the ground under them can't be hit: a second click on the plant
        // whose panel is open goes through to the planting mark underneath.
        entitySelectionService.Unselect();
        tool.ApplyDrag([], add: false, remove: false, tool.FieldPatch(hitObject.Coordinates));
      }
      return;
    }
    var dragTargets = DragTargets(blockObjects, start, end);
    tool.ApplyDrag(dragTargets, _addMode, _removeMode, DragFieldTiles(dragTargets, start, end));
    UpdateGroupPanel();
  }

  /// <summary>What Shift + click selects from: the last clicked building of the selection, or the one whose panel is open.</summary>
  BlockObject FindRangeAnchor() {
    if (_lastClicked && tool.IsSelected(_lastClicked)) {
      return _lastClicked;
    }
    var selected = entitySelectionService.SelectedObject;
    var blockObject = selected ? selected.GetComponent<BlockObject>() : null;
    return blockObject && tool.CanSelect(blockObject) ? blockObject : null;
  }

  /// <summary>
  /// Shift + click: adds everything from one building to the other, on all levels between them, e.g. a whole stack of
  /// vertical power shafts. If both are of the same type only that type, otherwise all buildings except paths.
  /// </summary>
  void SelectRange(BlockObject from, BlockObject to) {
    var type = SelectAndDeleteTool.TypeKey(from);
    var sameType = SelectAndDeleteTool.TypeKey(to) == type;
    var cells = from.PositionedBlocks.GetOccupiedBlocks().Concat(to.PositionedBlocks.GetOccupiedBlocks())
        .Select(x => x.Coordinates).ToList();
    var min = cells.Aggregate(Vector3Int.Min);
    var max = cells.Aggregate(Vector3Int.Max);
    var result = new HashSet<BlockObject> { from, to };
    for (var x = min.x; x <= max.x; x++) {
      for (var y = min.y; y <= max.y; y++) {
        for (var z = min.z; z <= max.z; z++) {
          foreach (var blockObject in blockService.GetObjectsAt(new Vector3Int(x, y, z))) {
            if (blockObject && tool.CanSelect(blockObject)
                && (sameType ? SelectAndDeleteTool.TypeKey(blockObject) == type : blockObject.GetComponent<PathSpec>() == null)) {
              result.Add(blockObject);
            }
          }
        }
      }
    }
    tool.ApplyDrag(result, add: true, remove: false);
    _lastClicked = from;
    UpdateGroupPanel();
  }

  /// <summary>
  /// Double-click: selects everything of the clicked object's type that the camera shows (on screen, and not hidden by
  /// the level slider).
  /// </summary>
  void SelectAllInView(BlockObject clicked) {
    var camera = cameraService.Transform.GetComponentInChildren<Camera>();
    if (!camera) {
      return;
    }
    var type = SelectAndDeleteTool.TypeKey(clicked);
    var result = new List<BlockObject> { clicked };
    foreach (var entity in entityRegistry.Entities) {
      var blockObject = entity.GetComponent<BlockObject>();
      if (!blockObject || blockObject == clicked || !CanPick(blockObject) || SelectAndDeleteTool.TypeKey(blockObject) != type
          || !levelVisibilityService.BlockIsVisible(blockObject.Coordinates)) {
        continue;
      }
      var point = camera.WorldToViewportPoint(blockObject.Transform.position);
      if (point.z > 0 && point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1) {
        result.Add(blockObject);
      }
    }
    entitySelectionService.Unselect();
    tool.ApplyDrag(result, add: true, remove: false);
    _lastClicked = clicked;
    UpdateGroupPanel();
    if (!tool.GroupLeader && result.Count == 1) {
      entitySelectionService.Select(clicked); // Nothing else like it in view: just the normal panel.
    }
  }

  /// <summary>
  /// Two or more buildings of one type selected: open the panel of one of them for the whole group (see
  /// <c>GroupPanel.cs</c>). Otherwise close a group panel that was open.
  /// </summary>
  void UpdateGroupPanel() {
    var leader = tool.PickGroupLeader();
    if (leader) {
      if (leader != tool.GroupLeader || tool.GroupMixChanged) {
        entitySelectionService.Select(leader);
        tool.StartGroup(leader);
        Debug.Log($"[SelectAndDelete] Group panel opened for {tool.DescribeSelectionTypes()}.");
      }
      return;
    }
    if (tool.GroupLeader) {
      tool.StopGroup();
      entitySelectionService.Unselect();
    } else if (tool.SelectionCount > 0 && entitySelectionService.IsAnythingSelected) {
      // Mixed types (e.g. a plain click on one, Ctrl + click on another): close the panel that is still open, or its
      // buttons would take the keys (P etc.) for that one building only.
      entitySelectionService.Unselect();
    }
  }

  /// <summary>The picked objects plus those in the same box on nearby levels (see <see cref="ExtraLevels"/>).</summary>
  /// <remarks>
  /// A normal box takes everything underneath too, down to the ground, so a whole stack can be copied. With Shift it doesn't: a tile where
  /// something was picked already adds nothing, and a drag that starts on something stacked on a building (the upper row
  /// of a levee) stays on its level.
  /// <para>
  /// The box reaches up to the highest level something was picked on. The end of a dam often stands on a ledge, where
  /// the level the drag started on is inside the rock: the game's picker finds nothing there to stack upwards from.
  /// </para>
  /// </remarks>
  IEnumerable<BlockObject> WithOtherLevels(IEnumerable<BlockObject> picked, Vector3Int start, Vector3Int end) {
    var result = new HashSet<BlockObject>(picked);
    var pickedTiles = new HashSet<Vector2Int>();
    if (_onlyType != null) {
      if (blockService.GetObjectsAt(start + Vector3Int.back).Any(x => x && tool.CanSelect(x) && !result.Contains(x))) {
        return result;
      }
      pickedTiles.UnionWith(
          result.SelectMany(x => x.PositionedBlocks.GetOccupiedBlocks()).Select(x => (Vector2Int) x.Coordinates));
    }
    var size = blockService.Size;
    var minX = Mathf.Max(0, Mathf.Min(start.x, end.x));
    var maxX = Mathf.Min(size.x - 1, Mathf.Max(start.x, end.x));
    var minY = Mathf.Max(0, Mathf.Min(start.y, end.y));
    var maxY = Mathf.Min(size.y - 1, Mathf.Max(start.y, end.y));
    var minZ = Mathf.Max(0, Mathf.Min(start.z, end.z) - ExtraLevels);
    var topPicked = result.Select(x => x.CoordinatesAtBaseZ.z).DefaultIfEmpty(0).Max();
    var maxZ = Mathf.Min(size.z - 1, Mathf.Max(Mathf.Max(start.z, end.z) + ExtraLevels, topPicked));
    for (var x = minX; x <= maxX; x++) {
      for (var y = minY; y <= maxY; y++) {
        if (pickedTiles.Contains(new Vector2Int(x, y))) {
          continue;
        }
        for (var z = minZ; z <= maxZ; z++) {
          foreach (var blockObject in blockService.GetObjectsAt(new Vector3Int(x, y, z))) {
            if (blockObject && CanPick(blockObject)) {
              result.Add(blockObject);
            }
          }
        }
      }
    }
    AddStacked(result);
    if (_onlyType == null) {
      AddSupports(result);
    }
    return result;
  }

  /// <summary>Adds what stands on the given objects, as the game's picker does for the level the drag started on.</summary>
  void AddStacked(HashSet<BlockObject> blockObjects) {
    var queue = new Queue<BlockObject>(blockObjects);
    while (queue.Count > 0) {
      foreach (var block in queue.Dequeue().PositionedBlocks.GetOccupiedBlocks()) {
        if (!block.Stackable.IsStackable()) {
          continue;
        }
        var above = block.Coordinates + Vector3Int.forward;
        foreach (var stacked in blockService.GetObjectsAt(above)) {
          if (stacked && CanPick(stacked) && stacked.PositionedBlocks.GetBlock(above).IsFoundationBlock
              && blockObjects.Add(stacked)) {
            queue.Enqueue(stacked);
          }
        }
      }
    }
  }

  /// <summary>Adds the buildings the given ones stand on, and what those stand on, down to the ground.</summary>
  void AddSupports(HashSet<BlockObject> blockObjects) {
    var queue = new Queue<BlockObject>(blockObjects);
    while (queue.Count > 0) {
      foreach (var block in queue.Dequeue().PositionedBlocks.GetOccupiedBlocks()) {
        if (!block.IsFoundationBlock) {
          continue;
        }
        var below = block.Coordinates + Vector3Int.back;
        foreach (var support in blockService.GetObjectsAt(below)) {
          if (support && tool.CanSelect(support) && support.PositionedBlocks.GetBlock(below).Stackable.IsStackable()
              && blockObjects.Add(support)) {
            queue.Enqueue(support);
          }
        }
      }
    }
  }

  bool CanPick(BlockObject blockObject) =>
      tool.CanSelect(blockObject) || SelectAndDeleteTool.IsNatural(blockObject) || SelectAndDeleteTool.IsGoodPile(blockObject);

  /// <summary>
  /// What a box picks: buildings win (paths come along with them, except when the box has buildings still to be built). Without buildings, paths win over piles of goods on
  /// the ground; without paths the piles win (rubble, to set their pick-up priority). Then trees, stumps and crops;
  /// paths are ignored there, so a path through a forest doesn't get in the way. Only paths: the paths.
  /// </summary>
  List<BlockObject> Targets(IEnumerable<BlockObject> blockObjects) {
    var all = blockObjects.ToList();
    var buildings = all.Where(tool.CanSelect).ToList();
    if (buildings.Any(x => x.GetComponent<PathSpec>() == null)) {
      // Buildings still to be built in the box: leave the paths out, so the selection is only construction sites and
      // their construction priority can be set for all of them at once in the group panel.
      if (buildings.Any(x => x.GetComponent<PathSpec>() == null && !x.IsFinished)) {
        return buildings.Where(x => x.GetComponent<PathSpec>() == null).ToList();
      }
      return buildings;
    }
    var piles = all.Where(SelectAndDeleteTool.IsGoodPile).ToList();
    if (piles.Count > 0) {
      // A path wins over rubble: piles often lie right on the road, which was then hard to get at. Only piles:
      // Shift + drag starting on one.
      return buildings.Count > 0 ? buildings : piles;
    }
    var plants = all.Where(SelectAndDeleteTool.IsNatural).ToList();
    return plants.Count > 0 ? plants : buildings;
  }

  void StopDrag() {
    _drawer.StopDrawing();
    _dragFieldTiles = null;
    _dragging = false;
  }

  /// <summary>What a box picks, limited to one type while Shift + dragging.</summary>
  List<BlockObject> DragTargets(IEnumerable<BlockObject> blockObjects, Vector3Int start, Vector3Int end) {
    var all = WithOtherLevels(blockObjects, start, end);
    if (_onlyType == null) {
      return Targets(all);
    }
    return all.Where(x => CanPick(x) && SelectAndDeleteTool.TypeKey(x) == _onlyType).ToList();
  }

  static bool IsShiftHeld => Keyboard.current?.shiftKey.isPressed == true;

  static bool IsCtrlHeld => Keyboard.current?.ctrlKey.isPressed == true;
  static bool IsAltHeld => Keyboard.current?.altKey.isPressed == true;
}
