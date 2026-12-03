namespace ZapperRadio.Core.Playback;

/// <summary>
/// Brings a shown list in line with a new one, item by item, instead of replacing it: a list that is replaced
/// scrolls back to the top, which a history that grows by a song every few seconds would do all the time.
/// Items are matched by key; a kept item is updated in place, so the row on screen stays where it is.
/// Both lists have to be in the same order, which a list sorted by time always is.
/// </summary>
public static class ListSync
{
    public static void Sync<T>(IList<T> target, IReadOnlyList<T> source, Func<T, string> key, Action<T, T> update)
    {
        var wanted = source.Select(key).ToHashSet(StringComparer.Ordinal);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(key(target[i])))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < source.Count; i++)
        {
            if (i < target.Count && key(target[i]) == key(source[i]))
            {
                update(target[i], source[i]);
            }
            else
            {
                target.Insert(i, source[i]);
            }
        }

        while (target.Count > source.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }
}
