// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Linq;
using HarmonyLib;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Fix for another mod, Building Blueprints: dragging a blueprint over paths deleted those paths for good.
/// </summary>
/// <remarks>
/// While the blueprint is dragged, Building Blueprints checks whether it fits by really placing its buildings and then
/// deleting them again (<c>BlueprintPlacementValidator.ValidatePreviews</c> with <c>delete = true</c>). Placing a building
/// makes the game remove the paths under it (<c>OverridenBlockObjectService.OverrideBlockObjects</c>), and those don't come
/// back when the trial building is deleted. During that check only, the game is kept from removing what is under the
/// trial buildings. Really placing a blueprint is not touched: buildings still replace the paths under them, as in the
/// game. Found by name: nothing happens when Building Blueprints isn't installed or its code changes.
/// </remarks>
sealed class BlueprintPathFix : ILoadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.BlueprintPathFix";

  static int _checking;

  public void Load() {
    if (Harmony.HasAnyPatches(HarmonyId)) {
      return;
    }
    var validator = AccessTools.TypeByName("BuildingBlueprints.Services.BlueprintPlacementValidator");
    var validate = validator == null
        ? null
        : AccessTools.GetDeclaredMethods(validator).FirstOrDefault(m => m.Name == "ValidatePreviews"
            && m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(bool));
    var overrideObjects = AccessTools.Method("Timberborn.BlockSystem.OverridenBlockObjectService:OverrideBlockObjects");
    if (validate == null || overrideObjects == null) {
      return;
    }
    var harmony = new Harmony(HarmonyId);
    harmony.Patch(validate, prefix: new HarmonyMethod(typeof(BlueprintPathFix), nameof(ValidatePrefix)),
                  finalizer: new HarmonyMethod(typeof(BlueprintPathFix), nameof(ValidateFinalizer)));
    harmony.Patch(overrideObjects, prefix: new HarmonyMethod(typeof(BlueprintPathFix), nameof(OverridePrefix)));
    Debug.Log("[SelectAndDelete] Building Blueprints found: dragging a blueprint no longer deletes paths.");
  }

  // __1 is the "delete" argument: true for the check while dragging, false when the blueprint is really built.
  static void ValidatePrefix(bool __1) {
    if (__1) {
      _checking++;
    }
  }

  static void ValidateFinalizer(bool __1) {
    if (__1 && _checking > 0) {
      _checking--;
    }
  }

  static bool OverridePrefix() => _checking == 0;

}
