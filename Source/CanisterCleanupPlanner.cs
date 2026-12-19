using System;
using System.Collections.Generic;

#if FOCUSED_TESTS
namespace WeatherWiseVisitors.FocusedTests
#else
namespace WeatherWiseVisitors
#endif
{
    internal static class CanisterCleanupPlanner
    {
        internal sealed class StackCount<T> where T : class
        {
            internal readonly T Thing;
            internal readonly int Count;

            internal StackCount(T thing, int count)
            {
                Thing = thing;
                Count = count;
            }
        }

        internal sealed class StackRemoval<T> where T : class
        {
            internal readonly T Thing;
            internal readonly int Count;
            internal readonly int PreservedCount;

            internal StackRemoval(T thing, int count, int preservedCount)
            {
                Thing = thing;
                Count = count;
                PreservedCount = preservedCount;
            }
        }

        internal static List<StackRemoval<T>> BuildStackCleanupPlan<T>(
            bool canisterDefAvailable,
            List<StackCount<T>> before,
            List<StackCount<T>> after)
            where T : class
        {
            List<StackRemoval<T>> removals = new List<StackRemoval<T>>();
            if (!canisterDefAvailable)
            {
                return removals;
            }

            foreach (StackCount<T> current in after)
            {
                StackCount<T> previous = FindSnapshot(before, current.Thing);
                int addedCount = previous == null ? current.Count : current.Count - previous.Count;
                if (addedCount > 0)
                {
                    removals.Add(new StackRemoval<T>(current.Thing, addedCount, previous?.Count ?? 0));
                }
            }

            return removals;
        }

        internal static int GetRemovableCount<T>(StackRemoval<T> removal, int currentCount)
            where T : class
        {
            return Math.Min(removal.Count, Math.Max(0, currentCount - removal.PreservedCount));
        }

        private static StackCount<T> FindSnapshot<T>(List<StackCount<T>> snapshots, T thing)
            where T : class
        {
            foreach (StackCount<T> snapshot in snapshots)
            {
                if (ReferenceEquals(snapshot.Thing, thing))
                {
                    return snapshot;
                }
            }

            return null;
        }
    }
}
