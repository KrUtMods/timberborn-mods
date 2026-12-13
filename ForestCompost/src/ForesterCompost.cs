using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.BuildingsNavigation;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace ForestCompost
{
    // Added to the game's Forester blueprints (CompostBlueprintProvider).
    public record ForesterCompostSpec : ComponentSpec
    {
        // Compost the forester's store holds (filled by haulers).
        [Serialize] public int Capacity { get; init; }
        // Growing trees and bushes one compost is enough for.
        [Serialize] public int TreesPerCompost { get; init; }
        // How long one tree stays fertilized.
        [Serialize] public float DaysPerTree { get; init; }
        // 0.5 = grows 50 % faster while fertilized.
        [Serialize] public float GrowthBonus { get; init; }
        // Work at each tree (hours, before the worker's speed bonuses).
        [Serialize] public float HoursPerTree { get; init; }
        // A tree whose compost runs out within this many days counts as needing more.
        [Serialize] public float RefreshMarginDays { get; init; }
    }

    // The forester's compost store, its fertilize-first setting, and which trees need compost.
    public class ForesterCompost : BaseComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity, IRegisteredComponent,
        IDuplicable<ForesterCompost>
    {
        public const string CompostId = "Compost";
        private static readonly ComponentKey ForesterKey = new ComponentKey("ForesterCompost");
        private static readonly PropertyKey<bool> PrioritizedKey = new PropertyKey<bool>("FertilizingPrioritized");

        private readonly IBlockService _blockService;
        private BuildingTerrainRange? _range;

        public ForesterCompostSpec Spec { get; private set; } = null!;
        public Inventory Inventory { get; private set; } = null!;
        public Workplace Workplace { get; private set; } = null!;
        // Like the farmhouse's plant-first / harvest-first: when true, fertilize before planting.
        public bool FertilizingPrioritized { get; private set; }

        public ForesterCompost(IBlockService blockService)
        {
            _blockService = blockService;
        }

        public void Awake()
        {
            Spec = GetComponent<ForesterCompostSpec>();
            Workplace = GetComponent<Workplace>();
            _range = GetComponent<BuildingTerrainRange>();
        }

        public void InitializeInventory(Inventory inventory) => Inventory = inventory;

        public void OnEnterFinishedState() => Inventory.Enable();

        public void OnExitFinishedState() => Inventory.Disable();

        public void PrioritizeFertilizing() => FertilizingPrioritized = true;

        public void PrioritizePlanting() => FertilizingPrioritized = false;

        public int CompostInStock => Inventory != null ? Inventory.AmountInStock(CompostId) : 0;

        public bool HasCompost => Inventory != null && Inventory.UnreservedAmountInStock(CompostId) > 0;

        public void TakeCompost() => Inventory.TakeConsumed(new GoodAmount(CompostId, 1));

        public IEnumerable<CompostTarget> TargetsInRange()
        {
            if (_range == null) yield break;
            foreach (Vector3Int coordinates in _range.GetRange())
            {
                CompostTarget target = _blockService.GetBottomObjectComponentAt<CompostTarget>(coordinates);
                if (target != null) yield return target;
            }
        }

        // The trees one trip should cover: the one nearest to the worker, then each next
        // nearest to the previous one, so the beaver walks a short round.
        public List<CompostTarget> PlanTrip(Vector3 from)
        {
            var candidates = new List<CompostTarget>();
            foreach (CompostTarget target in TargetsInRange())
            {
                if (target.NeedsCompost(Spec.RefreshMarginDays)) candidates.Add(target);
            }
            var trip = new List<CompostTarget>();
            Vector3 position = from;
            while (trip.Count < Spec.TreesPerCompost && candidates.Count > 0)
            {
                int best = 0;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float d = (candidates[i].Transform.position - position).sqrMagnitude;
                    if (d < bestDistance) { bestDistance = d; best = i; }
                }
                trip.Add(candidates[best]);
                position = candidates[best].Transform.position;
                candidates.RemoveAt(best);
            }
            return trip;
        }

        public void DuplicateFrom(ForesterCompost source) => FertilizingPrioritized = source.FertilizingPrioritized;

        public void Save(IEntitySaver entitySaver)
        {
            entitySaver.GetComponent(ForesterKey).Set(PrioritizedKey, FertilizingPrioritized);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (entityLoader.TryGetComponent(ForesterKey, out IObjectLoader loader) && loader.Has(PrioritizedKey))
            {
                FertilizingPrioritized = loader.Get(PrioritizedKey);
            }
        }
    }

    // Gives the forester an input store for compost that haulers fill, like the game does
    // for its good-consuming buildings.
    public class ForesterCompostInventoryInitializer : IDedicatedDecoratorInitializer<ForesterCompost, Inventory>
    {
        private readonly InventoryInitializerFactory _factory;

        public ForesterCompostInventoryInitializer(InventoryInitializerFactory factory)
        {
            _factory = factory;
        }

        public void Initialize(ForesterCompost subject, Inventory decorator)
        {
            int capacity = subject.GetComponent<ForesterCompostSpec>().Capacity;
            InventoryInitializer initializer = _factory.Create(decorator, capacity, "ForesterCompost");
            initializer.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(ForesterCompost.CompostId), capacity));
            initializer.Initialize();
            subject.InitializeInventory(decorator);
        }
    }
}
