using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Timberborn.BlueprintSystem;
using UnityEngine;

namespace PowerPole
{
    // The pole reuses the game's Lantern pole (both factions) instead of shipping a model.
    // Its blueprint files in the mod are empty ({}); this provider fills them in at load
    // time: copy the vanilla Lantern, drop its wellbeing effect, and add the power
    // connection (same specs as the Iron Teeth Charging Station, a 1x1 power user).
    // TEMPORARY until the pole has its own model (see CLAUDE.md).
    public class PowerPoleBlueprintProvider : IBlueprintModifierProvider
    {
        private const string PowerPolePath = "buildings/power/powerpole/powerpole.";
        private const string SwitchPath = "buildings/automation/powerpriorityswitch/powerpriorityswitch.";
        // "Generic" is the variant handed to modded factions; it is built from the Folktails lantern.
        private static readonly string[] Factions = { "Folktails", "IronTeeth", "Generic" };
        private const string GenericCollection = "PowerPole.Generic";

        private const int ScienceCost = 600;
        // Like the game's Indicator / Contamination Sensor.
        private const int SwitchScienceCost = 400;

        private readonly BlueprintFileBundleLoader _bundleLoader;
        private readonly Dictionary<string, string?> _cache = new Dictionary<string, string?>();

        public string ModifierName => "Power Pole";

        public PowerPoleBlueprintProvider(BlueprintFileBundleLoader bundleLoader)
        {
            _bundleLoader = bundleLoader;
        }

        public IEnumerable<string> GetModifiers(string blueprintPath)
        {
            string path = blueprintPath.Replace('\\', '/').ToLowerInvariant().Replace(".blueprint.json", ".blueprint");
            if (path.Contains("faction"))
            {
                if (!_cache.TryGetValue("faction:" + path, out string? patch))
                {
                    try { patch = PatchModdedFaction(blueprintPath); }
                    catch (Exception e) { Debug.LogError("[Power Pole] Could not read faction " + blueprintPath + ": " + e); patch = null; }
                    _cache["faction:" + path] = patch;
                }
                if (patch != null) yield return patch;
                yield break;
            }
            foreach (string faction in Factions)
            {
                bool pole = path.EndsWith(PowerPolePath + faction.ToLowerInvariant() + ".blueprint");
                bool powerSwitch = path.EndsWith(SwitchPath + faction.ToLowerInvariant() + ".blueprint");
                if (pole || powerSwitch)
                {
                    string key = (pole ? "pole:" : "switch:") + faction;
                    if (!_cache.TryGetValue(key, out string? json))
                    {
                        try { json = pole ? Build(faction) : BuildSwitch(faction); }
                        catch (Exception e)
                        {
                            Debug.LogError("[Power Pole] Could not build blueprint for " + faction + ": " + e);
                            json = null;
                        }
                        _cache[key] = json;
                    }
                    if (json != null) yield return json;
                }
            }
        }

        // Modded factions (anything but Folktails / Iron Teeth) get the generic pole, unless
        // they already use the Folktails or Iron Teeth building collection.
        private string? PatchModdedFaction(string path)
        {
            BlueprintFileBundle? bundle = _bundleLoader.GetBundle(path);
            if (bundle == null) return null;
            string? id = null;
            var collections = new HashSet<string>();
            foreach (string json in bundle.Jsons)
            {
                if (!(JObject.Parse(json)["FactionSpec"] is JObject spec)) continue;
                id = spec["Id"]?.Value<string>() ?? id;
                foreach (JProperty property in spec.Properties())
                {
                    if (property.Name.StartsWith("TemplateCollectionIds") && property.Value is JArray ids)
                    {
                        foreach (JToken t in ids) collections.Add(t.Value<string>() ?? "");
                    }
                }
            }
            if (id == null || id == "Folktails" || id == "IronTeeth") return null;
            if (collections.Contains("Buildings.Folktails") || collections.Contains("Buildings.IronTeeth")) return null;
            Debug.Log("[Power Pole] Adding the pole to modded faction " + id);
            return new JObject
            {
                ["FactionSpec"] = new JObject { ["TemplateCollectionIds#append"] = new JArray(GenericCollection) },
            }.ToString();
        }

        private const string ModelFolder = "Buildings/Power/PowerPole";

        // Collider coordinates are Unity's: X/Z across the tile (0..1), Y up.
        private static JObject Box(float x, float y, float z, float sx, float sy, float sz) => new JObject
        {
            ["Center"] = new JObject { ["X"] = x, ["Y"] = y, ["Z"] = z },
            ["Size"] = new JObject { ["X"] = sx, ["Y"] = sy, ["Z"] = sz },
        };

        private static JObject Colliders(params JObject[] boxes) => new JObject
        {
            ["BoxColliders"] = new JArray(boxes),
            ["SphereColliders"] = new JArray(),
            ["CapsuleColliders"] = new JArray(),
        };

