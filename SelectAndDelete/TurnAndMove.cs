// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Common;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntityNaming;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.PathSystem;
using Timberborn.RecoverableGoodSystemUI;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Turning a building where it stands (the game's rotate keys, with its panel open), and moving construction sites that
/// got no material yet.
/// </summary>
/// <remarks>
/// The game fixes a building's direction when it is made: doors, paths, power and water connections are all set up then.
/// So the building is replaced by a new one of the same kind in the same frame. Materials, building progress, stored
/// goods, settings and the name go along, nothing is dropped and nothing gained. Workers and residents leave and are
/// assigned again by the game.
/// </remarks>
sealed partial class SelectAndDeleteTool {

  const string MoveKey = "SelectAndDelete-MoveUnbuilt";

  internal bool MoveKeyDown => KeyDown(MoveKey);

  #region Move

  /// <summary>Picks up the selected construction sites that can be moved, or else the given ones.</summary>
  /// <returns><c>false</c> if there was nothing to move.</returns>
  internal bool StartMove(IEnumerable<BlockObject> otherwise) {
    PurgeDeadObjects();
    var sites = (_selection.Count > 0 ? _selection : otherwise).Where(CanMove).ToList();
    if (sites.Count == 0) {
      _groupCopyTool.PlayCantDoSound();
      return false;
    }
    ClearSelection();
    return _groupCopyTool.Start(sites, CanMove);
  }

  static bool CanMove(BlockObject blockObject) {
    var site = blockObject && blockObject.IsUnfinished ? blockObject.GetComponent<ConstructionSite>() : null;
    return site != null && !site.WasStarted && !LinkedPartner(blockObject);
  }

  #endregion

  #region Turn

  /// <summary>
  /// Turns a building a quarter turn, or further if it doesn't fit that way. One undo step.
  /// </summary>
  /// <returns>The turned building, or null if it can't be turned.</returns>
  internal BlockObject TurnInPlace(BlockObject building, bool clockwise) {
    var reason = WhyNotTurn(building);
    if (reason != null) {
      Debug.Log($"[SelectAndDelete] {building.Name} can't be turned: {reason}.");
      _groupCopyTool.PlayCantDoSound();
      return null;
    }
    var before = building.Placement;
    var candidates = new List<Placement>();
    var placement = before;
    for (var i = 0; i < 3; i++) {
      placement = Turned(building.GetComponent<BlockObjectSpec>(), placement, clockwise);
      if (HasRoom(building, placement)) {
        candidates.Add(placement);
      }
    }
    var turned = candidates.Count > 0 ? Replace(building, candidates) : null;
    if (!turned || turned.Placement == before) {
      Debug.Log($"[SelectAndDelete] {before.Coordinates}: no room to turn the building.");
      _groupCopyTool.PlayCantDoSound();
      return turned;
    }
    _undoStack.Add(("turned", [() => {
      if (turned && WhyNotTurn(turned) == null && HasRoom(turned, before)) {
        Replace(turned, [before]);
      }
    }]));
    if (_undoStack.Count > MaxUndoSteps) {
      _undoStack.RemoveAt(0);
    }
    _groupCopyTool.PlayPlacedSound();
    return turned;
  }

  static string WhyNotTurn(BlockObject building) {
    if (building.GetComponent<PathSpec>() != null) {
      return "it's a path";
    }
    if (building.GetComponent<DistrictCenter>() != null) {
      return "its whole district would be dissolved";
    }
    if (LinkedPartner(building) || building.GetComponent<IRecoverableObjectAdder>()?.GetAdditionalObjectToRecover()) {
      return "it belongs together with another building";
    }
    if (!building.CanDelete()) {
      return "something is built on top";
    }
    return RecoveredGoodsTracker.IsActive ? null : "its goods can't be followed in this game version";
  }

  /// <summary>A quarter turn on the spot: the turned building covers the same area, as far as its shape allows.</summary>
  static Placement Turned(BlockObjectSpec spec, Placement placement, bool clockwise) {
    var orientation = clockwise
        ? placement.Orientation.RotateClockwise()
        : placement.Orientation.RotateCounterclockwise();
    var turned = new Placement(placement.Coordinates, orientation, placement.FlipMode);
    var (oldMin, oldSize) = Bounds(spec, placement);
    var (newMin, newSize) = Bounds(spec, turned);
    // Whole-number division rounds towards zero both ways, so four turns end exactly where they began.
    var min = oldMin + new Vector3Int((oldSize.x - newSize.x) / 2, (oldSize.y - newSize.y) / 2, 0);
    return new Placement(placement.Coordinates + min - newMin, orientation, placement.FlipMode);
  }

  static (Vector3Int min, Vector3Int size) Bounds(BlockObjectSpec spec, Placement placement) {
    var cells = spec.GetBlocks(placement).Select(x => x.Coordinates).ToList();
    var min = cells.Aggregate(Vector3Int.Min);
    return (min, cells.Aggregate(Vector3Int.Max) - min);
  }

  /// <summary>
  /// Nothing else stands where the turned building would be. The game itself (or UnPath) would take away paths there.
  /// </summary>
  bool HasRoom(BlockObject building, Placement placement) {
    var spec = building.GetComponent<BlockObjectSpec>();
    var size = _blockService.Size;
    var neighbours = new HashSet<BlockObject>(
        spec.GetBlocks(building.Placement).SelectMany(x => _blockService.GetObjectsAt(x.Coordinates))) { building };
    return spec.GetBlocks(placement).Select(x => x.Coordinates).All(
        c => c.x >= 0 && c.y >= 0 && c.z >= 0 && c.x < size.x && c.y < size.y && c.z < size.z
             && _blockService.GetObjectsAt(c).All(neighbours.Contains));
  }

  /// <summary>
  /// Replaces a building with one of the same kind at the first of the placements the game allows, or where it was.
  /// </summary>
  BlockObject Replace(BlockObject building, List<Placement> placements) {
    var deleted = DeletedBuilding.Capture(building, _blockObjectPlacerService);
    if (deleted == null) {
      return null;
    }
    var placeable = building.GetComponent<PlaceableBlockObjectSpec>();
    var oldSite = building.GetComponent<ConstructionSite>();
    var materials = deleted.WasFinished ? [] : oldSite.Inventory.Stock.Where(x => x.Amount > 0).ToList();
    var buildTime = deleted.WasFinished ? 0f : oldSite.BuildTimeProgressInHours;
    var named = building.GetComponent<NamedEntity>();
    var name = named != null && named.IsEditable ? named.EntityName : null;

    deleted.HeldBackDrops = [];
    RecoveredGoodsTracker.Watch(building, deleted);
    _entityService.Delete(building);

    foreach (var placement in placements.Append(deleted.Placement)) {
      BlockObject created = null;
      try {
        if (!_blockValidator.BlocksValid(deleted.Spec, placement)
            || placement != deleted.Placement && !_groupCopyTool.IsPlacementValid(deleted.Spec, placeable, placement)) {
          continue;
        }
        var setup = new EntitySetup.Builder(deleted.Spec.Blueprint);
        created = deleted.WasFinished
            ? _constructionFactory.CreateAsFinished(setup, placement)
            : _constructionFactory.CreateAsUnfinished(setup, placement);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Turning {deleted.Spec.Blueprint?.Name} at {placement.Coordinates} failed: {e}");
      }
      if (!created) {
        continue;
      }
      try {
        MoveIn(created, deleted, materials, buildTime, name);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Turning {deleted.Spec.Blueprint?.Name}: something didn't come along: {e}");
      }
      Debug.Log($"[SelectAndDelete] {deleted.Spec.Blueprint?.Name} turned to {created.Orientation}.");
      return created;
    }
    // Should not happen, the old spot was fine a moment ago. Don't lose the goods, too.
    Debug.LogWarning($"[SelectAndDelete] {deleted.Spec.Blueprint?.Name} couldn't be put back; its goods are dropped.");
    foreach (var drop in deleted.HeldBackDrops) {
      drop();
    }
    return null;
  }

  /// <summary>Gives the new building what the old one had.</summary>
  static void MoveIn(BlockObject created, DeletedBuilding deleted, List<GoodAmount> materials, float buildTime, string name) {
    if (deleted.WasFinished && created.IsUnfinished) {
      FinishRestored(created, deleted.Spec.Blueprint?.Name);
    }
    // Settings first: a warehouse only takes potatoes again once it is set to potatoes.
    RestoreSettings(created, deleted);
    if (name != null) {
      created.GetComponent<NamedEntity>()?.SetEntityName(name);
    }
    if (!deleted.WasFinished) {
      var site = created.GetComponent<ConstructionSite>();
      foreach (var good in materials) {
        site.Inventory.GiveExistingIgnoringCapacityReservation(good);
      }
      site.IncreaseBuildTime(buildTime);
      return;
    }
    var inventories = created.GetComponent<Inventories>();
    foreach (var (inventoryName, goods) in deleted.StoredGoods) {
      var inventory = inventories?.AllInventories.FirstOrDefault(x => x.ComponentName == inventoryName);
      foreach (var good in goods) {
        inventory?.GiveExistingIgnoringCapacity(good);
      }
    }
  }

  #endregion
}
