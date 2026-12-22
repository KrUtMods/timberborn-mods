// Timberborn Select & Delete (add-on for Custom Tools)
// License: CC0 1.0 Universal (public domain), see LICENSE

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Bindito.Core;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockObjectTools;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace SelectAndDelete;

/// <summary>
/// Ctrl+Z after deleting: puts the buildings and paths back.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A finished building whose pile of returned materials is still untouched comes back finished, with its
/// settings, and the materials are taken back from the pile (so nothing is gained). Goods that were stored in it go back
/// into it.</item>
/// <item>If the beavers already carried something away, or the building was still being built, it comes back as a
/// construction site (it has to be built again) and the pile is left alone.</item>
/// </list>
/// </remarks>
sealed partial class SelectAndDeleteTool {

  /// <summary>How far from the building to look for its pile; the game may move a pile a few tiles aside.</summary>
  const int PileSearchRadius = 3;

  ConstructionFactory _constructionFactory;
  IBlockService _blockService;

  /// <summary>Injects the dependencies for undoing deletions. It has to be public to work.</summary>
  [Inject]
  public void InjectDeletionUndoDependencies(ConstructionFactory constructionFactory, IBlockService blockService) {
    _constructionFactory = constructionFactory;
    _blockService = blockService;
  }

  /// <summary>Remembers objects that are about to be deleted, as one undo step.</summary>
  /// <param name="objects">The objects about to be deleted, top ones first (the order they are deleted in).</param>
  internal void RecordDeletion(IEnumerable<BlockObject> objects) {
    var list = objects.ToList();
    var step = BeginDeletionStep(list);
    var restore = new List<Action>();
    foreach (var blockObject in list) {
      CaptureForUndo(blockObject, restore, step);
    }
    PushDeletion(restore);
  }

  /// <summary>
  /// Everything deleted in one go is one undo step. The check for left-over goods runs once, after the whole step is
  /// back: buildings stacked on each other drop their piles in the same place, so one building's check would otherwise
  /// take away goods the next one still needs.
  /// </summary>
  internal sealed class DeletionStep {
    public List<DeletedBuilding> Buildings { get; } = [];
    public List<Vector3Int> Centers { get; } = [];
    public Dictionary<string, int> PilesBefore { get; set; } = new();
    public int Remaining { get; set; }
    public HashSet<BlockObject> Captured { get; } = [];
  }

  static readonly System.Reflection.FieldInfo LinkedField = FindLinkedField();

  static System.Reflection.FieldInfo FindLinkedField() {
    try {
      var type = AccessTools.TypeByName("Timberborn.LinkedBuildingSystem.LinkedBuilding");
      return type != null ? AccessTools.Field(type, "_linked") : null;
    } catch (Exception) {
      return null;
    }
  }

  /// <summary>
  /// The other half of a linked building (for example a lodge and its stairs): the game deletes both together, and
  /// finishes neither while the other is missing or unfinished.
  /// </summary>
  static BlockObject LinkedPartner(BlockObject blockObject) {
    if (LinkedField == null || !blockObject) {
      return null;
    }
    foreach (var component in blockObject.AllComponents) {
      if (component?.GetType().FullName == "Timberborn.LinkedBuildingSystem.LinkedBuilding") {
        var linked = LinkedField.GetValue(component) as BaseComponent;
        return linked ? linked.GetComponent<BlockObject>() : null;
      }
    }
    return null;
  }

  static IEnumerable<BlockObject> WithLinkedPartners(IEnumerable<BlockObject> objects) {
    var result = new List<BlockObject>();
    foreach (var blockObject in objects) {
      if (blockObject && !result.Contains(blockObject)) {
        result.Add(blockObject);
        var partner = LinkedPartner(blockObject);
        if (partner && !result.Contains(partner)) {
          result.Add(partner);
        }
      }
    }
    return result;
  }

  /// <summary>Starts a step: notes what lies in piles around these objects before any of them is deleted.</summary>
  internal DeletionStep BeginDeletionStep(IEnumerable<BlockObject> objects) {
    var step = new DeletionStep();
    foreach (var blockObject in WithLinkedPartners(objects)) {
      if (blockObject) {
        step.Centers.Add(blockObject.Placement.Coordinates);
      }
    }
    step.PilesBefore = PileTotals(AreaPiles(step.Centers));
    return step;
  }

