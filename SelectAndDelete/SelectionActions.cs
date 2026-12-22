// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Buildings;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.Demolishing;
using Timberborn.Hauling;
using Timberborn.PrioritySystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.WaterBuildings;
using Timberborn.WorkSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Mass actions: while there is a selection, the game's own per-building hotkeys act on every selected building
/// instead of only the one shown in the info panel.
/// </summary>
/// <remarks>
/// The key ids are the game's own, so the keys follow whatever the player has bound them to in the settings. Each
/// action is recorded as one undo step, so a single Ctrl+Z reverts the whole mass change.
/// </remarks>
sealed partial class SelectAndDeleteTool {

  // The game's own key binding ids (Settings → Key bindings).
  const string PauseKey = "ToggleBuildingPause";
  const string IncreaseBuildersPriorityKey = "IncreaseBuildersPriority";
  const string DecreaseBuildersPriorityKey = "DecreaseBuildersPriority";
  const string IncreaseWorkplacePriorityKey = "IncreaseWorkplacePriority";
  const string DecreaseWorkplacePriorityKey = "DecreaseWorkplacePriority";
  const string IncreaseWorkersKey = "IncreaseWorkers";
  const string DecreaseWorkersKey = "DecreaseWorkers";
  const string ToggleHaulingPriorityKey = "ToggleHaulingPriority";
  const string DuplicateSettingsKey = "DuplicateSettings";
  const string DuplicateObjectKey = "DuplicateObject";

  /// <summary>
  /// The keys the mod applies to the whole selection. While the group panel is open, the panel's own buttons for these
  /// keys are skipped (they would only change the one building whose panel it is, and they get the key first).
  /// </summary>
  internal static readonly HashSet<string> MassActionKeys = [
      PauseKey, IncreaseBuildersPriorityKey, DecreaseBuildersPriorityKey, IncreaseWorkplacePriorityKey,
      DecreaseWorkplacePriorityKey, IncreaseWorkersKey, DecreaseWorkersKey, ToggleHaulingPriorityKey,
      DuplicateSettingsKey, DuplicateObjectKey,
  ];

  const string ActionDoneLocKey = "SelectAndDelete.Action.Done";

  Duplicator _duplicator;
  BlockObjectPlacerService _blockObjectPlacerService;
  BlockValidator _blockValidator;
  GroupCopyTool _groupCopyTool;

  readonly HashSet<string> _missingKeys = [];
  readonly Dictionary<BaseComponent, Action> _pendingUndo = new();

  string _lastActionText;
  float _lastActionTime = -100f;

  /// <summary>Injects the dependencies for the mass actions. It has to be public to work.</summary>
  [Inject]
  public void InjectSelectionActionDependencies(Duplicator duplicator,
                                                BlockObjectPlacerService blockObjectPlacerService,
                                                BlockValidator blockValidator,
                                                GroupCopyTool groupCopyTool) {
    _duplicator = duplicator;
    _blockObjectPlacerService = blockObjectPlacerService;
    _blockValidator = blockValidator;
    _groupCopyTool = groupCopyTool;
  }

  /// <summary>
  /// Something on the map that isn't a building: a plant, or anything else the builders can demolish, such as thorns and
  /// ruins. A box without buildings takes these, and Ctrl+D marks them for demolition.
  /// </summary>
  internal static bool IsNatural(BlockObject blockObject) =>
      IsPlant(blockObject)
      || blockObject && blockObject.GetComponent<BuildingSpec>() == null && blockObject.GetComponent<Demolishable>() != null;

  /// <summary>Tells if there are plants (or other things that aren't buildings) in the selection.</summary>
  internal bool HasNaturalSelected => _selection.Any(IsNatural);

  /// <summary>
  /// A pile of goods lying on the ground (rubble left after demolishing, for example). It can be selected and its pick-up
  /// priority set for many piles at once (the group panel or the builders' priority keys); it is never deleted.
  /// </summary>
  internal static bool IsGoodPile(BlockObject blockObject) =>
      blockObject && blockObject.GetComponent<RecoveredGoodStack>() != null;

  /// <summary>
  /// A living plant (tree, sapling, bush, crop; not a stump) that can be marked for demolition: Ctrl+D marks it instead
  /// of deleting it, like the demolish button in its panel. Builders then come and remove it.
  /// </summary>
  internal static bool IsDemolishablePlant(BlockObject blockObject) =>
      IsNatural(blockObject) && !IsStump(blockObject) && blockObject.GetEnabledComponent<Demolishable>() != null;

