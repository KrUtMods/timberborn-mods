using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;

namespace PowerPole
{
    // In the Power Pole's own panel: what it found along its road, so it is clear why it powers what it powers
    // (or nothing): road tiles, buildings powered and the workers paid for, and buildings by the road it skips.
    public class PowerPoleFragment : IEntityPanelFragment
    {
        private readonly VisualElementLoader _loader;
        private readonly ILoc _loc;
        private VisualElement _root = null!;
        private Label? _text;
        private PowerPole? _pole;

        public PowerPoleFragment(VisualElementLoader loader, ILoc loc)
        {
            _loader = loader;
            _loc = loc;
        }

        public VisualElement InitializeFragment()
        {
            _root = _loader.LoadVisualElement("Game/EntityPanel/DyingNaturalResourceFragment");
            _root.Q<Timberborn.CoreUI.ProgressBar>("ProgressBar")?.ToggleDisplayStyle(false);
            _text = _root.Q<Label>("Description");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity) => _pole = entity.GetComponent<PowerPole>();

        public void ClearFragment()
        {
            _pole = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            bool show = _pole != null && _pole;
            _root.ToggleDisplayStyle(show);
            if (!show || _text == null) return;
            PowerPole pole = _pole!;
            int otherOwner = pole.ElectrifiedBuildings.Count(b => b.Owner != null && b.Owner != pole);
            string text = string.Format(_loc.T("KrUt.PowerPole.Panel.Pole"), pole.ElectrifiedRoad.Count,
                pole.ElectrifiedCount, pole.PaidWorkers, otherOwner);
            if (!pole.Powered) text += "\n" + _loc.T("KrUt.PowerPole.Panel.PoleNoPower");
            if (pole.SkippedPowered > 0) text += "\n" + string.Format(_loc.T("KrUt.PowerPole.Panel.SkippedPowered"), pole.SkippedPowered);
            if (pole.SkippedNotWorkplace > 0) text += "\n" + string.Format(_loc.T("KrUt.PowerPole.Panel.SkippedOther"), pole.SkippedNotWorkplace);
            _text.text = text;
        }
    }

    public class PowerPolePanelModuleProvider : Bindito.Core.IProvider<EntityPanelModule>
    {
        private readonly PowerPoleFragment _fragment;

        public PowerPolePanelModuleProvider(PowerPoleFragment fragment)
        {
            _fragment = fragment;
        }

        public EntityPanelModule Get()
        {
            var builder = new EntityPanelModule.Builder();
            builder.AddMiddleFragment(_fragment, 50);
            return builder.Build();
        }
    }
}
