// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using HarmonyLib;
using Timberborn.AreaSelectionSystem;
using Timberborn.BlockSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Drag out longer rows with the game's building tools. The game stops at 10 x 10 for platforms and levees, 25 for
/// dams and floodgates and 40 for paths and power shafts.
/// </summary>
/// <remarks>
/// Rows get twice as long. Areas get twice as many tiles, in any shape up to <see cref="MaxSide"/> long (40 x 5, 20 x 10,
/// 14 x 14): the game makes one preview model per tile, so four times as many for 20 x 20 would make the tools slow to
/// open. The building tools read the number when they are made, so this has to be in place before the game loads them.
/// </remarks>
static class LongerDrag {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.LongerDrag";
  const int Factor = 2;
  const int MaxSide = 40;

  internal static void Patch() {
    if (Harmony.HasAnyPatches(HarmonyId)) {
      return;
    }
    var previewCount = AccessTools.Method(typeof(BlockObjectLayoutExtensions), nameof(BlockObjectLayoutExtensions.GetPreviewCount));
    var rectangle = AccessTools.Method(typeof(AreaPicker), "RectangleCoordinates");
    if (previewCount == null || rectangle == null) {
      Debug.LogWarning("[SelectAndDelete] Longer drags are off: the game's area picker has changed.");
      return;
    }
    var harmony = new Harmony(HarmonyId);
    harmony.Patch(previewCount, postfix: new HarmonyMethod(typeof(LongerDrag), nameof(PreviewCountPostfix)));
    harmony.Patch(rectangle, prefix: new HarmonyMethod(typeof(LongerDrag), nameof(RectanglePrefix)));
  }

  static void PreviewCountPostfix(BlockObjectLayout __0, ref int __result) {
    if (__0 != BlockObjectLayout.Single && __0 != BlockObjectLayout.Half) {
      __result *= Factor;
    }
  }

  /// <summary>
  /// The game allows a square of the root of the number of previews. This allows any rectangle with that many tiles: the
  /// longer side gives way until it fits.
  /// </summary>
  static void RectanglePrefix(ref int __0, Vector3Int __3, ref Vector3Int __4) {
    var width = Mathf.Min(Mathf.Abs(__4.x - __3.x) + 1, MaxSide);
    var depth = Mathf.Min(Mathf.Abs(__4.y - __3.y) + 1, MaxSide);
    while (width * depth > __0) {
      if (width >= depth) {
        width--;
      } else {
        depth--;
      }
    }
    __4 = new Vector3Int(__3.x + (width - 1) * (__4.x < __3.x ? -1 : 1), __3.y + (depth - 1) * (__4.y < __3.y ? -1 : 1),
                         __4.z);
    __0 = MaxSide * MaxSide;
  }
}
