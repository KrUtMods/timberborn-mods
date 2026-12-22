using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BonusSystem;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.MechanicalSystem;
using Timberborn.Persistence;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;

namespace PowerPole
{
    // Added to every workplace. Buildings that use power themselves (a MechanicalNode) still need their
    // shafts for that power as usual, and get the pole's bonus on top (user decision 2026-12-11).
    // Several poles may cover the same building; the bonus is applied once, and exactly one
    // of them (the Owner) pays the building's power. The owner stays the same until it stops
    // covering the building or loses power; then another covering pole takes over.
    // Each building also has its own switch (in its panel): with it off, the building gets no bonus and no pole pays
    // for it. It is saved, and copied with the building's settings. A paused pole turns off all its buildings, but each
    // keeps its own setting for when the pole runs again.
    public class Electrifiable : BaseComponent, IAwakableComponent, IPersistentEntity, IDuplicable<Electrifiable>
    {
        private static readonly ComponentKey SaveKey = new ComponentKey("KrUt.PowerPole.Electrifiable");
        private static readonly PropertyKey<bool> EnabledKey = new PropertyKey<bool>("PoleEnabled");

        private const string WorkingSpeed = "WorkingSpeed";
        private const string MovementSpeed = "MovementSpeed";
        private const string CarryingCapacity = "CarryingCapacity";

        private readonly HashSet<PowerPole> _sources = new HashSet<PowerPole>();
        // Finished poles whose powered road reaches this building, powered or not (the panel shows the switch then).
        private readonly HashSet<PowerPole> _coveredBy = new HashSet<PowerPole>();
        private Workplace _workplace = null!;
        private List<(string bonus, float amount)> _bonuses = new List<(string, float)>();
        // The share of the full bonus that is applied right now: the best power efficiency
        // among the poles covering this building (1 = fully powered network).
        private float _scale;

        public bool CanBeElectrified { get; private set; }
        public bool Electrified => _sources.Count > 0;
        public PowerPole? Owner { get; private set; }
        // The building's own power switch (on by default).
        public bool PoleEnabled { get; private set; } = true;
        public bool Covered => _coveredBy.Count > 0;
        public BlockObject BlockObject { get; private set; } = null!;
        private WorkplacePriority? _priority;
        // The building's own workplace priority: a Power Priority Switch cuts off buildings below its setting.
        public Priority Priority => _priority != null ? _priority.Priority : Priority.Normal;
        // Share of the full bonus applied right now (0 to 1).
        public float Share => Electrified ? _scale : 0f;
        // Power is paid per worker who is doing their job right now, the same test the game uses to switch off a
        // workshop's own power use (WorkplacePowerConsumptionSwitch). A paused building has no assigned workers.
        public int WorkersOnTheJob
        {
            get
            {
                int count = 0;
                foreach (Worker worker in _workplace.AssignedWorkers)
                {
                    if (worker.JobRunning) count++;
                }
                return count;
            }
        }

        public void Awake()
        {
            _workplace = GetComponent<Workplace>();
            BlockObject = GetComponent<BlockObject>();
            _priority = GetComponent<WorkplacePriority>();
            // Power generators (Power Wheel, water wheels, windmills...) make the power: no bonus for them (user 2026-12-12).
            MechanicalNodeSpec? node = GetComponent<MechanicalNodeSpec>();
            CanBeElectrified = node == null || node.PowerOutput <= 0;
        }

        public void SetPoleEnabled(bool enabled)
        {
            if (enabled == PoleEnabled) return;
            PoleEnabled = enabled;
            foreach (PowerPole pole in _sources) pole.UpdateDraw();
            RefreshScale();
        }

        public void SetCovered(PowerPole pole, bool covered)
        {
            if (covered) _coveredBy.Add(pole);
            else _coveredBy.Remove(pole);
        }

        public void DuplicateFrom(Electrifiable source) => SetPoleEnabled(source.PoleEnabled);

        public void Save(IEntitySaver entitySaver)
        {
            if (!PoleEnabled) entitySaver.GetComponent(SaveKey).Set(EnabledKey, false);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (entityLoader.TryGetComponent(SaveKey, out IObjectLoader loader) && loader.Has(EnabledKey))
            {
                PoleEnabled = loader.Get(EnabledKey);
            }
        }

