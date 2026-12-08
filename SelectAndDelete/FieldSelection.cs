// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using Bindito.Core;
using Timberborn.Planting;
using Timberborn.Rendering;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Fields where nothing grows yet (tiles marked for a crop or tree, still empty) can be selected like buildings: a click
/// on one selects that tile, Ctrl + click adds it or, if it's selected, takes it away, and a box over crops takes the empty tiles too. The
/// delete key turns them back into plain ground (the game's "cancel planting"), and Ctrl+Z marks them again.
/// </summary>
sealed partial class SelectAndDeleteTool {

  const string PanelDeleteKey = "DeleteObject";

  readonly HashSet<Vector3Int> _fieldTiles = [];
  PlantingService _plantingService;
  PlantingAreaValidator _plantingAreaValidator;
  MarkerDrawerFactory _markerDrawerFactory;
  MeshDrawer _tileDrawer;

  /// <summary>Injects the dependencies for field selection. It has to be public to work.</summary>
  [Inject]
  public void InjectFieldDependencies(PlantingService plantingService, PlantingAreaValidator plantingAreaValidator,
                                      MarkerDrawerFactory markerDrawerFactory) {
    _plantingService = plantingService;
    _plantingAreaValidator = plantingAreaValidator;
    _markerDrawerFactory = markerDrawerFactory;
  }

  /// <summary>A tile marked for planting where nothing stands yet.</summary>
  internal bool IsEmptyField(Vector3Int tile) =>
      _plantingService.IsResourceAt(tile) && !_blockService.GetBottomObjectAt(tile);

  /// <summary>The selected empty field tiles (tiles that got planted or unmarked meanwhile are dropped).</summary>
  internal List<Vector3Int> SelectedFieldTiles {
    get {
      PurgeFieldTiles();
      return _fieldTiles.ToList();
    }
  }

  void PurgeFieldTiles() => _fieldTiles.RemoveWhere(x => !IsEmptyField(x));

  /// <summary>What a click on a field selects: that one tile, if it's an empty field.</summary>
  internal List<Vector3Int> FieldPatch(Vector3Int start) => IsEmptyField(start) ? [start] : [];

  /// <summary>Tells if the field tile is in the selection.</summary>
  internal bool IsFieldSelected(Vector3Int tile) => _fieldTiles.Contains(tile);

  /// <summary>Adds (or with <paramref name="remove"/> takes away) field tiles in the selection.</summary>
  internal void ApplyFieldTiles(IEnumerable<Vector3Int> tiles, bool remove) {
    foreach (var tile in tiles) {
      if (remove) {
        _fieldTiles.Remove(tile);
      } else if (IsEmptyField(tile)) {
        _fieldTiles.Add(tile);
      }
    }
  }

  /// <summary>Draws the selected field tiles (and those a box would take). Called every frame.</summary>
  internal void DrawFieldTiles(IEnumerable<Vector3Int> preview = null) {
    if (_fieldTiles.Count == 0 && preview == null) {
      return;
    }
    _tileDrawer ??= _markerDrawerFactory.CreateTileDrawer();
    PurgeFieldTiles();
    foreach (var tile in _fieldTiles) {
      _tileDrawer.DrawAtCoordinates(tile, 0.02f, SelectionColor);
    }
    if (preview != null) {
      foreach (var tile in preview) {
        _tileDrawer.DrawAtCoordinates(tile, 0.02f, FrameColor);
      }
    }
  }

  /// <summary>Unmarks the selected field tiles: plain ground again. One undo step. Returns how many went.</summary>
  int RemoveSelectedFields() {
    var tiles = SelectedFieldTiles.Select(x => (tile: x, resource: _plantingService.GetResourceAt(x))).ToList();
    _fieldTiles.Clear();
    if (tiles.Count == 0) {
      return 0;
    }
    foreach (var (tile, _) in tiles) {
      _plantingService.UnsetPlantingCoordinates(tile);
    }
    _undoStack.Add(("field tiles unmarked", [() => {
      foreach (var (tile, resource) in tiles) {
        if (!_plantingService.IsResourceAt(tile) && _plantingAreaValidator.CanPlant(tile, resource)) {
          _plantingService.SetPlantingCoordinates(tile, resource);
        }
      }
    }]));
    if (_undoStack.Count > MaxUndoSteps) {
      _undoStack.RemoveAt(0);
    }
    Report(tiles.Count, "field tiles unmarked");
    Debug.Log($"[SelectAndDelete] Unmarked {tiles.Count} empty field tiles.");
    return tiles.Count;
  }
}
