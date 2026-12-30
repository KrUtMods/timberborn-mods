// Timberborn Replant Swap
// License: CC0 1.0 Universal (public domain), see LICENSE

// Shows which crops the bees have boosted: in the crop's panel, and as outlines around crops while a
// beehive is selected or the overlay key is held. It only reads what the game already keeps.

#nullable enable

using Bindito.Core;
using ProgressBar = Timberborn.CoreUI.ProgressBar;
using System.Collections.Generic;
using System.Reflection;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlockSystemUI;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.InputSystem;
using Timberborn.Localization;
using Timberborn.Pollination;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace ReplantSwap;

// Reads what the game already keeps per crop: when a beehive last boosted it. The game's
// Pollinatee class is internal, so its one field is read by reflection. Nothing is changed.
public class PollinationReader
{
    private const string PollinateeName = "Timberborn.Pollination.Pollinatee";
    private static FieldInfo? _timestampField;

    private readonly EntityRegistry _entityRegistry;
    private readonly IDayNightCycle _dayNightCycle;

    public PollinationReader(EntityRegistry entityRegistry, IDayNightCycle dayNightCycle)
    {
        _entityRegistry = entityRegistry;
        _dayNightCycle = dayNightCycle;
    }

    // Finished beehives only (an unfinished one has its Hive component disabled).
    public IEnumerable<Hive> Hives()
    {
        foreach (EntityComponent entity in _entityRegistry.Entities)
        {
            Hive hive = entity.GetComponent<Hive>();
            if (hive && hive.Enabled) yield return hive;
        }
    }

    public static BaseComponent? Pollinatee(BaseComponent entity)
    {
        foreach (object component in entity.AllComponents)
        {
            if (component.GetType().FullName == PollinateeName) return (BaseComponent)component;
        }
        return null;
    }

    // Game hours since the last boost, or null if this crop never got one.
    public float? HoursSinceBoost(BaseComponent pollinatee)
    {
        _timestampField ??= pollinatee.GetType()
            .GetField("_lastPollinationTimestamp", BindingFlags.Instance | BindingFlags.NonPublic);
        if (_timestampField == null) return null;
        float timestamp = (float)_timestampField.GetValue(pollinatee);
        if (timestamp < 0f) return null;
        return (_dayNightCycle.PartialDayNumber - timestamp) * 24f;
    }

    public static bool Growing(BaseComponent crop)
    {
        Growable growable = crop.GetComponent<Growable>();
        return growable && growable.GrowthInProgress;
    }

    public bool InReachOfHive(BlockObject blockObject)
    {
        foreach (Hive hive in Hives())
        {
            foreach (var block in hive.GetBlocksInRange())
            {
                if (block == blockObject.Coordinates) return true;
            }
        }
        return false;
    }
}

// Outlines the crops the bees have reached while a beehive is selected (that hive's reach),
// or while the game's overlay key (Tab) is held (every hive): yellow = boosted within the
// last day, grey = growing but not boosted. The key is never swallowed.
public class PollinationOverlay : IUpdatableSingleton
{
    private const string OverlayKey = "ShowStockpileOverlay";
    private const int RescanFrames = 30;
    private const float BoostLastsHours = 24f;

    private static readonly Color Boosted = new Color(1f, 0.82f, 0.1f, 1f);
    private static readonly Color Waiting = new Color(0.55f, 0.55f, 0.6f, 1f);

    private readonly InputService _inputService;
    private readonly PollinationReader _reader;
    private readonly BlockObjectBoundsDrawerFactory _drawerFactory;
    private BlockObjectBoundsDrawer? _boostedDrawer;
    private BlockObjectBoundsDrawer? _waitingDrawer;
    private readonly HashSet<BlockObject> _boosted = new HashSet<BlockObject>();
    private readonly HashSet<BlockObject> _waiting = new HashSet<BlockObject>();
    private int _framesToRescan;

    // Set by the beehive's panel while it is open.
    public Hive? SelectedHive;

    public PollinationOverlay(InputService inputService, PollinationReader reader,
                              BlockObjectBoundsDrawerFactory drawerFactory)
    {
        _inputService = inputService;
        _reader = reader;
        _drawerFactory = drawerFactory;
    }

    public void UpdateSingleton()
    {
        bool all = _inputService.IsKeyHeld(OverlayKey);
        bool selected = SelectedHive != null && SelectedHive && SelectedHive.Enabled;
        if (!all && !selected)
        {
            _framesToRescan = 0;
            return;
        }
        // Created on first use: the factory is ready only after the game has loaded.
        _boostedDrawer ??= _drawerFactory.Create(Boosted);
        _waitingDrawer ??= _drawerFactory.Create(Waiting);
        if (--_framesToRescan <= 0)
        {
            _framesToRescan = RescanFrames;
            _boosted.Clear();
            _waiting.Clear();
            if (all)
            {
                foreach (Hive hive in _reader.Hives()) Scan(hive);
            }
            else
            {
                Scan(SelectedHive!);
            }
        }
        foreach (BlockObject blockObject in _boosted) if (blockObject) _boostedDrawer.DrawBounds(blockObject);
        foreach (BlockObject blockObject in _waiting) if (blockObject) _waitingDrawer.DrawBounds(blockObject);
    }

