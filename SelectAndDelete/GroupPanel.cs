// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Buildings;
using Timberborn.Hauling;
using Timberborn.PrioritySystem;
using Timberborn.WaterBuildings;
using Timberborn.WorkSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Group panel: when every selected building is of the same type, the game's normal panel of one of them (the
/// "leader") opens, and whatever is changed there is applied to all the others too. When they are of different types and
/// two or more are still to be built (or piles to pick up, or plants marked for removal), one of their panels opens and
/// only its construction priority is passed on, to those that have one.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Workers, workplace and construction priority, pause, hauling priority and floodgate height are watched every
/// frame: when the leader's value changes, the others get the same value. This is one undo step (Ctrl+Z).</item>
/// <item>Everything else in the panel (recipe, goods, worker type, ...) is copied with the game's own "copy settings"
/// after each click in the panel.</item>
/// </list>
/// </remarks>
sealed partial class SelectAndDeleteTool {

  BlockObject _groupLeader;
  GroupState _groupState;

  /// <summary>The building whose panel is open for the whole group, if any.</summary>
  internal BlockObject GroupLeader => _groupLeader ? _groupLeader : null;

  /// <summary>Returns the building to show the panel of, if the selection is 2+ buildings of one type.</summary>
  internal BlockObject PickGroupLeader() {
    PurgeDeadObjects();
    if (_selection.Count < 2) {
      return null;
    }
    var first = _selection.First();
    var prioritized = _selection.Where(x => x.GetEnabledComponent<BuilderPrioritizable>() != null).ToList();
    if (!IsMixedWith(first)) {
      // One type, some finished and some still to be built: a finished building has no construction priority, so its
      // panel is only the better one when it has settings of its own and most of them are finished.
      var useUnfinished = prioritized.Count > 0 && (prioritized.Count * 2 >= _selection.Count || !HasSettings(first));
      return useUnfinished ? prioritized[0] : first;
    }
    // Different types, or plants: one of those with a construction priority opens. A box takes everything the selected
    // buildings stand on, so there are often finished ones among them; they just don't take part.
    if (prioritized.Count < 2) {
      return null;
    }
    return _groupLeader && prioritized.Contains(_groupLeader) ? _groupLeader : prioritized[0];
  }

  static bool HasSettings(BlockObject blockObject) =>
      blockObject.GetComponent<Workplace>() != null || blockObject.GetComponent<Floodgate>() != null
      || blockObject.GetComponent<HaulPrioritizable>() != null;

  /// <summary>Only the construction priority can be shared: other types are selected too, or it's plants.</summary>
  bool IsMixedWith(BlockObject leader) {
    var type = TypeKey(leader);
    return _selection.Any(x => x && (IsNatural(x) || TypeKey(x) != type));
  }

  /// <summary>The open group panel shows one type of building: its followers are full copies, not only in priority.</summary>
  internal bool GroupHasOneType => _groupLeader && !_groupMixed;

  /// <summary>The other buildings of the open group panel.</summary>
  internal IEnumerable<BlockObject> GroupFollowers => _selection.Where(x => x && x != _groupLeader);

  /// <summary>The group has different types: only the construction priority is passed on, no settings are copied.</summary>
  bool _groupMixed;

  /// <summary>The selection went from one type to several (or back) under the same leader: the group must restart.</summary>
  internal bool GroupMixChanged => _groupLeader && _groupMixed != IsMixedWith(_groupLeader);

  GroupState Snapshot(BlockObject leader) {
    var state = GroupState.Of(leader);
    return _groupMixed ? new GroupState(null, null, null, state.BuilderPriority, null, null) : state;
  }

  /// <summary>
  /// What makes two buildings "the same type": their blueprint (e.g. the lumber mill), not the object name, which can
  /// differ per building.
  /// </summary>
  internal static string TypeKey(BlockObject blockObject) {
    var spec = blockObject.GetComponent<BlockObjectSpec>();
    var blueprintName = spec != null ? spec.Blueprint?.Name : null;
    return string.IsNullOrEmpty(blueprintName) ? blockObject.Name : blueprintName;
  }

  /// <summary>For the log: how many buildings of how many types are selected.</summary>
  internal string DescribeSelectionTypes() {
    var types = _selection.Where(x => x).GroupBy(TypeKey).Select(g => $"{g.Count()} x {g.Key}");
    return string.Join(", ", types);
  }

  internal void StartGroup(BlockObject leader) {
    _groupLeader = leader;
    _groupMixed = IsMixedWith(leader);
    _groupState = Snapshot(leader);
  }

  internal void StopGroup() {
    _groupLeader = null;
  }

  /// <summary>Takes in a change the mod itself made (mass action, undo), so it isn't applied a second time.</summary>
  void RefreshGroupState() {
    if (_groupLeader) {
      _groupState = Snapshot(_groupLeader);
    }
  }

