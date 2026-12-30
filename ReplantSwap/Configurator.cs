// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using Bindito.Core;
using HarmonyLib;
using Timberborn.BlockSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace ReplantSwap;

/// <summary>
/// Applies the Harmony patches as soon as a game's container is configured, i.e. before the save is read, so the
/// planting marks survive loading. They are removed again when the game is left, so they never leak into the main
/// menu or the map editor.
/// </summary>
[Context("Game")]
sealed class Configurator : IConfigurator {

  internal const string HarmonyId = "Timberborn.KrUt.ReplantSwap";

  public void Configure(IContainerDefinition containerDefinition) {
    if (!Harmony.HasAnyPatches(HarmonyId)) {
      var harmony = new Harmony(HarmonyId);
      harmony.CreateClassProcessor(typeof(PlantingAreaValidatorPatch)).Patch();
      harmony.CreateClassProcessor(typeof(KeepMarksOnLoadPatch)).Patch();
      harmony.CreateClassProcessor(typeof(BeehivePreviewPatch)).Patch();
      harmony.CreateClassProcessor(typeof(BeehiveOccupationPatch)).Patch();
      harmony.CreateClassProcessor(typeof(BeehivePlacementPatch)).Patch();
      harmony.CreateClassProcessor(typeof(BeehiveCancelPatch)).Patch();
      harmony.CreateClassProcessor(typeof(BeehiveReplacedByPlantingPatch)).Patch();
    }
    containerDefinition.Bind<PatchLifecycle>().AsSingleton();
    containerDefinition.Bind<GrowthOverlay>().AsSingleton();
    containerDefinition.Bind<BeehiveOrders>().AsSingleton();
    containerDefinition.Bind<BeehiveGhosts>().AsSingleton();
  }
}

/// <summary>Hands the block service to the validator patch, and removes the patches when the game is left.</summary>
sealed class PatchLifecycle(IBlockService blockService) : ILoadableSingleton, IUnloadableSingleton {

  public void Load() {
    PlantingAreaValidatorPatch.BlockService = blockService;
    Debug.Log("[ReplantSwap] Planting over existing trees and crops is enabled; swap marks are kept on load.");
  }

  public void Unload() {
    new Harmony(Configurator.HarmonyId).UnpatchAll(Configurator.HarmonyId);
    PlantingAreaValidatorPatch.BlockService = null;
    BeehiveOrders.Instance = null;
  }
}
