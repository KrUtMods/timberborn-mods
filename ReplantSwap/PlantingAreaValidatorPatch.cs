// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using HarmonyLib;
using Timberborn.BlockSystem;
using Timberborn.Planting;
using UnityEngine;

namespace ReplantSwap;

/// <summary>
/// Lets the planting tool mark tiles that are occupied by a different tree or crop.
/// </summary>
/// <remarks>
/// <para>
/// The game stores "what to plant here" per tile, separately from what is growing there, and foresters/farmers already
/// skip a marked tile until it is free (see <c>PlantingSpotFinder.CanPlantAt</c>). The only thing that stops you from
/// re-marking a fir tile as oak is <see cref="PlantingAreaValidator.CanPlant"/>, which accepts a tile only if it is
/// empty or holds the same plant. This patch also accepts tiles where everything on the tile is a plant.
/// </para>
/// <para>
/// Result: the old tree or crop keeps growing and is cut/harvested as usual; afterwards the new type is planted.
/// Tiles with buildings, paths or other non-plant objects are still refused, exactly as before.
/// </para>
/// </remarks>
[HarmonyPatch(typeof(PlantingAreaValidator), nameof(PlantingAreaValidator.CanPlant))]
static class PlantingAreaValidatorPatch {

  /// <summary>Set by the configurator; the validator itself doesn't expose its block service.</summary>
  internal static IBlockService BlockService;

  // ReSharper disable once InconsistentNaming
  static void Postfix(Vector3Int coordinates, ref bool __result) {
    if (__result || BlockService == null) {
      return;
    }
    __result = OnlyPlantsAt(coordinates);
  }

  static bool OnlyPlantsAt(Vector3Int coordinates) {
    var objects = BlockService.GetObjectsAt(coordinates);
    if (objects.Count == 0) {
      return false;  // Blocked by something that isn't a block object (e.g. terrain or water): keep the game's answer.
    }
    for (var i = 0; i < objects.Count; i++) {
      var blockObject = objects[i];
      if (!blockObject || blockObject.GetComponent<PlantableSpec>() == null) {
        return false;
      }
    }
    return true;
  }
}
