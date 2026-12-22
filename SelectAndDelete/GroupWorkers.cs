// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace SelectAndDelete;

/// <summary>
/// With the group panel open (e.g. two builders' huts), the panel's row of workers shows the workers of all of them, not
/// only of the one whose panel it is.
/// </summary>
sealed class GroupWorkers(EntitySelectionService entitySelectionService, SelectAndDeleteTool tool)
    : ILoadableSingleton, IUnloadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.GroupWorkers";

  /// <summary>Enough for a few buildings; with hundreds selected the panel would fill the screen.</summary>
  const int MaxExtraViews = 40;

  sealed class Slot {
    public Workplace Workplace;
    public int Index;
    public object View;
    public VisualElement Root;
    public Character Shown;
    public int State = -1;
  }

  static GroupWorkers _instance;

  readonly List<Slot> _slots = [];
  List<Workplace> _workplaces = [];
  VisualElement _container;
  Harmony _harmony;
  MethodInfo _fill;
  MethodInfo _showVacant;
  MethodInfo _showEmpty;
  MethodInfo _create;
  PropertyInfo _root;
  bool _failed;

  public void Load() {
    _instance = this;
    var fragment = AccessTools.TypeByName("Timberborn.WorkSystemUI.WorkplaceFragment");
    var view = AccessTools.TypeByName("Timberborn.WorkSystemUI.WorkerView");
    var factory = AccessTools.TypeByName("Timberborn.WorkSystemUI.WorkerViewFactory");
    if (fragment == null || view == null || factory == null) {
      Debug.LogWarning("[SelectAndDelete] Workers of a whole group can't be shown: the game's panel has changed.");
      return;
    }
    _fill = AccessTools.Method(view, "Fill");
    _showVacant = AccessTools.Method(view, "ShowVacant");
    _showEmpty = AccessTools.Method(view, "ShowEmpty", Type.EmptyTypes);
    _root = AccessTools.Property(view, "Root");
    _create = AccessTools.Method(factory, "Create");
    var update = AccessTools.Method(fragment, "UpdateFragment");
    if (new object[] { _fill, _showVacant, _showEmpty, _root, _create, update }.Any(x => x == null)) {
      Debug.LogWarning("[SelectAndDelete] Workers of a whole group can't be shown: the game's panel has changed.");
      return;
    }
    _harmony = new Harmony(HarmonyId);
    _harmony.Patch(update, postfix: new HarmonyMethod(typeof(GroupWorkers), nameof(UpdateFragmentPostfix)));
  }

  public void Unload() {
    _harmony?.UnpatchAll(HarmonyId);
    _harmony = null;
    _instance = null;
  }

  static void UpdateFragmentPostfix(Workplace ____workplace, VisualElement ____workplaceUsers, object ____workerViewFactory) {
    if (_instance == null || _instance._failed) {
      return;
    }
    try {
      _instance.Update(____workplace, ____workplaceUsers, ____workerViewFactory);
    } catch (Exception e) {
      _instance._failed = true;
      _instance.RemoveSlots();
      Debug.LogWarning($"[SelectAndDelete] Showing the workers of the whole group failed: {e}");
    }
  }

  void Update(Workplace leader, VisualElement container, object factory) {
    var workplaces = leader && leader.Enabled && tool.GroupHasOneType && leader.GetComponent<BlockObject>() == tool.GroupLeader
        ? tool.GroupFollowers.Select(x => x.GetEnabledComponent<Workplace>()).Where(x => x != null).ToList()
        : [];
    if (container != _container || !workplaces.SequenceEqual(_workplaces) || _slots.Any(x => x.Root.parent != container)) {
      RemoveSlots();
      _container = container;
      _workplaces = workplaces;
      foreach (var workplace in workplaces) {
        if (_slots.Count + workplace.MaxWorkers > MaxExtraViews) {
          break;
        }
        for (var i = 0; i < workplace.MaxWorkers; i++) {
          var view = _create.Invoke(factory, [workplace.GetComponent<WorkplaceWorkerType>()]);
          var root = (VisualElement) _root.GetValue(view);
          container.Add(root);
          _slots.Add(new Slot { Workplace = workplace, Index = i, View = view, Root = root });
        }
      }
    }
    foreach (var slot in _slots) {
      Show(slot);
    }
  }

  void Show(Slot slot) {
    var assigned = slot.Workplace.AssignedWorkers;
    var character = slot.Index < assigned.Count ? assigned[slot.Index].GetComponent<Character>() : null;
    // 0: a worker, 1: a free place, 2: a place that isn't wanted.
    var state = character ? 0 : slot.Index < slot.Workplace.DesiredWorkers ? 1 : 2;
    if (state == slot.State && character == slot.Shown) {
      return;
    }
    slot.State = state;
    slot.Shown = character;
    if (state == 0) {
      Action onClick = () => entitySelectionService.SelectAndFollow(character);
      _fill.Invoke(slot.View, [character, onClick, character.FirstName]);
    } else {
      (state == 1 ? _showVacant : _showEmpty).Invoke(slot.View, []);
    }
  }

  void RemoveSlots() {
    foreach (var slot in _slots) {
      slot.Root.RemoveFromHierarchy();
    }
    _slots.Clear();
    _workplaces = [];
  }
}
