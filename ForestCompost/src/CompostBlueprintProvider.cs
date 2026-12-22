using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Timberborn.BlueprintSystem;
using UnityEngine;

namespace ForestCompost
{
    // The Compost Heap's blueprint files in the mod are empty ({}). When the game loads
    // them, this provider fills them in from the vanilla Inventor (workshop behaviour) with
    // our own footprint and model. It also adds the compost store and settings to the
    // game's own Forester, which carries compost out to growing trees.
    public class CompostBlueprintProvider : IBlueprintModifierProvider
    {
        // How much faster a fertilized tree grows (0.6 = +60 %). Trees in a save get no more than this when loaded.
        public const float GrowthBonus = 0.6f;

        private const string HeapPath = "Buildings/Wood/CompostHeap/CompostHeap.";
        private const string ForesterPath = "Buildings/Wood/Forester/Forester.";

        // "Generic" is the variant handed to modded factions; it is built from the Folktails models.
        private static readonly string[] Factions = { "Folktails", "IronTeeth", "Generic" };
        private const string GenericCollection = "ForestCompost.Generic";

        // Unlocking the heap unlocks fertilizing too, so it costs more than a single building would.
        private const int ScienceCost = 600;

        private static string Source(string faction) => faction == "Generic" ? "Folktails" : faction;

        private static readonly string[] HeapDroppedKeywords = { "Science", "Inventor" };

        private readonly BlueprintFileBundleLoader _bundleLoader;
        private readonly Dictionary<string, string?> _cache = new Dictionary<string, string?>();

        public string ModifierName => "Forest Compost";

        public CompostBlueprintProvider(BlueprintFileBundleLoader bundleLoader)
        {
            _bundleLoader = bundleLoader;
        }

        public IEnumerable<string> GetModifiers(string blueprintPath)
        {
            string path = Normalize(blueprintPath);
            if (path.Contains("faction"))
            {
                string? factionPatch = GetCached("faction:" + path, () => PatchModdedFaction(blueprintPath));
                if (factionPatch != null) yield return factionPatch;
                yield break;
            }
            foreach (string faction in Factions)
            {
                string suffix = faction.ToLowerInvariant() + ".blueprint";
                if (path.EndsWith((HeapPath + suffix).ToLowerInvariant()))
                {
                    string? json = GetCached("heap." + faction, () => BuildHeap(faction));
                    if (json != null) yield return json;
                }
                else if (faction != "Generic" && path.EndsWith((ForesterPath + suffix).ToLowerInvariant()))
                {
                    yield return ForesterPatch();
                }
            }
        }

        private string? GetCached(string key, Func<string?> build)
        {
            if (!_cache.TryGetValue(key, out string? json))
            {
                try
                {
                    json = build();
                }
                catch (Exception e)
                {
                    Debug.LogError("[Forest Compost] Could not build blueprint " + key + ": " + e);
                    json = null;
                }
                _cache[key] = json;
            }
            return json;
        }

