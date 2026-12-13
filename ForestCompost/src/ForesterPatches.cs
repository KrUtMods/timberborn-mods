using Bindito.Core;
using HarmonyLib;
using Timberborn.BehaviorSystem;
using Timberborn.Planting;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using Timberborn.Workshops;
using UnityEngine;

namespace ForestCompost
{
    // The forester's job is decided by the game's PlanterWorkplaceBehavior. Fertilizing is
    // slotted in around it: with "fertilize first" before planting, otherwise only when the
    // planter finds nothing to plant (when the forester would otherwise wait idly inside).
    [HarmonyPatch(typeof(PlanterWorkplaceBehavior), nameof(PlanterWorkplaceBehavior.Decide))]
    internal static class PlanterDecidePatch
    {
        private static bool Prefix(PlanterWorkplaceBehavior __instance, BehaviorAgent agent, ref Decision __result)
        {
            ForesterCompost? forester = __instance.GetComponent<ForesterCompost>();
            if (forester == null || !forester.FertilizingPrioritized) return true;
            if (!TryFertilize(forester, agent, out Decision decision)) return true;
            __result = decision;
            return false;
        }

        private static void Postfix(PlanterWorkplaceBehavior __instance, BehaviorAgent agent, ref Decision __result)
        {
            if (!__result.ShouldReleaseNow) return;
            ForesterCompost? forester = __instance.GetComponent<ForesterCompost>();
            if (forester == null) return;
            if (TryFertilize(forester, agent, out Decision decision)) __result = decision;
            else if (TryFetchCompost(forester, agent, out decision)) __result = decision;
        }

        // No hauler brought compost and there is nothing else to do: the forester fetches it
        // himself, the way workshop workers fill their own inputs.
        private static bool TryFetchCompost(ForesterCompost forester, BehaviorAgent agent, out Decision decision)
        {
            decision = default;
            if (forester.HasCompost || forester.Inventory == null || forester.Inventory.IsFull) return false;
            Worker? worker = agent.GetComponent<Worker>();
            if (worker == null || worker.Workplace != forester.Workplace) return false;
            if (forester.PlanTrip(agent.Transform.position).Count == 0) return false;
            FillInputWorkplaceBehavior? fill = forester.GetComponent<FillInputWorkplaceBehavior>();
            if (fill == null) return false;
            decision = fill.Decide(agent);
            return !decision.ShouldReleaseNow;
        }

        private static bool TryFertilize(ForesterCompost forester, BehaviorAgent agent, out Decision decision)
        {
            decision = default;
            Worker? worker = agent.GetComponent<Worker>();
            FertilizeBehavior? behavior = agent.GetComponent<FertilizeBehavior>();
            if (worker == null || behavior == null || worker.Workplace != forester.Workplace) return false;
            if (!behavior.TryStart(forester)) return false;
            Decision first = behavior.Decide(agent);
            if (first.ShouldReleaseNow) return false;
            decision = Decision.TransferNow(behavior, in first);
            return true;
        }
    }

    // Patches are applied when a game is configured and removed when it is left, so they
    // never leak into the main menu or the map editor (same pattern as Replant Swap).
    [Context("Game")]
    internal sealed class ForesterPatchConfigurator : IConfigurator
    {
        internal const string HarmonyId = "Timberborn.KrUt.ForestCompost";

        public void Configure(IContainerDefinition containerDefinition)
        {
            if (!Harmony.HasAnyPatches(HarmonyId))
            {
                new Harmony(HarmonyId).CreateClassProcessor(typeof(PlanterDecidePatch)).Patch();
            }
            containerDefinition.Bind<ForesterPatchLifecycle>().AsSingleton();
        }
    }

    internal sealed class ForesterPatchLifecycle : ILoadableSingleton, IUnloadableSingleton
    {
        public void Load() => Debug.Log("[Forest Compost] Foresters fertilize growing trees with compost.");

        public void Unload() => new Harmony(ForesterPatchConfigurator.HarmonyId).UnpatchAll(ForesterPatchConfigurator.HarmonyId);
    }
}
