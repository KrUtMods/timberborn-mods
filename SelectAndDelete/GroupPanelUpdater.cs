// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using Timberborn.BlockSystem;
using Timberborn.InputSystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using UnityEngine.InputSystem;

namespace SelectAndDelete;

/// <summary>Drives the group panel every frame (see <c>GroupPanel.cs</c>).</summary>
sealed class GroupPanelUpdater(
    EntitySelectionService entitySelectionService, InputService inputService, SelectAndDeleteTool tool)
    : IUpdatableSingleton {

  bool _clickPending;

  public void UpdateSingleton() {
    var leader = tool.GroupLeader;
    if (!leader) {
      _clickPending = false;
      return;
    }
    var selected = entitySelectionService.SelectedObject;
    if (!selected || selected.GetComponent<BlockObject>() != leader) {
      // The panel was closed or another object was picked: the group panel ends, the selection stays.
      tool.StopGroup();
      _clickPending = false;
      return;
    }
    // A click in the panel is applied one frame later, when the panel has updated the building.
    var clicked = _clickPending;
    _clickPending = Mouse.current?.leftButton.wasReleasedThisFrame == true && inputService.MouseOverUI;
    tool.SyncGroup(clicked);
  }
}
