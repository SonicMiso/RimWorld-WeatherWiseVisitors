using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;

namespace WeatherWiseVisitors
{
    public sealed class WeatherWiseVisitorsSettings : ModSettings
    {
        public int comfortRangePreset = 1;
        public bool destroyReplacedApparel = true;
        public bool logOutfitGeneration;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref comfortRangePreset, "comfortRangePreset", 1);
            Scribe_Values.Look(ref destroyReplacedApparel, "destroyReplacedApparel", true);
            Scribe_Values.Look(ref logOutfitGeneration, "logOutfitGeneration", false);
            comfortRangePreset = Mathf.Clamp(comfortRangePreset, 0, 2);
            base.ExposeData();
        }
    }

    public sealed class WeatherWiseVisitorsMod : Mod
    {
        private static WeatherWiseVisitorsSettings settings;

        internal static WeatherWiseVisitorsSettings Settings => settings;

        public WeatherWiseVisitorsMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<WeatherWiseVisitorsSettings>();
        }

        public override string SettingsCategory()
        {
            return "WeatherWise Visitors";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.Label("Adaptive comfort range (based on absolute outdoor map temperature)");
            if (listing.RadioButton("Loose (50%)", settings.comfortRangePreset == 0))
            {
                settings.comfortRangePreset = 0;
            }

            if (listing.RadioButton("Moderate (30%)", settings.comfortRangePreset == 1))
            {
                settings.comfortRangePreset = 1;
            }

            if (listing.RadioButton("Close-fitting (10%)", settings.comfortRangePreset == 2))
            {
                settings.comfortRangePreset = 2;
            }

            listing.CheckboxLabeled("Destroy replaced apparel", ref settings.destroyReplacedApparel);
            listing.CheckboxLabeled("Log visitor outfit generation", ref settings.logOutfitGeneration);
            listing.End();
        }
    }

    [StaticConstructorOnStartup]
    internal static class ModBootstrap
    {
        static ModBootstrap()
        {
            Harmony harmony = new Harmony("SonicMiso.WeatherWiseVisitors");
            harmony.PatchAll(typeof(ModBootstrap).Assembly);
            PatchHospitalityVisitorSpawn(harmony);
        }

        private static void PatchHospitalityVisitorSpawn(Harmony harmony)
        {
            const string utilityTypeName = "Hospitality.Utilities.SpawnGroupUtility";
            Type utilityType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(utilityTypeName, throwOnError: false))
                .FirstOrDefault(type => type != null);
            if (utilityType == null)
            {
                return;
            }

            Type[] signature = { typeof(List<Pawn>), typeof(Pawn), typeof(Map), typeof(IntVec3) };
            MethodInfo target = utilityType.GetMethod(
                "SpawnVisitor",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance,
                binder: null,
                types: signature,
                modifiers: null);
            if (target == null || !target.IsStatic || target.ReturnType != typeof(Pawn))
            {
                Log.Warning("[WeatherWise Visitors] Hospitality is loaded, but its expected SpawnVisitor method was not found.");
                return;
            }

            MethodInfo postfix = typeof(HospitalityVisitorSpawnPatch).GetMethod(
                nameof(HospitalityVisitorSpawnPatch.Postfix),
                BindingFlags.Public | BindingFlags.Static);
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
        }
    }

    [HarmonyPatch(typeof(IncidentWorker_VisitorGroup), "TryExecuteWorker")]
    internal static class VisitorGroupSpawnPatch
    {
        private const int OutfitBeamWidth = 32;
        private const int MaxOutfitPieces = 6;
        private const string OxygenPackDefName = "VGE_Apparel_OxygenPack";
        private const string OxygenCanisterDefName = "VGE_OxygenCanister";

        private static void Prefix(IncidentParms parms, out SpawnSnapshot __state)
        {
            Map map = parms.target as Map;
            __state = map == null
                ? null
                : new SpawnSnapshot(map, new HashSet<Pawn>(map.mapPawns.AllPawnsSpawned));
        }

        private static void Postfix(bool __result, SpawnSnapshot __state)
        {
            if (!__result || __state == null)
            {
                return;
            }

            float outdoorTemperature = __state.Map.mapTemperature.OutdoorTemp;
            foreach (Pawn pawn in __state.Map.mapPawns.AllPawnsSpawned)
            {
                if (!__state.ExistingPawns.Contains(pawn) && pawn.RaceProps.Humanlike)
                {
                    EquipForTemperature(pawn, outdoorTemperature);
                }
            }
        }

        internal static void EquipForTemperature(Pawn pawn, float outdoorTemperature)
        {
            if (pawn?.apparel == null || WeatherWiseVisitorsMod.Settings == null)
            {
                return;
            }

            int requestedPreset = WeatherWiseVisitorsMod.Settings.comfortRangePreset;
            float randomFactor = Rand.Range(1.05f, 1.10f);
            float margin = GetEffectiveMargin(outdoorTemperature, requestedPreset, randomFactor);
            float targetMin = outdoorTemperature - margin;
            float targetMax = outdoorTemperature + margin;
            List<Apparel> originalApparel = pawn.apparel.WornApparel.ToList();
            List<Apparel> newApparel = new List<Apparel>();
            bool outfitCommitted = false;
            List<ApparelChoice> selectedOutfit = null;
            ScoredOutfit selectedScoredOutfit = null;
            bool closestFallback = false;
            string result = "rolled back (unexpected failure)";
            CanisterSnapshot canisterSnapshot = CreateCanisterSnapshot(pawn.Map);

            try
            {
                try
                {
                    foreach (Apparel apparel in originalApparel)
                    {
                        DetachApparelFromOwner(pawn, apparel);
                    }

                    float baseMin = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
                    float baseMax = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
                    List<ApparelChoice> choices = BuildApparelChoices(pawn, baseMin, baseMax, out List<ApparelChoice> neutralChoices);
                    selectedScoredOutfit = SelectFirstPresetOutfit(
                        requestedPreset,
                        outdoorTemperature,
                        randomFactor,
                        (candidateMin, candidateMax) =>
                            FindScoredOutfits(pawn, choices, neutralChoices, candidateMin, candidateMax, outdoorTemperature),
                        out int selectedPreset,
                        out margin);

                    if (selectedScoredOutfit == null)
                    {
                        margin = 0f;
                        targetMin = outdoorTemperature;
                        targetMax = outdoorTemperature;
                        List<ScoredOutfit> zeroMarginOutfits =
                            FindScoredOutfits(pawn, choices, neutralChoices, targetMin, targetMax, outdoorTemperature);
                        selectedScoredOutfit = SelectBestTargetCoveringOutfit(
                            zeroMarginOutfits,
                            targetMin,
                            targetMax,
                            outdoorTemperature);

                        if (selectedScoredOutfit == null)
                        {
                            selectedScoredOutfit = SelectClosestScoredOutfit(zeroMarginOutfits, outdoorTemperature);
                            closestFallback = selectedScoredOutfit != null;
                        }

                        result = selectedScoredOutfit == null
                            ? "rolled back (no constructible and wearable apparel outfit was available; original apparel retained)"
                            : closestFallback
                                ? "equipped closest evaluated outfit (comfort distance " +
                                  GetTemperatureDistance(
                                      selectedScoredOutfit.Min,
                                      selectedScoredOutfit.Max,
                                      outdoorTemperature).ToString("0.0") +
                                  " °C; no evaluated outfit covers outdoor temperature)"
                                : "equipped with zero-margin target";
                    }
                    else
                    {
                        targetMin = outdoorTemperature - margin;
                        targetMax = outdoorTemperature + margin;
                        result = selectedPreset == requestedPreset ? "equipped" : "equipped using a tighter preset";
                    }

                    if (selectedScoredOutfit == null || !HasUsableOutfit(selectedScoredOutfit.Items?.Count ?? 0))
                    {
                        return;
                    }

                    selectedOutfit = selectedScoredOutfit.Items;
                    foreach (ApparelChoice choice in selectedOutfit)
                    {
                        Apparel apparel = ThingMaker.MakeThing(choice.Def, choice.Stuff) as Apparel;
                        if (apparel == null || !ApparelUtility.HasPartsToWear(pawn, choice.Def))
                        {
                            apparel?.Destroy(DestroyMode.Vanish);
                            result = "rolled back (selected apparel could not be created or worn)";
                            return;
                        }

                        newApparel.Add(apparel);
                    }

                    if (!WeatherWiseVisitorsMod.Settings.destroyReplacedApparel)
                    {
                        RestoreApparel(pawn, originalApparel, originalApparel);
                        foreach (Apparel apparel in originalApparel)
                        {
                            if (!pawn.apparel.TryDrop(apparel))
                            {
                                result = "rolled back (original apparel could not be dropped)";
                                return;
                            }
                        }
                    }

                    foreach (Apparel apparel in newApparel)
                    {
                        pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                        if (!pawn.apparel.WornApparel.Contains(apparel))
                        {
                            result = "rolled back (selected apparel could not be equipped)";
                            return;
                        }
                    }

                    float actualMin = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
                    float actualMax = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
                    if (Math.Abs(actualMin - selectedScoredOutfit.Min) > 0.01f ||
                        Math.Abs(actualMax - selectedScoredOutfit.Max) > 0.01f ||
                        (!closestFallback && !IsComfortableAtTemperature(actualMin, actualMax, outdoorTemperature)))
                    {
                        result = "rolled back (equipped outfit did not match its evaluated temperature stats)";
                        return;
                    }

                    outfitCommitted = true;
                }
                finally
                {
                    if (!outfitCommitted)
                    {
                        try
                        {
                            foreach (Apparel apparel in newApparel)
                            {
                                if (apparel.Destroyed)
                                {
                                    continue;
                                }

                                DetachApparelFromOwner(pawn, apparel);
                                if (apparel.Spawned)
                                {
                                    apparel.DeSpawn(DestroyMode.Vanish);
                                }

                                apparel.Destroy(DestroyMode.Vanish);
                            }
                        }
                        finally
                        {
                            RestoreApparel(pawn, originalApparel, originalApparel);
                        }
                    }
                }

                if (WeatherWiseVisitorsMod.Settings.destroyReplacedApparel)
                {
                    foreach (Apparel apparel in originalApparel)
                    {
                        DestroyReplacedApparel(pawn, apparel);
                    }
                }
            }
            finally
            {
                try
                {
                    CleanupNewCanisters(canisterSnapshot);
                }
                finally
                {
                    if (WeatherWiseVisitorsMod.Settings.logOutfitGeneration)
                    {
                        LogOutfitAttempt(pawn, outdoorTemperature, margin, targetMin, targetMax, selectedOutfit, result);
                    }
                }
            }
        }

        internal static bool IsOxygenPackCandidate(string apparelDefName)
        {
            return !string.Equals(apparelDefName, OxygenPackDefName, StringComparison.Ordinal);
        }

        private static CanisterSnapshot CreateCanisterSnapshot(Map map)
        {
            if (map == null)
            {
                return null;
            }

            ThingDef canisterDef = DefDatabase<ThingDef>.GetNamedSilentFail(OxygenCanisterDefName);
            if (canisterDef == null)
            {
                return null;
            }

            return new CanisterSnapshot(map, canisterDef, GetMapCanisterStacks(map, canisterDef));
        }

        private static List<CanisterCleanupPlanner.StackCount<Thing>> GetMapCanisterStacks(Map map, ThingDef canisterDef)
        {
            return map.listerThings.ThingsOfDef(canisterDef)
                .Where(thing => thing != null && !thing.Destroyed)
                .Select(thing => new CanisterCleanupPlanner.StackCount<Thing>(thing, thing.stackCount))
                .ToList();
        }

        private static void CleanupNewCanisters(CanisterSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return;
            }

            try
            {
                List<CanisterCleanupPlanner.StackRemoval<Thing>> removals = CanisterCleanupPlanner.BuildStackCleanupPlan(
                    true,
                    snapshot.Stacks,
                    GetMapCanisterStacks(snapshot.Map, snapshot.Def));

                foreach (CanisterCleanupPlanner.StackRemoval<Thing> removal in removals)
                {
                    Thing thing = removal.Thing;
                    if (thing == null || thing.Destroyed || removal.Count <= 0)
                    {
                        continue;
                    }

                    int currentAddedCount = CanisterCleanupPlanner.GetRemovableCount(removal, thing.stackCount);
                    if (currentAddedCount <= 0)
                    {
                        continue;
                    }

                    if (removal.PreservedCount == 0 && currentAddedCount >= thing.stackCount)
                    {
                        thing.Destroy(DestroyMode.Vanish);
                        continue;
                    }

                    Thing addedStack = thing.SplitOff(currentAddedCount);
                    if (addedStack == null)
                    {
                        Log.Error("[WeatherWise Visitors] Could not split newly added VGE oxygen canisters from an existing stack.");
                        continue;
                    }

                    addedStack.Destroy(DestroyMode.Vanish);
                }
            }
            catch (Exception exception)
            {
                Log.Error("[WeatherWise Visitors] Failed to clean up newly added VGE oxygen canisters: " + exception);
            }
        }

        private sealed class CanisterSnapshot
        {
            internal readonly Map Map;
            internal readonly ThingDef Def;
            internal readonly List<CanisterCleanupPlanner.StackCount<Thing>> Stacks;

            internal CanisterSnapshot(Map map, ThingDef def, List<CanisterCleanupPlanner.StackCount<Thing>> stacks)
            {
                Map = map;
                Def = def;
                Stacks = stacks;
            }
        }

        private static void LogOutfitAttempt(
            Pawn pawn,
            float outdoorTemperature,
            float margin,
            float targetMin,
            float targetMax,
            List<ApparelChoice> outfit,
            string result)
        {
            string selectedApparel = outfit == null || outfit.Count == 0
                ? "none"
                : string.Join(", ", outfit.Select(choice =>
                    choice.Stuff == null
                        ? choice.Def.label
                        : choice.Stuff.label + " " + choice.Def.label));
            Log.Message(
                "[WeatherWise Visitors] Visitor outfit " + result +
                " for " + pawn.LabelShort +
                "; outdoor temperature: " + outdoorTemperature.ToString("0.0") + " °C" +
                "; effective margin: " + margin.ToString("0.0") + " °C" +
                "; target comfort range: " + targetMin.ToString("0.0") + " to " + targetMax.ToString("0.0") + " °C" +
                "; selected outfit: " + selectedApparel + ".");
        }

        internal static float GetRangeMultiplier(int comfortRangePreset)
        {
            switch (comfortRangePreset)
            {
                case 0:
                    return 0.50f;
                case 2:
                    return 0.10f;
                default:
                    return 0.30f;
            }
        }

        internal static float GetEffectiveMargin(float outdoorTemperature, int comfortRangePreset, float randomFactor)
        {
            return Math.Abs(outdoorTemperature) *
                   GetRangeMultiplier(comfortRangePreset) *
                   Math.Clamp(randomFactor, 1.05f, 1.10f);
        }

        internal static bool HasUsableOutfit(int apparelCount)
        {
            return apparelCount > 0;
        }

        internal static List<int> GetPresetFallbackOrder(int selectedPreset)
        {
            List<int> presets = new List<int>();
            for (int preset = Math.Clamp(selectedPreset, 0, 2); preset <= 2; preset++)
            {
                presets.Add(preset);
            }

            return presets;
        }

        internal static ScoredOutfit SelectFirstPresetOutfit(
            int selectedPreset,
            float outdoorTemperature,
            float randomFactor,
            Func<float, float, List<ScoredOutfit>> evaluateTarget,
            out int matchedPreset,
            out float matchedMargin)
        {
            foreach (int preset in GetPresetFallbackOrder(selectedPreset))
            {
                float margin = GetEffectiveMargin(outdoorTemperature, preset, randomFactor);
                float targetMin = outdoorTemperature - margin;
                float targetMax = outdoorTemperature + margin;
                ScoredOutfit selected = SelectBestTargetCoveringOutfit(
                    evaluateTarget(targetMin, targetMax),
                    targetMin,
                    targetMax,
                    outdoorTemperature);
                if (selected != null)
                {
                    matchedPreset = preset;
                    matchedMargin = margin;
                    return selected;
                }
            }

            matchedPreset = -1;
            matchedMargin = 0f;
            return null;
        }

        private static List<ScoredOutfit> FindScoredOutfits(
            Pawn pawn,
            List<ApparelChoice> choices,
            List<ApparelChoice> neutralChoices,
            float targetMin,
            float targetMax,
            float outdoorTemperature)
        {
            float baseMin = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
            float baseMax = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
            List<OutfitNode> beam = new List<OutfitNode>
            {
                new OutfitNode(new List<ApparelChoice>(), -1, baseMin, baseMax)
            };
            List<OutfitNode> finalists = new List<OutfitNode>();

            for (int depth = 0; depth < MaxOutfitPieces && beam.Count > 0; depth++)
            {
                List<OutfitNode> expanded = new List<OutfitNode>();
                foreach (OutfitNode node in beam)
                {
                    for (int index = node.NextChoiceIndex + 1; index < choices.Count; index++)
                    {
                        ApparelChoice choice = choices[index];
                        if (node.Items.Any(item =>
                                item.Def == choice.Def ||
                                !ApparelUtility.CanWearTogether(choice.Def, item.Def, pawn.RaceProps.body)))
                        {
                            continue;
                        }

                        List<ApparelChoice> items = new List<ApparelChoice>(node.Items) { choice };
                        expanded.Add(new OutfitNode(
                            items,
                            index,
                            node.EstimatedMin + choice.MinDelta,
                            node.EstimatedMax + choice.MaxDelta));
                    }
                }

                expanded.Sort((left, right) => CompareOutfits(
                    left.EstimatedMin,
                    left.EstimatedMax,
                    left.Items.Count,
                    right.EstimatedMin,
                    right.EstimatedMax,
                    right.Items.Count,
                    targetMin,
                    targetMax,
                    outdoorTemperature));
                beam = expanded.Take(OutfitBeamWidth).ToList();
                finalists.AddRange(beam);
            }

            List<ScoredOutfit> scored = new List<ScoredOutfit>();
            foreach (OutfitNode finalist in finalists)
            {
                if (TryEvaluateOutfit(pawn, finalist.Items, out float min, out float max))
                {
                    scored.Add(new ScoredOutfit(finalist.Items, min, max));
                }
            }

            foreach (ApparelChoice choice in neutralChoices)
            {
                List<ApparelChoice> items = new List<ApparelChoice> { choice };
                if (TryEvaluateOutfit(pawn, items, out float min, out float max))
                {
                    scored.Add(new ScoredOutfit(items, min, max));
                }
            }

            return scored;
        }

        internal static ScoredOutfit SelectBestTargetCoveringOutfit(
            List<ScoredOutfit> scored,
            float targetMin,
            float targetMax,
            float outdoorTemperature)
        {
            List<ScoredOutfit> covering = scored
                .Where(candidate =>
                    candidate.Min <= targetMin &&
                    candidate.Max >= targetMax &&
                    IsComfortableAtTemperature(candidate.Min, candidate.Max, outdoorTemperature))
                .ToList();
            if (covering.Count == 0)
            {
                return null;
            }

            covering.Sort((left, right) => CompareOutfits(
                left.Min,
                left.Max,
                left.Items?.Count ?? 0,
                right.Min,
                right.Max,
                right.Items?.Count ?? 0,
                targetMin,
                targetMax,
                outdoorTemperature));
            ScoredOutfit best = covering[0];
            List<ScoredOutfit> equallyGood = covering
                .Where(candidate => SameOutfitScore(candidate, best, targetMin, targetMax))
                .ToList();
            return equallyGood.Count == 1 ? equallyGood[0] : ChooseRandomOutfit(equallyGood);
        }

        internal static ScoredOutfit SelectClosestScoredOutfit(List<ScoredOutfit> scored, float outdoorTemperature)
        {
            return SelectClosestScoredOutfit(scored, outdoorTemperature, count => Rand.Range(0, count));
        }

        internal static ScoredOutfit SelectClosestScoredOutfit(
            List<ScoredOutfit> scored,
            float outdoorTemperature,
            Func<int, int> chooseRandomIndex)
        {
            if (scored.Count == 0)
            {
                return null;
            }

            List<ScoredOutfit> ordered = scored.ToList();
            ordered.Sort((left, right) => CompareClosestOutfits(left, right, outdoorTemperature));
            ScoredOutfit best = ordered[0];
            List<ScoredOutfit> equallyGood = ordered
                .Where(candidate => CompareClosestOutfits(candidate, best, outdoorTemperature) == 0)
                .ToList();
            return equallyGood.Count == 1
                ? equallyGood[0]
                : equallyGood[chooseRandomIndex(equallyGood.Count)];
        }

        private static ScoredOutfit ChooseRandomOutfit(List<ScoredOutfit> equallyGood)
        {
            return equallyGood[Rand.Range(0, equallyGood.Count)];
        }

        private static int CompareClosestOutfits(ScoredOutfit left, ScoredOutfit right, float outdoorTemperature)
        {
            int compare = GetTemperatureDistance(left.Min, left.Max, outdoorTemperature)
                .CompareTo(GetTemperatureDistance(right.Min, right.Max, outdoorTemperature));
            if (compare != 0)
            {
                return compare;
            }

            compare = (left.Max - left.Min).CompareTo(right.Max - right.Min);
            if (compare != 0)
            {
                return compare;
            }

            return (left.Items?.Count ?? 0).CompareTo(right.Items?.Count ?? 0);
        }

        internal static bool IsComfortableAtTemperature(float min, float max, float temperature)
        {
            return min <= temperature && temperature <= max;
        }

        internal static float GetTemperatureDistance(float min, float max, float temperature)
        {
            return Math.Max(0f, min - temperature) + Math.Max(0f, temperature - max);
        }

        private static List<ApparelChoice> BuildApparelChoices(
            Pawn pawn,
            float baseMin,
            float baseMax,
            out List<ApparelChoice> neutralChoices)
        {
            List<ApparelChoice> choices = new List<ApparelChoice>();
            neutralChoices = new List<ApparelChoice>();
            foreach (ThingDef apparelDef in DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.IsApparel && def.destroyable))
            {
                if (!IsOxygenPackCandidate(apparelDef.defName) ||
                    !ApparelUtility.HasPartsToWear(pawn, apparelDef))
                {
                    continue;
                }

                ThingDef stuff = apparelDef.MadeFromStuff ? GenStuff.DefaultStuffFor(apparelDef) : null;
                if (apparelDef.MadeFromStuff && stuff == null)
                {
                    continue;
                }

                Apparel apparel = ThingMaker.MakeThing(apparelDef, stuff) as Apparel;
                if (apparel == null || !apparel.PawnCanWear(pawn))
                {
                    apparel?.Destroy(DestroyMode.Vanish);
                    continue;
                }

                bool worn = false;
                try
                {
                    pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                    worn = pawn.apparel.WornApparel.Contains(apparel);
                    if (worn)
                    {
                        float minDelta = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin) - baseMin;
                        float maxDelta = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax) - baseMax;
                        if (!HasTemperatureEffect(minDelta, maxDelta))
                        {
                            neutralChoices.Add(new ApparelChoice(apparelDef, stuff, 0f, 0f));
                            continue;
                        }

                        choices.Add(new ApparelChoice(
                            apparelDef,
                            stuff,
                            minDelta,
                            maxDelta));
                    }
                }
                finally
                {
                    if (pawn.apparel.WornApparel.Contains(apparel))
                    {
                        pawn.apparel.Remove(apparel);
                    }

                    if (!apparel.Destroyed)
                    {
                        apparel.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            ShuffleChoices(choices);
            ShuffleChoices(neutralChoices);
            return choices;
        }

        internal static bool HasTemperatureEffect(float minDelta, float maxDelta)
        {
            return !Mathf.Approximately(minDelta, 0f) || !Mathf.Approximately(maxDelta, 0f);
        }

        private static void ShuffleChoices(List<ApparelChoice> choices)
        {
            for (int i = choices.Count - 1; i > 0; i--)
            {
                int swapIndex = Rand.Range(0, i + 1);
                ApparelChoice choice = choices[i];
                choices[i] = choices[swapIndex];
                choices[swapIndex] = choice;
            }
        }

        private static bool TryEvaluateOutfit(Pawn pawn, List<ApparelChoice> choices, out float min, out float max)
        {
            List<Apparel> trialApparel = new List<Apparel>(choices.Count);
            min = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
            max = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);

            try
            {
                foreach (ApparelChoice choice in choices)
                {
                    Apparel apparel = ThingMaker.MakeThing(choice.Def, choice.Stuff) as Apparel;
                    if (apparel == null || !apparel.PawnCanWear(pawn))
                    {
                        apparel?.Destroy(DestroyMode.Vanish);
                        return false;
                    }

                    trialApparel.Add(apparel);
                    pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                    if (!pawn.apparel.WornApparel.Contains(apparel))
                    {
                        return false;
                    }
                }

                min = pawn.GetStatValue(StatDefOf.ComfyTemperatureMin);
                max = pawn.GetStatValue(StatDefOf.ComfyTemperatureMax);
                return true;
            }
            finally
            {
                foreach (Apparel apparel in trialApparel)
                {
                    if (pawn.apparel.WornApparel.Contains(apparel))
                    {
                        pawn.apparel.Remove(apparel);
                    }

                    if (!apparel.Destroyed)
                    {
                        apparel.Destroy(DestroyMode.Vanish);
                    }
                }
            }
        }

        private static int CompareOutfits(
            float leftMin,
            float leftMax,
            int leftCount,
            float rightMin,
            float rightMax,
            int rightCount,
            float targetMin,
            float targetMax,
            float outdoorTemperature)
        {
            int compare = GetTemperatureDistance(leftMin, leftMax, outdoorTemperature)
                .CompareTo(GetTemperatureDistance(rightMin, rightMax, outdoorTemperature));
            if (compare != 0)
            {
                return compare;
            }

            GetOutfitScore(leftMin, leftMax, targetMin, targetMax, out float leftShortfall, out float leftExcess);
            GetOutfitScore(rightMin, rightMax, targetMin, targetMax, out float rightShortfall, out float rightExcess);
            compare = leftShortfall.CompareTo(rightShortfall);
            if (compare != 0)
            {
                return compare;
            }

            compare = leftExcess.CompareTo(rightExcess);
            return compare != 0 ? compare : leftCount.CompareTo(rightCount);
        }

        private static void GetOutfitScore(
            float min,
            float max,
            float targetMin,
            float targetMax,
            out float shortfall,
            out float excess)
        {
            shortfall = Math.Max(0f, min - targetMin) + Math.Max(0f, targetMax - max);
            excess = Math.Max(0f, targetMin - min) + Math.Max(0f, max - targetMax);
        }

        private static bool SameOutfitScore(ScoredOutfit left, ScoredOutfit right, float targetMin, float targetMax)
        {
            GetOutfitScore(left.Min, left.Max, targetMin, targetMax, out float leftShortfall, out float leftExcess);
            GetOutfitScore(right.Min, right.Max, targetMin, targetMax, out float rightShortfall, out float rightExcess);
            return Math.Abs(leftShortfall - rightShortfall) < 0.01f &&
                   Math.Abs(leftExcess - rightExcess) < 0.01f &&
                   (left.Items?.Count ?? 0) == (right.Items?.Count ?? 0);
        }

        private static void DestroyReplacedApparel(Pawn pawn, Apparel apparel)
        {
            DetachApparelFromOwner(pawn, apparel);
            if (!apparel.Destroyed)
            {
                apparel.Destroy(DestroyMode.Vanish);
            }

            if (!apparel.Destroyed ||
                apparel.ParentHolder != null ||
                pawn.apparel.WornApparel.Contains(apparel) ||
                (pawn.inventory != null && pawn.inventory.innerContainer.Contains(apparel)))
            {
                Log.Error("[WeatherWise Visitors] Replaced apparel could not be fully removed from " + pawn + ".");
            }
        }

        private static void RestoreApparel(Pawn pawn, List<Apparel> originalOrder, List<Apparel> removedApparel)
        {
            foreach (Apparel apparel in removedApparel)
            {
                if (!apparel.Destroyed && !pawn.apparel.WornApparel.Contains(apparel))
                {
                    DetachApparelFromOwner(pawn, apparel);
                    pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                }
            }

            RestoreApparelOrder(pawn, originalOrder);
        }

        private static void DetachApparelFromOwner(Pawn pawn, Apparel apparel)
        {
            if (pawn.apparel.WornApparel.Contains(apparel))
            {
                pawn.apparel.Remove(apparel);
            }

            if (pawn.inventory != null && pawn.inventory.innerContainer.Contains(apparel))
            {
                pawn.inventory.innerContainer.Remove(apparel);
            }

            IThingHolder holder = apparel.ParentHolder;
            ThingOwner owner = holder?.GetDirectlyHeldThings();
            if (owner != null && owner.Contains(apparel))
            {
                owner.Remove(apparel);
            }
        }

        private static void RestoreApparelOrder(Pawn pawn, List<Apparel> originalOrder)
        {
            RestoreApparelOrder(pawn.apparel.WornApparel, originalOrder);
        }

        private static void RestoreApparelOrder(List<Apparel> wornApparel, List<Apparel> originalOrder)
        {
            // Wear appends restored garments; keep unaffected apparel in its original order.
            int targetIndex = 0;
            foreach (Apparel apparel in originalOrder)
            {
                if (apparel.Destroyed)
                {
                    continue;
                }

                int currentIndex = wornApparel.IndexOf(apparel);
                if (currentIndex < 0)
                {
                    continue;
                }

                if (currentIndex != targetIndex)
                {
                    wornApparel.RemoveAt(currentIndex);
                    wornApparel.Insert(targetIndex, apparel);
                }

                targetIndex++;
            }
        }

        private sealed class SpawnSnapshot
        {
            public readonly Map Map;
            public readonly HashSet<Pawn> ExistingPawns;

            public SpawnSnapshot(Map map, HashSet<Pawn> existingPawns)
            {
                Map = map;
                ExistingPawns = existingPawns;
            }
        }

        internal sealed class ApparelChoice
        {
            public readonly ThingDef Def;
            public readonly ThingDef Stuff;
            public readonly float MinDelta;
            public readonly float MaxDelta;

            public ApparelChoice(ThingDef def, ThingDef stuff, float minDelta, float maxDelta)
            {
                Def = def;
                Stuff = stuff;
                MinDelta = minDelta;
                MaxDelta = maxDelta;
            }
        }

        private sealed class OutfitNode
        {
            public readonly List<ApparelChoice> Items;
            public readonly int NextChoiceIndex;
            public readonly float EstimatedMin;
            public readonly float EstimatedMax;

            public OutfitNode(List<ApparelChoice> items, int nextChoiceIndex, float estimatedMin, float estimatedMax)
            {
                Items = items;
                NextChoiceIndex = nextChoiceIndex;
                EstimatedMin = estimatedMin;
                EstimatedMax = estimatedMax;
            }
        }

        internal sealed class ScoredOutfit
        {
            internal readonly List<ApparelChoice> Items;
            internal readonly float Min;
            internal readonly float Max;

            internal ScoredOutfit(List<ApparelChoice> items, float min, float max)
            {
                Items = items;
                Min = min;
                Max = max;
            }
        }
    }

    internal static class HospitalityVisitorSpawnPatch
    {
        public static void Postfix(List<Pawn> __0, Pawn __result, Map __2)
        {
            if (__2 == null)
            {
                return;
            }

            HashSet<Pawn> spawnedVisitors = new HashSet<Pawn>();
            if (__0 != null)
            {
                foreach (Pawn pawn in __0)
                {
                    spawnedVisitors.Add(pawn);
                }
            }

            if (__result != null)
            {
                spawnedVisitors.Add(__result);
            }

            foreach (Pawn pawn in spawnedVisitors)
            {
                if (pawn != null && pawn.RaceProps.Humanlike && pawn.Spawned && pawn.Map == __2)
                {
                    VisitorGroupSpawnPatch.EquipForTemperature(pawn, __2.mapTemperature.OutdoorTemp);
                }
            }
        }
    }
}
