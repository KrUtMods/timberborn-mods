// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Collections.Generic;
using System.Linq;
using Bindito.Core;
using IgorZ.CustomTools.Tools;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CoreUI;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Planting;
using Timberborn.RecoverableGoodSystemUI;
using Timberborn.SelectionSystem;
using Timberborn.UndoSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// A selection tool: drag boxes to build up a selection of buildings, then press the "Delete selection" key to delete
/// them all at once.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Drag: replace the selection.</item>
/// <item>CTRL + drag: add to the selection.</item>
/// <item>ALT + drag: remove from the selection.</item>
/// <item>SHIFT + drag (inherited): only pick buildings of the type under the cursor.</item>
/// <item>Delete key: delete the whole selection. Leaving the tool (ESC) clears the selection.</item>
/// <item>The game's own building keys (pause, priorities, workers, hauling, floodgate height, copy settings) act on
/// the whole selection. See <c>SelectionActions.cs</c>.</item>
/// </list>
/// Deletion mirrors the game's own building deletion tool: stacked-blocked objects are skipped, the objects are
/// deleted top-down, the action is committed to the undo stack, and a confirmation dialog is shown only if the game
/// itself would show one (undo not available and SHIFT not held).
/// </remarks>
sealed partial class SelectAndDeleteTool : AbstractLockingTool {

  internal const string DeleteSelectionKeyId = "SelectAndDelete-DeleteSelection";
  const string GameDeletePromptLocKey = "DeletionTool.Prompt.Buildings";
  const string SelectedCountLocKey = "SelectAndDelete.Tool.SelectedCount";
  const string CtrlHintLocKey = "SelectAndDelete.Tool.CtrlHint";
  const string AltHintLocKey = "SelectAndDelete.Tool.AltHint";
  const string DeleteHintLocKey = "SelectAndDelete.Tool.DeleteHint";
  const string ActionsHintLocKey = "SelectAndDelete.Tool.ActionsHint";

  // Soft, warm yellow: neutral enough for pausing or reprioritizing, not only for deleting.
  internal static readonly Color SelectionColor = new(1f, 0.85f, 0.4f);
  // Frame of the box while dragging, a little paler than the selected buildings.
  internal static readonly Color FrameColor = new(1f, 0.92f, 0.6f);
  // Hovered building before dragging: near-white, so it reads differently from "selected".
  static readonly Color HoverColor = new(0.9f, 0.9f, 0.85f);

  readonly HashSet<BlockObject> _selection = [];
  readonly List<IBlockObjectDeletionBlocker> _deletionBlockers = [];

  Highlighter _highlighter;
  EntityService _entityService;
  IUndoRegistry _undoRegistry;
  DialogBoxShower _dialogBoxShower;
  RecoverableGoodElementFactory _recoverableGoodElementFactory;

  bool _dialogOpen;
  bool _addMode;
  bool _removeMode;

  #region Injection

  /// <summary>Injects the dependencies. It has to be public to work.</summary>
  [Inject]
  public void InjectSelectAndDeleteDependencies(Highlighter highlighter, EntityService entityService,
                                                IUndoRegistry undoRegistry, DialogBoxShower dialogBoxShower,
                                                RecoverableGoodElementFactory recoverableGoodElementFactory) {
    _highlighter = highlighter;
    _entityService = entityService;
    _undoRegistry = undoRegistry;
    _dialogBoxShower = dialogBoxShower;
    _recoverableGoodElementFactory = recoverableGoodElementFactory;
  }

  #endregion

  #region AbstractCustomTool overrides

  /// <inheritdoc/>
  protected override void Initialize() {
    SetColorSchema(HoverColor, SelectionColor, FrameColor, FrameColor);
    base.Initialize();
    DescriptionBullets = [
        ..(DescriptionBullets ?? System.Array.Empty<string>()),
        Loc.T(CtrlHintLocKey),
        Loc.T(AltHintLocKey),
        Loc.T(DeleteHintLocKey),
        Loc.T(ActionsHintLocKey),
    ];
  }

  /// <inheritdoc/>
  public override void Exit() {
    ClearSelection();
    base.Exit();
  }

  /// <inheritdoc/>
  public override string GetWarningText() {
    var baseText = base.GetWarningText();
    if (!string.IsNullOrEmpty(baseText)) {
      return baseText;
    }
    var count = SelectionCount;
    if (count == 0) {
      return "";
    }
    return RecentActionText ?? Loc.T(SelectedCountLocKey, count);
  }

  #endregion

  #region AbstractLockingTool overrides

  /// <inheritdoc/>
  protected override bool CheckCanLockOnComponent(BlockObject obj) {
    return IsDeletableBuilding(obj);
  }

  #endregion

  #region AbstractAreaSelectionTool overrides

  /// <inheritdoc/>
  protected override string CursorName => null;

  /// <inheritdoc/>
  public override bool ProcessInput() {
    if (_dialogOpen) {
      return false;
    }
    DrawFieldTiles();
    if (ProcessUndoKey() || ProcessSelectionKeys()) {
      return true;
    }
    return base.ProcessInput();
  }

