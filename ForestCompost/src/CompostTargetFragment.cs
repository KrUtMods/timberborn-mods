using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using ProgressBar = Timberborn.CoreUI.ProgressBar;

namespace ForestCompost
{
    // In a tree's or bush's panel: while it is fertilized, a bar with the time left, using
    // the same panel section the game uses for "dying in x days".
    public class CompostTargetFragment : IEntityPanelFragment
    {
        private readonly VisualElementLoader _loader;
        private readonly ILoc _loc;
        private VisualElement _root = null!;
        private ProgressBar? _bar;
        private Label? _text;
        private CompostTarget? _target;

        public CompostTargetFragment(VisualElementLoader loader, ILoc loc)
        {
            _loader = loader;
            _loc = loc;
        }

        public VisualElement InitializeFragment()
        {
            _root = _loader.LoadVisualElement("Game/EntityPanel/DyingNaturalResourceFragment");
            _bar = _root.Q<ProgressBar>("ProgressBar");
            // The borrowed layout is the game's "dying" bar, filled in alarm red; recolour the fill to a muted moss green: fertilizing is good news.
            VisualElement? fill = _bar?.Q<VisualElement>("Progress");
            if (fill != null)
            {
                fill.style.backgroundImage = new StyleBackground(StyleKeyword.None);
                fill.style.backgroundColor = new UnityEngine.Color(0.36f, 0.47f, 0.24f, 1f);
            }
            _text = _root.Q<Label>("Description");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity) => _target = entity.GetComponent<CompostTarget>();

        public void ClearFragment()
        {
            _target = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            bool show = _target != null && _target && _target.Fertilized;
            _root.ToggleDisplayStyle(show);
            if (!show) return;
            float days = _target!.DaysLeft;
            _bar?.SetProgress(UnityEngine.Mathf.Clamp01(days / 3f));
            if (_text != null)
            {
                _text.text = string.Format(_loc.T("KrUt.Compost.Target.Fertilized"),
                    UnityEngine.Mathf.RoundToInt(_target.GrowthBonus * 100f), days.ToString("0.0"));
            }
        }
    }

    public class CompostTargetPanelModuleProvider : Bindito.Core.IProvider<EntityPanelModule>
    {
        private readonly CompostTargetFragment _fragment;

        public CompostTargetPanelModuleProvider(CompostTargetFragment fragment)
        {
            _fragment = fragment;
        }

        public EntityPanelModule Get()
        {
            var builder = new EntityPanelModule.Builder();
            builder.AddMiddleFragment(_fragment, 1);
            return builder.Build();
        }
    }
}
