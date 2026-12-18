using System;
using System.Collections.Generic;
using WeatherWiseVisitors;

namespace WeatherWiseVisitors.FocusedTests
{
    internal static class Program
    {
        private static int Main()
        {
            TestPresetMultipliersAndTemperatureMargins();
            TestPerPawnRandomFactorBounds();
            TestComfortableFallbackSelection();
            TestNoComfortableOutfitReturnsNoSelection();
            Console.WriteLine("All focused temperature and outfit-selection checks passed.");
            return 0;
        }

        private static void TestPresetMultipliersAndTemperatureMargins()
        {
            Equal("Loose multiplier", 0.50f, VisitorGroupSpawnPatch.GetRangeMultiplier(0));
            Equal("Moderate multiplier", 0.30f, VisitorGroupSpawnPatch.GetRangeMultiplier(1));
            Equal("Close-fitting multiplier", 0.10f, VisitorGroupSpawnPatch.GetRangeMultiplier(2));
            Equal("Cold loose margin", 26.25f, VisitorGroupSpawnPatch.GetEffectiveMargin(-50f, 0, 1.05f));
            Equal("Hot moderate margin", 16.5f, VisitorGroupSpawnPatch.GetEffectiveMargin(50f, 1, 1.10f));
            Equal("Cold close-fitting margin", 5.25f, VisitorGroupSpawnPatch.GetEffectiveMargin(-50f, 2, 1.05f));
            Equal("Near-zero margin", 0.0033f, VisitorGroupSpawnPatch.GetEffectiveMargin(-0.01f, 1, 1.10f));
            Equal("Zero-degree margin", 0f, VisitorGroupSpawnPatch.GetEffectiveMargin(0f, 0, 1.10f));
        }

        private static void TestPerPawnRandomFactorBounds()
        {
            Equal("Lower random bound", 15.75f, VisitorGroupSpawnPatch.GetEffectiveMargin(-50f, 1, 1.05f));
            Equal("Upper random bound", 16.5f, VisitorGroupSpawnPatch.GetEffectiveMargin(-50f, 1, 1.10f));
            Equal("Random factor clamped below", 15.75f, VisitorGroupSpawnPatch.GetEffectiveMargin(50f, 1, 0f));
            Equal("Random factor clamped above", 16.5f, VisitorGroupSpawnPatch.GetEffectiveMargin(50f, 1, 2f));
        }

        private static void TestComfortableFallbackSelection()
        {
            List<VisitorGroupSpawnPatch.ScoredOutfit> candidates = new List<VisitorGroupSpawnPatch.ScoredOutfit>
            {
                new VisitorGroupSpawnPatch.ScoredOutfit(null, -9f, 20f),
                new VisitorGroupSpawnPatch.ScoredOutfit(null, -5f, 25f),
                new VisitorGroupSpawnPatch.ScoredOutfit(null, -20f, 9f)
            };

            VisitorGroupSpawnPatch.ScoredOutfit selected =
                VisitorGroupSpawnPatch.SelectBestScoredOutfit(candidates, -10f, 30f, 10f);
            Equal("Best comfortable fallback minimum", -5f, selected.Min);
            Equal("Best comfortable fallback maximum", 25f, selected.Max);

            candidates.Add(new VisitorGroupSpawnPatch.ScoredOutfit(null, -10f, 30f));
            selected = VisitorGroupSpawnPatch.SelectBestScoredOutfit(candidates, -10f, 30f, 10f);
            Equal("Full target coverage is preferred", -10f, selected.Min);
            Equal("Full target coverage upper bound", 30f, selected.Max);

            True("Comfort includes temperature bounds", VisitorGroupSpawnPatch.IsComfortableAtTemperature(-5f, 25f, 25f));
            False("Uncomfortable outfit is rejected", VisitorGroupSpawnPatch.IsComfortableAtTemperature(-20f, 9f, 10f));
        }

        private static void TestNoComfortableOutfitReturnsNoSelection()
        {
            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectBestScoredOutfit(
                new List<VisitorGroupSpawnPatch.ScoredOutfit>
                {
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, -20f, 9f)
                },
                -10f,
                30f,
                10f);
            True("No comfortable outfit means no selection", selected == null);
            True("Empty outfit is not a usable replacement", !VisitorGroupSpawnPatch.HasUsableOutfit(0));
        }

        private static void Equal(string name, float expected, float actual)
        {
            if (Math.Abs(expected - actual) > 0.00001f)
            {
                throw new InvalidOperationException(name + ": expected " + expected + ", got " + actual);
            }
        }

        private static void True(string name, bool condition)
        {
            if (!condition)
            {
                throw new InvalidOperationException(name);
            }
        }

        private static void False(string name, bool condition)
        {
            True(name, !condition);
        }
    }
}
