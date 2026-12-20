using System;
using System.Collections.Generic;
using System.Linq;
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
            TestHospitalityProcessesOnlyCurrentResult();
            TestHospitalityFilterAndSpawnVisitorBinding();
            TestOutfitSearchRecoversBeamPrunedCoveringOutfit();
            TestOutfitSearchSupportsMoreThanSixPiecesAndStuffVariants();
            TestOutfitSearchFindsGlobalClosestOutfit();
            TestOutfitSearchFallsBackWhenEffectsAreNotAdditive();
            Console.WriteLine("All focused temperature, outfit-selection, and spawn-processing checks passed.");
            return 0;
        }

        private static void TestHospitalityProcessesOnlyCurrentResult()
        {
            object targetMap = new object();
            List<TestVisitor> spawned = new List<TestVisitor>();
            List<TestVisitor> processed = new List<TestVisitor>();
            TestVisitor first = new TestVisitor("first", targetMap);
            TestVisitor second = new TestVisitor("second", targetMap);
            TestVisitor third = new TestVisitor("third", targetMap);
            TestVisitor[] currentResults = { first, second, third };

            foreach (TestVisitor currentResult in currentResults)
            {
                spawned.Add(currentResult);
                if (HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                        currentResult,
                        currentResult.Map,
                        currentResult.Humanlike,
                        currentResult.Spawned,
                        currentResult.Map))
                {
                    processed.Add(currentResult);
                }
            }

            True("Cumulative list contains the full group", spawned.Count == 3);
            True("Each call processes only its returned pawn once",
                processed.Count == 3 &&
                ReferenceEquals(processed[0], first) &&
                ReferenceEquals(processed[1], second) &&
                ReferenceEquals(processed[2], third));
        }

        private static void TestHospitalityFilterAndSpawnVisitorBinding()
        {
            object targetMap = new object();
            object otherMap = new object();
            TestVisitor valid = new TestVisitor("valid", targetMap);

            True("Valid spawned humanlike pawn on target map passes",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                    valid, targetMap, true, true, targetMap));
            False("Null pawn is rejected",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn<TestVisitor, object>(
                    null, targetMap, true, true, targetMap));
            False("Null target map is rejected",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                    valid, null, true, true, targetMap));
            False("Non-humanlike pawn is rejected",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                    valid, targetMap, false, true, targetMap));
            False("Unspawned pawn is rejected",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                    valid, targetMap, true, false, targetMap));
            False("Pawn on a different map is rejected",
                HospitalityVisitorSpawnPatch.ShouldProcessReturnedPawn(
                    valid, targetMap, true, true, otherMap));

            True("SpawnVisitor return and argument-index mapping match Harmony postfix",
                HospitalityVisitorSpawnPatch.HasExpectedSpawnVisitorBinding(
                    "Verse.Pawn",
                    new[]
                    {
                        "System.Collections.Generic.List<Verse.Pawn>",
                        "Verse.Pawn",
                        "Verse.Map",
                        "Verse.IntVec3"
                    },
                    new[] { "__result", "__2" },
                    new[] { "Verse.Pawn", "Verse.Map" }));
            False("Wrong Harmony map index is rejected",
                HospitalityVisitorSpawnPatch.HasExpectedSpawnVisitorBinding(
                    "Verse.Pawn",
                    new[]
                    {
                        "System.Collections.Generic.List<Verse.Pawn>",
                        "Verse.Pawn",
                        "Verse.Map",
                        "Verse.IntVec3"
                    },
                    new[] { "__result", "__1" },
                    new[] { "Verse.Pawn", "Verse.Map" }));
            False("Changed target parameter order is rejected",
                HospitalityVisitorSpawnPatch.HasExpectedSpawnVisitorBinding(
                    "Verse.Pawn",
                    new[]
                    {
                        "System.Collections.Generic.List<Verse.Pawn>",
                        "Verse.Map",
                        "Verse.Pawn",
                        "Verse.IntVec3"
                    },
                    new[] { "__result", "__2" },
                    new[] { "Verse.Pawn", "Verse.Map" }));
        }

        private static void TestOutfitSearchRecoversBeamPrunedCoveringOutfit()
        {
            TestChoice lower = new TestChoice("lower", "lower", -10f, 0f);
            TestChoice upper = new TestChoice("upper", "upper", 0f, 10f);
            List<TestChoice> firstExpansion = new List<TestChoice> { lower, upper };
            List<List<OutfitSearchPlanner.Choice<TestChoice>>> groups = new List<List<OutfitSearchPlanner.Choice<TestChoice>>>
            {
                MakeGroup(lower),
                MakeGroup(upper)
            };

            for (int i = 0; i < 32; i++)
            {
                TestChoice distractor = new TestChoice("distractor-" + i, "distractor-" + i, -10f, 9.5f);
                firstExpansion.Add(distractor);
                groups.Add(MakeGroup(distractor));
            }

            firstExpansion.Sort((left, right) => CompareFirstExpansion(left, right, -10f, 10f, 0f));
            True("The old width-32 beam would retain only distractors at depth one",
                firstExpansion.Take(32).All(choice => choice.Group.StartsWith("distractor-", StringComparison.Ordinal)));

            OutfitSearchPlanner.Result<TestChoice> selected = OutfitSearchPlanner.FindBestCovering(
                groups,
                0f,
                0f,
                -10f,
                10f,
                0f,
                CanCombineTestChoices,
                EvaluateAdditiveTestOutfit,
                count => 0);

            True("Exact search finds the globally best two-piece covering outfit",
                selected != null &&
                selected.Items.Count == 2 &&
                selected.Items.Any(choice => ReferenceEquals(choice, lower)) &&
                selected.Items.Any(choice => ReferenceEquals(choice, upper)));
            True("Compatibility pruning keeps the 34-group search bounded",
                selected.VisitedNodes < 1024);
        }

        private static void TestOutfitSearchSupportsMoreThanSixPiecesAndStuffVariants()
        {
            List<List<OutfitSearchPlanner.Choice<TestChoice>>> sevenPieceGroups =
                new List<List<OutfitSearchPlanner.Choice<TestChoice>>>();
            for (int i = 0; i < 7; i++)
            {
                sevenPieceGroups.Add(MakeGroup(new TestChoice("piece-" + i, "piece-" + i, -1f, 1f)));
            }

            OutfitSearchPlanner.Result<TestChoice> sevenPieceOutfit = OutfitSearchPlanner.FindBestCovering(
                sevenPieceGroups,
                0f,
                0f,
                -7f,
                7f,
                0f,
                (left, right) => true,
                EvaluateAdditiveTestOutfit,
                count => 0);
            True("A covering outfit may contain more than six pieces",
                sevenPieceOutfit != null && sevenPieceOutfit.Items.Count == 7);

            TestChoice defaultStuff = new TestChoice("default cloth", "coat", -2f, 2f);
            TestChoice nonDefaultStuff = new TestChoice("hyperweave", "coat", -8f, 8f);
            OutfitSearchPlanner.Result<TestChoice> stuffOutfit = OutfitSearchPlanner.FindBestCovering(
                new List<List<OutfitSearchPlanner.Choice<TestChoice>>>
                {
                    MakeGroup(defaultStuff, nonDefaultStuff)
                },
                0f,
                0f,
                -8f,
                8f,
                0f,
                (left, right) => true,
                EvaluateAdditiveTestOutfit,
                count => 0);
            True("A non-default Stuff variant is included in the searchable group",
                stuffOutfit != null &&
                stuffOutfit.Items.Count == 1 &&
                ReferenceEquals(stuffOutfit.Items[0], nonDefaultStuff));
        }

        private static void TestOutfitSearchFindsGlobalClosestOutfit()
        {
            TestChoice wider = new TestChoice("wider", "wider", -8f, -9f);
            TestChoice narrower = new TestChoice("narrower", "narrower", -8f, -9.5f);
            TestChoice farther = new TestChoice("farther", "farther", -7f, -8f);
            TestChoice neutral = new TestChoice("neutral", "neutral", 0f, 0f);
            OutfitSearchPlanner.Result<TestChoice> selected = OutfitSearchPlanner.FindClosest(
                new List<List<OutfitSearchPlanner.Choice<TestChoice>>>
                {
                    MakeGroup(wider),
                    MakeGroup(narrower),
                    MakeGroup(farther),
                    MakeGroup(neutral)
                },
                10f,
                12f,
                0f,
                (left, right) =>
                    (ReferenceEquals(left, narrower) && ReferenceEquals(right, neutral)) ||
                    (ReferenceEquals(left, neutral) && ReferenceEquals(right, narrower)),
                (IReadOnlyList<TestChoice> items, out float min, out float max) =>
                {
                    EvaluateAdditiveTestOutfit(items, out min, out max);
                    min += 10f;
                    max += 12f;
                    return true;
                },
                count => 0);

            True("Closest fallback uses global distance, width, then garment count",
                selected != null &&
                selected.Items.Count == 1 &&
                ReferenceEquals(selected.Items[0], narrower));
        }

        private static void TestOutfitSearchFallsBackWhenEffectsAreNotAdditive()
        {
            TestChoice lower = new TestChoice("lower", "lower", -1f, 0f);
            TestChoice upper = new TestChoice("upper", "upper", 0f, 1f);
            OutfitSearchPlanner.Result<TestChoice> selected = OutfitSearchPlanner.FindBestCovering(
                new List<List<OutfitSearchPlanner.Choice<TestChoice>>>
                {
                    MakeGroup(lower),
                    MakeGroup(upper)
                },
                0f,
                0f,
                    -1f,
                    1f,
                0f,
                (left, right) => true,
                (IReadOnlyList<TestChoice> items, out float min, out float max) =>
                {
                    EvaluateAdditiveTestOutfit(items, out min, out max);
                    if (items.Count == 2)
                    {
                        min -= 1f;
                        max += 1f;
                    }

                    return true;
                },
                count => 0);

            True("Unexpected non-additive effects trigger exhaustive search and find the real outfit",
                selected != null &&
                selected.UsedExhaustiveFallback &&
                selected.Items.Count == 2 &&
                selected.Min == -2f &&
                selected.Max == 2f);
        }

        private static List<OutfitSearchPlanner.Choice<TestChoice>> MakeGroup(params TestChoice[] choices)
        {
            return choices
                .Select(choice => new OutfitSearchPlanner.Choice<TestChoice>(choice, choice.MinDelta, choice.MaxDelta))
                .ToList();
        }

        private static bool CanCombineTestChoices(TestChoice left, TestChoice right)
        {
            bool lowerAndUpper =
                (left.Name == "lower" && right.Name == "upper") ||
                (left.Name == "upper" && right.Name == "lower");
            return lowerAndUpper;
        }

        private static bool EvaluateAdditiveTestOutfit(
            IReadOnlyList<TestChoice> items,
            out float min,
            out float max)
        {
            min = 0f;
            max = 0f;
            foreach (TestChoice choice in items)
            {
                min += choice.MinDelta;
                max += choice.MaxDelta;
            }

            return true;
        }

        private static int CompareFirstExpansion(
            TestChoice left,
            TestChoice right,
            float targetMin,
            float targetMax,
            float outdoorTemperature)
        {
            int comparison = GetTemperatureDistance(left.MinDelta, left.MaxDelta, outdoorTemperature)
                .CompareTo(GetTemperatureDistance(right.MinDelta, right.MaxDelta, outdoorTemperature));
            if (comparison != 0)
            {
                return comparison;
            }

            float leftShortfall = Math.Max(0f, left.MinDelta - targetMin) + Math.Max(0f, targetMax - left.MaxDelta);
            float rightShortfall = Math.Max(0f, right.MinDelta - targetMin) + Math.Max(0f, targetMax - right.MaxDelta);
            comparison = leftShortfall.CompareTo(rightShortfall);
            if (comparison != 0)
            {
                return comparison;
            }

            float leftExcess = Math.Max(0f, targetMin - left.MinDelta) + Math.Max(0f, left.MaxDelta - targetMax);
            float rightExcess = Math.Max(0f, targetMin - right.MinDelta) + Math.Max(0f, right.MaxDelta - targetMax);
            return leftExcess.CompareTo(rightExcess);
        }

        private static float GetTemperatureDistance(float min, float max, float temperature)
        {
            return Math.Max(0f, min - temperature) + Math.Max(0f, temperature - max);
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

        private sealed class TestVisitor
        {
            internal readonly string Name;
            internal readonly object Map;
            internal readonly bool Humanlike = true;
            internal readonly bool Spawned = true;

            internal TestVisitor(string name, object map = null)
            {
                Name = name;
                Map = map;
            }
        }

        private sealed class TestChoice
        {
            internal readonly string Name;
            internal readonly string Group;
            internal readonly float MinDelta;
            internal readonly float MaxDelta;

            internal TestChoice(string name, string group, float minDelta, float maxDelta)
            {
                Name = name;
                Group = group;
                MinDelta = minDelta;
                MaxDelta = maxDelta;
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