  /// <summary>
  /// Ctrl+D on selected living plants: marks them for demolition. If all of them are marked already, unmarks them
  /// instead. One undo step.
  /// </summary>
  /// <returns>How many plants were changed.</returns>
  int ToggleDemolition() {
    var plants = _selection.Where(IsDemolishablePlant).Select(x => x.GetEnabledComponent<Demolishable>()).ToList();
    if (plants.Count == 0) {
      return 0;
    }
    var mark = !plants.All(x => x.IsMarked);
    var changed = plants.Where(x => x.IsMarked != mark).ToList();
    foreach (var plant in changed) {
      if (mark) {
        plant.Mark();
      } else {
        plant.Unmark();
      }
    }
    _undoStack.Add(("demolition marks", [() => {
      foreach (var plant in changed) {
        if (!plant) {
          continue;
        }
        if (mark) {
          plant.Unmark();
        } else {
          plant.Mark();
        }
      }
    }]));
    if (_undoStack.Count > MaxUndoSteps) {
      _undoStack.RemoveAt(0);
    }
    Report(plants.Count, mark ? "marked for demolition" : "demolition marks removed");
    return plants.Count;
  }

  /// <summary>Handles the mass-action keys. Returns <c>true</c> if a key was consumed.</summary>
  bool ProcessSelectionActions() {
    if (_selection.Count == 0 || SelectionModeActive) {
      return false;
    }
    if (KeyDown(PauseKey)) {
      TogglePause();
    } else if (KeyDown(IncreaseBuildersPriorityKey)) {
      StepPriority<BuilderPrioritizable>(+1);
    } else if (KeyDown(DecreaseBuildersPriorityKey)) {
      StepPriority<BuilderPrioritizable>(-1);
    } else if (KeyDown(IncreaseWorkplacePriorityKey)) {
      StepPriority<WorkplacePriority>(+1);
    } else if (KeyDown(DecreaseWorkplacePriorityKey)) {
      StepPriority<WorkplacePriority>(-1);
    } else if (KeyDown(IncreaseWorkersKey)) {
      ChangeWorkers(+1);
    } else if (KeyDown(DecreaseWorkersKey)) {
      ChangeWorkers(-1);
    } else if (KeyDown(ToggleHaulingPriorityKey)) {
      ToggleHaulingPriority();
    } else if (KeyDown(DuplicateSettingsKey) && ActionSourceObject && !InputService.MouseOverUI) {
      CopySettingsFrom(ActionSourceObject);
    } else if (KeyDown(DuplicateObjectKey) && !InputService.MouseOverUI && _groupCopyTool.CanCopy(_selection)) {
      // The game's "duplicate" key: copy the whole selected group and place it somewhere else.
      var group = _selection.ToList();
      ClearSelection();
      _groupCopyTool.Start(group);
    } else {
      return false;
    }
    return true;
  }

  /// <summary>A short "what just happened" line for the tool's status text; fades after a few seconds.</summary>
  string RecentActionText => Time.unscaledTime - _lastActionTime < 3f ? _lastActionText : null;

  #region Actions

  void TogglePause() {
    var targets = Targets<PausableBuilding>(x => x.IsPausable());
    if (targets.Count == 0) {
      return;
    }
    var resume = targets.All(x => x.Paused);
    Apply(targets, x => {
      if (resume) {
        x.Resume();
      } else if (!x.Paused) {
        x.Pause();
      }
    }, resume ? "resumed" : "paused");
  }

  void StepPriority<T>(int direction) where T : BaseComponent, IPrioritizable {
    var targets = Targets<T>();
    var min = Enum.GetValues(typeof(Priority)).Cast<Priority>().Min();
    var max = Enum.GetValues(typeof(Priority)).Cast<Priority>().Max();
    Apply(targets, x => {
      var next = (Priority)Mathf.Clamp((int)x.Priority + direction, (int)min, (int)max);
      if (next != x.Priority) {
        x.SetPriority(next);
      }
    }, direction > 0 ? "priority raised" : "priority lowered");
  }

  void ChangeWorkers(int direction) {
    Apply(Targets<Workplace>(), x => {
      if (direction > 0) {
        x.IncreaseDesiredWorkers();
      } else {
        x.DecreaseDesiredWorkers();
      }
    }, direction > 0 ? "workers +1" : "workers -1");
  }

  void ToggleHaulingPriority() {
    var targets = Targets<HaulPrioritizable>();
    if (targets.Count == 0) {
      return;
    }
    var value = !targets.All(x => x.Prioritized);
    Apply(targets, x => x.Prioritized = value, value ? "hauling prioritized" : "hauling priority off");
  }

  void CopySettingsFrom(BlockObject source) {
    // Only same-type buildings: copying a pump's settings onto a workshop would do nothing useful.
    var targets = _selection
        .Where(x => x && x != source && TypeKey(x) == TypeKey(source))
        .Cast<BaseComponent>()
        .ToList();
    Apply(targets, x => _duplicator.Duplicate(source, x), "settings copied");
  }

  #endregion

  #region Helpers

