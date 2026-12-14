using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using UnityEngine;

namespace WeatherWiseVisitors
{
    public sealed class WeatherWiseVisitorsSettings : ModSettings
    {
        public float temperatureMargin = 10f;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref temperatureMargin, "temperatureMargin", 10f);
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
            listing.End();
        }
    }

    [StaticConstructorOnStartup]
    internal static class ModBootstrap
    {
        static ModBootstrap()
        {
            new Harmony("SonicMiso.WeatherWiseVisitors").PatchAll(typeof(ModBootstrap).Assembly);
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

        private static void EquipForTemperature(Pawn pawn, float outdoorTemperature)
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

                    if (!pawn.apparel.CanWearWithoutDroppingAnything(apparel.def))
                    {
                        apparel.Destroy(DestroyMode.Vanish);
                        continue;
                    }

                    pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                    float candidateValue = pawn.GetStatValue(comfortStat);
                    pawn.apparel.Remove(apparel);
                    apparel.Destroy(DestroyMode.Vanish);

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

                Apparel bestApparel = ThingMaker.MakeThing(bestDef, bestStuff) as Apparel;
                if (bestApparel == null || !pawn.apparel.CanWearWithoutDroppingAnything(bestApparel.def))
                {
                    bestApparel?.Destroy(DestroyMode.Vanish);
                    return;
                }

                pawn.apparel.Wear(bestApparel, dropReplacedApparel: false);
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
}
