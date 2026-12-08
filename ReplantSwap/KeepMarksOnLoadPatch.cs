// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Reflection;
using HarmonyLib;
using Timberborn.BlockSystem;
using Timberborn.Planting;

namespace ReplantSwap;

/// <summary>
/// Keeps "plant something else here" marks when a tree or crop is placed on a marked tile, most importantly when a
/// save is loaded.
/// </summary>
/// <remarks>
/// <para>
/// The game's <c>PlantingCoordinatesUnsetter</c> listens for every block object that is placed on the map and removes
/// the planting marks on its tiles if they are for a different plant. In the base game that can never matter for a
/// plant, because you can't mark an occupied tile. With this mod you can, and the marks are saved correctly, but when
/// the save is loaded every tree and crop is placed again, and the unsetter wipes all the swap marks.
/// </para>
/// <para>
/// This prefix skips the unsetter when the object being placed is a plant. Buildings, paths and terrain changes still
/// clear marks exactly as before.
/// </para>
/// </remarks>
[HarmonyPatch]
static class KeepMarksOnLoadPatch {

  static MethodBase TargetMethod() =>
      AccessTools.Method("Timberborn.Planting.PlantingCoordinatesUnsetter:UnsetCoordinatesIntersectingBlockObject");

  // ReSharper disable once InconsistentNaming
  static bool Prefix(BlockObject blockObject) {
    return !blockObject || blockObject.GetComponent<PlantableSpec>() == null;
  }
}