        public void AddSource(PowerPole pole)
        {
            bool was = Electrified;
            _sources.Add(pole);
            if (Owner == null) SetOwner(pole);
            if (!was && Electrified)
            {
                _bonuses = BonusesFor(pole.Spec);
                _scale = BestEfficiency();
                foreach (Worker worker in _workplace.AssignedWorkers) Apply(worker, true);
                _workplace.WorkerAssigned += OnWorkerAssigned;
                _workplace.WorkerUnassigned += OnWorkerUnassigned;
            }
            else
            {
                RefreshScale();
            }
        }

        // Called when a covering pole's power efficiency changes.
        public void RefreshScale()
        {
            if (!Electrified) return;
            float scale = BestEfficiency();
            if (scale == _scale) return;
            foreach (Worker worker in _workplace.AssignedWorkers) Apply(worker, false);
            _scale = scale;
            foreach (Worker worker in _workplace.AssignedWorkers) Apply(worker, true);
        }

        // Only the owner pays for this building, so its network decides how much of the bonus applies.
        private float BestEfficiency() => PoleEnabled ? Owner?.ShareFor(this) ?? 0f : 0f;

        private PowerPole? PickOwner()
        {
            PowerPole? best = null;
            foreach (PowerPole source in _sources)
            {
                if (best == null || source.Efficiency > best.Efficiency) best = source;
            }
            return best;
        }

        private void SetOwner(PowerPole? owner)
        {
            if (owner == Owner) return;
            PowerPole? old = Owner;
            Owner = owner;
            old?.UpdateDraw();
            owner?.UpdateDraw();
        }

        public void RemoveSource(PowerPole pole)
        {
            bool was = Electrified;
            _sources.Remove(pole);
            if (Owner == pole) SetOwner(PickOwner());
            if (was && !Electrified)
            {
                _workplace.WorkerAssigned -= OnWorkerAssigned;
                _workplace.WorkerUnassigned -= OnWorkerUnassigned;
                foreach (Worker worker in _workplace.AssignedWorkers) Apply(worker, false);
                _scale = 0f;
            }
            else
            {
                RefreshScale();
            }
        }

        private void OnWorkerAssigned(object sender, WorkerChangedEventArgs e) => Apply(e.Worker, true);

        private void OnWorkerUnassigned(object sender, WorkerChangedEventArgs e) => Apply(e.Worker, false);

        private void Apply(Worker worker, bool add)
        {
            BonusManager bonusManager = worker.GetComponent<BonusManager>();
            if (bonusManager == null) return;
            foreach ((string bonus, float amount) in _bonuses)
            {
                float scaled = amount * _scale;
                if (scaled == 0f) continue;
                if (add) bonusManager.AddBonus(bonus, scaled);
                else bonusManager.RemoveBonus(bonus, scaled);
            }
        }

        // The bonuses applied right now (already scaled by the power share), for the panel.
        public IEnumerable<(string bonus, float amount)> CurrentBonuses
        {
            get
            {
                if (!Electrified) yield break;
                foreach ((string bonus, float amount) in _bonuses) yield return (bonus, amount * _scale);
            }
        }

        public IEnumerable<(string bonus, float amount)> FullBonuses =>
            Owner != null ? BonusesFor(Owner.Spec) : new List<(string, float)>();

        // Which bonus a building gets depends on what its workers do.
        private List<(string, float)> BonusesFor(PowerPoleSpec spec)
        {
            string name = GetComponent<TemplateSpec>()?.TemplateName ?? "";
            if (name.StartsWith("BuildersHut") || name.StartsWith("DistrictCenter"))
            {
                return new List<(string, float)>
                {
                    (MovementSpeed, spec.BuilderSpeedBonus),
                    (WorkingSpeed, spec.BuilderSpeedBonus),
                };
            }
            if (name.StartsWith("HaulingPost"))
            {
                return new List<(string, float)>
                {
                    (MovementSpeed, spec.HaulerMovementBonus),
                    (CarryingCapacity, spec.HaulerCarryingBonus),
                };
            }
            return new List<(string, float)> { (WorkingSpeed, spec.DefaultWorkingSpeedBonus) };
        }
    }
}