  List<T> Targets<T>(Func<T, bool> filter = null) where T : BaseComponent {
    PurgeDeadObjects();
    return _selection
        .Select(x => x.GetEnabledComponent<T>())
        .Where(x => x != null && (filter == null || filter(x)))
        .ToList();
  }

  void Apply<T>(List<T> targets, Action<T> action, string what) where T : BaseComponent {
    if (targets.Count == 0) {
      return;
    }
    _pendingWhat = what;
    BeginUndo(targets);
    foreach (var target in targets) {
      action(target);
    }
    CommitUndo();
    Report(targets.Count, what);
  }

  void Report(int count, string what) {
    _lastActionText = Loc.T(ActionDoneLocKey, count, what);
    _lastActionTime = Time.unscaledTime;
    RefreshGroupState();
  }

  bool KeyDown(string keyId) => SafeKey(keyId, InputService.IsKeyDown);
  bool KeyHeld(string keyId) => SafeKey(keyId, InputService.IsKeyHeld);

  /// <summary>Guards against a game update renaming a key binding: a missing id is skipped instead of crashing.</summary>
  bool SafeKey(string keyId, Func<string, bool> check) {
    if (_missingKeys.Contains(keyId)) {
      return false;
    }
    try {
      return check(keyId);
    } catch (Exception) {
      _missingKeys.Add(keyId);
      Debug.LogWarning($"[SelectAndDelete] Key binding '{keyId}' not found in this game version; action disabled.");
      return false;
    }
  }

  #endregion

  #region Undo (one Ctrl+Z per mass action)

  // The game has no undo during play (its undo registry is a dummy there), so the mod keeps its own small stack. It only
  // restores the exact settings a mass action changed; reloading whole entities would also roll back goods, workers and
  // production. "Copy settings" can't be undone this way and is not recorded.
  const string UndoKey = "Undo";
  const int MaxUndoSteps = 30;

  readonly List<(string what, List<Action> restore)> _undoStack = [];
  string _pendingWhat;

  /// <summary>Ctrl+Z (the game's undo key): reverts the last mass action, in the tool and in normal cursor mode.</summary>
  /// <returns><c>true</c> if a step was undone.</returns>
  internal bool ProcessUndoKey() {
    if (_undoStack.Count == 0 || !KeyDown(UndoKey)) {
      return false;
    }
    var (what, restore) = _undoStack[_undoStack.Count - 1];
    _undoStack.RemoveAt(_undoStack.Count - 1);
    var done = 0;
    foreach (var action in restore) {
      try {
        action();
        done++;
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Undo step failed: {e.Message}");
      }
    }
    Report(done, "undone (" + what + ")");
    return true;
  }

  void BeginUndo<T>(IEnumerable<T> targets) where T : BaseComponent {
    foreach (var target in targets) {
      if (!_pendingUndo.ContainsKey(target)) {
        var restore = CaptureState(target);
        if (restore != null) {
          _pendingUndo[target] = restore;
        }
      }
    }
  }

  void CommitUndo() {
    if (_pendingUndo.Count > 0) {
      _undoStack.Add((_pendingWhat ?? "change", _pendingUndo.Values.ToList()));
      if (_undoStack.Count > MaxUndoSteps) {
        _undoStack.RemoveAt(0);
      }
    }
    _pendingUndo.Clear();
    _pendingWhat = null;
  }

  /// <summary>Remembers the one setting a mass action may change on this component; returns how to put it back.</summary>
  static Action CaptureState(BaseComponent component) {
    switch (component) {
      case PausableBuilding pausable: {
        var wasPaused = pausable.Paused;
        return () => {
          if (!pausable) return;
          if (wasPaused && !pausable.Paused) pausable.Pause();
          else if (!wasPaused && pausable.Paused) pausable.Resume();
        };
      }
      case Workplace workplace: {
        var desired = workplace.DesiredWorkers;
        return () => {
          // Step with the public methods; the guard stops if the game refuses a step (min/max reached).
          for (var guard = 0; workplace && workplace.DesiredWorkers != desired && guard < 32; guard++) {
            var before = workplace.DesiredWorkers;
            if (before < desired) workplace.IncreaseDesiredWorkers();
            else workplace.DecreaseDesiredWorkers();
            if (workplace.DesiredWorkers == before) break;
          }
        };
      }
      case HaulPrioritizable haul: {
        var prioritized = haul.Prioritized;
        return () => {
          if (haul) haul.Prioritized = prioritized;
        };
      }
      case Floodgate floodgate: {
        var height = floodgate.Height;
        return () => {
          if (floodgate) floodgate.SetHeightAndSynchronize(height);
        };
      }
      case IPrioritizable prioritizable: {
        var priority = prioritizable.Priority;
        return () => {
          if (component && prioritizable.Priority != priority) prioritizable.SetPriority(priority);
        };
      }
      default:
        return null;
    }
  }

  #endregion
}