  /// <summary>
  /// Remembers one object that is about to be deleted. Objects are deleted top ones first, so they are put back in the
  /// opposite order: each new one goes first in the list.
  /// </summary>
  internal void CaptureForUndo(BlockObject blockObject, List<Action> restore, DeletionStep step) {
    if (!blockObject || !step.Captured.Add(blockObject)) {
      return;
    }
    var deleted = DeletedBuilding.Capture(blockObject, _blockObjectPlacerService);
    if (deleted == null) {
      return;
    }
    step.Buildings.Add(deleted);
    step.Remaining++;
    RecoveredGoodsTracker.Watch(blockObject, deleted);
    restore.Insert(0, () => {
      try {
        Restore(deleted);
      } finally {
        if (--step.Remaining == 0) {
          FinishLinkedBuildings(step);
          RemoveExtraGoods(step);
        }
      }
    });
    // A linked partner is deleted by the game together with this one: remember it too.
    CaptureForUndo(LinkedPartner(blockObject), restore, step);
  }

  static readonly FieldInfo ValidatorsField = AccessTools.Field(typeof(ConstructionSite), "_constructionSiteValidators");
  static readonly MethodInfo BeaversOnSiteMethod = AccessTools.Method(typeof(ConstructionSite), "BlockedByBeaversOnSite");
  static readonly PropertyInfo FinishNotBlockedProperty =
      AccessTools.Property(typeof(ConstructionSite), "IsFinishNotBlocked");

  /// <summary>
  /// Finishes a building that came back finished: it has all its materials and build time. The game may still hold it
  /// back (beavers standing in it, or the site is blocked), but a moment ago it stood there finished, so only the
  /// game's own rules on what it stands on (validators) and linked partners are kept.
  /// </summary>
  static void FinishRestored(BlockObject restored, string name) {
    var site = restored.GetComponent<ConstructionSite>();
    if (site == null) {
      return;
    }
    site.FinishNow();
    if (!restored.IsUnfinished) {
      return;
    }
    bool? beavers = null, notBlocked = null, validatorsOk = null;
    try {
      beavers = BeaversOnSiteMethod?.Invoke(site, null) as bool?;
      notBlocked = FinishNotBlockedProperty?.GetValue(site) as bool?;
      if (ValidatorsField?.GetValue(site) is IEnumerable validators) {
        validatorsOk = validators.Cast<object>().All(v =>
            v.GetType().GetProperty("IsValid")?.GetValue(v) as bool? != false);
      }
    } catch (Exception e) {
      Debug.LogWarning($"[SelectAndDelete] Undo: checking {name} failed: {e.Message}");
    }
    Debug.Log($"[SelectAndDelete] Undo: {name} held back: inventory full {site.Inventory?.IsFull},"
              + $" build time {site.BuildTimeProgress:P0}, beavers on site {beavers}, on {site.IsOn},"
              + $" rules ok {validatorsOk}, partner ok {notBlocked}.");
    if (site.Inventory != null && site.Inventory.IsFull && site.BuildTimeProgress >= 1f
        && validatorsOk != false && notBlocked != false) {
      restored.MarkAsFinished();
      Debug.Log($"[SelectAndDelete] Undo: {name} finished anyway: {restored.IsFinished}.");
    }
  }

  /// <summary>Buildings that came back finished but were held back (a linked partner wasn't back yet): finish them.</summary>
  static void FinishLinkedBuildings(DeletionStep step) {
    foreach (var deleted in step.Buildings.Where(x => x.CameBackFinished && x.Restored && x.Restored.IsUnfinished)) {
      try {
        FinishRestored(deleted.Restored, deleted.Spec.Blueprint?.Name);
        Debug.Log($"[SelectAndDelete] Undo: {deleted.Spec.Blueprint?.Name} finished: {deleted.Restored.IsFinished}.");
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Undo: finishing {deleted.Spec.Blueprint?.Name} failed: {e.Message}");
      }
    }
  }

  void PushDeletion(List<Action> restore) {
    if (restore.Count > 0) {
      _undoStack.Add(("deletion", restore));
      if (_undoStack.Count > MaxUndoSteps) {
        _undoStack.RemoveAt(0);
      }
    }
  }

