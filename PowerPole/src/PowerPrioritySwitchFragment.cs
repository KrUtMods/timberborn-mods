using System.Collections.Generic;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.PrioritySystemUI;
using Timberborn.WorkSystemUI;
using UnityEngine.UIElements;

namespace PowerPole
{
    // The switch's panel: the game's own five priority buttons (the same ones workplaces
    // use) and a line that says what the switch does right now. It reuses the layout of the
    // game's Relay panel so it looks like the other automation panels; the relay's own
    // controls are hidden and only its description label is kept.
    public class PowerPrioritySwitchFragment : IEntityPanelFragment
    {
        private readonly VisualElementLoader _loader;
        private readonly PriorityToggleGroupFactory _toggleFactory;
        private readonly WorkplacePrioritySpriteLoader _sprites;
        private readonly ILoc _loc;
        private VisualElement _root = null!;
        private Label? _description;
        private PriorityToggleGroup _toggles = null!;
        private PowerPrioritySwitch? _switch;

        public PowerPrioritySwitchFragment(VisualElementLoader loader, PriorityToggleGroupFactory toggleFactory, WorkplacePrioritySpriteLoader sprites, ILoc loc)
        {
            _loader = loader;
            _toggleFactory = toggleFactory;
            _sprites = sprites;
            _loc = loc;
        }

        public VisualElement InitializeFragment()
        {
            _root = _loader.LoadVisualElement("Game/EntityPanel/RelayFragment");
            _description = _root.Q<Label>("ModeDescription");
            HideSiblings(_description);
            var toggleParent = new VisualElement();
            _root.Insert(0, toggleParent);
            _toggles = _toggleFactory.Create(toggleParent, "KrUt.PowerPole.Switch.PriorityLabel", _sprites,
                "DecreaseWorkplacePriority", "IncreaseWorkplacePriority");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        // Inside the kept branch, hide everything that isn't on the way to the description.
        private void HideSiblings(VisualElement? keep)
        {
            for (VisualElement? e = keep; e != null && e != _root; e = e.parent)
            {
                if (e.parent == null) break;
                foreach (VisualElement sibling in e.parent.Children())
                {
                    if (sibling != e) sibling.ToggleDisplayStyle(false);
                }
            }
        }

        public void ShowFragment(BaseComponent entity)
        {
            _switch = entity.GetComponent<PowerPrioritySwitch>();
            if (_switch == null) return;
            _toggles.Enable(_switch);
            _root.ToggleDisplayStyle(true);
        }

        public void ClearFragment()
        {
            _toggles.Disable();
            _switch = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            if (_switch == null) return;
            _toggles.UpdateGroup();
            if (_description == null) return;
            string priority = _loc.T("Priorities." + _switch.Priority);
            _description.text = _switch.SignalOn
                ? _loc.T("KrUt.PowerPole.Switch.On", priority)
                : _loc.T("KrUt.PowerPole.Switch.Off", priority);
        }
    }

    public class PowerPrioritySwitchPanelModuleProvider : Bindito.Core.IProvider<EntityPanelModule>
    {
        private readonly PowerPrioritySwitchFragment _fragment;

        public PowerPrioritySwitchPanelModuleProvider(PowerPrioritySwitchFragment fragment)
        {
            _fragment = fragment;
        }

        public EntityPanelModule Get()
        {
            var builder = new EntityPanelModule.Builder();
            builder.AddTopFragment(_fragment, 0);
            return builder.Build();
        }
    }
}
