using System.Collections.Generic;
using Timberborn.BlockSystem;
using Timberborn.BlockSystemUI;
using Timberborn.EntitySystem;
using Timberborn.InputSystem;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace ForestCompost
{
    // While the game's stockpile overlay key is held (Tab by default), the growing trees and
    // bushes in every forester's range are outlined: green while fertilized, brown when not. Reuses the game's own key
    // binding (no new one) and never swallows it, so the stockpile overlay and Replant
    // Swap's growth bars still show at the same time.
    public class CompostOverlay : IUpdatableSingleton
    {
        private const string OverlayKey = "ShowStockpileOverlay";
        // Rescan who is in range about twice a second while the key is held.
        private const int RescanFrames = 30;
        private const int MaxPlants = 1500;

        private static readonly Color Fertilized = new Color(0.35f, 0.9f, 0.3f, 1f);
        private static readonly Color Unfertilized = new Color(0.6f, 0.42f, 0.25f, 1f);

        private readonly InputService _inputService;
        private readonly EntityComponentRegistry _registry;
        private readonly BlockObjectBoundsDrawerFactory _drawerFactory;
        private BlockObjectBoundsDrawer? _fertilizedDrawer;
        private BlockObjectBoundsDrawer? _unfertilizedDrawer;

        private readonly List<BlockObject> _fertilized = new List<BlockObject>();
        private readonly List<BlockObject> _unfertilized = new List<BlockObject>();
        private int _framesToRescan;

        public CompostOverlay(InputService inputService, EntityComponentRegistry registry,
                              BlockObjectBoundsDrawerFactory drawerFactory)
        {
            _inputService = inputService;
            _registry = registry;
            _drawerFactory = drawerFactory;
        }

        public void UpdateSingleton()
        {
            if (!_inputService.IsKeyHeld(OverlayKey))
            {
                _framesToRescan = 0;
                return;
            }
            // Created on first use: the factory is ready only after the game has loaded.
            _fertilizedDrawer ??= _drawerFactory.Create(Fertilized);
            _unfertilizedDrawer ??= _drawerFactory.Create(Unfertilized);
            if (--_framesToRescan <= 0)
            {
                _framesToRescan = RescanFrames;
                Rescan();
            }
            foreach (BlockObject blockObject in _fertilized) if (blockObject) _fertilizedDrawer.DrawBounds(blockObject);
            foreach (BlockObject blockObject in _unfertilized) if (blockObject) _unfertilizedDrawer.DrawBounds(blockObject);
        }

        private void Rescan()
        {
            _fertilized.Clear();
            _unfertilized.Clear();
            var fertilizedSet = new HashSet<BlockObject>();
            var unfertilizedSet = new HashSet<BlockObject>();
            foreach (ForesterCompost forester in _registry.GetEnabled<ForesterCompost>())
            {
                foreach (CompostTarget target in forester.TargetsInRange())
                {
                    if (fertilizedSet.Count + unfertilizedSet.Count >= MaxPlants) break;
                    if (!target.Growing) continue;
                    if (target.Fertilized) fertilizedSet.Add(target.BlockObject);
                    else unfertilizedSet.Add(target.BlockObject);
                }
            }
            _fertilized.AddRange(fertilizedSet);
            _unfertilized.AddRange(unfertilizedSet);
        }
    }
}