  void Restore(DeletedBuilding deleted) {
    var spec = deleted.Spec;
    if (!_blockValidator.BlocksValid(spec, deleted.Placement)) {
      throw new InvalidOperationException(
          $"can't put {spec.Blueprint?.Name} back at {deleted.Placement.Coordinates}, the spot is taken");
    }
    var piles = FindPiles(deleted);
    var materials = deleted.Materials();
    BlockObject restored;
    if (deleted.WasFinished && IsAvailable(piles, deleted.Recovered)) {
      TakeFromPiles(piles, materials);
      restored = _constructionFactory.CreateAsFinished(new EntitySetup.Builder(spec.Blueprint), deleted.Placement);
      if (restored && restored.IsUnfinished) {
        // The game holds back finishing some buildings for a moment (e.g. on upper floors). The materials are already
        // taken from the pile, so give the site all of them and all build time: it finishes as soon as it may.
        FinishRestored(restored, spec.Blueprint?.Name);
        Debug.Log($"[SelectAndDelete] Undo: {spec.Blueprint?.Name} can't be finished right away;"
                  + $" it has all materials and finishes by itself (finished now: {restored.IsFinished}).");
      }
      // Settings first: a warehouse only takes potatoes again once it is set to potatoes.
      RestoreSettings(restored, deleted);
      PutStoredGoodsBack(restored, deleted, piles);
      deleted.CameBackFinished = true;
      deleted.Restored = restored;
      Debug.Log($"[SelectAndDelete] Undo: {spec.Blueprint?.Name} is back as it was.");
    } else {
      restored = _constructionFactory.CreateAsUnfinished(new EntitySetup.Builder(spec.Blueprint), deleted.Placement);
      RestoreSettings(restored, deleted);
      Debug.Log($"[SelectAndDelete] Undo: {spec.Blueprint?.Name} is back as a construction site"
                + (deleted.WasFinished ? " (its materials were already carried away)." : "."));
    }
    DeletePilesIfEmpty(piles);
  }

  static void RestoreSettings(BlockObject restored, DeletedBuilding deleted) {
    if (!restored) {
      return;
    }
    try {
      deleted.RestoreSettings(restored);
    } catch (Exception e) {
      Debug.LogWarning($"[SelectAndDelete] Undo: settings of {restored.Name} couldn't be restored: {e.Message}");
    }
  }

  #region Piles of returned materials

  /// <summary>Piles in a wide area around buildings: wide enough for their own piles wherever the game put them.</summary>
  List<RecoveredGoodStack> AreaPiles(IEnumerable<Vector3Int> centers) {
    const int radius = PileSearchRadius + 3;
    var result = new HashSet<RecoveredGoodStack>();
    var size = _blockService.Size;
    foreach (var center in centers.Distinct()) {
      for (var x = Mathf.Max(0, center.x - radius); x <= Mathf.Min(size.x - 1, center.x + radius); x++) {
        for (var y = Mathf.Max(0, center.y - radius); y <= Mathf.Min(size.y - 1, center.y + radius); y++) {
          for (var z = Mathf.Max(0, center.z - 2); z <= Mathf.Min(size.z - 1, center.z + 2); z++) {
            foreach (var stack in _blockService.GetObjectsWithComponentAt<RecoveredGoodStack>(new Vector3Int(x, y, z))) {
              if (stack) {
                result.Add(stack);
              }
            }
          }
        }
      }
    }
    return result.ToList();
  }

  static Dictionary<string, int> PileTotals(IEnumerable<RecoveredGoodStack> piles) {
    var totals = new Dictionary<string, int>();
    foreach (var pile in piles) {
      foreach (var good in pile.Inventory.Stock) {
        totals[good.GoodId] = totals.GetValueOrDefault(good.GoodId) + good.Amount;
      }
    }
    return totals;
  }

  /// <summary>
  /// The safety net against getting goods for free, after a whole step is back: the piles around the buildings may not
  /// hold more than before they were deleted, plus the piles of buildings that came back as construction sites (those
  /// keep their returned materials). Anything above that is taken away, at most what the finished ones held and were
  /// made of.
  /// </summary>
  void RemoveExtraGoods(DeletionStep step) {
    var finished = step.Buildings.Where(x => x.CameBackFinished).ToList();
    if (finished.Count == 0) {
      return;
    }
    var piles = AreaPiles(step.Centers);
    var now = PileTotals(piles);
    var allowed = Sum(step.Buildings.Where(x => !x.CameBackFinished).SelectMany(x => x.Recovered))
        .ToDictionary(x => x.GoodId, x => x.Amount);
    var cap = Sum(finished.SelectMany(x => x.Recovered.Concat(x.StoredGoods.SelectMany(g => g.goods))))
        .ToDictionary(x => x.GoodId, x => x.Amount);
    var extra = new List<GoodAmount>();
    foreach (var (goodId, amount) in now) {
      var over = Mathf.Min(amount - step.PilesBefore.GetValueOrDefault(goodId) - allowed.GetValueOrDefault(goodId),
                           cap.GetValueOrDefault(goodId));
      if (over > 0) {
        extra.Add(new GoodAmount(goodId, over));
      }
    }
    if (extra.Count == 0) {
      return;
    }
    Debug.Log("[SelectAndDelete] Undo: taking away goods left over from the deletion: "
              + string.Join(", ", extra.Select(x => $"{x.Amount} {x.GoodId}")));
    TakeFromPiles(piles, extra);
    DeletePilesIfEmpty(piles);
  }

