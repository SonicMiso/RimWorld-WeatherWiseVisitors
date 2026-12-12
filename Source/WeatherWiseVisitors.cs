using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace WeatherWiseVisitors
{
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
            StatDef comfortStat;
            StatDef insulationStat;

            if (outdoorTemperature < pawn.GetStatValue(StatDefOf.ComfyTemperatureMin))
            {
                comfortStat = StatDefOf.ComfyTemperatureMin;
                insulationStat = StatDefOf.Insulation_Cold;
            }
            else if (outdoorTemperature > pawn.GetStatValue(StatDefOf.ComfyTemperatureMax))
            {
                comfortStat = StatDefOf.ComfyTemperatureMax;
                insulationStat = StatDefOf.Insulation_Heat;
            }
            else
            {
                return;
            }

            IEnumerable<ThingDef> apparelDefs = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.IsApparel && !pawn.apparel.WornApparel.Any(worn => worn.def == def))
                .OrderByDescending(def => def.GetStatValueAbstract(insulationStat))
                .Where(def => def.GetStatValueAbstract(insulationStat) > 0f);

            foreach (ThingDef apparelDef in apparelDefs)
            {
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

                if (apparel.GetStatValue(insulationStat) <= 0f ||
                    !pawn.apparel.CanWearWithoutDroppingAnything(apparel.def))
                {
                    apparel.Destroy(DestroyMode.Vanish);
                    continue;
                }

                float previousComfortLimit = pawn.GetStatValue(comfortStat);
                pawn.apparel.Wear(apparel, dropReplacedApparel: false);
                if (pawn.GetStatValue(comfortStat) > previousComfortLimit)
                {
                    return;
                }

                pawn.apparel.Remove(apparel);
                apparel.Destroy(DestroyMode.Vanish);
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
