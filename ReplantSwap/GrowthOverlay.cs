// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Collections.Generic;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.Cutting;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.InputSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace ReplantSwap;

/// <summary>
/// While the game's stockpile overlay key is held (Tab by default), every tree, bush and crop still growing in view
/// gets a small bar under it that fills up as it grows, in the same style as the stockpile labels (just the bar, no
/// number, so a dense forest stays readable).
/// </summary>
sealed class GrowthOverlay(InputService inputService, CameraService cameraService, Underlay underlay,
                           VisualElementLoader visualElementLoader, EntityRegistry entityRegistry)
    : ILoadableSingleton, IUnloadableSingleton, ILateUpdatableSingleton, IInputProcessor {

  const string OverlayKey = "ShowStockpileOverlay";
  const int MaxLabels = 1000;          // nearest ones on screen; keeps it light on huge forests
  const float ViewMargin = 0.05f;      // also take plants just outside the screen edge
  const float RefreshInterval = 0.4f;  // seconds between re-picking the plants while the camera moves
  const float LabelGap = 2f;           // pixels between the plant's foot and the top of its label

  readonly List<(Growable growable, Vector3 foot, VisualElement item, Label text, VisualElement fill)> _shown = [];
  readonly Stack<(VisualElement item, Label text, VisualElement fill)> _pool = new();
  bool _held;
  Vector3 _cameraPosition;
  Quaternion _cameraRotation;
  float _lastPick;

  public void Load() => inputService.AddInputProcessor(this);

  public void Unload() {
    inputService.RemoveInputProcessor(this);
    Hide();
  }

  public bool ProcessInput() {
    var held = inputService.IsKeyHeld(OverlayKey);
    if (held && !_held) {
      Show();
    } else if (!held && _held) {
      Hide();
    }
    _held = held;
    return false;  // never swallow the key: the game's own stockpile overlay still shows
  }

  public void LateUpdateSingleton() {
    if (!_held) {
      return;
    }
    // The plants are picked from what is on screen, so pick again when the camera has moved or turned.
    var camera = Camera.main;
    if (camera && Time.unscaledTime - _lastPick > RefreshInterval
        && (camera.transform.position != _cameraPosition || camera.transform.rotation != _cameraRotation)) {
      Show();
    }
    if (_shown.Count == 0) {
      return;
    }
    var root = underlay.Root;
    foreach (var (growable, foot, item, text, fill) in _shown) {
      if (!growable || growable.IsGrown || !IsAlive(growable)) {
        item.ToggleDisplayStyle(false);
        continue;
      }
      var inFront = cameraService.IsInFront(foot);
      item.ToggleDisplayStyle(inFront);
      if (!inFront) {
        continue;
      }
      var progress = Mathf.Clamp01(growable.GrowthProgress);
      fill?.SetHeightAsPercent(progress);
      // pinned to the plant's foot on the ground, centred under it, like the stockpile labels are pinned to their pile
      var panel = cameraService.WorldSpaceToPanelSpace(root, foot);
      item.style.translate = new Vector2(panel.x - item.layout.width / 2, panel.y + LabelGap);
    }
  }

  void Show() {
    Hide();
    var camera = Camera.main;
    if (!camera) {
      return;
    }
    _cameraPosition = camera.transform.position;
    _cameraRotation = camera.transform.rotation;
    _lastPick = Time.unscaledTime;
    var eye = _cameraPosition;
    // Only plants actually on screen. (Before, everything in front of the camera counted, so when zoomed out the
    // budget was used up by plants below and beside the view, and many visible ones got no bar.)
    var growing = entityRegistry.Entities
        .Select(x => x.GetComponent<Growable>())
        .Where(x => x && x.Enabled && !x.IsGrown && IsAlive(x))
        .Where(x => OnScreen(camera, x.Transform.position))
        .OrderBy(x => (x.Transform.position - eye).sqrMagnitude)
        .Take(MaxLabels);
    foreach (var growable in growing) {
      var (item, text, fill) = _pool.Count > 0 ? _pool.Pop() : CreateItem();
      underlay.Add(item);
      _shown.Add((growable, Foot(growable), item, text, fill));
    }
  }

  void Hide() {
    foreach (var (_, _, item, text, fill) in _shown) {
      underlay.Remove(item);
      _pool.Push((item, text, fill));
    }
    _shown.Clear();
  }

  static bool OnScreen(Camera camera, Vector3 position) {
    var v = camera.WorldToViewportPoint(position);
    return v.z > 0 && v.x > -ViewMargin && v.x < 1 + ViewMargin && v.y > -ViewMargin && v.y < 1 + ViewMargin;
  }

  /// <summary>A living plant: not dead (dried out, drowned) and not a stump left after cutting.</summary>
  static bool IsAlive(Growable growable) {
    var living = growable.GetComponent<LivingNaturalResource>();
    if (living && living.IsDead) {
      return false;
    }
    var cuttable = growable.GetComponent<Cuttable>();
    return !(cuttable && cuttable.Yielder && cuttable.Yielder.IsYieldRemoved);
  }

  /// <summary>Where the plant meets the ground: the centre of its tile at ground level.</summary>
  static Vector3 Foot(Growable growable) {
    var center = growable.GetComponent<BlockObjectCenter>();
    return center ? center.WorldCenterGrounded : growable.Transform.position;
  }

  (VisualElement item, Label text, VisualElement fill) CreateItem() {
    var item = visualElementLoader.LoadVisualElement("Game/StockpileOverlayItem").Q<VisualElement>("StockpileOverlayItem");
    // absolute, at the panel's corner: the translate below then puts it exactly on the plant (otherwise each label is
    // also pushed down by the ones added before it, and they drift as the camera moves)
    item.style.position = Position.Absolute;
    item.style.left = 0;
    item.style.top = 0;
    item.pickingMode = PickingMode.Ignore;
    item.Query<VisualElement>().ForEach(x => x.pickingMode = PickingMode.Ignore);
    item.Q<VisualElement>("Icon")?.ToggleDisplayStyle(false);
    item.Q<VisualElement>("SelectionButton")?.ToggleDisplayStyle(false);
    var fill = item.Q<VisualElement>("Progress");
    fill?.parent?.ToggleDisplayStyle(true);
    var text = item.Q<Label>("Stock");
    text?.ToggleDisplayStyle(false);  // only the bar
    return (item, text, fill);
  }
}
