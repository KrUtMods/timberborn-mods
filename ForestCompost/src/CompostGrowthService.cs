using System.Collections.Generic;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;

namespace ForestCompost
{
    // Gives every fertilized tree its extra growth as time passes (a few times per in-game
    // hour), and forgets trees whose compost has run out.
    public class CompostGrowthService : ITickableSingleton
    {
        private const float StepDays = 1f / 24f / 4f;   // a quarter of an hour

        private readonly IDayNightCycle _dayNightCycle;
        private readonly HashSet<CompostTarget> _active = new HashSet<CompostTarget>();
        private readonly List<CompostTarget> _expired = new List<CompostTarget>();
        private float _last = -1f;

        public CompostGrowthService(IDayNightCycle dayNightCycle)
        {
            _dayNightCycle = dayNightCycle;
        }

        public int ActiveCount => _active.Count;

        public void Add(CompostTarget target) => _active.Add(target);

        public void Remove(CompostTarget target) => _active.Remove(target);

        public void Tick()
        {
            float now = _dayNightCycle.PartialDayNumber;
            if (_last < 0f || now < _last) _last = now;
            if (now - _last < StepDays) return;
            foreach (CompostTarget target in _active)
            {
                if (!target)
                {
                    _expired.Add(target);
                    continue;
                }
                target.ApplyGrowth(_last, now);
                if (target.FertilizedUntil <= now) _expired.Add(target);
            }
            foreach (CompostTarget target in _expired) _active.Remove(target);
            _expired.Clear();
            _last = now;
        }
    }
}