  /// <summary>The piles near the spots where the building's materials were dropped.</summary>
  List<RecoveredGoodStack> FindPiles(DeletedBuilding deleted) {
    var result = new HashSet<RecoveredGoodStack>();
    var size = _blockService.Size;
    foreach (var center in deleted.PileCoordinates.Concat([deleted.Placement.Coordinates]).Distinct()) {
      for (var x = center.x - PileSearchRadius; x <= center.x + PileSearchRadius; x++) {
        for (var y = center.y - PileSearchRadius; y <= center.y + PileSearchRadius; y++) {
          for (var z = center.z - 2; z <= center.z + 2; z++) {
            if (x < 0 || y < 0 || z < 0 || x >= size.x || y >= size.y || z >= size.z) {
              continue;
            }
            foreach (var stack in _blockService.GetObjectsWithComponentAt<RecoveredGoodStack>(new Vector3Int(x, y, z))) {
              if (stack) {
                result.Add(stack);
              }
            }
          }
        }
      }
    }
    // The building's own pile first (where its goods were dropped), so an older pile next to it isn't emptied instead.
    var dropped = deleted.PileCoordinates.Count > 0 ? deleted.PileCoordinates : [deleted.Placement.Coordinates];
    return result
        .OrderBy(x => {
          var at = x.GetComponent<BlockObject>().Coordinates;
          return dropped.Min(c => (c - at).sqrMagnitude);
        })
        .ToList();
  }

  /// <summary>Whether the piles still hold all these goods, none of them promised to a beaver already.</summary>
  static bool IsAvailable(List<RecoveredGoodStack> piles, IEnumerable<GoodAmount> goods) {
    foreach (var good in Sum(goods)) {
      var available = piles.Sum(x => x.Inventory.UnreservedAmountInStock(good.GoodId));
      if (available < good.Amount) {
        return false;
      }
    }
    return true;
  }

  static void TakeFromPiles(List<RecoveredGoodStack> piles, IEnumerable<GoodAmount> goods) {
    foreach (var good in Sum(goods)) {
      var left = good.Amount;
      foreach (var pile in piles) {
        if (left <= 0) {
          break;
        }
        var amount = Mathf.Min(left, pile.Inventory.UnreservedAmountInStock(good.GoodId));
        if (amount > 0) {
          pile.Inventory.TakeExisting(new GoodAmount(good.GoodId, amount));
          left -= amount;
        }
      }
    }
  }

  /// <summary>Moves the goods that were stored in the building from the pile back into it, as far as they fit.</summary>
  static void PutStoredGoodsBack(BlockObject restored, DeletedBuilding deleted, List<RecoveredGoodStack> piles) {
    var inventories = restored.GetComponent<Inventories>();
    if (inventories == null) {
      return;
    }
    var putBack = 0;
    var notPutBack = 0;
    foreach (var (inventoryName, stored) in deleted.StoredGoods) {
      var inventory = inventories.EnabledInventories.FirstOrDefault(x => x.ComponentName == inventoryName)
          ?? inventories.AllInventories.FirstOrDefault(x => x.ComponentName == inventoryName);
      if (inventory == null) {
        continue;
      }
      foreach (var good in stored) {
        var left = good.Amount;
        foreach (var pile in piles) {
          var amount = Mathf.Min(left, pile.Inventory.UnreservedAmountInStock(good.GoodId),
                                 inventory.UnreservedCapacity(good.GoodId));
          if (amount <= 0) {
            continue;
          }
          var goodAmount = new GoodAmount(good.GoodId, amount);
          pile.Inventory.TakeExisting(goodAmount);
          inventory.GiveExisting(goodAmount);
          left -= amount;
          if (left <= 0) {
            break;
          }
        }
        putBack += good.Amount - left;
        notPutBack += left;
      }
    }
    if (putBack + notPutBack > 0) {
      Debug.Log($"[SelectAndDelete] Undo: {putBack} stored goods put back"
                + (notPutBack > 0 ? $", {notPutBack} didn't fit and stay in the pile." : "."));
    }
  }