        private string Build(string faction)
        {
            string vanilla = $"Buildings/Decoration/Lantern/Lantern.{(faction == "Generic" ? "Folktails" : faction)}.blueprint";
            BlueprintFileBundle? bundle = _bundleLoader.GetBundle(vanilla);
            if (bundle == null || bundle.Jsons.Length == 0)
            {
                throw new InvalidOperationException("Vanilla blueprint not found: " + vanilla);
            }
            JObject pole = JObject.Parse(bundle.Jsons[0]);
            // Square lantern range doesn't apply: power follows the road instead.
            pole.Remove("ContinuousEffectBuildingSpec");
            pole.Remove("RangedEffectBuildingSpec");
            // Our own model has no lamp, so the lantern's light components go too.
            pole.Remove("NightTimeLightControllerSpec");
            pole.Remove("CustomizableIlluminatorSpec");
            // Our own model (tools/power_pole_model.py). Modded factions get the Folktails look.
            string modelFaction = faction == "IronTeeth" ? "IronTeeth" : "Folktails";
            pole.Merge(new JObject
            {
                ["Children"] = new JObject
                {
                    ["#Finished"] = new JObject
                    {
                        ["TimbermeshSpec"] = new JObject { ["Model"] = $"{ModelFolder}/PowerPole.{modelFaction}.Model" },
                        ["CollidersSpec"] = Colliders(
                            Box(0.5f, 0.04f, 0.5f, 0.86f, 0.08f, 0.86f),   // platform
                            Box(0.5f, 0.25f, 0.5f, 0.6f, 0.34f, 0.6f),     // gearbox
                            Box(0.5f, 1.08f, 0.5f, 0.18f, 1.6f, 0.18f),    // pole
                            Box(0.5f, 1.68f, 0.5f, 0.82f, 0.2f, 0.12f),    // crossbar
                            Box(0.5f, 0.11f, 0.1f, 0.26f, 0.22f, 0.15f)),  // junction box
                    },
                    ["#Unfinished"] = new JObject
                    {
                        ["Children"] = new JObject
                        {
                            ["ConstructionStage0"] = new JObject
                            {
                                ["TimbermeshSpec"] = new JObject { ["Model"] = $"{ModelFolder}/PowerPole.{modelFaction}.ConstructionStage0.Model" },
                                ["CollidersSpec"] = Colliders(
                                    Box(0.5f, 0.05f, 0.5f, 1f, 0.1f, 1f),
                                    Box(0.5f, 0.4f, 0.5f, 0.18f, 0.65f, 0.18f)),
                            },
                        },
                    },
                },
            }, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });

            // Door on the front (y=0) side, like the vanilla Bench (a 1x1 with an entrance): paths get a
            // driveway to the pole. Lantern's own Blocks are kept, so placement rules don't change.
            pole.Merge(new JObject
            {
                ["BlockObjectSpec"] = new JObject
                {
                    ["Entrance"] = new JObject
                    {
                        ["HasEntrance"] = true,
                        ["Coordinates"] = new JObject { ["X"] = 0, ["Y"] = -1, ["Z"] = 0 },
                    },
                },
                ["DrivewayModelsSpec"] = new JObject
                {
                    ["Driveways"] = new JArray(new JObject
                    {
                        ["Driveway"] = "NarrowCenter",
                        ["HasCustomCoordinates"] = false,
                        ["CustomCoordinates"] = new JObject { ["X"] = 0, ["Y"] = 0, ["Z"] = 0 },
                        ["CustomDirection"] = "Down",
                        ["DrivewayMode"] = "Unidirectional",
                    }),
                },
                ["BuildingAccessibleSpec"] = new JObject
                {
                    ["LocalAccess"] = new JObject { ["X"] = 0.5, ["Y"] = 0.0, ["Z"] = 0.2 },
                    ["ForceOneFinalAccess"] = false,
                },
            }, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });

