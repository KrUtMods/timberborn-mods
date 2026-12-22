// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockingSystem;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Coordinates;
using Timberborn.InputSystem;
using Timberborn.ScienceSystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.ToolButtonSystem;
using Timberborn.ToolSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Buildings that aren't unlocked yet can be placed as blueprints: a click with their tool puts a construction site that
/// waits, shown in blue. Once the building is unlocked the builders start on it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The game's duplicate key (B by default) on such a blueprint asks to unlock the building, with the game's own
/// question and price. The unlock button in the building tool works too.</item>
/// <item>Nothing is saved: a construction site of a building that isn't unlocked is a waiting blueprint, so it is found
/// again when a save is loaded.</item>
/// </list>
/// </remarks>
sealed class LockedBlueprints(
    EventBus eventBus, BuildingUnlockingService buildingUnlockingService, ToolUnlockingService toolUnlockingService,
    ToolButtonService toolButtonService, InputService inputService, Highlighter highlighter)
    : ILoadableSingleton, IUnloadableSingleton, IUpdatableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.LockedBlueprints";
  const float CheckInterval = 0.5f;

  static readonly Color BlueprintColor = new(0.25f, 0.55f, 1f);

  static LockedBlueprints _instance;
  static MethodInfo _place;
  static string _instantUnlockKey;

  readonly List<BlockObject> _new = [];
  readonly List<BlockObject> _waiting = [];
  Harmony _harmony;
  float _nextCheck;

  public void Load() {
    _instance = this;
    eventBus.Register(this);
    _place = AccessTools.Method(typeof(BlockObjectTool), "Place", [typeof(IEnumerable<Placement>)]);
    var action = AccessTools.Method(typeof(BlockObjectTool), "ActionCallback");
    var canDuplicate = AccessTools.Method("Timberborn.DuplicationSystemUI.DuplicationValidator:CanDuplicateObject");
    if (_place == null || action == null || canDuplicate == null) {
      Debug.LogWarning("[SelectAndDelete] Placing locked buildings as blueprints is off: the game's building tool has changed.");
      return;
    }
    _instantUnlockKey = AccessTools.Field("Timberborn.BuildingTools.BuildingToolLocker:InstantUnlockKey")?.GetValue(null) as string;
    _harmony = new Harmony(HarmonyId);
    _harmony.Patch(action, prefix: new HarmonyMethod(typeof(LockedBlueprints), nameof(ActionPrefix)));
    _harmony.Patch(canDuplicate, postfix: new HarmonyMethod(typeof(LockedBlueprints), nameof(CanDuplicatePostfix)));
  }

  public void Unload() {
    _harmony?.UnpatchAll(HarmonyId);
    _harmony = null;
    _instance = null;
  }

  [OnEvent]
  public void OnEnteredUnfinishedState(EnteredUnfinishedStateEvent unfinishedEvent) => _new.Add(unfinishedEvent.BlockObject);

  public void UpdateSingleton() {
    if (_new.Count > 0) {
      foreach (var blockObject in _new) {
        if (blockObject && IsLocked(blockObject.GetComponent<BuildingSpec>()) && !_waiting.Contains(blockObject)) {
          blockObject.GetComponent<BlockableObject>()?.Block(this);
          highlighter.HighlightSecondary(blockObject, BlueprintColor);
          _waiting.Add(blockObject);
        }
      }
      _new.Clear();
    }
    if (_waiting.Count == 0 || Time.unscaledTime < _nextCheck) {
      return;
    }
    _nextCheck = Time.unscaledTime + CheckInterval;
    _waiting.RemoveAll(x => !x);
    foreach (var blockObject in _waiting.Where(x => x.IsFinished || !IsLocked(x.GetComponent<BuildingSpec>())).ToList()) {
      blockObject.GetComponent<BlockableObject>()?.Unblock(this);
      highlighter.UnhighlightSecondary(blockObject);
      _waiting.Remove(blockObject);
    }
  }

  bool IsLocked(BuildingSpec spec) => spec != null && !buildingUnlockingService.Unlocked(spec);

  /// <summary>A click with a building tool. The game asks to unlock the building first; this places it, waiting.</summary>
  static bool ActionPrefix(BlockObjectTool __instance, IEnumerable<Placement> __0) {
    var spec = _instance != null ? __instance.Template.GetSpec<BuildingSpec>() : null;
    // Things that are finished at once (paths) can't wait: the game's question is right for them.
    if (spec == null || spec.PlaceFinished || !_instance.IsLocked(spec) || _instance.IsInstantUnlockHeld) {
      return true;
    }
    _place.Invoke(__instance, [__0]);
    return false;
  }

  bool IsInstantUnlockHeld {
    get {
      try {
        return _instantUnlockKey != null && inputService.IsKeyHeld(_instantUnlockKey);
      } catch (Exception) {
        return false;
      }
    }
  }

  /// <summary>The duplicate key and button on a waiting blueprint: unlock it instead of picking its tool.</summary>
  static void CanDuplicatePostfix(BaseComponent __0, ref Action __1, ref bool __result) {
    var blockObject = _instance != null && __0 ? __0.GetComponent<BlockObject>() : null;
    if (!blockObject || !_instance._waiting.Contains(blockObject)) {
      return;
    }
    var spec = blockObject.GetComponent<BuildingSpec>();
    var tool = _instance.FindTool(spec);
    if (tool != null) {
      __1 = () => _instance?.Unlock(tool);
      __result = true;
    }
  }

  void Unlock(ITool tool) => toolUnlockingService.TryToUnlock(tool, () => { }, () => { });

  ITool FindTool(BuildingSpec spec) =>
      toolButtonService.ToolButtons.Select(x => x.Tool).OfType<BlockObjectTool>()
          .FirstOrDefault(x => x.Template.Blueprint?.Name == spec.Blueprint?.Name && toolUnlockingService.IsLocked(x));
}
