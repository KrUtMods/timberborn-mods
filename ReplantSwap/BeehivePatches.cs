// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BlockSystem;
using Timberborn.BuildingTools;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Fields;
using Timberborn.Forestry;
using Timberborn.Planting;
using Timberborn.PlantingUI;
using Timberborn.Pollination;
using Timberborn.TerrainQueryingSystem;
using UnityEngine;

namespace ReplantSwap;

/// <summary>Trees and crops go away when they are harvested or cut; bushes stay, so they don't count.</summary>
static class BeehiveTiles {

  /// <summary>True while a beehive preview is checked, to let it stand on a tree or crop.</summary>
  internal static bool IgnorePlants;

  internal static bool IsPlant(BlockObject blockObject) =>
      blockObject.GetComponent<CropSpec>() != null || blockObject.GetComponent<TreeComponentSpec>() != null;

  /// <summary>There is a plant in the way, and nothing but plants.</summary>
  internal static bool BlockedOnlyByPlants(IBlockService blockService, Vector3Int coordinates) {
    var blocking = false;
    foreach (var blockObject in blockService.GetObjectsAt(coordinates)) {
      if (!blockObject || blockObject.Overridable) {
        continue;
      }
      if (!IsPlant(blockObject)) {
        return false;
      }
      blocking = true;
    }
    return blocking;
  }
}

/// <summary>Shows a beehive preview on a tree or crop as buildable. Only previews: nothing real is ever overlapped.</summary>
[HarmonyPatch]
static class BeehivePreviewPatch {

  static IEnumerable<MethodBase> TargetMethods() {
    yield return AccessTools.Method(typeof(BlockObject), nameof(BlockObject.IsValid));
    yield return AccessTools.Method(typeof(BlockObject), nameof(BlockObject.IsAlmostValid));
  }

  // ReSharper disable InconsistentNaming
  static void Postfix(BlockObject __instance, MethodBase __originalMethod, ref bool __result) {
    if (__result || BeehiveTiles.IgnorePlants || !__instance.IsPreview || !__instance.GetComponent<Hive>()) {
      return;
    }
    BeehiveTiles.IgnorePlants = true;
    try {
      __result = __originalMethod.Name == nameof(BlockObject.IsValid) ? __instance.IsValid() : __instance.IsAlmostValid();
    } finally {
      BeehiveTiles.IgnorePlants = false;
    }
  }
}

[HarmonyPatch]
static class BeehiveOccupationPatch {

  static MethodBase TargetMethod() =>
      AccessTools.Method("Timberborn.BlockSystem.BlockService:AnyNonOverridableObjectsAt");

  // ReSharper disable InconsistentNaming
  static void Postfix(IBlockService __instance, Vector3Int coordinates, ref bool __result) {
    if (__result && BeehiveTiles.IgnorePlants) {
      __result = !BeehiveTiles.BlockedOnlyByPlants(__instance, coordinates);
    }
  }
}

/// <summary>Placing a beehive on a tree or crop stores an order instead of building right away.</summary>
[HarmonyPatch(typeof(BuildingPlacer), nameof(BuildingPlacer.Place))]
static class BeehivePlacementPatch {

  // ReSharper disable InconsistentNaming
  static bool Prefix(EntitySetup.Builder entitySetupBuilder, Placement placement) {
    var template = entitySetupBuilder.Template;
    if (BeehiveOrders.Instance == null || PlantingAreaValidatorPatch.BlockService == null
        || !template.Specs.Any(spec => spec.GetType().Name == "HiveSpec")
        || !BeehiveTiles.BlockedOnlyByPlants(PlantingAreaValidatorPatch.BlockService, placement.Coordinates)) {
      return true;
    }
    BeehiveOrders.Instance.Add(template, placement);
    return false;
  }
}

/// <summary>The "remove planting marks" tool also removes beehive orders.</summary>
[HarmonyPatch(typeof(PlantingSelectionService), nameof(PlantingSelectionService.UnmarkArea))]
static class BeehiveCancelPatch {

  // ReSharper disable InconsistentNaming
  static void Postfix(IEnumerable<Vector3Int> inputBlocks, Ray ray, TerrainAreaService ____terrainAreaService) {
    foreach (var coordinates in ____terrainAreaService.InMapLeveledCoordinates(inputBlocks, ray)) {
      BeehiveOrders.Instance?.Cancel(coordinates);
    }
  }
}

/// <summary>Marking the tile for a plant again replaces the beehive order.</summary>
[HarmonyPatch(typeof(PlantingService), nameof(PlantingService.SetPlantingCoordinates))]
static class BeehiveReplacedByPlantingPatch {

  static void Postfix(Vector3Int coordinates) => BeehiveOrders.Instance?.Cancel(coordinates);
}
