// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Timberborn.CoreUI;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Deletes right away instead of asking "Are you sure ...?". Covers every place the game asks before deleting: the
/// demolish tools, the delete button and key in the building panel, recovered goods stacks, and this mod's own delete
/// key.
/// </summary>
/// <remarks>
/// All of them build their dialog with <see cref="DialogBoxShower.Builder"/>. The localization key of the message tells
/// a delete prompt apart from any other dialog; for those the confirm action runs at once and no dialog is shown.
/// </remarks>
sealed class SkipDeleteConfirmation : ILoadableSingleton, IUnloadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.SkipDeleteConfirmation";

  static readonly ConditionalWeakTable<DialogBoxShower.Builder, object> DeletePrompts = new();
  static readonly AccessTools.FieldRef<DialogBoxShower.Builder, Action> ConfirmAction =
      AccessTools.FieldRefAccess<DialogBoxShower.Builder, Action>("_confirmAction");

  Harmony _harmony;

  public void Load() {
    if (Harmony.HasAnyPatches(HarmonyId)) {
      return;
    }
    _harmony = new Harmony(HarmonyId);
    var builder = typeof(DialogBoxShower.Builder);
    _harmony.Patch(AccessTools.Method(builder, nameof(DialogBoxShower.Builder.SetLocalizedMessage), [typeof(string)]),
                   postfix: new HarmonyMethod(typeof(SkipDeleteConfirmation), nameof(SetLocalizedMessagePostfix)));
    _harmony.Patch(AccessTools.Method(builder, nameof(DialogBoxShower.Builder.Show), Type.EmptyTypes),
                   prefix: new HarmonyMethod(typeof(SkipDeleteConfirmation), nameof(ShowPrefix)));
    Debug.Log("[SelectAndDelete] Delete confirmations are turned off.");
  }

  public void Unload() {
    _harmony?.UnpatchAll(HarmonyId);
    _harmony = null;
  }

  static bool IsDeletePrompt(string locKey) =>
      locKey != null && (locKey.StartsWith("DeletionTool.Prompt") || locKey.EndsWith(".DeletePrompt"));

  static void SetLocalizedMessagePostfix(DialogBoxShower.Builder __instance, string locKey) {
    if (IsDeletePrompt(locKey)) {
      DeletePrompts.AddOrUpdate(__instance, null);
    }
  }

  static bool ShowPrefix(DialogBoxShower.Builder __instance, ref DialogBox __result) {
    if (!DeletePrompts.TryGetValue(__instance, out _)) {
      return true;
    }
    var confirm = ConfirmAction(__instance);
    if (confirm == null) {
      return true;
    }
    DeletePrompts.Remove(__instance);
    __result = null;
    confirm();
    return false;
  }
}