            pole.Merge(new JObject
            {
                ["TemplateSpec"] = new JObject
                {
                    ["TemplateName"] = $"PowerPole.{faction}",
                    ["BackwardCompatibleTemplateNames"] = new JArray(),
                },
                ["BuildingSpec"] = new JObject
                {
                    // Metal, so the pole comes later in the game (decision 2026-12-11).
                    ["BuildingCost"] = new JArray(
                        new JObject { ["Id"] = "TreatedPlank", ["Amount"] = 10 },
                        new JObject { ["Id"] = "Gear", ["Amount"] = 10 },
                        new JObject { ["Id"] = "MetalBlock", ["Amount"] = 8 }),
                    ["ScienceCost"] = ScienceCost,
                },
                ["PlaceableBlockObjectSpec"] = new JObject
                {
                    ["ToolGroupId"] = "Power",
                    ["ToolOrder"] = 95,
                },
                ["LabeledEntitySpec"] = new JObject
                {
                    ["DisplayNameLocKey"] = "KrUt.PowerPole.Name",
                    ["DescriptionLocKey"] = "KrUt.PowerPole.Description",
                    ["FlavorDescriptionLocKey"] = "KrUt.PowerPole.Flavor",
                    ["Icon"] = "Sprites/PowerPole/PowerPoleIcon",
                },
                ["MechanicalBuildingSpec"] = new JObject(),
                // PowerInput is per worker on the job in the electrified buildings; the component sets the multiplier.
                ["MechanicalNodeSpec"] = new JObject
                {
                    ["PowerOutput"] = 0,
                    ["PowerInput"] = 20,
                    ["IsShaft"] = false,
                },
                ["TransputProviderSpec"] = new JObject
                {
                    ["Transputs"] = new JArray(new JObject
                    {
                        ["Coordinates"] = new JObject { ["X"] = 0, ["Y"] = 0, ["Z"] = 0 },
                        ["Directions"] = "Left, Up, Right, Down",
                        ["ReverseRotation"] = false,
                    }),
                    ["IgnoreRotation"] = false,
                },
                ["MechanicalConnectorTargetSpec"] = new JObject(),
                ["PowerPoleSpec"] = new JObject
                {
                    ["RoadRange"] = 20,
                    ["DefaultWorkingSpeedBonus"] = 0.5,
                    ["BuilderSpeedBonus"] = 0.25,
                    ["HaulerMovementBonus"] = 0.25,
                    ["HaulerCarryingBonus"] = 1.0,
                },
            }, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
            return pole.ToString();
        }

        private const string SwitchFolder = "Buildings/Automation/PowerPrioritySwitch";

        // The priority switch is built from the game's Indicator (a 1x1 automation terminal),
        // with our own model and our component instead of the indicator's.
        private string BuildSwitch(string faction)
        {
            string vanilla = $"Buildings/Automation/Indicator/Indicator.{(faction == "Generic" ? "Folktails" : faction)}.blueprint";
            BlueprintFileBundle? bundle = _bundleLoader.GetBundle(vanilla);
            if (bundle == null || bundle.Jsons.Length == 0)
            {
                throw new InvalidOperationException("Vanilla blueprint not found: " + vanilla);
            }
            JObject sw = JObject.Parse(bundle.Jsons[0]);
            sw.Remove("IndicatorSpec");
            string modelFaction = faction == "IronTeeth" ? "IronTeeth" : "Folktails";
            sw.Merge(new JObject
            {
                ["TemplateSpec"] = new JObject
                {
                    ["TemplateName"] = $"PowerPrioritySwitch.{faction}",
                    ["BackwardCompatibleTemplateNames"] = new JArray(),
                },
                ["BuildingSpec"] = new JObject
                {
                    ["BuildingCost"] = new JArray(
                        new JObject { ["Id"] = "Gear", ["Amount"] = 4 },
                        new JObject { ["Id"] = "MetalBlock", ["Amount"] = 2 }),
                    ["ScienceCost"] = SwitchScienceCost,
                },
                ["PlaceableBlockObjectSpec"] = new JObject { ["ToolGroupId"] = "Automation", ["ToolOrder"] = 125 },
                ["LabeledEntitySpec"] = new JObject
                {
                    ["DisplayNameLocKey"] = "KrUt.PowerPole.Switch.Name",
                    ["DescriptionLocKey"] = "KrUt.PowerPole.Switch.Description",
                    ["FlavorDescriptionLocKey"] = "KrUt.PowerPole.Switch.Flavor",
                    ["Icon"] = "Sprites/PowerPole/PowerPrioritySwitchIcon",
                },
                ["DefaultIlluminatorColorSpec"] = new JObject { ["ColorId"] = "Automator" },
                ["PowerPrioritySwitchSpec"] = new JObject(),
                ["Children"] = new JObject
                {
                    ["#Finished"] = new JObject
                    {
                        ["TimbermeshSpec"] = new JObject { ["Model"] = $"{SwitchFolder}/PowerPrioritySwitch.{modelFaction}.Model" },
                        ["CollidersSpec"] = Colliders(
                            Box(0.5f, 0.04f, 0.5f, 0.8f, 0.08f, 0.8f),
                            Box(0.5f, 0.4f, 0.5f, 0.5f, 0.64f, 0.4f)),
                    },
                    ["#Unfinished"] = new JObject
                    {
                        ["Children"] = new JObject
                        {
                            ["ConstructionStage0"] = new JObject
                            {
                                ["TimbermeshSpec"] = new JObject { ["Model"] = $"{SwitchFolder}/PowerPrioritySwitch.{modelFaction}.ConstructionStage0.Model" },
                                ["CollidersSpec"] = Colliders(Box(0.5f, 0.2f, 0.5f, 0.6f, 0.4f, 0.5f)),
                            },
                        },
                    },
                },
            }, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
            return sw.ToString();
        }
    }
}