    private void Scan(Hive hive)
    {
        foreach (BaseComponent pollinatee in hive.GetObjectsInRange())
        {
            BlockObject blockObject = pollinatee.GetComponent<BlockObject>();
            float? hours = _reader.HoursSinceBoost(pollinatee);
            if (hours < BoostLastsHours) _boosted.Add(blockObject);
            else if (PollinationReader.Growing(pollinatee)) _waiting.Add(blockObject);
        }
    }
}

// In a crop's panel: when the bees last boosted it. Uses the game's "dying in x days" section.
public class CropFragment : IEntityPanelFragment
{
    private readonly VisualElementLoader _loader;
    private readonly ILoc _loc;
    private readonly PollinationReader _reader;
    private VisualElement _root = null!;
    private ProgressBar? _bar;
    private Label? _text;
    private BaseComponent? _pollinatee;
    private bool _inReach;

    public CropFragment(VisualElementLoader loader, ILoc loc, PollinationReader reader)
    {
        _loader = loader;
        _loc = loc;
        _reader = reader;
    }

    public VisualElement InitializeFragment()
    {
        _root = _loader.LoadVisualElement("Game/EntityPanel/DyingNaturalResourceFragment");
        _bar = _root.Q<ProgressBar>("ProgressBar");
        // The borrowed bar is alarm red: use the game's green fill instead, on a honey yellow ground.
        _bar?.RemoveFromClassList("progress-bar--red");
        _bar?.AddToClassList("progress-bar--green");
        VisualElement? fill = _bar?.Q<VisualElement>("Progress");
        if (fill != null) fill.style.backgroundColor = new UnityEngine.Color(0.72f, 0.56f, 0.12f, 1f);
        _text = _root.Q<Label>("Description");
        _root.ToggleDisplayStyle(false);
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _pollinatee = PollinationReader.Pollinatee(entity);
        _inReach = _pollinatee != null && _reader.InReachOfHive(entity.GetComponent<BlockObject>());
    }

    public void ClearFragment()
    {
        _pollinatee = null;
        _root.ToggleDisplayStyle(false);
    }

    public void UpdateFragment()
    {
        float? hours = _pollinatee != null && _pollinatee ? _reader.HoursSinceBoost(_pollinatee) : null;
        bool boosted = hours < 24f;
        bool show = boosted || hours != null || (_inReach && _pollinatee != null && PollinationReader.Growing(_pollinatee));
        _root.ToggleDisplayStyle(show);
        if (!show) return;
        // The green part drains over the day during which the crop can't be boosted again; all yellow after.
        _bar?.SetProgress(boosted ? UnityEngine.Mathf.Clamp01(1f - hours!.Value / 24f) : 0f);
        if (_text != null)
        {
            _text.text = boosted
                ? string.Format(_loc.T("KrUt.ReplantSwap.Pollination.Boosted"), UnityEngine.Mathf.FloorToInt(hours!.Value))
                : _loc.T("KrUt.ReplantSwap.Pollination.NotBoosted");
        }
    }
}

// Shows nothing in the beehive's panel; it only tells the overlay which hive is selected.
public class HiveFragment : IEntityPanelFragment
{
    private readonly PollinationOverlay _overlay;

    public HiveFragment(PollinationOverlay overlay)
    {
        _overlay = overlay;
    }

    public VisualElement InitializeFragment()
    {
        var root = new VisualElement();
        root.ToggleDisplayStyle(false);
        return root;
    }

    public void ShowFragment(BaseComponent entity) => _overlay.SelectedHive = entity.GetComponent<Hive>();

    public void ClearFragment() => _overlay.SelectedHive = null;

    public void UpdateFragment()
    {
    }
}

[Context("Game")]
public class PollinationConfigurator : Bindito.Core.Configurator
{
    protected override void Configure()
    {
        Bind<PollinationReader>().AsSingleton();
        Bind<PollinationOverlay>().AsSingleton();
        Bind<CropFragment>().AsSingleton();
        Bind<HiveFragment>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<PanelModuleProvider>().AsSingleton();
    }
}

public class PanelModuleProvider : IProvider<EntityPanelModule>
{
    private readonly CropFragment _crop;
    private readonly HiveFragment _hive;

    public PanelModuleProvider(CropFragment crop, HiveFragment hive)
    {
        _crop = crop;
        _hive = hive;
    }

    public EntityPanelModule Get()
    {
        var builder = new EntityPanelModule.Builder();
        builder.AddMiddleFragment(_crop, 1);
        builder.AddMiddleFragment(_hive, 1);
        return builder.Build();
    }
}
