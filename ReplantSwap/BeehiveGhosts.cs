// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.ConstructionMode;
using Timberborn.Coordinates;
using Timberborn.CursorToolSystem;
using Timberborn.InputSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.PlantingUI;
using Timberborn.Pollination;
using Timberborn.RangedEffectBuildingUI;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.TemplateSystem;
using Timberborn.ToolSystem;
using UnityEngine;

namespace ReplantSwap;

/// <summary>
/// Shows each waiting beehive the way the game shows a construction site nobody has started on: the wooden base, or the
/// grey beehive while building (and here also while planting, or when it is selected). Clicking it with the normal cursor
/// shows the range it will have, the delete key removes it, and its range is included whenever the game shows where
/// beehives reach.
/// </summary>
sealed class BeehiveGhosts(PreviewFactory previewFactory, Highlighter highlighter, MaterialColorer materialColorer,
                           ToolService toolService, ILevelVisibilityService levelVisibilityService,
                           TemplateNameMapper templateNameMapper, InputService inputService,
                           CameraService cameraService, EntitySelectionService entitySelectionService,
                           RangeTileMarkerService rangeTileMarkerService,
                           RangeObjectHighlighterService rangeObjectHighlighterService,
                           BuildingWithRangeUpdateService rangeUpdateService,
                           ConstructionModeService constructionModeService, ToolGroupService toolGroupService)
    : ILateUpdatableSingleton, IUnloadableSingleton, IInputProcessor {

  const string DeleteKey = "DeleteObject";

  static readonly Color SelectedColor = new(0.55f, 0.85f, 1f);

  readonly Dictionary<Vector3Int, (Preview preview, Placement placement)> _ghosts = new();
  Vector3Int? _selected;

  public void Unload() => inputService.RemoveInputProcessor(this);

  public void LateUpdateSingleton() {
    var orders = BeehiveOrders.Instance?.Orders;
    if (orders == null) {
      return;
    }
    // drop the ghosts of orders that are gone or have been turned
    foreach (var coordinates in _ghosts.Keys
                 .Where(c => !orders.TryGetValue(c, out var order) || order.placement != _ghosts[c].placement).ToList()) {
      Remove(coordinates);
    }
    // The newest input processor is asked first, and the normal cursor adds itself each time it is picked, so stay newest.
    inputService.RemoveInputProcessor(this);
    if (orders.Count == 0) {
      return;
    }
    inputService.AddInputProcessor(this);
    if (_selected != null && (toolService.ActiveTool is not CursorTool || entitySelectionService.IsAnythingSelected)) {
      Unselect();
    }
    var building = constructionModeService.InConstructionMode || IsPlanting();
    foreach (var (coordinates, order) in orders) {
      if (!_ghosts.TryGetValue(coordinates, out var ghost)) {
        _ghosts[coordinates] = ghost = (Create(order.template, order.placement), order.placement);
        var hive = ghost.preview.GetComponent<Hive>();
        rangeTileMarkerService.AddBuildingWithRange(hive);
        rangeObjectHighlighterService.AddBuildingWithObjectRange(hive);
      }
      var visible = coordinates.z <= levelVisibilityService.MaxVisibleLevel;
      ghost.preview.GameObject.SetActive(visible);
      if (!visible) {
        continue;
      }
      var selected = coordinates == _selected;
      ShowModel(ghost.preview, building || selected);
      // every frame: other tools clear highlights when they are done with them
      if (selected) {
        highlighter.HighlightSecondary(ghost.preview, SelectedColor);
      } else {
        highlighter.UnhighlightSecondary(ghost.preview);
      }
    }
  }

  bool IsPlanting() =>
      toolService.ActiveTool is PlantingTool or CancelPlantingTool
      || toolGroupService.ActiveToolGroup is { } group
      && group.Blueprint.Specs.Any(spec => spec.GetType().Name == "PlantingToolGroupSpec");

  /// <summary>Finished model in grey, or the bare construction base, as for a real construction site.</summary>
  void ShowModel(Preview preview, bool finished) {
    var model = preview.GetComponent<BuildingModel>();
    if (finished) {
      model.ShowFinishedModel();
      materialColorer.EnableGrayscale(model.FinishedModel);
    } else {
      model.ShowUnfinishedModel();
      // the first part of the unfinished model is the base; the building stages appear when work starts
      model.UnfinishedModel.transform.GetChild(0).gameObject.SetActive(true);
    }
  }

  public bool ProcessInput() {
    if (_selected is { } tile && inputService.IsKeyDown(DeleteKey)) {
      Unselect();
      BeehiveOrders.Instance?.Delete(tile);
      return true;
    }
    if (_selected != null && inputService.Cancel) {
      Unselect();
      return true;
    }
    if (toolService.ActiveTool is not CursorTool || !inputService.MainMouseButtonDown || inputService.MouseOverUI) {
      return false;
    }
    var hit = GhostUnderMouse();
    Unselect();
    if (hit == null) {
      return false;  // an ordinary click: let the game handle it
    }
    entitySelectionService.Unselect();
    var preview = _ghosts[hit.Value].preview;
    _selected = hit;
    rangeUpdateService.AddPreview(preview.GetComponent<Hive>(), preview);
    return true;
  }

  Vector3Int? GhostUnderMouse() {
    var ray = cameraService.ScreenPointToRayInWorldSpace(inputService.MousePosition);
    Vector3Int? nearest = null;
    var nearestDistance = float.MaxValue;
    foreach (var (coordinates, ghost) in _ghosts) {
      // a box about the size of the beehive (game coordinates have z up, the world has y up)
      var box = new Bounds(new Vector3(coordinates.x + 0.5f, coordinates.z + 0.45f, coordinates.y + 0.5f),
                           new Vector3(0.85f, 0.9f, 0.85f));
      if (ghost.preview.GameObject.activeSelf && box.IntersectRay(ray, out var distance) && distance < nearestDistance) {
        nearest = coordinates;
        nearestDistance = distance;
      }
    }
    return nearest;
  }

  void Unselect() {
    if (_selected == null) {
      return;
    }
    _selected = null;
    rangeUpdateService.RemovePreview();
  }

  void Remove(Vector3Int coordinates) {
    if (_selected == coordinates) {
      Unselect();
    }
    if (_ghosts.Remove(coordinates, out var ghost) && ghost.preview) {
      var hive = ghost.preview.GetComponent<Hive>();
      rangeTileMarkerService.RemoveBuildingWithRange(hive);
      rangeObjectHighlighterService.RemoveBuildingWithObjectRange(hive);
      highlighter.UnhighlightSecondary(ghost.preview);
      Object.Destroy(ghost.preview.GameObject);
    }
  }

  /// <summary>The game's own placement preview, kept out of the block services so it never gets in the way.</summary>
  Preview Create(string templateName, Placement placement) {
    var template = templateNameMapper.GetTemplate(templateName).Blueprint;
    var preview = previewFactory.Create(template.GetSpec<PlaceableBlockObjectSpec>());
    preview.Reposition(placement);
    // Sets up the model. Not Preview.Show: that also registers it as the building being placed, with its range.
    AccessTools.Method(typeof(Preview), "InitializeIfNeeded").Invoke(preview, null);
    preview.GameObject.SetActive(true);
    foreach (var collider in preview.GameObject.GetComponentsInChildren<Collider>(true)) {
      collider.enabled = false;  // the game's own clicks go to what is really there
    }
    return preview;
  }
}