  /// <summary>Applies changes made in the leader's panel to the rest of the group.</summary>
  /// <param name="panelClicked">A click in the panel just ended: also copy the other settings.</param>
  internal void SyncGroup(bool panelClicked) {
    if (!_groupLeader) {
      StopGroup();
      return;
    }
    PurgeDeadObjects();
    var followers = _selection.Where(x => x && x != _groupLeader).ToList();
    if (followers.Count == 0) {
      return;
    }
    var now = Snapshot(_groupLeader);
    var change = now.ChangedFrom(_groupState);
    if (change.Equals(default)) {
      _groupState = now; // E.g. the leader was finished: it lost its priority and got workers, but nobody changed them.
    } else {
      _pendingWhat = "group panel";
      foreach (var follower in followers) {
        BeginUndo(GroupComponents(follower));
      }
      // The leader was already changed by its panel: put back the values it had before, from the last snapshot.
      var leader = _groupLeader;
      var before = _groupState;
      _pendingUndo[leader] = () => {
        if (leader) {
          before.ApplyTo(leader);
        }
      };
      foreach (var follower in followers) {
        change.ApplyTo(follower);
      }
      CommitUndo();
      Report(followers.Count, "changed like the open panel");
      _groupState = now;
    }
    if (panelClicked && !_groupMixed) {
      foreach (var follower in followers) {
        try {
          _duplicator.Duplicate(_groupLeader, follower);
        } catch (Exception e) {
          Debug.LogWarning($"[SelectAndDelete] Copying settings to {follower.Name} failed: {e.Message}");
        }
      }
      // Copying may touch the watched values too (e.g. floodgate height): take them in without a second undo step.
      _groupState = Snapshot(_groupLeader);
    }
  }

  static IEnumerable<BaseComponent> GroupComponents(BlockObject blockObject) {
    BaseComponent[] all = [
        blockObject.GetEnabledComponent<PausableBuilding>(),
        blockObject.GetEnabledComponent<Workplace>(),
        blockObject.GetEnabledComponent<WorkplacePriority>(),
        blockObject.GetEnabledComponent<BuilderPrioritizable>(),
        blockObject.GetEnabledComponent<HaulPrioritizable>(),
        blockObject.GetEnabledComponent<Floodgate>(),
    ];
    return all.Where(x => x != null);
  }

  /// <summary>The leader's values the group follows. <c>null</c> means the building doesn't have that setting.</summary>
  readonly record struct GroupState(
      bool? Paused, int? Workers, Priority? WorkplacePriority, Priority? BuilderPriority, bool? Hauling,
      float? FloodgateHeight) {

    /// <summary>Only the settings the leader had before too and that have another value now.</summary>
    public GroupState ChangedFrom(GroupState before) => new(
        Changed(Paused, before.Paused), Changed(Workers, before.Workers),
        Changed(WorkplacePriority, before.WorkplacePriority), Changed(BuilderPriority, before.BuilderPriority),
        Changed(Hauling, before.Hauling), Changed(FloodgateHeight, before.FloodgateHeight));

    static T? Changed<T>(T? now, T? before) where T : struct =>
        now.HasValue && before.HasValue && !now.Value.Equals(before.Value) ? now : null;

    public static GroupState Of(BlockObject blockObject) {
      var pausable = blockObject.GetEnabledComponent<PausableBuilding>();
      var workplace = blockObject.GetEnabledComponent<Workplace>();
      var workplacePriority = blockObject.GetEnabledComponent<WorkplacePriority>();
      var builderPriority = blockObject.GetEnabledComponent<BuilderPrioritizable>();
      var haul = blockObject.GetEnabledComponent<HaulPrioritizable>();
      var floodgate = blockObject.GetEnabledComponent<Floodgate>();
      return new GroupState(
          pausable != null && pausable.IsPausable() ? pausable.Paused : null,
          workplace != null ? workplace.DesiredWorkers : null,
          workplacePriority != null ? workplacePriority.Priority : null,
          builderPriority != null ? builderPriority.Priority : null,
          haul != null ? haul.Prioritized : null,
          floodgate != null ? floodgate.Height : null);
    }

    public void ApplyTo(BlockObject blockObject) {
      if (Paused.HasValue) {
        var pausable = blockObject.GetEnabledComponent<PausableBuilding>();
        if (pausable != null && pausable.IsPausable() && pausable.Paused != Paused.Value) {
          if (Paused.Value) {
            pausable.Pause();
          } else {
            pausable.Resume();
          }
        }
      }
      if (Workers.HasValue) {
        var workplace = blockObject.GetEnabledComponent<Workplace>();
        for (var guard = 0; workplace != null && workplace.DesiredWorkers != Workers.Value && guard < 32; guard++) {
          var before = workplace.DesiredWorkers;
          if (before < Workers.Value) {
            workplace.IncreaseDesiredWorkers();
          } else {
            workplace.DecreaseDesiredWorkers();
          }
          if (workplace.DesiredWorkers == before) {
            break;
          }
        }
      }
      if (WorkplacePriority.HasValue) {
        var priority = blockObject.GetEnabledComponent<WorkplacePriority>();
        if (priority != null && priority.Priority != WorkplacePriority.Value) {
          priority.SetPriority(WorkplacePriority.Value);
        }
      }
      if (BuilderPriority.HasValue) {
        var priority = blockObject.GetEnabledComponent<BuilderPrioritizable>();
        if (priority != null && priority.Priority != BuilderPriority.Value) {
          priority.SetPriority(BuilderPriority.Value);
        }
      }
      if (Hauling.HasValue) {
        var haul = blockObject.GetEnabledComponent<HaulPrioritizable>();
        if (haul != null && haul.Prioritized != Hauling.Value) {
          haul.Prioritized = Hauling.Value;
        }
      }
      if (FloodgateHeight.HasValue) {
        var floodgate = blockObject.GetEnabledComponent<Floodgate>();
        if (floodgate != null) {
          var height = Mathf.Min(FloodgateHeight.Value, floodgate.MaxHeight);
          if (!Mathf.Approximately(floodgate.Height, height)) {
            floodgate.SetHeightAndSynchronize(height);
          }
        }
      }
    }
  }
}
