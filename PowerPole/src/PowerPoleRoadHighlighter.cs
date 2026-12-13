using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystemUI;
using Timberborn.EntitySystem;
using Timberborn.InputSystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace PowerPole
{
    // Draws one pole's reach: electrified road yellow (grey while the pole has no power),
    // boosted buildings outlined blue. Same technique as the game's own range highlighter
    // (BlockObjectBoundsDrawer, drawn every frame), so nothing is left behind afterwards.
    public class PowerPoleRangeDrawer
    {
        private static readonly Color RoadPowered = new Color(1f, 0.85f, 0.1f, 1f);
        private static readonly Color RoadUnpowered = new Color(0.55f, 0.55f, 0.55f, 1f);
        private static readonly Color Building = new Color(0.3f, 0.75f, 1f, 1f);

        private readonly BlockObjectBoundsDrawerFactory _factory;
        private BlockObjectBoundsDrawer? _poweredRoad;
        private BlockObjectBoundsDrawer? _unpoweredRoad;
        private BlockObjectBoundsDrawer? _building;

        public PowerPoleRangeDrawer(BlockObjectBoundsDrawerFactory factory)
        {
            _factory = factory;
        }

        public void Draw(PowerPole pole)
        {
            // Created on first use: the factory is ready only after the game has loaded.
            _poweredRoad ??= _factory.Create(RoadPowered);
            _unpoweredRoad ??= _factory.Create(RoadUnpowered);
            _building ??= _factory.Create(Building);

            BlockObjectBoundsDrawer road = pole.Powered ? _poweredRoad : _unpoweredRoad;
            foreach (var roadObject in pole.RoadObjects) road.DrawBounds(roadObject);
            // Blue: gets power. Grey: in range but cut off (low priority, priority switch or no power).
            foreach (Electrifiable target in pole.ElectrifiedBuildings)
            {
                (target.Share > 0f ? _building : _unpoweredRoad).DrawBounds(target.BlockObject);
            }
        }
    }

    // Selecting a pole shows its reach.
    public class PowerPoleRoadHighlighter : BaseComponent, IAwakableComponent, IUpdatableComponent, ISelectionListener
    {
        private readonly PowerPoleRangeDrawer _drawer;
        private PowerPole _pole = null!;

        public PowerPoleRoadHighlighter(PowerPoleRangeDrawer drawer)
        {
            _drawer = drawer;
        }

        public void Awake()
        {
            _pole = GetComponent<PowerPole>();
            DisableComponent();
        }

        public void OnSelect() => EnableComponent();

        public void OnUnselect() => DisableComponent();

        public void Update()
        {
            // While the key is held the overlay below already draws every pole.
            if (!PowerPoleRangeOverlay.KeyHeld) _drawer.Draw(_pole);
        }
    }

    // Holding the stockpile-overlay key (Tab by default) also shows every pole's reach.
    // We reuse the game's own key binding instead of adding one, so a player who rebinds
    // the overlay key gets the pole range on the same key.
    public class PowerPoleRangeOverlay : IUpdatableSingleton
    {
        private const string OverlayKey = "ShowStockpileOverlay";

        private readonly InputService _inputService;
        private readonly EntityComponentRegistry _registry;
        private readonly PowerPoleRangeDrawer _drawer;

        public static bool KeyHeld { get; private set; }

        public PowerPoleRangeOverlay(InputService inputService, EntityComponentRegistry registry, PowerPoleRangeDrawer drawer)
        {
            _inputService = inputService;
            _registry = registry;
            _drawer = drawer;
        }

        public void UpdateSingleton()
        {
            KeyHeld = _inputService.IsKeyHeld(OverlayKey);
            if (!KeyHeld) return;
            foreach (PowerPole pole in _registry.GetEnabled<PowerPole>())
            {
                _drawer.Draw(pole);
            }
        }
    }
}
