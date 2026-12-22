using Timberborn.AssetSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.SliderToggleSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace ForestCompost
{
    // In the forester's panel: the same kind of two-way toggle the farmhouse has for
    // plant first / harvest first, here plant first / fertilize first, plus a line with
    // the compost in store and how many growing trees in range are fertilized.
    public class ForesterCompostFragment : IEntityPanelFragment
    {
        private const string PlantingIconClass = "farmhouse-toggle__icon--planting";

        private readonly VisualElementLoader _loader;
        private readonly SliderToggleFactory _sliderToggleFactory;
        private readonly IAssetLoader _assetLoader;
        private readonly ILoc _loc;
        private readonly CompostUnlock _unlock;
        private VisualElement _root = null!;
        private SliderToggle _toggle = null!;
        private Label _status = null!;
        private ForesterCompost? _forester;
        private int _framesToRecount;
        private string _statusText = "";

        public ForesterCompostFragment(VisualElementLoader loader, SliderToggleFactory sliderToggleFactory,
                                       IAssetLoader assetLoader, ILoc loc, CompostUnlock unlock)
        {
            _unlock = unlock;
            _loader = loader;
            _sliderToggleFactory = sliderToggleFactory;
            _assetLoader = assetLoader;
            _loc = loc;
        }

        public VisualElement InitializeFragment()
        {
            // The farmhouse's panel section: the green frame with the "Prioritized action" title. The game
            // creates the toggle in code, straight into that row, and so do we.
            // Everything must stay INSIDE the green frame: the entity panel behind the sections is solid
            // gold (it makes the lines between them), so anything placed outside a frame gets a gold background.
            _root = _loader.LoadVisualElement("Game/EntityPanel/FarmHouseFragment");
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.Add(_root.Q<Label>("Title"));
            _root.style.flexDirection = FlexDirection.Column;
            _root.style.alignItems = Align.Stretch;
            _root.Add(row);
            Sprite compost = _assetLoader.Load<Sprite>("Sprites/Compost/CompostIcon");
            _toggle = _sliderToggleFactory.Create(row, new[]
            {
                SliderToggleItem.Create(() => _loc.T("KrUt.Compost.Forester.Planting"), PlantingIconClass,
                    () => _forester?.PrioritizePlanting(), () => _forester != null && !_forester.FertilizingPrioritized),
                SliderToggleItem.Create(() => _loc.T("KrUt.Compost.Forester.Fertilizing"), compost,
                    () => _forester?.PrioritizeFertilizing(), () => _forester != null && _forester.FertilizingPrioritized),
            });
            _status = new Label();
            _status.AddToClassList("entity-panel__text");
            _status.style.marginTop = 6;
            _root.Add(_status);
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity)
        {
            _forester = entity.GetComponent<ForesterCompost>();
            _framesToRecount = 0;
        }

        public void ClearFragment()
        {
            _forester = null;
            _toggle.Clear();
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            bool show = _forester != null && _unlock.Unlocked;
            _root.ToggleDisplayStyle(show);
            if (!show) return;
            _toggle.Update();
            if (--_framesToRecount <= 0)
            {
                _framesToRecount = 30;
                int growing = 0, fertilized = 0;
                foreach (CompostTarget target in _forester!.TargetsInRange())
                {
                    if (!target.Growing) continue;
                    growing++;
                    if (target.Fertilized) fertilized++;
                }
                _statusText = string.Format(_loc.T("KrUt.Compost.Forester.Stock"), _forester!.CompostInStock, _forester.Spec.Capacity, fertilized, growing);
            }
            _status.text = _statusText;
        }
    }

    public class ForesterCompostPanelModuleProvider : Bindito.Core.IProvider<EntityPanelModule>
    {
        private readonly ForesterCompostFragment _fragment;

        public ForesterCompostPanelModuleProvider(ForesterCompostFragment fragment)
        {
            _fragment = fragment;
        }

        public EntityPanelModule Get()
        {
            var builder = new EntityPanelModule.Builder();
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
    }
}
