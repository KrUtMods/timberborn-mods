using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Growing;
using Timberborn.Persistence;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace ForestCompost
{
    // Added to every tree and bush. A forester works compost into the soil of one tree at a
    // time; the tree then grows faster until FertilizedUntil (an in-game day number). The
    // growth itself is applied by CompostGrowthService.
    public class CompostTarget : BaseComponent, IAwakableComponent, IPersistentEntity, IPostLoadableEntity, IDeletableEntity
    {
        private static readonly ComponentKey TargetKey = new ComponentKey("CompostTarget");
        private static readonly PropertyKey<float> UntilKey = new PropertyKey<float>("FertilizedUntil");
        private static readonly PropertyKey<float> BonusKey = new PropertyKey<float>("GrowthBonus");

        private readonly IDayNightCycle _dayNightCycle;
        private readonly CompostGrowthService _growthService;
        private Growable? _growable;
        private GatherableYieldGrower? _yieldGrower;
        private float _yieldDays;
        private Gatherable? _gatherable;
        private LivingNaturalResource? _living;
        private DyingNaturalResource? _dying;

        public BlockObject BlockObject { get; private set; } = null!;
        public float FertilizedUntil { get; private set; } = -1f;
        public float GrowthBonus { get; private set; }
        // Set while a forester is on its way here, so two foresters don't pick the same tree.
        public object? ReservedBy { get; set; }

        public CompostTarget(IDayNightCycle dayNightCycle, CompostGrowthService growthService)
        {
            _dayNightCycle = dayNightCycle;
            _growthService = growthService;
        }

        public void Awake()
        {
            _growable = GetComponent<Growable>();
            _yieldGrower = GetComponent<GatherableYieldGrower>();
            _gatherable = GetComponent<Gatherable>();
            _living = GetComponent<LivingNaturalResource>();
            _dying = GetComponent<DyingNaturalResource>();
            GatherableSpec? gatherable = GetComponent<GatherableSpec>();
            _yieldDays = gatherable != null ? gatherable.YieldGrowthTimeInDays : 0f;
            BlockObject = GetComponent<BlockObject>();
        }

        private bool GrowingUp => _growable != null && _growable.GrowthInProgress && _growable.GrowthTimeInDays > 0f;

        // A grown tree or bush whose yield (berries, pine resin, maple syrup...) is growing back.
        // (Same conditions as the game's GatherableYieldGrower uses for growing the yield.)
        private bool YieldGrowing => _yieldGrower != null && _gatherable != null && _yieldDays > 0f
                                     && _growable != null && _growable.IsGrown
                                     && (_living == null || !_living.IsDead)
                                     && (_dying == null || !_dying.IsDying)
                                     && _gatherable.Yielder != null && !_gatherable.Yielder.IsYielding
                                     && _yieldGrower.GrowthProgress < 1f;

        // Compost helps it: still growing up, or growing its yield back.
        public bool Growing => GrowingUp || YieldGrowing;

        public float DaysLeft => Mathf.Max(0f, FertilizedUntil - _dayNightCycle.PartialDayNumber);

        public bool Fertilized => FertilizedUntil > _dayNightCycle.PartialDayNumber;

        // Still growing, not taken by another forester, and its compost runs out within the margin.
        public bool NeedsCompost(float marginDays) =>
            Growing && ReservedBy == null && FertilizedUntil - _dayNightCycle.PartialDayNumber < marginDays;

        public void Fertilize(float days, float growthBonus)
        {
            float now = _dayNightCycle.PartialDayNumber;
            FertilizedUntil = now + days;
            GrowthBonus = growthBonus;
            _growthService.Add(this);
        }

        // Extra growth for the part of [from, to] (day numbers) this tree was fertilized.
        public void ApplyGrowth(float from, float to)
        {
            float end = to < FertilizedUntil ? to : FertilizedUntil;
            if (end <= from) return;
            if (GrowingUp) _growable!.IncreaseGrowthProgress(GrowthBonus * (end - from) / _growable.GrowthTimeInDays);
            else if (YieldGrowing) _yieldGrower!.FastForwardGrowth(GrowthBonus * (end - from) / _yieldDays);
        }

        public void Save(IEntitySaver entitySaver)
        {
            if (FertilizedUntil < 0f) return;
            IObjectSaver saver = entitySaver.GetComponent(TargetKey);
            saver.Set(UntilKey, FertilizedUntil);
            saver.Set(BonusKey, GrowthBonus);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (!entityLoader.TryGetComponent(TargetKey, out IObjectLoader loader)) return;
            if (loader.Has(UntilKey)) FertilizedUntil = loader.Get(UntilKey);
            // A tree fertilized before the bonus was lowered gets the current bonus, not the one it was saved with.
            if (loader.Has(BonusKey)) GrowthBonus = Mathf.Min(loader.Get(BonusKey), CompostBlueprintProvider.GrowthBonus);
        }

        public void PostLoadEntity()
        {
            if (Fertilized) _growthService.Add(this);
        }

        public void DeleteEntity() => _growthService.Remove(this);
    }
}
