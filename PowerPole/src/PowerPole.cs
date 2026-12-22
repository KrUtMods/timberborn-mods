using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.MechanicalSystem;
using Timberborn.PathSystem;
using Timberborn.PrioritySystem;
using Timberborn.TickSystem;
using UnityEngine;

namespace PowerPole
{
    public record PowerPoleSpec : ComponentSpec
    {
        // How far power travels along the road from the pole, in road tiles.
        [Serialize] public int RoadRange { get; init; }
        // Workers in an ordinary electrified workplace (farmhouse, lumberjack, gatherer...).
        [Serialize] public float DefaultWorkingSpeedBonus { get; init; }
        // Builders (Builders' Hut, District Center): movement and working speed.
        [Serialize] public float BuilderSpeedBonus { get; init; }
        // Haulers (Hauling Post).
        [Serialize] public float HaulerMovementBonus { get; init; }
        [Serialize] public float HaulerCarryingBonus { get; init; }
    }

    // Anno-style: the road is the wire. From the road tiles next to the pole, power
    // spreads along connected road for RoadRange tiles. Every workplace whose entrance
    // opens onto an electrified road tile (also ones that run on shaft power themselves) is
    // electrified while the pole is powered. Power draw grows per electrified building.
    public class PowerPole : TickableComponent, IAwakableComponent, IFinishedStateListener, IRegisteredComponent
    {
        // Rescan the road network every this many ticks (cheap: a short breadth-first walk).
        private const int RescanInterval = 60;
        // Recount the draw this often (also catches priority switch changes).
        private const int ShareInterval = 10;

        private static readonly Vector3Int[] Sideways =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
        };

        private readonly IBlockService _blockService;
        private readonly PowerPrioritySwitchRegistry _switches;
        private DistrictBuilding? _districtBuilding;
        private readonly Dictionary<Electrifiable, float> _shares = new Dictionary<Electrifiable, float>();
        private readonly List<Electrifiable> _owned = new List<Electrifiable>();
        private int _ticksToShare;
        private PowerPoleSpec _spec = null!;
        private BlockObject _blockObject = null!;
        private MechanicalBuilding _mechanicalBuilding = null!;
        private MechanicalNode _mechanicalNode = null!;

        private readonly HashSet<Electrifiable> _electrified = new HashSet<Electrifiable>();
        private readonly HashSet<Vector3Int> _roadTiles = new HashSet<Vector3Int>();
        private readonly List<BlockObject> _roadObjects = new List<BlockObject>();
        private bool _powered;
        private int _ticksToRescan;

        public PowerPoleSpec Spec => _spec;
        public IReadOnlyCollection<Vector3Int> ElectrifiedRoad => _roadTiles;
        public int ElectrifiedCount => _electrified.Count;
        // Buildings this pole actually pays for (a building covered by several poles is paid by one).
        public int PaidCount { get; private set; }
        // Workers on the job in those buildings right now: the pole draws PowerInput (20 hp) for each.
        public int PaidWorkers { get; private set; }
        public IReadOnlyList<BlockObject> RoadObjects => _roadObjects;
        public IEnumerable<Electrifiable> ElectrifiedBuildings => _electrified;
        public bool Powered => _powered;
        // What the last scan found by the road, for the pole's panel: buildings whose door opens onto it that use
        // power themselves (they keep their shafts), and ones that aren't workplaces (houses, storage...).
        public int SkippedPowered { get; private set; }
        public int SkippedNotWorkplace { get; private set; }
        // Share of the full bonus this pole gives: the network's power efficiency
        // (supply / demand, capped at 1), rounded to 5 % steps so small swings don't churn bonuses.
        public float Efficiency { get; private set; }

        public PowerPole(IBlockService blockService, PowerPrioritySwitchRegistry switches)
        {
            _blockService = blockService;
            _switches = switches;
        }

        // Lowest priority this pole powers right now (a priority switch in the district with its signal on), or null.
        public Priority? Cutoff => _switches.CutoffFor(_districtBuilding?.GetInstantOrConstructionDistrict());

        // Share of the full bonus a building owned by this pole gets (0 when cut off or short of power).
        public float ShareFor(Electrifiable target) => _shares.TryGetValue(target, out float share) ? share : 0f;

        public void Awake()
        {
            _spec = GetComponent<PowerPoleSpec>();
            _blockObject = GetComponent<BlockObject>();
            _mechanicalBuilding = GetComponent<MechanicalBuilding>();
            _mechanicalNode = GetComponent<MechanicalNode>();
            _districtBuilding = GetComponent<DistrictBuilding>();
            DisableComponent();
        }

        public void OnEnterFinishedState()
        {
            _ticksToRescan = 0;
            EnableComponent();
        }

        public void OnExitFinishedState()
        {
            SetPowered(false);
            foreach (Electrifiable target in _electrified) target.SetCovered(this, false);
            _electrified.Clear();
            _roadTiles.Clear();
            _roadObjects.Clear();
            DisableComponent();
        }

        public override void Tick()
        {
            if (--_ticksToRescan <= 0)
            {
                _ticksToRescan = RescanInterval;
                Rescan();
            }
            SetPowered(_mechanicalBuilding.ActiveAndPowered);
            UpdateEfficiency();
            if (--_ticksToShare <= 0)
            {
                _ticksToShare = ShareInterval;
                UpdateDraw();
            }
        }

        private void UpdateEfficiency()
        {
            float efficiency = _powered ? NetworkEfficiency() : 0f;
            if (efficiency == Efficiency) return;
            Efficiency = efficiency;
            UpdateDraw();
        }