        private string BuildHeap(string faction)
        {
            JObject heap = LoadVanilla($"Buildings/Science/Inventor/Inventor.{Source(faction)}.blueprint");
            JObject forester = LoadVanilla($"Buildings/Wood/Forester/Forester.{Source(faction)}.blueprint");
            DropKeys(heap, HeapDroppedKeywords);

            Merge(heap, new JObject
            {
                ["TemplateSpec"] = Template($"CompostHeap.{faction}"),
                ["BuildingSpec"] = new JObject
                {
                    // Gears as a progression gate before metal (decision 2026-12-11).
                    ["BuildingCost"] = Cost(("Log", 20), ("Plank", 20), ("Gear", 15)),
                    ["ScienceCost"] = ScienceCost,
                },
                ["LabeledEntitySpec"] = Label("CompostHeap", "Sprites/Compost/CompostHeapIcon"),
                ["ManufactorySpec"] = new JObject
                {
                    ["ProductionRecipeIds"] = new JArray("KrUt.Compost"),
                },
            });
            PlaceNextToForester(heap, forester, 1);
            // Inventor parts that don't fit a compost yard (power hookup, animated machine).
            heap.Remove("TransputProviderSpec");
            heap.Remove("MechanicalConnectorTargetSpec");
            heap.Remove("WorkshopAnimationControllerSpec");
            // Own footprint (3x2, door in the middle of the long side) and own model.
            JObject block = (JObject)heap.SelectToken("BlockObjectSpec.Blocks[0]")!.DeepClone();
            SetFootprint(heap, 3, 2, 1, Enumerable.Range(0, 6).Select(_ => (JObject)block.DeepClone()), 1);
            heap["BuildingAccessibleSpec"]!["LocalAccess"] = Vec(1.5f, 0.05f, 0.3f);
            // The game's own driveway piece, so the road runs in under the walkway without a strip of grass.
            heap["DrivewayModelsSpec"] = new JObject
            {
                ["Driveways"] = new JArray(new JObject
                {
                    ["Driveway"] = "NarrowCenter",
                    ["HasCustomCoordinates"] = false,
                    ["CustomCoordinates"] = new JObject { ["X"] = 0, ["Y"] = 0, ["Z"] = 0 },
                    ["CustomDirection"] = "Down",
                    ["DrivewayMode"] = "Unidirectional",
                }),
            };
            heap["Children"] = Model("CompostHeap", faction, "ConstructionBase3x2",
                new[] { Box(1.5f, 0.29f, 1.27f, 2.95f, 0.58f, 1.36f), Box(1.5f, 0.87f, 1.3f, 1.15f, 0.18f, 1.3f), Box(1.5f, 0.04f, 0.31f, 2.95f, 0.08f, 0.6f), Box(2.68f, 0.25f, 0.3f, 0.4f, 0.45f, 0.4f), Box(0.62f, 0.17f, 0.32f, 0.42f, 0.22f, 0.3f) },
                new[] { Box(1.5f, 0.24f, 1.27f, 2.95f, 0.48f, 1.36f) });
            return heap.ToString();
        }

        // Patch for the game's own Forester (both factions): a small compost store that
        // haulers fill, and the fertilizing settings. The behaviour itself is added in code.
        private static string ForesterPatch() => new JObject
        {
            ["ForesterCompostSpec"] = new JObject
            {
                ["Capacity"] = 10,
                ["TreesPerCompost"] = 3,
                ["DaysPerTree"] = 3.0,
                ["GrowthBonus"] = GrowthBonus,
                ["HoursPerTree"] = 0.25,
                // Refresh a tree this long before its compost runs out, so growth isn't interrupted.
                ["RefreshMarginDays"] = 0.5,
            },
        }.ToString();

        // Modded factions (anything but Folktails / Iron Teeth) get our generic building
        // collection added to their FactionSpec, unless they already use the Folktails or
        // Iron Teeth building collection (then they get those buildings already).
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
            Debug.Log("[Forest Compost] Adding compost buildings to modded faction " + id);
            return new JObject
            {
                ["FactionSpec"] = new JObject
                {
                    ["TemplateCollectionIds#append"] = new JArray(GenericCollection),
                },
            }.ToString();
        }

        private static void SetFootprint(JObject blueprint, int x, int y, int z, IEnumerable<JObject> blocks, int entranceX)
        {
            JObject spec = (JObject)blueprint["BlockObjectSpec"]!;
            spec["Size"] = new JObject { ["X"] = x, ["Y"] = y, ["Z"] = z };
            spec["Blocks"] = new JArray(blocks);
            spec["Entrance"] = new JObject
            {
                ["HasEntrance"] = true,
                ["Coordinates"] = new JObject { ["X"] = entranceX, ["Y"] = -1, ["Z"] = 0 },
            };
        }

