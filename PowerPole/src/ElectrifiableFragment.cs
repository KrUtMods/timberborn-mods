using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.SliderToggleSystem;
using UnityEngine;
using UnityEngine.UIElements;
using ProgressBar = Timberborn.CoreUI.ProgressBar;

namespace PowerPole
{
    // In the panel of a building a Power Pole's road reaches: an on/off switch for the pole's power (the game's clutch
    // toggle, same icons), and while it gets power the bonus it gets right now, with a bar for the share of the full
    // bonus (less when the network is short of power).
    public class ElectrifiableFragment : IEntityPanelFragment
    {
        private const string OnClass = "clutch-toggle__icon--engaged";
        private const string OffClass = "clutch-toggle__icon--disengaged";

        private readonly VisualElementLoader _loader;
        private readonly SliderToggleFactory _sliderToggleFactory;
        private readonly ILoc _loc;
        private VisualElement _root = null!;
        private VisualElement _bonusPart = null!;
        private SliderToggle _toggle = null!;
        private Label? _switchLabel;
        private ProgressBar? _bar;
        private Label? _text;
        private Electrifiable? _target;

        public ElectrifiableFragment(VisualElementLoader loader, SliderToggleFactory sliderToggleFactory, ILoc loc)
        {
            _loader = loader;
            _sliderToggleFactory = sliderToggleFactory;
            _loc = loc;
        }

        public VisualElement InitializeFragment()
        {
            _root = new VisualElement();
            // The game's clutch panel gives the look (and the clutch icons' style); its toggle is made in code, into
            // the "ModeToggle" element, and so is ours.
            VisualElement clutch = _loader.LoadVisualElement("Game/EntityPanel/ClutchFragment");
            _root.Add(clutch);
            VisualElement toggleParent = clutch.Q<VisualElement>("ModeToggle") ?? clutch;
            _toggle = _sliderToggleFactory.Create(toggleParent, new[]
            {
                SliderToggleItem.Create(() => _loc.T("KrUt.PowerPole.Switch.BuildingOn"), OnClass,
                    () => _target?.SetPoleEnabled(true), () => _target != null && _target.PoleEnabled),
                SliderToggleItem.Create(() => _loc.T("KrUt.PowerPole.Switch.BuildingOff"), OffClass,
                    () => _target?.SetPoleEnabled(false), () => _target != null && !_target.PoleEnabled),
            });
            _switchLabel = clutch.Q<Label>("ModeLabel");
            _bonusPart = _loader.LoadVisualElement("Game/EntityPanel/DyingNaturalResourceFragment");
            _root.Add(_bonusPart);
            _bar = _bonusPart.Q<ProgressBar>("ProgressBar");
            // The borrowed layout is the game's "dying" bar, filled in alarm red; recolour the fill to a muted blue, like the blue outline of powered buildings.
            VisualElement? fill = _bar?.Q<VisualElement>("Progress");
            if (fill != null)
            {
                fill.style.backgroundImage = new StyleBackground(StyleKeyword.None);
                fill.style.backgroundColor = new Color(0.24f, 0.40f, 0.52f, 1f);
            }
            _text = _bonusPart.Q<Label>("Description");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity) => _target = entity.GetComponent<Electrifiable>();

        public void ClearFragment()
        {
            _target = null;
            _toggle.Clear();
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            bool show = _target != null && _target && (_target.Covered || _target.Electrified);
            _root.ToggleDisplayStyle(show);
            if (!show) return;
            _toggle.Update();
            if (_switchLabel != null)
            {
                _switchLabel.text = _loc.T(_target!.PoleEnabled ? "KrUt.PowerPole.Switch.BuildingOnText" : "KrUt.PowerPole.Switch.BuildingOffText");
            }
            bool bonus = _target!.Electrified && _target.PoleEnabled;
            _bonusPart.ToggleDisplayStyle(bonus);
            if (!bonus) return;
            _bar?.SetProgress(Mathf.Clamp01(_target!.Share));
            if (_text == null) return;
            List<(string bonus, float amount)> now = _target!.CurrentBonuses.ToList();
            string bonuses = now.Count == 0 || now.All(b => b.amount <= 0f)
                ? _loc.T("KrUt.PowerPole.Panel.NoPower") + " " + Reason(_target!)
                : string.Join(", ", now.Select(b => $"+{Mathf.RoundToInt(b.amount * 100f)}% {_loc.T("KrUt.PowerPole.Bonus." + b.bonus)}"));
            _text.text = string.Format(_loc.T("KrUt.PowerPole.Panel.Electrified"), bonuses, Mathf.RoundToInt(_target.Share * 100f));
        }

        // Why a powered building gets no bonus right now, so a player (and we) can tell what to fix.
        private string Reason(Electrifiable target)
        {
            PowerPole? owner = target.Owner;
            if (owner == null || !owner) return "";
            if (!owner.Powered) return _loc.T("KrUt.PowerPole.Reason.PoleUnpowered");
            Timberborn.PrioritySystem.Priority? cutoff = owner.Cutoff;
            if (cutoff != null && target.Priority < cutoff.Value) return _loc.T("KrUt.PowerPole.Reason.Switch");
            return string.Format(_loc.T("KrUt.PowerPole.Reason.Network"), Mathf.RoundToInt(owner.Efficiency * 100f));
        }
    }

    public class ElectrifiablePanelModuleProvider : Bindito.Core.IProvider<EntityPanelModule>
    {
        private readonly ElectrifiableFragment _fragment;

        public ElectrifiablePanelModuleProvider(ElectrifiableFragment fragment)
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
