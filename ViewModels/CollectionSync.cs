using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Mixer.ViewModels;

internal static class CollectionSync
{
    /// <summary>
    /// Makes <paramref name="target"/> mirror <paramref name="source"/> while keeping existing items,
    /// so their controls (and any drag in progress) survive a refresh.
    /// </summary>
    public static void Mirror<TItem, TSource>(
        ObservableCollection<TItem> target,
        IReadOnlyList<TSource> source,
        Func<TItem, string> itemId,
        Func<TSource, string> sourceId,
        Func<TSource, TItem> create,
        Action<TItem, TSource> update)
    {
        HashSet<string> wanted = source.Select(sourceId).ToHashSet();
        foreach (TItem item in target.Where(item => !wanted.Contains(itemId(item))).ToList())
        {
            target.Remove(item);
        }

        for (int index = 0; index < source.Count; index++)
        {
            string id = sourceId(source[index]);
            TItem? existing = target.FirstOrDefault(item => itemId(item) == id);
            if (existing is null)
            {
                target.Insert(index, create(source[index]));
                continue;
            }

            update(existing, source[index]);
            int current = target.IndexOf(existing);
            if (current != index)
            {
                target.Move(current, index);
            }
        }
    }
}