        // Our models (tools/compost_model.py). Modded factions get the Folktails look.
        private static JObject Model(string building, string faction, string constructionBase, JObject[] finished, JObject[] unfinished)
        {
            string look = faction == "IronTeeth" ? "IronTeeth" : "Folktails";
            string folder = $"Buildings/Wood/{building}/{building}.{look}";
            return new JObject
            {
                ["#Finished"] = new JObject
                {
                    ["TimbermeshSpec"] = new JObject { ["Model"] = folder + ".Model" },
                    ["CollidersSpec"] = Colliders(finished),
                },
                ["#Unfinished"] = new JObject
                {
                    ["Children"] = new JObject
                    {
                        [constructionBase + "#nested"] = new JObject
                        {
                            ["BlueprintPath"] = $"ConstructionBases/{constructionBase}/{constructionBase}.blueprint",
                        },
                        ["ConstructionStage0"] = new JObject
                        {
                            ["TimbermeshSpec"] = new JObject { ["Model"] = folder + ".ConstructionStage0.Model" },
                            ["CollidersSpec"] = Colliders(unfinished),
                        },
                    },
                },
            };
        }

        // Unity coordinates: X/Z across the footprint, Y up.
        private static JObject Vec(float x, float y, float z) => new JObject { ["X"] = x, ["Y"] = y, ["Z"] = z };

        private static JObject Box(float x, float y, float z, float sx, float sy, float sz) => new JObject
        {
            ["Center"] = Vec(x, y, z),
            ["Size"] = Vec(sx, sy, sz),
        };

        private static JObject Colliders(JObject[] boxes) => new JObject
        {
            ["BoxColliders"] = new JArray(boxes),
            ["SphereColliders"] = new JArray(),
            ["CapsuleColliders"] = new JArray(),
        };

        private JObject LoadVanilla(string path)
        {
            BlueprintFileBundle? bundle = _bundleLoader.GetBundle(path);
            if (bundle == null || bundle.Jsons.Length == 0)
            {
                throw new InvalidOperationException("Vanilla blueprint not found: " + path);
            }
            // The first file in the bundle is the game's own; later ones are other
            // mods' patches, which we don't want copied into our building.
            return JObject.Parse(bundle.Jsons[0]);
        }

        private static void PlaceNextToForester(JObject building, JObject forester, int offset)
        {
            JToken? group = forester.SelectToken("PlaceableBlockObjectSpec.ToolGroupId");
            int? order = forester.SelectToken("PlaceableBlockObjectSpec.ToolOrder")?.Value<int?>();
            if (building["PlaceableBlockObjectSpec"] is JObject placeable)
            {
                if (group != null) placeable["ToolGroupId"] = group.DeepClone();
                if (order.HasValue) placeable["ToolOrder"] = order.Value + offset;
            }
        }

        private static void DropKeys(JObject blueprint, string[] keywords)
        {
            foreach (JProperty property in blueprint.Properties().ToList())
            {
                if (property.Name == "Children") continue;
                if (keywords.Any(k => property.Name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    property.Remove();
                }
            }
        }

        private static void Merge(JObject target, JObject changes)
        {
            target.Merge(changes, new JsonMergeSettings
            {
                MergeArrayHandling = MergeArrayHandling.Replace,
                MergeNullValueHandling = MergeNullValueHandling.Ignore,
            });
        }

        private static JObject Template(string name) => new JObject
        {
            ["TemplateName"] = name,
            ["BackwardCompatibleTemplateNames"] = new JArray(),
        };

        private static JObject Label(string building, string icon) => new JObject
        {
            ["DisplayNameLocKey"] = $"KrUt.{building}.Name",
            ["DescriptionLocKey"] = $"KrUt.{building}.Description",
            ["FlavorDescriptionLocKey"] = $"KrUt.{building}.Flavor",
            ["Icon"] = icon,
        };

        private static JArray Cost(params (string id, int amount)[] goods) =>
            new JArray(goods.Select(g => new JObject { ["Id"] = g.id, ["Amount"] = g.amount }));

        private static string Normalize(string path) =>
            path.Replace('\\', '/').TrimStart('/').ToLowerInvariant()
                .Replace(".blueprint.json", ".blueprint");
    }
}
