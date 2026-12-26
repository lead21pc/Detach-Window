namespace FolderWorkspace.Core;

public static class ListReconciler
{
    /// <summary>
    /// Turns <paramref name="current"/> into <paramref name="desired"/> with as few removals and insertions as possible,
    /// so a bound list view keeps its selection and scroll position. Items are matched by reference and
    /// <paramref name="desired"/> must not contain the same instance twice.
    /// </summary>
    public static void Reconcile<T>(IList<T> current, IReadOnlyList<T> desired) where T : class
    {
        var desiredIndex = new Dictionary<T, int>(desired.Count, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < desired.Count; i++)
            desiredIndex.Add(desired[i], i);

        var keep = FindItemsAlreadyInOrder(current, desiredIndex, out var keepCount);

        // When most of the list changes (navigation, re-sort), a reset is cheaper than item-by-item edits.
        if (keepCount * 2 < current.Count)
        {
            current.Clear();
        }
        else
        {
            for (var i = current.Count - 1; i >= 0; i--)
            {
                if (!keep[i])
                    current.RemoveAt(i);
            }
        }

        for (var i = 0; i < desired.Count; i++)
        {
            if (i >= current.Count || !ReferenceEquals(current[i], desired[i]))
                current.Insert(i, desired[i]);
        }
    }

    /// <summary>Marks a longest run of items whose relative order already matches the desired order.</summary>
    private static bool[] FindItemsAlreadyInOrder<T>(IList<T> current, Dictionary<T, int> desiredIndex, out int keepCount)
        where T : class
    {
        var count = current.Count;
        var target = new int[count];
        var previous = new int[count];
        var tails = new List<int>(); // tails[n] = position ending the best increasing run of length n + 1

        for (var i = 0; i < count; i++)
        {
            target[i] = desiredIndex.TryGetValue(current[i], out var index) ? index : -1;
            previous[i] = -1;
            if (target[i] < 0)
                continue;

            int low = 0, high = tails.Count;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (target[tails[mid]] < target[i])
                    low = mid + 1;
                else
                    high = mid;
            }

            if (low > 0)
                previous[i] = tails[low - 1];
            if (low == tails.Count)
                tails.Add(i);
            else
                tails[low] = i;
        }

        var keep = new bool[count];
        for (var i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = previous[i])
            keep[i] = true;

        keepCount = tails.Count;
        return keep;
    }
}
