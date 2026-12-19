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
            TestCurrentPresetStopsPromotion();
            TestLooseToModerateToCloseFallback();
            TestCloseFallbackToZeroMargin();
            TestClosestOutfitScoring();
            TestNoConstructibleOutfitReturnsNoSelection();
            TestOxygenPackCandidateFiltering();
            TestMissingCanisterDefIsNoOp();
            TestCanisterCleanupOnlyRemovesMapDelta();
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

        private static void TestCurrentPresetStopsPromotion()
        {
            List<float> attemptedMargins = new List<float>();
            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectFirstPresetOutfit(
                1,
                -20f,
                1.07f,
                (targetMin, targetMax) =>
                {
                    attemptedMargins.Add((targetMax - targetMin) / 2f);
                    return new List<VisitorGroupSpawnPatch.ScoredOutfit>
                    {
                        new VisitorGroupSpawnPatch.ScoredOutfit(null, targetMin, targetMax)
                    };
                },
                out int selectedPreset,
                out float selectedMargin);

            True("Current preset finds a complete target outfit", selected != null);
            Equal("Current preset is retained", 1f, selectedPreset);
            Equal("One pawn-specific factor is used", 6.42f, selectedMargin);
            Equal("A successful preset does not promote further", 1f, attemptedMargins.Count);
            Equal("Current preset margin", 6.42f, attemptedMargins[0]);
        }

        private static void TestLooseToModerateToCloseFallback()
        {
            List<float> attemptedMargins = new List<float>();
            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectFirstPresetOutfit(
                0,
                -20f,
                1.05f,
                (targetMin, targetMax) =>
                {
                    attemptedMargins.Add((targetMax - targetMin) / 2f);
                    return attemptedMargins.Count < 3
                        ? new List<VisitorGroupSpawnPatch.ScoredOutfit>()
                        : new List<VisitorGroupSpawnPatch.ScoredOutfit>
                        {
                            new VisitorGroupSpawnPatch.ScoredOutfit(null, targetMin, targetMax)
                        };
                },
                out int selectedPreset,
                out float selectedMargin);

            True("Close preset eventually finds an outfit", selected != null);
            Equal("Fallback reaches close-fitting preset", 2f, selectedPreset);
            Equal("Same random factor is reused at loose", 10.5f, attemptedMargins[0]);
            Equal("Same random factor is reused at moderate", 6.3f, attemptedMargins[1]);
            Equal("Same random factor is reused at close", 2.1f, attemptedMargins[2]);
            Equal("Close preset margin is reported", 2.1f, selectedMargin);
        }

        private static void TestCloseFallbackToZeroMargin()
        {
            int calls = 0;
            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectFirstPresetOutfit(
                2,
                -20f,
                1.05f,
                (targetMin, targetMax) =>
                {
                    calls++;
                    return new List<VisitorGroupSpawnPatch.ScoredOutfit>();
                },
                out int selectedPreset,
                out float selectedMargin);

            True("Close preset can miss all target combinations", selected == null);
            Equal("Close stage is attempted once", 1f, calls);
            Equal("No preset match is reported", -1f, selectedPreset);
            Equal("Fallback reports zero margin", 0f, selectedMargin);

            float temperature = -20f;
            List<VisitorGroupSpawnPatch.ScoredOutfit> zeroMarginCandidates = new List<VisitorGroupSpawnPatch.ScoredOutfit>
            {
                new VisitorGroupSpawnPatch.ScoredOutfit(null, -20.5f, -19.5f)
            };
            selected = VisitorGroupSpawnPatch.SelectBestTargetCoveringOutfit(
                zeroMarginCandidates,
                temperature,
                temperature,
                temperature);
            True("Zero-margin stage selects an outfit covering outdoor temperature", selected != null);
            True("Zero-margin outfit is comfortable at outdoor temperature",
                VisitorGroupSpawnPatch.IsComfortableAtTemperature(selected.Min, selected.Max, temperature));
        }

        private static void TestClosestOutfitScoring()
        {
            Equal("Above-temperature distance", 2f, VisitorGroupSpawnPatch.GetTemperatureDistance(12f, 20f, 10f));
            Equal("Below-temperature distance", 2f, VisitorGroupSpawnPatch.GetTemperatureDistance(5f, 8f, 10f));
            Equal("Covered temperature distance", 0f, VisitorGroupSpawnPatch.GetTemperatureDistance(5f, 15f, 10f));

            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectClosestScoredOutfit(
                new List<VisitorGroupSpawnPatch.ScoredOutfit>
                {
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, 12f, 20f),
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, 5f, 8f),
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, 11f, 14f)
                },
                10f);
            Equal("Minimum comfort distance wins", 11f, selected.Min);
            Equal("Closest outfit upper bound", 14f, selected.Max);

            selected = VisitorGroupSpawnPatch.SelectClosestScoredOutfit(
                new List<VisitorGroupSpawnPatch.ScoredOutfit>
                {
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, 12f, 20f),
                    new VisitorGroupSpawnPatch.ScoredOutfit(null, 5f, 8f)
                },
                10f);
            Equal("Narrower range breaks equal-distance ties", 5f, selected.Min);
            Equal("Narrower tie winner upper bound", 8f, selected.Max);

            List<VisitorGroupSpawnPatch.ScoredOutfit> equalCandidates = new List<VisitorGroupSpawnPatch.ScoredOutfit>
            {
                new VisitorGroupSpawnPatch.ScoredOutfit(null, 12f, 20f),
                new VisitorGroupSpawnPatch.ScoredOutfit(null, 12f, 20f)
            };
            selected = VisitorGroupSpawnPatch.SelectClosestScoredOutfit(equalCandidates, 10f, count => count - 1);
            True("Exact score ties use the random-choice hook", ReferenceEquals(selected, equalCandidates[1]));
        }

        private static void TestNoConstructibleOutfitReturnsNoSelection()
        {
            VisitorGroupSpawnPatch.ScoredOutfit selected = VisitorGroupSpawnPatch.SelectClosestScoredOutfit(
                new List<VisitorGroupSpawnPatch.ScoredOutfit>(),
                10f);
            True("No constructible outfit means no selection", selected == null);
            True("Empty outfit is not a usable replacement", !VisitorGroupSpawnPatch.HasUsableOutfit(0));
        }

        private static void TestOxygenPackCandidateFiltering()
        {
            True("VGE oxygen pack is filtered from all outfit candidate paths",
                !VisitorGroupSpawnPatch.IsOxygenPackCandidate("VGE_Apparel_OxygenPack"));
            True("Other apparel remains eligible for candidate evaluation",
                VisitorGroupSpawnPatch.IsOxygenPackCandidate("Apparel_Parka"));
        }

        private static void TestMissingCanisterDefIsNoOp()
        {
            TestThing beforeThing = new TestThing("existing");
            List<CanisterCleanupPlanner.StackRemoval<TestThing>> removals =
                CanisterCleanupPlanner.BuildStackCleanupPlan(
                    false,
                    new List<CanisterCleanupPlanner.StackCount<TestThing>>
                    {
                        new CanisterCleanupPlanner.StackCount<TestThing>(beforeThing, 4)
                    },
                    new List<CanisterCleanupPlanner.StackCount<TestThing>>
                    {
                        new CanisterCleanupPlanner.StackCount<TestThing>(beforeThing, 6),
                        new CanisterCleanupPlanner.StackCount<TestThing>(new TestThing("new"), 2)
                    });
            Equal("Missing VGE canister def is a no-op", 0f, removals.Count);
        }

        private static void TestCanisterCleanupOnlyRemovesMapDelta()
        {
            TestThing oldMapStack = new TestThing("old map stack");
            TestThing newMapStack = new TestThing("new map stack");
            TestThing otherMapItem = new TestThing("unrelated item");
            TestThing pawnInventoryCanister = new TestThing("pawn inventory canister");
            List<CanisterCleanupPlanner.StackRemoval<TestThing>> removals =
                CanisterCleanupPlanner.BuildStackCleanupPlan(
                    true,
                    new List<CanisterCleanupPlanner.StackCount<TestThing>>
                    {
                        new CanisterCleanupPlanner.StackCount<TestThing>(oldMapStack, 7)
                    },
                    new List<CanisterCleanupPlanner.StackCount<TestThing>>
                    {
                        new CanisterCleanupPlanner.StackCount<TestThing>(oldMapStack, 10),
                        new CanisterCleanupPlanner.StackCount<TestThing>(newMapStack, 2)
                    });

            Equal("Only old-stack increment and new map stack are removed", 2f, removals.Count);
            True("Existing stack loses only the added canisters",
                HasRemoval(removals, oldMapStack, 3, 7));
            True("New map stack is fully removed",
                HasRemoval(removals, newMapStack, 2, 0));
            True("Pre-existing stack is not deleted",
                !HasRemoval(removals, oldMapStack, 7, 0));
            True("Unrelated items are untouched", !ContainsThing(removals, otherMapItem));
            True("Pawn inventory canisters are untouched", !ContainsThing(removals, pawnInventoryCanister));
            Equal("Cleanup planning does not mutate prior stack count", 7f, oldMapStack.OriginalCount);
            Equal("Cleanup never removes below the prior stack count",
                0f,
                CanisterCleanupPlanner.GetRemovableCount(removals[0], 2));
            Equal("Cleanup removes only the still-present increment",
                1f,
                CanisterCleanupPlanner.GetRemovableCount(removals[0], 8));
        }

        private static bool HasRemoval(
            List<CanisterCleanupPlanner.StackRemoval<TestThing>> removals,
            TestThing thing,
            int count,
            int preservedCount)
        {
            foreach (CanisterCleanupPlanner.StackRemoval<TestThing> removal in removals)
            {
                if (ReferenceEquals(removal.Thing, thing) &&
                    removal.Count == count &&
                    removal.PreservedCount == preservedCount)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsThing(
            List<CanisterCleanupPlanner.StackRemoval<TestThing>> removals,
            TestThing thing)
        {
            foreach (CanisterCleanupPlanner.StackRemoval<TestThing> removal in removals)
            {
                if (ReferenceEquals(removal.Thing, thing))
                {
                    return true;
                }
            }

            return false;
        }

        private sealed class TestThing
        {
            internal readonly string Name;
            internal readonly int OriginalCount = 7;

            internal TestThing(string name)
            {
                Name = name;
            }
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
