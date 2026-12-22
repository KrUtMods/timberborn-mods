// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BlockSystem;
using Timberborn.PathSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Fix for another mod, Building Blueprints: dragging a blueprint over paths deleted those paths for good.
/// </summary>
/// <remarks>
/// While the blueprint is dragged, Building Blueprints checks whether it fits by really placing its buildings and then
/// deleting them again (<c>BlueprintPlacementValidator.ValidatePreviews</c> with <c>delete = true</c>). What is under a
/// trial building is deleted when it is placed, and doesn't come back when the trial building goes. Two things delete:
/// the game, for things that may be built over (<c>OverridenBlockObjectService.OverrideBlockObjects</c>), and the mod
/// UnPath, for paths (its own prefix on <c>BlockObject.AddToService</c>). During that check only, whatever is in the way
/// is therefore taken off the map's block grid before either of them sees it, and put back once the trial buildings are
/// gone. Just leaving it in place isn't possible: the game throws when two things claim the same part of a tile.
/// Really placing a blueprint is not touched: buildings still replace the paths under them. Found by name: nothing
/// happens when Building Blueprints isn't installed or its code changes.
/// </remarks>
sealed class BlueprintPathFix(IBlockService blockService) : ILoadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.BlueprintPathFix";

  static readonly MethodInfo AddToService = AccessTools.Method(typeof(BlockObject), "AddToService");
  static readonly MethodInfo RemoveFromService = AccessTools.Method(typeof(BlockObject), "RemoveFromService");

  static readonly List<BlockObject> SetAside = [];
  static readonly HashSet<BlockObject> TrialObjects = [];
  static IBlockService _blockService;
  static int _checking;

  public void Load() {
    // Every loaded game has its own block service, but the patches stay from the first one.
    _blockService = blockService;
    _checking = 0;
    SetAside.Clear();
    TrialObjects.Clear();
    if (Harmony.HasAnyPatches(HarmonyId)) {
      return;
    }
    var validator = AccessTools.TypeByName("BuildingBlueprints.Services.BlueprintPlacementValidator");
    var validate = validator == null
        ? null
        : AccessTools.GetDeclaredMethods(validator).FirstOrDefault(m => m.Name == "ValidatePreviews"
            && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(bool));
    if (validate == null || AddToService == null || RemoveFromService == null) {
      return;
    }
    var harmony = new Harmony(HarmonyId);
    harmony.Patch(validate, prefix: new HarmonyMethod(typeof(BlueprintPathFix), nameof(ValidatePrefix)),
                  finalizer: new HarmonyMethod(typeof(BlueprintPathFix), nameof(ValidateFinalizer)));
    // First: before UnPath's prefix on the same method, which deletes the paths it finds.
    harmony.Patch(AddToService,
                  prefix: new HarmonyMethod(typeof(BlueprintPathFix), nameof(AddToServicePrefix)) { priority = Priority.First });
    Debug.Log("[SelectAndDelete] Building Blueprints found: dragging a blueprint no longer deletes paths.");
  }

  // __1 is the "delete" argument: true for the check while dragging, false when the blueprint is really built.
  static void ValidatePrefix(bool __1) {
    if (__1) {
      _checking++;
    }
  }

  // A finalizer, so that everything is put back even when the check fails with an exception.
  static void ValidateFinalizer(bool __1) {
    if (!__1 || _checking == 0 || --_checking > 0) {
      return;
    }
    foreach (var blockObject in SetAside) {
      // Part of the trial itself (e.g. a path of the blueprint): deleted by now.
      if (!blockObject || TrialObjects.Contains(blockObject)) {
        continue;
      }
      try {
        AddToService.Invoke(blockObject, null);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Blueprint check: {blockObject.Name} at {blockObject.Coordinates} could not be"
                         + $" put back: {(e.InnerException ?? e).Message}");
      }
    }
    SetAside.Clear();
    TrialObjects.Clear();
  }

  static void AddToServicePrefix(BlockObject __instance) {
    if (_checking == 0 || __instance.IsPreview || __instance.AddedToService || __instance.PositionedBlocks == null) {
      return;
    }
    TrialObjects.Add(__instance);
    foreach (var block in __instance.PositionedBlocks.GetOccupiedAndUndergroundBlocks()) {
      // Collected first: taking one off the grid changes the list being read.
      var inTheWay = new List<BlockObject>();
      foreach (var other in _blockService.GetObjectsAt(block.Coordinates)) {
        if (other && other != __instance && (other.Overridable || other.GetComponent<PathSpec>() != null)
            && other.PositionedBlocks.GetBlock(block.Coordinates).Occupation.Intersects(block.Occupation)) {
          inTheWay.Add(other);
        }
      }
      foreach (var other in inTheWay) {
        RemoveFromService.Invoke(other, null);
        SetAside.Add(other);
      }
    }
  }

}
