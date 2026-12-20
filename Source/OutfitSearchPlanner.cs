using System;
using System.Collections.Generic;

namespace WeatherWiseVisitors
{
    internal static class OutfitSearchPlanner
    {
        private const float BoundTolerance = 0.01f;

        internal delegate bool OutfitEvaluator<T>(
            IReadOnlyList<T> items,
            out float min,
            out float max);

        internal sealed class Choice<T>
        {
            internal readonly T Item;
            internal readonly float MinDelta;
            internal readonly float MaxDelta;

            internal Choice(T item, float minDelta, float maxDelta)
            {
                Item = item;
                MinDelta = minDelta;
                MaxDelta = maxDelta;
            }
        }

        internal sealed class Result<T>
        {
            internal readonly List<T> Items;
            internal readonly float Min;
            internal readonly float Max;
            internal readonly int VisitedNodes;
            internal readonly bool UsedExhaustiveFallback;

            internal Result(List<T> items, float min, float max, int visitedNodes, bool usedExhaustiveFallback)
            {
                Items = items;
                Min = min;
                Max = max;
                VisitedNodes = visitedNodes;
                UsedExhaustiveFallback = usedExhaustiveFallback;
            }
        }

        internal static Result<T> FindBestCovering<T>(
            List<List<Choice<T>>> groups,
            float baseMin,
            float baseMax,
            float targetMin,
            float targetMax,
            float outdoorTemperature,
            Func<T, T, bool> canCombine,
            OutfitEvaluator<T> evaluate,
            Func<int, int> chooseRandomIndex,
            bool useAdditiveBounds = true)
        {
            Search<T> search = new Search<T>(
                groups,
                baseMin,
                baseMax,
                targetMin,
                targetMax,
                outdoorTemperature,
                canCombine,
                evaluate,
                chooseRandomIndex,
                SearchObjective.Covering,
                useBounds: useAdditiveBounds);
            search.Visit(0, baseMin, baseMax);
            bool usedExhaustiveFallback = !useAdditiveBounds || search.NonAdditiveDetected;
            if (search.NonAdditiveDetected && useAdditiveBounds)
            {
                search = new Search<T>(
                    groups,
                    baseMin,
                    baseMax,
                    targetMin,
                    targetMax,
                    outdoorTemperature,
                    canCombine,
                    evaluate,
                    chooseRandomIndex,
                    SearchObjective.Covering,
                    useBounds: false);
                search.Visit(0, baseMin, baseMax);
            }

            return search.CreateResult(usedExhaustiveFallback);
        }

        internal static Result<T> FindClosest<T>(
            List<List<Choice<T>>> groups,
            float baseMin,
            float baseMax,
            float outdoorTemperature,
            Func<T, T, bool> canCombine,
            OutfitEvaluator<T> evaluate,
            Func<int, int> chooseRandomIndex,
            bool useAdditiveBounds = true)
        {
            Search<T> search = new Search<T>(
                groups,
                baseMin,
                baseMax,
                outdoorTemperature,
                outdoorTemperature,
                outdoorTemperature,
                canCombine,
                evaluate,
                chooseRandomIndex,
                SearchObjective.Closest,
                useBounds: useAdditiveBounds);
            search.Visit(0, baseMin, baseMax);
            bool usedExhaustiveFallback = !useAdditiveBounds || search.NonAdditiveDetected;
            if (search.NonAdditiveDetected && useAdditiveBounds)
            {
                search = new Search<T>(
                    groups,
                    baseMin,
                    baseMax,
                    outdoorTemperature,
                    outdoorTemperature,
                    outdoorTemperature,
                    canCombine,
                    evaluate,
                    chooseRandomIndex,
                    SearchObjective.Closest,
                    useBounds: false);
                search.Visit(0, baseMin, baseMax);
            }

            return search.CreateResult(usedExhaustiveFallback);
        }

        private enum SearchObjective
        {
            Covering,
            Closest
        }

        private sealed class Search<T>
        {
            private readonly List<List<Choice<T>>> groups;
            private readonly float targetMin;
            private readonly float targetMax;
            private readonly float outdoorTemperature;
            private readonly Func<T, T, bool> canCombine;
            private readonly OutfitEvaluator<T> evaluate;
            private readonly Func<int, int> chooseRandomIndex;
            private readonly SearchObjective objective;
            private readonly bool useBounds;
            private readonly Bounds<T> suffixBounds;
            private readonly List<T> currentItems = new List<T>();
            private List<T> bestItems;
            private float bestMin;
            private float bestMax;
            private int visitedNodes;

