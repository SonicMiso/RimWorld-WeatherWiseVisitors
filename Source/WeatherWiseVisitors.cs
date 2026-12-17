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
        public float temperatureMargin = 10f;
        public bool destroyReplacedApparel = true;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref temperatureMargin, "temperatureMargin", 10f);
            Scribe_Values.Look(ref destroyReplacedApparel, "destroyReplacedApparel", true);
            temperatureMargin = Mathf.Clamp(temperatureMargin, 0f, 50f);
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
            listing.Label("Visitor comfort margin: " + settings.temperatureMargin.ToString("0") + " °C");
            settings.temperatureMargin = listing.Slider(settings.temperatureMargin, 0f, 50f);
            listing.CheckboxLabeled("Destroy replaced apparel", ref settings.destroyReplacedApparel);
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
            float margin = WeatherWiseVisitorsMod.Settings.temperatureMargin;
            EnsureComfortMargin(pawn, StatDefOf.ComfyTemperatureMin, outdoorTemperature - margin, cold: true);
            EnsureComfortMargin(pawn, StatDefOf.ComfyTemperatureMax, outdoorTemperature + margin, cold: false);
        }

        private static void EnsureComfortMargin(Pawn pawn, StatDef comfortStat, float target, bool cold)
        {
            List<ThingDef> apparelDefs = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.IsApparel)
                .ToList();

            while (cold
                ? pawn.GetStatValue(comfortStat) > target
                : pawn.GetStatValue(comfortStat) < target)
            {
                ThingDef bestDef = null;
                ThingDef bestStuff = null;
                float currentValue = pawn.GetStatValue(comfortStat);
                float bestValue = currentValue;
                bool bestMeetsTarget = false;

                foreach (ThingDef apparelDef in apparelDefs)
                {
                    if (pawn.apparel.WornApparel.Any(worn => worn.def == apparelDef))
                    {
                        continue;
                    }

                    if (!ApparelUtility.HasPartsToWear(pawn, apparelDef))
                    {
                        continue;
                    }

                    ThingDef stuff = apparelDef.MadeFromStuff ? GenStuff.DefaultStuffFor(apparelDef) : null;
                    if (apparelDef.MadeFromStuff && stuff == null)
                    {
                        continue;
                    }

                    Apparel apparel = ThingMaker.MakeThing(apparelDef, stuff) as Apparel;
                    if (apparel == null)
                    {
                        continue;
                    }

                    List<Apparel> wornBeforeTrial = pawn.apparel.WornApparel.ToList();
                    List<Apparel> replacedForTrial = GetConflictingApparel(pawn, apparelDef);
                    float candidateValue = currentValue;
                    bool trialSucceeded = false;
                    try
                    {
                        foreach (Apparel replaced in replacedForTrial)
                        {
                            pawn.apparel.Remove(replaced);
                        }

                        if (!pawn.apparel.CanWearWithoutDroppingAnything(apparel.def))
                        {
                            continue;
                        }

                        pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                        trialSucceeded = pawn.apparel.WornApparel.Contains(apparel);
                        if (trialSucceeded)
                        {
                            candidateValue = pawn.GetStatValue(comfortStat);
                        }
                    }
                    finally
                    {
                        if (pawn.apparel.WornApparel.Contains(apparel))
                        {
                            pawn.apparel.Remove(apparel);
                        }

                        RestoreApparel(pawn, wornBeforeTrial, replacedForTrial);
                        if (!apparel.Destroyed)
                        {
                            apparel.Destroy(DestroyMode.Vanish);
                        }
                    }

                    if (!trialSucceeded)
                    {
                        continue;
                    }

                    bool candidateMeetsTarget = cold ? candidateValue <= target : candidateValue >= target;
                    bool improves = cold ? candidateValue < currentValue : candidateValue > currentValue;
                    bool isBetter = improves &&
                        (bestDef == null ||
                         (candidateMeetsTarget && !bestMeetsTarget) ||
                         (candidateMeetsTarget == bestMeetsTarget &&
                          (cold ? candidateValue > bestValue : candidateValue < bestValue)) ||
                         (!bestMeetsTarget && !candidateMeetsTarget &&
                          (cold ? candidateValue < bestValue : candidateValue > bestValue)));

                    if (isBetter)
                    {
                        bestDef = apparelDef;
                        bestStuff = stuff;
                        bestValue = candidateValue;
                        bestMeetsTarget = candidateMeetsTarget;
                    }
                }

                if (bestDef == null)
                {
                    return;
                }

                if (!TryEquipApparel(pawn, bestDef, bestStuff))
                {
                    return;
                }
            }
        }

        private static bool TryEquipApparel(Pawn pawn, ThingDef apparelDef, ThingDef stuff)
        {
            Apparel apparel = ThingMaker.MakeThing(apparelDef, stuff) as Apparel;
            if (apparel == null || !ApparelUtility.HasPartsToWear(pawn, apparelDef))
            {
                apparel?.Destroy(DestroyMode.Vanish);
                return false;
            }

            List<Apparel> wornBeforeEquip = pawn.apparel.WornApparel.ToList();
            List<Apparel> replacedApparel = GetConflictingApparel(pawn, apparelDef);
            bool destroyReplaced = WeatherWiseVisitorsMod.Settings.destroyReplacedApparel;
            bool equipped = false;

            try
            {
                if (destroyReplaced)
                {
                    foreach (Apparel replaced in replacedApparel)
                    {
                        pawn.apparel.Remove(replaced);
                    }

                    if (!pawn.apparel.CanWearWithoutDroppingAnything(apparel.def))
                    {
                        return false;
                    }
                }

                pawn.apparel.Wear(apparel, dropReplacedApparel: !destroyReplaced);
                equipped = pawn.apparel.WornApparel.Contains(apparel);
                if (!equipped)
                {
                    return false;
                }
            }
            finally
            {
                if (!equipped)
                {
                    if (pawn.apparel.WornApparel.Contains(apparel))
                    {
                        pawn.apparel.Remove(apparel);
                    }

                    if (destroyReplaced)
                    {
                        RestoreApparel(pawn, wornBeforeEquip, replacedApparel);
                    }

                    if (!apparel.Destroyed)
                    {
                        apparel.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            if (destroyReplaced)
            {
                foreach (Apparel replaced in replacedApparel)
                {
                    DestroyReplacedApparel(pawn, replaced);
                }
            }

            RestoreApparelOrder(pawn, wornBeforeEquip);
            return true;
        }

        private static List<Apparel> GetConflictingApparel(Pawn pawn, ThingDef apparelDef)
        {
            // Match Pawn_ApparelTracker.Wear so only clothes the game would replace are removed.
            return pawn.apparel.WornApparel
                .Where(worn => !ApparelUtility.CanWearTogether(apparelDef, worn.def, pawn.RaceProps.body))
                .ToList();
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