  /// <inheritdoc/>
  protected override bool ObjectFilterExpression(BlockObject blockObject) {
    return base.ObjectFilterExpression(blockObject) && IsDeletableBuilding(blockObject);
  }

  /// <inheritdoc/>
  protected override void OnSelectionModeChange(bool newMode) {
    base.OnSelectionModeChange(newMode);
    if (!newMode) {
      return;
    }
    // The modifiers are captured when the drag starts, so releasing them mid-drag doesn't change the outcome.
    _addMode = IsCtrlHeld;
    _removeMode = IsAltHeld;
    if (!_addMode && !_removeMode) {
      ClearSelection();
    }
  }

  /// <inheritdoc/>
  protected override void OnObjectAction(BlockObject blockObject) {
    if (_removeMode) {
      if (_selection.Remove(blockObject)) {
        _highlighter.UnhighlightPrimary(blockObject);
      }
    } else if (_selection.Add(blockObject)) {
      // Primary: the game colours the whole power network of an open panel with the secondary highlight, which hid ours
      // on power shafts, so selected ones looked as if they weren't.
      _highlighter.HighlightPrimary(blockObject, SelectionColor);
    }
  }

  #endregion

  #region Implementation

  /// <summary>Tells if the object is in the selection.</summary>
  internal bool IsSelected(BlockObject blockObject) => _selection.Contains(blockObject);

  /// <summary>The selected object if exactly one is selected, otherwise null.</summary>
  internal BlockObject OnlySelected => SelectionCount == 1 ? _selection.FirstOrDefault() : null;

  /// <summary>Tells if the object can be part of the selection. Used by the map drag selection too.</summary>
  internal bool CanSelect(BlockObject blockObject) => IsDeletableBuilding(blockObject);

  /// <summary>Tells if the object is a tree, bush or crop (anything that can be planted).</summary>
  internal static bool IsPlant(BlockObject blockObject) =>
      blockObject && blockObject.GetComponent<PlantableSpec>() != null;

  /// <summary>The trees and crops in the selection (map drag selection in cursor mode can select plants).</summary>
  internal List<BlockObject> SelectedPlants {
    get {
      PurgeDeadObjects();
      return _selection.Where(IsPlant).ToList();
    }
  }

  /// <summary>Number of selected objects and empty field tiles (dead ones are dropped first).</summary>
  internal int SelectionCount {
    get {
      PurgeDeadObjects();
      PurgeFieldTiles();
      return _selection.Count + _fieldTiles.Count;
    }
  }

  /// <summary>Building under the mouse in normal cursor mode, set by the map drag selection (for copy settings).</summary>
  internal BlockObject CursorHoverObject { get; set; }

  /// <summary>The building the copy-settings key copies from: the hovered one, in the tool or in cursor mode.</summary>
  BlockObject ActionSourceObject => HighlightedBlockObject ? HighlightedBlockObject : CursorHoverObject;

  /// <summary>
  /// Applies a box drag made in normal cursor mode: replaces the selection, or adds/removes with Ctrl/Alt, exactly like
  /// a drag inside the tool.
  /// </summary>
  internal void ApplyDrag(IEnumerable<BlockObject> blockObjects, bool add, bool remove,
                          IEnumerable<Vector3Int> fieldTiles = null) {
    _addMode = add;
    _removeMode = remove;
    if (!add && !remove) {
      ClearSelection();
    }
    foreach (var blockObject in blockObjects) {
      if (blockObject) {
        OnObjectAction(blockObject);
      }
    }
    if (fieldTiles != null) {
      ApplyFieldTiles(fieldTiles, remove);
    }
    _addMode = _removeMode = false;
  }

  /// <summary>
  /// The delete key for a single building picked with a plain click (its panel is open) in normal cursor mode.
  /// </summary>
  /// <returns><c>true</c> if the key was pressed and the building could be deleted.</returns>
  internal bool ProcessDeleteSingle(BlockObject blockObject) {
    if (_dialogOpen || !InputService.IsKeyDown(DeleteSelectionKeyId)
        || !(IsDeletable(blockObject) || IsDemolishablePlant(blockObject))) {
      return false;
    }
    ClearSelection();
    _selection.Add(blockObject);
    RequestDeletion();
    ClearSelection();
    return true;
  }

  /// <summary>Deletes the whole selection if it has 2+ objects and includes this one. Returns whether it did.</summary>
  internal bool DeleteSelectionContaining(BlockObject blockObject) {
    PurgeDeadObjects();
    if (_dialogOpen || _selection.Count < 2 || !_selection.Contains(blockObject)) {
      return false;
    }
    RequestDeletion();
    return true;
  }