  static void DeletePilesIfEmpty(List<RecoveredGoodStack> piles) {
    foreach (var pile in piles) {
      try {
        if (pile && pile.Inventory.TotalAmountInStock == 0) {
          pile.Delete();
        }
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Removing an empty pile failed: {e.Message}");
      }
    }
  }

  static IEnumerable<GoodAmount> Sum(IEnumerable<GoodAmount> goods) =>
      goods.GroupBy(x => x.GoodId).Select(g => new GoodAmount(g.Key, g.Sum(x => x.Amount))).Where(x => x.Amount > 0);

  #endregion

  /// <summary>What is needed to put a deleted building back.</summary>
  internal sealed class DeletedBuilding {

    public BlockObjectSpec Spec { get; private init; }
    public Placement Placement { get; private init; }
    public bool WasFinished { get; private init; }
    public List<(string inventory, List<GoodAmount> goods)> StoredGoods { get; } = [];

    /// <summary>The goods the game dropped when it was deleted (filled in by <see cref="RecoveredGoodsTracker"/>).</summary>
    public List<GoodAmount> Recovered { get; } = [];
    public List<Vector3Int> PileCoordinates { get; } = [];

    /// <summary>
    /// Set while a building is turned: its goods go straight into the new one, so no pile is dropped. Each entry drops
    /// one of the held back piles after all.
    /// </summary>
    public List<Action> HeldBackDrops { get; set; }

    /// <summary>Set by undo when the building came back finished (its materials were taken from the pile).</summary>
    public bool CameBackFinished { get; set; }
    public BlockObject Restored { get; set; }

    List<(object component, int index)> _settings = [];
    GroupState _groupState;

    public static DeletedBuilding Capture(BlockObject blockObject, BlockObjectPlacerService placerService) {
      if (!blockObject) {
        return null;
      }
      var spec = blockObject.GetComponent<BlockObjectSpec>();
      if (spec == null || blockObject.GetComponent<ConstructionSite>() == null) {
        // Only things that are built (buildings, paths): trees, piles and the like are not put back.
        return null;
      }
      var placer = placerService.GetMatchingPlacer(spec);
      if (placer == null || placer is DefaultBlockObjectPlacer) {
        return null;
      }
      var deleted = new DeletedBuilding {
          Spec = spec,
          Placement = blockObject.Placement,
          WasFinished = blockObject.IsFinished,
          _settings = DuplicableComponents(blockObject).ToList(),
          _groupState = GroupState.Of(blockObject),
      };
      var inventories = blockObject.GetComponent<Inventories>();
      if (inventories != null && blockObject.IsFinished) {
        foreach (var inventory in inventories.EnabledInventories) {
          var stock = inventory.Stock.Where(x => x.Amount > 0).ToList();
          if (stock.Count > 0) {
            deleted.StoredGoods.Add((inventory.ComponentName, stock));
          }
        }
      }
      return deleted;
    }

    /// <summary>What the building itself was worth: the returned goods minus what was only stored in it.</summary>
    public List<GoodAmount> Materials() {
      var stored = StoredGoods.SelectMany(x => x.goods).GroupBy(x => x.GoodId)
          .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
      return Sum(Recovered)
          .Select(x => new GoodAmount(x.GoodId, Mathf.Max(0, x.Amount - stored.GetValueOrDefault(x.GoodId))))
          .Where(x => x.Amount > 0)
          .ToList();
    }

    /// <summary>
    /// Copies the old building's settings (recipe, goods, priorities, workers, ...) onto the new one, the same way the
    /// game's "copy settings" does.
    /// </summary>
    public void RestoreSettings(BlockObject restored) {
      foreach (var (source, index) in _settings) {
        try {
          var target = restored.AllComponents.OfType<object>().Where(x => x.GetType() == source.GetType())
              .ElementAtOrDefault(index);
          if (target == null) {
            continue;
          }
          var duplicable = source.GetType().GetInterfaces()
              .First(x => x.IsGenericType && x.GetGenericTypeDefinition().Name == "IDuplicable`1");
          duplicable.GetMethod("DuplicateFrom")!.Invoke(target, [source]);
        } catch (Exception e) {
          Debug.LogWarning(
              $"[SelectAndDelete] Undo: couldn't restore {source.GetType().Name}: {e.InnerException?.Message ?? e.Message}");
        }
      }
      // The basic settings come from a snapshot taken before deleting, in case a copy above went wrong.
      try {
        _groupState.ApplyTo(restored);
      } catch (Exception e) {
        Debug.LogWarning($"[SelectAndDelete] Undo: couldn't restore the basic settings: {e.Message}");
      }
    }

