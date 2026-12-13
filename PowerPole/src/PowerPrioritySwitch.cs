using System.Collections.Generic;
using Timberborn.Automation;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Illumination;
using Timberborn.Persistence;
using Timberborn.PrioritySystem;
using Timberborn.WorldPersistence;

namespace PowerPole
{
    public record PowerPrioritySwitchSpec : ComponentSpec
    {
    }

    // An automation terminal, built like the game's own (Speaker, Indicator): connect an
    // input (Power Meter, Timer, Weather Station, Lever ...). While the input signal is on,
    // power poles in the same district only power buildings with at least the chosen
    // priority, and stop drawing power for the rest. The priority is set with the game's
    // own five priority buttons in the switch's panel.
    public class PowerPrioritySwitch : BaseComponent, IAwakableComponent, IPersistentEntity,
        IDuplicable<PowerPrioritySwitch>, IFinishedStateListener, IAutomatableNeeder, ITerminal, IPrioritizable
    {
        private static readonly ComponentKey SwitchKey = new ComponentKey("PowerPrioritySwitch");
        private static readonly PropertyKey<int> PriorityKey = new PropertyKey<int>("MinimumPriority");

        private readonly PowerPrioritySwitchRegistry _registry;
        private Automatable? _automatable;
        private DistrictBuilding? _districtBuilding;
        private IlluminatorToggle? _light;

        public Priority Priority { get; private set; } = Priority.High;
        public bool NeedsAutomatable => true;
        public bool SignalOn => _automatable != null && _automatable.State == ConnectionState.On;
        public DistrictCenter? District => _districtBuilding?.GetInstantOrConstructionDistrict();

        public PowerPrioritySwitch(PowerPrioritySwitchRegistry registry)
        {
            _registry = registry;
        }

        public void Awake()
        {
            _automatable = GetComponent<Automatable>();
            _districtBuilding = GetComponent<DistrictBuilding>();
            _light = GetComponent<Illuminator>()?.CreateToggle();
        }

        public void SetPriority(Priority priority) => Priority = priority;

        public void OnEnterFinishedState()
        {
            _registry.Add(this);
            Evaluate();
        }

        public void OnExitFinishedState()
        {
            _registry.Remove(this);
            _light?.Toggle(false);
        }

        // Called by the automation system when the input changes. Poles read the signal
        // themselves, so this only lights the switch up while it is cutting off power.
        public void Evaluate() => _light?.Toggle(SignalOn);

        public void DuplicateFrom(PowerPrioritySwitch source) => SetPriority(source.Priority);

        public void Save(IEntitySaver entitySaver)
        {
            entitySaver.GetComponent(SwitchKey).Set(PriorityKey, (int)Priority);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (entityLoader.TryGetComponent(SwitchKey, out IObjectLoader loader) && loader.Has(PriorityKey))
            {
                Priority = (Priority)loader.Get(PriorityKey);
            }
        }
    }

    // All finished priority switches, so poles can ask which cutoff applies in their district.
    public class PowerPrioritySwitchRegistry
    {
        private readonly HashSet<PowerPrioritySwitch> _switches = new HashSet<PowerPrioritySwitch>();

        public void Add(PowerPrioritySwitch powerSwitch) => _switches.Add(powerSwitch);

        public void Remove(PowerPrioritySwitch powerSwitch) => _switches.Remove(powerSwitch);

        // The strictest cutoff among the switches in this district whose signal is on, or null.
        public Priority? CutoffFor(DistrictCenter? district)
        {
            if (district == null) return null;
            Priority? cutoff = null;
            foreach (PowerPrioritySwitch powerSwitch in _switches)
            {
                if (!powerSwitch.SignalOn || powerSwitch.District != district) continue;
                if (cutoff == null || powerSwitch.Priority > cutoff.Value) cutoff = powerSwitch.Priority;
            }
            return cutoff;
        }
    }
}