            internal bool NonAdditiveDetected { get; private set; }

            internal Search(
                List<List<Choice<T>>> groups,
                float baseMin,
                float baseMax,
                float targetMin,
                float targetMax,
                float outdoorTemperature,
                Func<T, T, bool> canCombine,
                OutfitEvaluator<T> evaluate,
                Func<int, int> chooseRandomIndex,
                SearchObjective objective,
                bool useBounds)
            {
                this.groups = groups;
                this.targetMin = targetMin;
                this.targetMax = targetMax;
                this.outdoorTemperature = outdoorTemperature;
                this.canCombine = canCombine;
                this.evaluate = evaluate;
                this.chooseRandomIndex = chooseRandomIndex ?? (count => 0);
                this.objective = objective;
                this.useBounds = useBounds;
                suffixBounds = new Bounds<T>(groups);
            }

            internal void Visit(int groupIndex, float estimatedMin, float estimatedMax)
            {
                if (NonAdditiveDetected)
                {
                    return;
                }

                visitedNodes++;
                if (currentItems.Count > 0)
                {
                    if (!evaluate(currentItems, out float actualMin, out float actualMax))
                    {
                        return;
                    }

                    if (useBounds &&
                        (Math.Abs(actualMin - estimatedMin) > BoundTolerance ||
                         Math.Abs(actualMax - estimatedMax) > BoundTolerance))
                    {
                        NonAdditiveDetected = true;
                        return;
                    }

                    if (objective == SearchObjective.Covering)
                    {
                        if (actualMin <= targetMin &&
                            actualMax >= targetMax &&
                            IsBetter(actualMin, actualMax, currentItems.Count))
                        {
                            SaveBest(actualMin, actualMax);
                        }
                    }
                    else if (IsBetter(actualMin, actualMax, currentItems.Count))
                    {
                        SaveBest(actualMin, actualMax);
                    }
                }

                if (groupIndex == groups.Count || ShouldPrune(groupIndex, estimatedMin, estimatedMax))
                {
                    return;
                }

                foreach (Choice<T> choice in groups[groupIndex])
                {
                    bool compatible = true;
                    foreach (T item in currentItems)
                    {
                        if (!canCombine(choice.Item, item))
                        {
                            compatible = false;
                            break;
                        }
                    }

                    if (!compatible)
                    {
                        continue;
                    }

                    currentItems.Add(choice.Item);
                    Visit(
                        groupIndex + 1,
                        estimatedMin + choice.MinDelta,
                        estimatedMax + choice.MaxDelta);
                    currentItems.RemoveAt(currentItems.Count - 1);
                    if (NonAdditiveDetected)
                    {
                        return;
                    }
                }

                Visit(groupIndex + 1, estimatedMin, estimatedMax);
            }

            internal Result<T> CreateResult(bool usedExhaustiveFallback)
            {
                return bestItems == null
                    ? null
                    : new Result<T>(bestItems, bestMin, bestMax, visitedNodes, usedExhaustiveFallback);
            }

            private bool ShouldPrune(int groupIndex, float estimatedMin, float estimatedMax)
            {
                if (!useBounds)
                {
                    return false;
                }

                // Ignoring wear conflicts only widens these reachable intervals, keeping the bounds optimistic.
                float minLower = estimatedMin + suffixBounds.MinLower[groupIndex];
                float minUpper = estimatedMin + suffixBounds.MinUpper[groupIndex];
                float maxLower = estimatedMax + suffixBounds.MaxLower[groupIndex];
                float maxUpper = estimatedMax + suffixBounds.MaxUpper[groupIndex];
                int minimumItemCount = currentItems.Count == 0 ? 1 : currentItems.Count;

                if (objective == SearchObjective.Covering)
                {
                    if (minLower > targetMin + BoundTolerance || maxUpper < targetMax - BoundTolerance)
                    {
                        return true;
                    }

                    if (bestItems == null)
                    {
                        return false;
                    }

                    float optimisticExcess =
                        Math.Max(0f, targetMin - minUpper - BoundTolerance) +
                        Math.Max(0f, maxLower - targetMax - BoundTolerance);
                    float bestExcess = GetExcess(bestMin, bestMax);
                    return optimisticExcess >= bestExcess && minimumItemCount >= bestItems.Count;
                }

                if (bestItems == null)
                {
                    return false;
                }

                float optimisticDistance =
                    Math.Max(0f, minLower - outdoorTemperature - BoundTolerance) +
                    Math.Max(0f, outdoorTemperature - maxUpper - BoundTolerance);
                float bestDistance = GetDistance(bestMin, bestMax);
                if (optimisticDistance > bestDistance)
                {
                    return true;
                }

                if (optimisticDistance < bestDistance)
                {
                    return false;
                }

                float optimisticWidth = Math.Max(0f, maxLower - minUpper - BoundTolerance);
                float bestWidth = bestMax - bestMin;
                return optimisticWidth > bestWidth ||
                       (optimisticWidth == bestWidth && minimumItemCount >= bestItems.Count);
            }

