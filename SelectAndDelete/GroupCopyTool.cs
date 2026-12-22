// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.Coordinates;
using Timberborn.CoreUI;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.InputSystem;
using Timberborn.Localization;
using Timberborn.TerrainQueryingSystem;
using Timberborn.ToolSystem;
using Timberborn.ToolSystemUI;
using Timberborn.UISound;
using Timberborn.UndoSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Copies a group of buildings: the game's "duplicate" key with a selection picks up every selected building, keeping
/// how they stand to each other. The group follows the mouse as a preview; a click puts construction sites for all of
/// them, with the settings of the originals (like the game's own duplicate). The rotate keys turn the whole group.
/// </summary>
/// <remarks>
/// Each building is placed exactly as the game's own building tool places it (its placer, its preview and validation),
/// the lowest ones first, so a platform is there before what stands on it. The tool stays open for more copies; ESC or
/// right-click leaves it. One click is one undo step in the game's own undo.
/// </remarks>
sealed class GroupCopyTool(
    InputService inputService, ToolService toolService, PreviewFactory previewFactory, PreviewShower previewShower,
    BlockObjectValidationService validationService, BlockObjectPlacerService placerService, IUndoRegistry undoRegistry,
    TerrainPicker terrainPicker, CameraService cameraService, UISoundController soundController, ILoc loc,
    EntityRegistry entityRegistry, EntityService entityService)
    : ITool, IInputProcessor, IToolDescriptor {

  const string RotateClockwiseKey = "RotateClockwise";
  const string RotateCounterclockwiseKey = "RotateCounterclockwise";
  const string PlacedSound = "UI.BlockObjectPlaced";
  const string TitleLocKey = "SelectAndDelete.Copy.Title";
  const string HintLocKey = "SelectAndDelete.Copy.Hint";
  const string MoveTitleLocKey = "SelectAndDelete.Move.Title";
  const string MoveHintLocKey = "SelectAndDelete.Move.Hint";

  sealed class Item {
    public BlockObject Source;
    public BlockObjectSpec Spec;
    public IBlockObjectPlacer Placer;
    public Placement Relative;
    public Preview Preview;
    public bool InServices;
    public bool Valid;
    public Placement Current;
  }

  readonly List<Item> _items = [];
  Vector3Int? _lastBase;
  bool _active;

  /// <summary>Set when the group is moved, not copied: one click, and the originals go away.</summary>
  Func<BlockObject, bool> _canMove;

  /// <summary>Can these objects be copied? True if at least one of them is a building the game can place.</summary>
  public bool CanCopy(IEnumerable<BlockObject> objects) => objects.Any(x => PlacerFor(x) != null);

  /// <summary>Picks up the buildings among <paramref name="objects"/> and opens the tool with them.</summary>
  /// <returns><c>false</c> if there was nothing to copy.</returns>
  /// <param name="canMove">
  /// Moves the group instead of copying it. Asked again for each building right before it is moved, since the beavers may
  /// have brought materials in the meantime.
  /// </param>
  public bool Start(IEnumerable<BlockObject> objects, Func<BlockObject, bool> canMove = null) {
    var sources = objects.Where(x => PlacerFor(x) != null).ToList();
    if (sources.Count == 0) {
      return false;
    }
    if (_active) {
      toolService.SwitchToDefaultTool();
    }
    ClearItems();
    foreach (var source in sources) {
      var placeable = source.GetComponent<PlaceableBlockObjectSpec>();
      Preview preview;
      try {
        preview = previewFactory.Create(placeable);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Copy: no preview for {source.Name}: {e.Message}");
        continue;
      }
      _items.Add(new Item {
          Source = source,
          Spec = source.GetComponent<BlockObjectSpec>(),
          Placer = PlacerFor(source),
          Relative = source.Placement,
          Preview = preview,
      });
    }
    if (_items.Count == 0) {
      return false;
    }
    Normalize();
    toolService.SwitchTool(this);
    _canMove = canMove;
    Debug.Log($"[SelectAndDelete] {(_canMove != null ? "Move" : "Copy")}: {_items.Count} buildings picked up.");
    return true;
  }

  #region ITool

  public void Enter() {
    _active = true;
    _lastBase = null;
    inputService.AddInputProcessor(this);
  }

  public void Exit() {
    _active = false;
    inputService.RemoveInputProcessor(this);
    ClearItems();
  }

  public ToolDescription DescribeTool() =>
      new ToolDescription.Builder(loc.T(_canMove != null ? MoveTitleLocKey : TitleLocKey, _items.Count))
          .AddSection(loc.T(_canMove != null ? MoveHintLocKey : HintLocKey)).Build();

  /// <summary>Whether the game would let a building be built there now, checked with a preview like when placing.</summary>
  internal bool IsPlacementValid(BlockObjectSpec spec, PlaceableBlockObjectSpec placeable, Placement placement) {
    var item = new Item { Spec = spec, Current = placement, Preview = previewFactory.Create(placeable) };
    try {
      return StillValid(item);
    } finally {
      previewShower.HidePreviews([item.Preview]);
      UnityEngine.Object.Destroy(item.Preview.GameObject);
    }
  }

  internal void PlayCantDoSound() => soundController.PlayCantDoSound();
  internal void PlayPlacedSound() => soundController.PlaySound(PlacedSound);

  #endregion

  /// <inheritdoc/>
  public bool ProcessInput() {
    if (_items.Count == 0) {
      toolService.SwitchToDefaultTool();
      return true;
    }
    if (inputService.IsKeyDown(RotateClockwiseKey)) {
      Rotate(true);
    } else if (inputService.IsKeyDown(RotateCounterclockwiseKey)) {
      Rotate(false);
    }
    if (inputService.MouseOverUI) {
      return false;
    }
    var baseTile = HoveredBase();
    if (baseTile.HasValue && baseTile != _lastBase) {
      ShowAt(baseTile.Value);
    }
    if (inputService.MainMouseButtonDown && _lastBase.HasValue) {
      Place();
      return true;
    }
    return false;
  }

  #region Implementation

  IBlockObjectPlacer PlacerFor(BlockObject blockObject) {
    if (!blockObject || blockObject.GetComponent<PlaceableBlockObjectSpec>() == null) {
      return null;
    }
    var spec = blockObject.GetComponent<BlockObjectSpec>();
    var placer = spec != null ? placerService.GetMatchingPlacer(spec) : null;
    return placer is null or DefaultBlockObjectPlacer ? null : placer;
  }

  /// <summary>The tile the group's lowest corner goes to, so the group is centred on the mouse.</summary>
  Vector3Int? HoveredBase() {
    var ray = cameraService.ScreenPointToRayInGridSpace(inputService.MousePosition);
    var hit = terrainPicker.PickTerrainCoordinates(ray);
    if (!hit.HasValue) {
      return null;
    }
    var level = hit.Value.Coordinates.z + 1;
    var onLevel = terrainPicker.FindCoordinatesOnLevelInMap(ray, level);
    var tile = onLevel.HasValue ? onLevel.Value.Coordinates : hit.Value.Coordinates;
    var size = Size();
    return new Vector3Int(tile.x - (size.x - 1) / 2, tile.y - (size.y - 1) / 2, level);
  }

  IEnumerable<Vector3Int> Cells(Item item, Placement placement) =>
      item.Spec.GetBlocks(placement).Select(x => x.Coordinates);

  /// <summary>Moves the group so its lowest, front-left block is at (0, 0, 0).</summary>
  void Normalize() {
    var all = _items.SelectMany(x => Cells(x, x.Relative)).ToList();
    var min = new Vector3Int(all.Min(c => c.x), all.Min(c => c.y), all.Min(c => c.z));
    foreach (var item in _items) {
      var r = item.Relative;
      item.Relative = new Placement(r.Coordinates - min, r.Orientation, r.FlipMode);
    }
    _lastBase = null;
  }

  Vector3Int Size() {
    var all = _items.SelectMany(x => Cells(x, x.Relative)).ToList();
    return new Vector3Int(all.Max(c => c.x) + 1, all.Max(c => c.y) + 1, all.Max(c => c.z) + 1);
  }

  /// <summary>
  /// Turns the whole group a quarter turn. Each building turns the same way as the game's rotate key turns it, and moves
  /// so that its blocks end up where the turned group has them.
  /// </summary>
  void Rotate(bool clockwise) {
    var turn = clockwise ? Orientation.Cw90 : Orientation.Cw270;
    foreach (var item in _items) {
      var r = item.Relative;
      var anchor = Cells(item, r).First();
      var turnedAnchor = OrientationExtensions.Transform(turn, anchor);
      var orientation = clockwise ? r.Orientation.RotateClockwise() : r.Orientation.RotateCounterclockwise();
      var turned = new Placement(r.Coordinates, orientation, r.FlipMode);
      var offset = turnedAnchor - Cells(item, turned).First();
      item.Relative = new Placement(r.Coordinates + offset, orientation, r.FlipMode);
    }
    Normalize();
  }

  void ShowAt(Vector3Int baseTile) {
    _lastBase = baseTile;
    RemoveFromServices();
    var ordered = _items.OrderBy(x => x.Relative.Coordinates.z).ToList();
    foreach (var item in ordered) {
      var r = item.Relative;
      item.Current = new Placement(baseTile + r.Coordinates, r.Orientation, r.FlipMode);
      item.Preview.Reposition(item.Current);
    }
    foreach (var item in ordered) {
      if (item.Preview.BlockObject.IsAlmostValid()) {
        item.Preview.AddToPreviewServices();
        item.InServices = true;
      }
    }
    foreach (var item in ordered) {
      item.Valid = item.InServices && validationService.IsValid(item.Preview.BlockObject);
    }
    previewShower.UnhighlightAllPreviews();
    var valid = ordered.Where(x => x.Valid).Select(x => x.Preview).ToList();
    var invalid = ordered.Where(x => !x.Valid).Select(x => x.Preview).ToList();
    if (valid.Count > 0) {
      previewShower.ShowBuildablePreviews(valid, out _);
    }
    if (invalid.Count > 0) {
      previewShower.ShowUnbuildablePreviews(invalid);
    }
  }

  void Place() {
    var toPlace = _items.Where(x => x.Valid).OrderBy(x => x.Current.Coordinates.z).ToList();
    if (toPlace.Count == 0
        || _canMove != null && (toPlace.Count < _items.Count || !_items.All(x => x.Source && _canMove(x.Source)))) {
      soundController.PlayCantDoSound();
      return;
    }
    RemoveFromServices();
    var placed = 0;
    var moved = new List<BlockObject>();
    foreach (var item in toPlace) {
      // Check again right before placing: what was placed just before (or anything else since the preview was drawn)
      // can make the spot invalid. The game creates the building before it checks the spot, and a failed check left
      // a finished building on the map that nobody paid for.
      if (!StillValid(item)) {
        Debug.LogWarning($"[SelectAndDelete] Copy: {item.Spec.Blueprint?.Name} not placed: its spot is no longer free.");
        continue;
      }
      try {
        var builder = new EntitySetup.Builder(item.Spec.Blueprint);
        if (item.Source) {
          builder.AddInitComponent(new DuplicationInit(item.Source));
        }
        item.Placer.Place(builder, item.Current);
        placed++;
        moved.Add(item.Source);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Copy: placing {item.Spec.Blueprint?.Name} failed: {e.Message}");
        RemoveHalfPlaced(item);
      }
    }
    if (_canMove != null) {
      foreach (var source in moved.Where(x => x).OrderByDescending(x => x.Coordinates.z)) {
        entityService.Delete(source);
      }
    }
    undoRegistry.CommitStack();
    soundController.PlaySound(PlacedSound);
    Debug.Log($"[SelectAndDelete] Copy: {placed} of {_items.Count} buildings placed.");
    if (_canMove != null) {
      toolService.SwitchToDefaultTool();
      return;
    }
    // Show the previews again next frame, now on top of the new construction sites (so they turn red there).
    _lastBase = null;
  }

  /// <summary>Whether the item can still be built where it is about to be placed, checked with its own preview.</summary>
  bool StillValid(Item item) {
    try {
      item.Preview.Reposition(item.Current);
      if (!item.Preview.BlockObject.IsAlmostValid()) {
        return false;
      }
      item.Preview.AddToPreviewServices();
      try {
        return validationService.IsValid(item.Preview.BlockObject);
      } finally {
        item.Preview.RemoveFromPreviewServices();
      }
    } catch (Exception e) {
      Debug.LogWarning($"[SelectAndDelete] Copy: checking {item.Spec.Blueprint?.Name} failed: {e.Message}");
      return false;
    }
  }

  /// <summary>
  /// A placement that failed after the game created the building leaves it on the map without being built (and without
  /// a cost). Finds that leftover by its blueprint and spot and deletes it.
  /// </summary>
  void RemoveHalfPlaced(Item item) {
    var name = item.Spec.Blueprint?.Name;
    var leftovers = entityRegistry.Entities
        .Select(x => x.GetComponent<BlockObject>())
        .Where(x => x && !x.IsPreview && !x.AddedToService && x.Coordinates == item.Current.Coordinates
                    && x.GetComponent<BlockObjectSpec>()?.Blueprint?.Name == name)
        .ToList();
    foreach (var leftover in leftovers) {
      entityService.Delete(leftover);
      Debug.LogWarning($"[SelectAndDelete] Copy: removed the half-placed {name} again.");
    }
  }

  void RemoveFromServices() {
    foreach (var item in _items.Where(x => x.InServices)) {
      try {
        item.Preview.RemoveFromPreviewServices();
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Copy: {e.Message}");
      }
      item.InServices = false;
    }
  }

  void ClearItems() {
    RemoveFromServices();
    if (_items.Count > 0) {
      previewShower.UnhighlightAllPreviews();
      previewShower.HidePreviews(_items.Select(x => x.Preview));
    }
    foreach (var item in _items) {
      if (item.Preview) {
        UnityEngine.Object.Destroy(item.Preview.GameObject);
      }
    }
    _items.Clear();
    _lastBase = null;
  }

  #endregion
}
