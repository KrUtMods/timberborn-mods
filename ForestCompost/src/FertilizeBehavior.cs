using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.Coordinates;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace ForestCompost
{
    // On every worker. A forester with nothing better to do takes one compost from its store
    // and walks a short round of growing trees, working the compost into the soil at each
    // one with the game's own "Planting" animation (kneeling, working the ground).
    public class FertilizeBehavior : Behavior, IAwakableComponent
    {
        private const string WorkAnimation = "Planting";
        // How close (in tiles) the beaver must get for the walk to count as arrived.
        private const float ArriveDistance = 1.6f;
        // Work time for each extra tree done at the same stop, as a share of HoursPerTree.
        private const float ExtraTreeShare = 0.4f;

        private enum Phase { Next, Walking, Working }

        private readonly List<CompostTarget> _trip = new List<CompostTarget>();
        private Worker _worker = null!;
        private WalkToPositionExecutor _walk = null!;
        private AnimateExecutor _animate = null!;
        private ForesterCompost? _source;
        private Phase _phase;
        // How many of the first _trip entries are being worked at the current stop.
        private int _stopCount;

        public void Awake()
        {
            _worker = GetComponent<Worker>();
            _walk = GetComponent<WalkToPositionExecutor>();
            _animate = GetComponent<AnimateExecutor>();
        }

        // Starts a trip if there is compost in the store and growing trees that need it.
        public bool TryStart(ForesterCompost forester)
        {
            if (_walk == null || _animate == null || !forester.HasCompost) return false;
            List<CompostTarget> trip = forester.PlanTrip(Transform.position);
            if (trip.Count == 0) return false;
            Finish();
            forester.TakeCompost();
            foreach (CompostTarget target in trip) target.ReservedBy = this;
            _trip.AddRange(trip);
            _source = forester;
            _phase = Phase.Next;
            return true;
        }

        public override Decision Decide(BehaviorAgent agent)
        {
            if (_source == null || !_source || _worker.Workplace != _source.Workplace)
            {
                Finish();
                return Decision.ReleaseNow();
            }
            if (_phase == Phase.Working)
            {
                // Everything worked at this stop: the tree walked to and its trip neighbours.
                for (int i = _stopCount - 1; i >= 0; i--)
                {
                    CompostTarget done = _trip[i];
                    if (done && done.Growing) done.Fertilize(_source.Spec.DaysPerTree, _source.Spec.GrowthBonus);
                    Drop(i);
                }
                _stopCount = 0;
                _phase = Phase.Next;
            }
            else if (_phase == Phase.Walking)
            {
                if (Arrived(_trip[0])) return StartWork();
                Drop(0);   // couldn't get there: skip this tree
                _phase = Phase.Next;
            }
            while (_trip.Count > 0)
            {
                CompostTarget target = _trip[0];
                if (!target || !target.Growing)
                {
                    Drop(0);
                    continue;
                }
                Vector3 destination = CoordinateSystem.GridToWorldCentered(target.BlockObject.Coordinates);
                ExecutorStatus status = _walk.Launch(destination);
                if (status == ExecutorStatus.Failure)
                {
                    Drop(0);
                    continue;
                }
                if (status == ExecutorStatus.Success) return StartWork();
                _phase = Phase.Walking;
                return Decision.ReturnWhenFinished(_walk);
            }
            Finish();
            return Decision.ReleaseNow();
        }

        // Kneels once at _trip[0] and works the soil of every other trip tree on a
        // neighbouring tile too (diagonals included), so a tight group of trees costs one
        // stop. Each extra tree adds only ExtraTreeShare of the work time.
        private Decision StartWork()
        {
            Vector3Int here = _trip[0].BlockObject.Coordinates;
            int count = 1;
            for (int i = 1; i < _trip.Count; i++)
            {
                CompostTarget other = _trip[i];
                if (!other || !other.Growing) continue;
                Vector3Int c = other.BlockObject.Coordinates;
                if (Mathf.Abs(c.x - here.x) > 1 || Mathf.Abs(c.y - here.y) > 1 || Mathf.Abs(c.z - here.z) > 1) continue;
                (_trip[count], _trip[i]) = (_trip[i], _trip[count]);
                count++;
            }
            _stopCount = count;
            _phase = Phase.Working;
            float speed = Mathf.Max(0.1f, _worker.WorkingSpeedMultiplier);
            float hours = _source!.Spec.HoursPerTree * (1f + ExtraTreeShare * (count - 1));
            _animate.Launch(WorkAnimation, hours / speed);
            return Decision.ReturnWhenFinished(_animate);
        }

        private bool Arrived(CompostTarget target)
        {
            if (!target) return false;
            Vector3 a = Transform.position, b = CoordinateSystem.GridToWorldCentered(target.BlockObject.Coordinates);
            a.y = b.y = 0f;
            return (a - b).magnitude <= ArriveDistance;
        }

        private void Drop(int index)
        {
            CompostTarget target = _trip[index];
            if (target && target.ReservedBy == this) target.ReservedBy = null;
            _trip.RemoveAt(index);
        }

        private void Finish()
        {
            while (_trip.Count > 0) Drop(0);
            _stopCount = 0;
            _source = null;
            _phase = Phase.Next;
        }
    }
}