    /// <summary>
    /// The components that hold settings, taken before deleting: the game empties the building's component list when it
    /// deletes it, but the components themselves keep their values.
    /// </summary>
    static IEnumerable<(object component, int index)> DuplicableComponents(BlockObject blockObject) {
      var seen = new Dictionary<Type, int>();
      foreach (var component in blockObject.AllComponents.OfType<object>().ToList()) {
        if (component == null) {
          continue;
        }
        var type = component.GetType();
        if (component is Timberborn.Buildings.PausableBuilding) {
          continue; // Its copy needs the old building; pause is restored from the snapshot instead.
        }
        var index = seen.GetValueOrDefault(type);
        seen[type] = index + 1;
        if (type.GetInterfaces().Any(x => x.IsGenericType && x.GetGenericTypeDefinition().Name == "IDuplicable`1")) {
          yield return (component, index);
        }
      }
    }
  }
}

/// <summary>
/// Listens in on the game while it drops a deleted building's materials, so undo knows which goods went into the pile
/// and where.
/// </summary>
sealed class RecoveredGoodsTracker : ILoadableSingleton, IUnloadableSingleton {

  const string HarmonyId = "Timberborn.KrUt.SelectAndDelete.RecoveredGoods";

  static readonly ConditionalWeakTable<BlockObject, SelectAndDeleteTool.DeletedBuilding> Watched = new();
  static SelectAndDeleteTool.DeletedBuilding _current;

  Harmony _harmony;

  /// <summary>Whether the mod gets to know (and can hold back) the goods of deleted buildings.</summary>
  public static bool IsActive => Harmony.HasAnyPatches(HarmonyId);

  public static void Watch(BlockObject blockObject, SelectAndDeleteTool.DeletedBuilding deleted) => Watched.AddOrUpdate(blockObject, deleted);

  public void Load() {
    if (Harmony.HasAnyPatches(HarmonyId)) {
      return;
    }
    var prepare = AccessTools.Method("Timberborn.RecoveredGoodSystem.BuildingGoodsRecoveryService:PrepareToSpawning");
    var addGoods = AccessTools.Method("Timberborn.RecoveredGoodSystem.RecoveredGoodStackSpawner:AddAwaitingGoods");
    if (prepare == null || addGoods == null) {
      Debug.LogWarning("[SelectAndDelete] Can't follow returned materials in this game version: undo will rebuild"
                       + " deleted buildings as construction sites.");
      return;
    }
    _harmony = new Harmony(HarmonyId);
    _harmony.Patch(prepare, prefix: new HarmonyMethod(typeof(RecoveredGoodsTracker), nameof(PreparePrefix)),
                   finalizer: new HarmonyMethod(typeof(RecoveredGoodsTracker), nameof(PrepareFinalizer)));
    _harmony.Patch(addGoods, prefix: new HarmonyMethod(typeof(RecoveredGoodsTracker), nameof(AddGoodsPrefix)));
  }

  public void Unload() {
    _harmony?.UnpatchAll(HarmonyId);
    _harmony = null;
    _current = null;
  }

  static void PreparePrefix(object deconstructible) {
    _current = null;
    var blockObject = (deconstructible as BaseComponent)?.GetComponent<BlockObject>();
    if (blockObject != null && Watched.TryGetValue(blockObject, out var deleted)) {
      _current = deleted;
    }
  }

  static Exception PrepareFinalizer(Exception __exception) {
    _current = null;
    return __exception;
  }

  static bool AddGoodsPrefix(object __instance, MethodBase __originalMethod, Vector3Int position,
                             IEnumerable<GoodAmount> recoveredGoods) {
    if (_current == null || recoveredGoods == null) {
      if (recoveredGoods != null) {
        Debug.Log($"[SelectAndDelete] Goods dropped at {position} by something not followed: "
                  + string.Join(", ", recoveredGoods.Select(x => $"{x.Amount} {x.GoodId}")));
      }
      return true;
    }
    var goods = recoveredGoods.ToList();
    if (_current.HeldBackDrops != null) {
      _current.HeldBackDrops.Add(() => __originalMethod.Invoke(__instance, [position, goods]));
      return false;
    }
    _current.Recovered.AddRange(goods);
    _current.PileCoordinates.Add(position);
    return true;
  }
}