            private bool IsBetter(float min, float max, int itemCount)
            {
                if (bestItems == null)
                {
                    return true;
                }

                int comparison = objective == SearchObjective.Covering
                    ? CompareCovering(min, max, itemCount, bestMin, bestMax, bestItems.Count)
                    : CompareClosest(min, max, itemCount, bestMin, bestMax, bestItems.Count);
                if (comparison < 0)
                {
                    return true;
                }

                if (comparison > 0)
                {
                    return false;
                }

                return chooseRandomIndex(2) == 1;
            }

            private void SaveBest(float min, float max)
            {
                bestItems = new List<T>(currentItems);
                bestMin = min;
                bestMax = max;
            }

            private int CompareCovering(float leftMin, float leftMax, int leftCount, float rightMin, float rightMax, int rightCount)
            {
                int comparison = GetDistance(leftMin, leftMax).CompareTo(GetDistance(rightMin, rightMax));
                if (comparison != 0)
                {
                    return comparison;
                }

                GetOutfitScore(leftMin, leftMax, targetMin, targetMax, out float leftShortfall, out float leftExcess);
                GetOutfitScore(rightMin, rightMax, targetMin, targetMax, out float rightShortfall, out float rightExcess);
                comparison = leftShortfall.CompareTo(rightShortfall);
                if (comparison != 0)
                {
                    return comparison;
                }

                comparison = leftExcess.CompareTo(rightExcess);
                return comparison != 0 ? comparison : leftCount.CompareTo(rightCount);
            }

            private int CompareClosest(float leftMin, float leftMax, int leftCount, float rightMin, float rightMax, int rightCount)
            {
                int comparison = GetDistance(leftMin, leftMax).CompareTo(GetDistance(rightMin, rightMax));
                if (comparison != 0)
                {
                    return comparison;
                }

                comparison = (leftMax - leftMin).CompareTo(rightMax - rightMin);
                return comparison != 0 ? comparison : leftCount.CompareTo(rightCount);
            }

            private float GetDistance(float min, float max)
            {
                return Math.Max(0f, min - outdoorTemperature) + Math.Max(0f, outdoorTemperature - max);
            }

            private float GetExcess(float min, float max)
            {
                return Math.Max(0f, targetMin - min) + Math.Max(0f, max - targetMax);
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
        }

        private sealed class Bounds<T>
        {
            internal readonly float[] MinLower;
            internal readonly float[] MinUpper;
            internal readonly float[] MaxLower;
            internal readonly float[] MaxUpper;

            internal Bounds(List<List<Choice<T>>> groups)
            {
                MinLower = new float[groups.Count + 1];
                MinUpper = new float[groups.Count + 1];
                MaxLower = new float[groups.Count + 1];
                MaxUpper = new float[groups.Count + 1];
                for (int groupIndex = groups.Count - 1; groupIndex >= 0; groupIndex--)
                {
                    float groupMinLower = 0f;
                    float groupMinUpper = 0f;
                    float groupMaxLower = 0f;
                    float groupMaxUpper = 0f;
                    foreach (Choice<T> choice in groups[groupIndex])
                    {
                        groupMinLower = Math.Min(groupMinLower, choice.MinDelta);
                        groupMinUpper = Math.Max(groupMinUpper, choice.MinDelta);
                        groupMaxLower = Math.Min(groupMaxLower, choice.MaxDelta);
                        groupMaxUpper = Math.Max(groupMaxUpper, choice.MaxDelta);
                    }

                    MinLower[groupIndex] = MinLower[groupIndex + 1] + groupMinLower;
                    MinUpper[groupIndex] = MinUpper[groupIndex + 1] + groupMinUpper;
                    MaxLower[groupIndex] = MaxLower[groupIndex + 1] + groupMaxLower;
                    MaxUpper[groupIndex] = MaxUpper[groupIndex + 1] + groupMaxUpper;
                }
            }
        }
    }
}
