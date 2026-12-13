using System;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.ScienceSystem;
using Timberborn.TemplateSystem;

namespace ForestCompost
{
    // Fertilizing is unlocked together with the Compost Heap: there is no compost without it.
    // Until then the forester's panel doesn't show the fertilizing part.
    public class CompostUnlock
    {
        private const string HeapPrefix = "CompostHeap.";

        private readonly BuildingUnlockingService _unlockingService;
        private readonly BuildingService _buildingService;
        private readonly TemplateService _templateService;
        private BuildingSpec[]? _heaps;
        private bool _unlocked;

        public CompostUnlock(BuildingUnlockingService unlockingService, BuildingService buildingService,
                             TemplateService templateService)
        {
            _unlockingService = unlockingService;
            _buildingService = buildingService;
            _templateService = templateService;
        }

        public bool Unlocked
        {
            get
            {
                if (_unlocked) return true;
                _heaps ??= _templateService.GetAll<BuildingSpec>()
                    .Where(spec => _buildingService.GetTemplateName(spec).StartsWith(HeapPrefix, StringComparison.Ordinal))
                    .ToArray();
                // No heap in this faction (should not happen): don't hide anything.
                _unlocked = _heaps.Length == 0 || _heaps.Any(_unlockingService.Unlocked);
                return _unlocked;
            }
        }
    }
}