        // A network that only has batteries reports 0 while nothing draws from it. The pole draws nothing when nobody
        // works, so treat "no demand" as fully supplied.
        private float NetworkEfficiency()
        {
            if (_mechanicalNode.Graph.PowerDemand <= 0) return 1f;
            return Mathf.Round(Mathf.Clamp01(_mechanicalNode.PowerEfficiency) * 20f) / 20f;
        }

        // While the pole is being placed: fills RoadObjects and the given set with what a pole on this spot would
        // reach. Only looks; no building is changed.
        public void ScanFromPreview(HashSet<Electrifiable> found)
        {
            WalkRoad();
            found.Clear();
            FindBuildings(found, new HashSet<BlockObject>(), new HashSet<BlockObject>());
        }

        private void Rescan()
        {
            WalkRoad();
            var found = new HashSet<Electrifiable>();
            var skippedPowered = new HashSet<BlockObject>();
            var skippedOther = new HashSet<BlockObject>();
            FindBuildings(found, skippedPowered, skippedOther);
            foreach (Electrifiable gone in _electrified)
            {
                if (found.Contains(gone)) continue;
                gone.SetCovered(this, false);
                if (_powered) gone.RemoveSource(this);
            }
            foreach (Electrifiable added in found)
            {
                if (_electrified.Contains(added)) continue;
                added.SetCovered(this, true);
                if (_powered) added.AddSource(this);
            }
            _electrified.Clear();
            _electrified.UnionWith(found);
            SkippedPowered = skippedPowered.Count;
            SkippedNotWorkplace = skippedOther.Count;
            UpdateDraw();
        }

        // Finished buildings whose door opens onto the road tiles of the last walk.
        private void FindBuildings(HashSet<Electrifiable> found, HashSet<BlockObject> skippedPowered, HashSet<BlockObject> skippedOther)
        {
            foreach (Vector3Int road in _roadTiles)
            {
                foreach (Vector3Int side in Sideways)
                {
                    foreach (BlockObject blockObject in _blockService.GetObjectsAt(road + side))
                    {
                        // PositionedEntrance.Coordinates is the tile in front of the door (where the road
                        // is); DoorstepCoordinates is the building's own edge tile behind it.
                        if (!blockObject.HasEntrance) continue;
                        PositionedEntrance entrance = blockObject.PositionedEntrance;
                        if (entrance.Coordinates != road && entrance.DoorstepCoordinates != road) continue;
                        if (blockObject == _blockObject) continue;
                        // Construction sites get no power and cost none: only finished buildings are powered.
                        if (!blockObject.IsFinished) continue;
                        Electrifiable? target = blockObject.GetComponent<Electrifiable>();
                        if (target != null && target.CanBeElectrified) found.Add(target);
                        else if (blockObject.GetComponent<MechanicalNode>() != null) skippedPowered.Add(blockObject);
                        else skippedOther.Add(blockObject);
                    }
                }
            }
        }

        // Draw = PowerInput x workers on the job in the buildings this pole owns and powers; the pole itself draws
        // nothing. So an unstaffed or paused building costs nothing, nor does one whose workers are off for the day.
        // Also not paid for: buildings switched off in their own panel, and ones below a priority switch's cutoff. When the network is short, every paid building gets the same share of its bonus
        // (the network's power efficiency); the building's priority no longer matters for that.
        public void UpdateDraw()
        {
            Priority? cutoff = Cutoff;
            _owned.Clear();
            foreach (Electrifiable target in _electrified)
            {
                if (target.Owner == this && target.PoleEnabled && (cutoff == null || target.Priority >= cutoff.Value))
                {
                    _owned.Add(target);
                }
            }
            PaidCount = _owned.Count;
            int workers = 0;
            foreach (Electrifiable target in _owned) workers += target.WorkersOnTheJob;
            PaidWorkers = workers;
            _mechanicalNode.SetInputMultiplier(workers);

            float share = _powered ? Efficiency : 0f;
            _shares.Clear();
            foreach (Electrifiable target in _owned) _shares[target] = share;
            foreach (Electrifiable target in _electrified) target.RefreshScale();
        }

        // Breadth-first walk over road tiles, starting next to the pole.
        private void WalkRoad()
        {
            _roadTiles.Clear();
            _roadObjects.Clear();
            var queue = new Queue<(Vector3Int tile, int distance)>();
            Vector3Int origin = _blockObject.Coordinates;
            foreach (Vector3Int side in Sideways)
            {
                TryEnqueue(origin + side, 1, queue);
            }
            while (queue.Count > 0)
            {
                (Vector3Int tile, int distance) = queue.Dequeue();
                if (distance >= _spec.RoadRange) continue;
                foreach (Vector3Int side in Sideways)
                {
                    // Same level, or one up/down for stairs and ramps.
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        TryEnqueue(tile + side + new Vector3Int(0, 0, dz), distance + 1, queue);
                    }
                }
            }
        }

        private void TryEnqueue(Vector3Int tile, int distance, Queue<(Vector3Int, int)> queue)
        {
            if (_roadTiles.Contains(tile)) return;
            BlockObject? road = RoadAt(tile);
            if (road == null) return;
            _roadTiles.Add(tile);
            _roadObjects.Add(road);
            queue.Enqueue((tile, distance));
        }

        private BlockObject? RoadAt(Vector3Int tile)
        {
            foreach (BlockObject blockObject in _blockService.GetObjectsAt(tile))
            {
                if (blockObject.IsFinished && blockObject.GetComponent<PathSpec>() != null) return blockObject;
            }
            return null;
        }

        private void SetPowered(bool powered)
        {
            if (powered == _powered) return;
            _powered = powered;
            Efficiency = powered ? NetworkEfficiency() : 0f;
            foreach (Electrifiable target in _electrified)
            {
                if (powered) target.AddSource(this);
                else target.RemoveSource(this);
            }
        }
    }
}
