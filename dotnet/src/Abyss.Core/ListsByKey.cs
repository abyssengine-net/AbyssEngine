namespace Abyss.Core;

/// <summary>A list of values for each key, as the world keeps what plugins ask of each component.</summary>
internal static class ListsByKey
{
    /// <summary>Adds <paramref name="value"/> to <paramref name="key"/>'s list, made where there is none.</summary>
    internal static void AddTo<TKey, TValue>(this Dictionary<TKey, List<TValue>> lists, TKey key, TValue value)
        where TKey : notnull
    {
        if (!lists.TryGetValue(key, out List<TValue>? list))
        {
            list = [];
            lists[key] = list;
        }

        list.Add(value);
    }

    /// <summary>Takes <paramref name="value"/> out of <paramref name="key"/>'s list, and the list once it is empty.</summary>
    internal static void RemoveFrom<TKey, TValue>(this Dictionary<TKey, List<TValue>> lists, TKey key, TValue value)
        where TKey : notnull
    {
        if (lists.TryGetValue(key, out List<TValue>? list))
        {
            list.Remove(value);
            if (list.Count == 0)
            {
                lists.Remove(key);
            }
        }
    }
}
