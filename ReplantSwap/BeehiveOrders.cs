// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Persistence;
using Timberborn.Planting;
using Timberborn.SingletonSystem;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace ReplantSwap;

/// <summary>
/// Beehives ordered on a tree or crop. Nothing is built while the plant is there, and as
/// soon as the plant has been harvested or cut, the ordinary beehive construction site is placed. The orders are saved
/// with the game.
/// </summary>
sealed class BeehiveOrders(ISingletonLoader singletonLoader, TemplateNameMapper templateNameMapper,
                           BlockValidator blockValidator, IBlockService blockService, PlantingService plantingService,
                           BlockObjectPlacerService blockObjectPlacerService)
    : ILoadableSingleton, ISaveableSingleton, IUpdatableSingleton {

  const float CheckInterval = 0.25f;  // seconds between looking for tiles that have become free

  static readonly SingletonKey Key = new("Timberborn.KrUt.ReplantSwap.BeehiveOrders");
  static readonly ListKey<string> OrdersKey = new("Orders");

  /// <summary>The instance of the running game, for the Harmony patches.</summary>
  internal static BeehiveOrders Instance;

  readonly Dictionary<Vector3Int, (string template, Placement placement)> _orders = new();
  // what the tile was marked for before the beehive was ordered, to give it back if the order is deleted
  readonly Dictionary<Vector3Int, string> _previousMarks = new();
  float _lastCheck;

  internal IReadOnlyDictionary<Vector3Int, (string template, Placement placement)> Orders => _orders;

  public void Load() {
    Instance = this;
    if (singletonLoader.TryGetSingleton(Key, out var loader)) {
      foreach (var entry in loader.Get(OrdersKey)) {
        var parts = entry.Split(';');
        var coordinates = new Vector3Int(Parse(parts[0]), Parse(parts[1]), Parse(parts[2]));
        var placement = new Placement(coordinates, (Orientation) Parse(parts[3]), new FlipMode(parts[4] == "1"));
        _orders[coordinates] = (parts[5], placement);
        if (parts.Length > 6) {
          _previousMarks[coordinates] = parts[6];
        }
      }
    }
  }

  public void Save(ISingletonSaver singletonSaver) {
    var entries = _orders.Values.Select(order => {
      var c = order.placement.Coordinates;
      return string.Join(";", Text(c.x), Text(c.y), Text(c.z), Text((int) order.placement.Orientation),
                         order.placement.FlipMode.IsFlipped ? "1" : "0", order.template)
             + (_previousMarks.TryGetValue(c, out var mark) ? ";" + mark : "");
    }).ToList();
    singletonSaver.GetSingleton(Key).Set(OrdersKey, entries);
  }

  /// <summary>Remembers a beehive for a tile that still has a plant on it.</summary>
  internal void Add(Blueprint template, Placement placement) {
    var coordinates = placement.Coordinates;
    if (plantingService.IsResourceAt(coordinates)) {
      _previousMarks[coordinates] = plantingService.GetResourceAt(coordinates);
    }
    // Without this, a farmer could plant the tile again as soon as the crop is harvested.
    plantingService.UnsetPlantingCoordinates(coordinates);
    _orders[coordinates] = (template.GetSpec<TemplateSpec>().TemplateName, placement);
  }

  /// <summary>The player deletes the waiting beehive: the tile is as it was before.</summary>
  internal void Delete(Vector3Int coordinates) {
    var hadMark = _previousMarks.TryGetValue(coordinates, out var mark);
    Cancel(coordinates);
    if (hadMark) {
      plantingService.SetPlantingCoordinates(coordinates, mark);
    }
  }

  internal void Cancel(Vector3Int coordinates) {
    _orders.Remove(coordinates);
    _previousMarks.Remove(coordinates);
  }

  public void UpdateSingleton() {
    if (_orders.Count == 0 || Time.unscaledTime - _lastCheck < CheckInterval) {
      return;
    }
    _lastCheck = Time.unscaledTime;
    foreach (var coordinates in _orders.Keys.ToList()) {
      var (templateName, placement) = _orders[coordinates];
      if (!templateNameMapper.TryGetTemplate(templateName, out var template) || TakenBySomethingElse(coordinates)) {
        Cancel(coordinates);
        continue;
      }
      var blueprint = template.Blueprint;
      var spec = blueprint.GetSpec<BlockObjectSpec>();
      if (blockValidator.BlocksValid(spec, placement)) {
        Cancel(coordinates);
        blockObjectPlacerService.GetMatchingPlacer(spec).Place(new EntitySetup.Builder(blueprint), placement);
      }
    }
  }

  /// <summary>Something that is not a plant stands on the tile now, so the order can never be carried out.</summary>
  bool TakenBySomethingElse(Vector3Int coordinates) {
    foreach (var blockObject in blockService.GetObjectsAt(coordinates)) {
      if (blockObject && !blockObject.Overridable && blockObject.GetComponent<PlantableSpec>() == null) {
        return true;
      }
    }
    return false;
  }

  static int Parse(string text) => int.Parse(text, CultureInfo.InvariantCulture);

  static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