  /// <summary>
  /// The delete key and the mass-action keys. Used by the tool and, while there is a selection, by normal cursor mode.
  /// </summary>
  /// <returns><c>true</c> if a key was consumed.</returns>
  internal bool ProcessSelectionKeys() {
    if (_dialogOpen) {
      return true;
    }
    var deleteKey = InputService.IsKeyDown(DeleteSelectionKeyId)
        || (_selection.Count == 0 && _fieldTiles.Count > 0 && KeyDown(PanelDeleteKey));
    if (SelectionCount > 0 && !SelectionModeActive && deleteKey) {
      RequestDeletion();
      return true;
    }
    return ProcessSelectionActions();
  }

  /// <summary>What the delete key removes: buildings (incl. paths) and tree stumps.</summary>
  bool IsDeletable(BlockObject blockObject) => IsDeletableBuilding(blockObject) || IsDeletableStump(blockObject);

  /// <summary>
  /// A tree stump: a cut tree whose log has been carried away. The game's own delete tool removes them too; living
  /// trees, crops and logs still lying there are never deleted.
  /// </summary>
  internal static bool IsStump(BlockObject blockObject) {
    var cuttable = blockObject ? blockObject.GetComponent<Cuttable>() : null;
    return cuttable && cuttable.Yielder && cuttable.Yielder.IsYieldRemoved;
  }

  bool IsDeletableStump(BlockObject blockObject) {
    if (!IsStump(blockObject)) {
      return false;
    }
    blockObject.GetComponents(_deletionBlockers);
    var blocked = _deletionBlockers.Any(x => x.IsStackedDeletionBlocked);
    _deletionBlockers.Clear();
    return !blocked;
  }

  bool IsDeletableBuilding(BlockObject blockObject) {
    if (!blockObject || blockObject.GetComponent<BuildingSpec>() == null) {
      return false;
    }
    blockObject.GetComponents(_deletionBlockers);
    var blocked = _deletionBlockers.Any(x => x.IsStackedDeletionBlocked);
    _deletionBlockers.Clear();
    return !blocked;
  }

  void PurgeDeadObjects() {
    _selection.RemoveWhere(x => !x);
  }

  internal void ClearSelection() {
    foreach (var blockObject in _selection) {
      if (blockObject) {
        _highlighter.UnhighlightPrimary(blockObject);
      }
    }
    _selection.Clear();
    _fieldTiles.Clear();
    StopGroup();
  }

  /// <summary>The selection plus the extra objects the game deletes together with them, ordered top-down.</summary>
  List<BlockObject> CollectObjectsToDelete() {
    PurgeDeadObjects();
    var result = new HashSet<BlockObject>();
    foreach (var blockObject in _selection.Where(IsDeletable)) {
      result.Add(blockObject);
      var extra = blockObject.GetComponent<IRecoverableObjectAdder>()?.GetAdditionalObjectToRecover();
      if (extra) {
        result.Add(extra);
      }
    }
    return result.OrderByDescending(x => x.Transform.position.y).ToList();
  }

  void RequestDeletion() {
    var fieldsRemoved = RemoveSelectedFields();
    var plantsMarked = ToggleDemolition();
    var objects = CollectObjectsToDelete();
    if (objects.Count == 0 && (plantsMarked > 0 || fieldsRemoved > 0)) {
      // Only plants and/or empty fields: the plants stay selected, so Ctrl+D again unmarks them.
      return;
    }
    if (objects.Count == 0) {
      ClearSelection();
      return;
    }
    // Same rule as the game's deletion tool: no confirmation when the action can be undone or SHIFT is held.
    if (IsShiftHeld || _undoRegistry.UndoAllowed) {
      DeleteObjects(objects);
      return;
    }
    _dialogOpen = true;
    _dialogBoxShower.Create()
        .SetLocalizedMessage(GameDeletePromptLocKey)
        .AddContent(_recoverableGoodElementFactory.Create(objects))
        .SetConfirmButton(() => {
          _dialogOpen = false;
          DeleteObjects(CollectObjectsToDelete());
        })
        .SetCancelButton(() => _dialogOpen = false)
        .SetOffset(new Vector2Int(0, -200))
        .Show();
  }

  /// <summary>
  /// Deletes top ones first. Each object is checked right before it goes, with the game's own rule (the panel's delete
  /// button uses the same): something with a building or path on top that isn't deleted too stays.
  /// </summary>
  void DeleteObjects(List<BlockObject> objects) {
    ClearSelection();
    var restore = new List<System.Action>();
    var step = BeginDeletionStep(objects);
    var skipped = 0;
    foreach (var blockObject in objects) {
      if (!blockObject) {
        continue;
      }
      if (!blockObject.CanDelete()) {
        skipped++;
        continue;
      }
      CaptureForUndo(blockObject, restore, step);
      _entityService.Delete(blockObject);
    }
    PushDeletion(restore);
    _undoRegistry.CommitStack();
    if (skipped > 0) {
      Report(skipped, "not deleted: something is built on top");
      Debug.Log($"[SelectAndDelete] {skipped} not deleted: something is built on top.");
    }
  }

  #endregion
}
