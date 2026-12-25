using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Audio.Playing;

/// <summary>
/// The order of the speech net, without Unity: the most urgent line first (priority 1 before 7), the older one first among equals.
/// A line waiting past its stale time leaves unspoken; a newer line with the same repeat key takes the older one's place.
/// </summary>
internal sealed class SpeechQueue<T> where T : class
{
    internal sealed class Item
    {
        public T Value;
        public int Priority;
        public float Since;
        public float StaleAfter;
        public string RepeatKey;
        public bool CutIn;
        public long Order;
    }

    private readonly List<Item> items = new();
    private long order;

    public int Count => items.Count;

    public IEnumerable<T> Values => items.Select(i => i.Value);

    /// <summary>Queues a line; returns the waiting line it replaced (same repeat key), or null.</summary>
    public T Add(T value, int priority, float now, float staleAfter, string repeatKey, bool cutIn)
    {
        T replaced = null;
        if (!string.IsNullOrEmpty(repeatKey))
        {
            int old = items.FindIndex(i => string.Equals(i.RepeatKey, repeatKey, StringComparison.Ordinal));
            if (old >= 0)
            {
                replaced = items[old].Value;
                items.RemoveAt(old);
            }
        }
        items.Add(new Item { Value = value, Priority = priority, Since = now, StaleAfter = staleAfter, RepeatKey = repeatKey, CutIn = cutIn, Order = order++ });
        return replaced;
    }

    /// <summary>Takes out every line that waited too long and hands them back.</summary>
    public List<T> DropStale(float now)
    {
        var gone = new List<T>();
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (items[i].StaleAfter <= 0f || now - items[i].Since <= items[i].StaleAfter)
                continue;
            gone.Insert(0, items[i].Value);
            items.RemoveAt(i);
        }
        return gone;
    }

    /// <summary>The line to speak next among those <paramref name="ready"/> lets go now (taken out), or null.</summary>
    public T Next(Func<T, bool> ready)
    {
        Item best = null;
        foreach (Item i in items)
            if (ready(i.Value) && (best == null || i.Priority < best.Priority || (i.Priority == best.Priority && i.Order < best.Order)))
                best = i;
        if (best == null)
            return null;
        items.Remove(best);
        return best.Value;
    }

    /// <summary>
    /// The least urgent line of <paramref name="onAir"/> that a more urgent waiting cut-in line stops, or null.
    /// <paramref name="holds"/> (on air, waiting): does this line keep that one from going on air?
    /// </summary>
    public T ToCut(IEnumerable<T> onAir, Func<T, int> priority, Func<T, T, bool> holds) =>
        onAir.OrderByDescending(priority).FirstOrDefault(on => items.Any(i => i.CutIn && i.Priority < priority(on) && holds(on, i.Value)));

    public bool Remove(T value) => items.RemoveAll(i => i.Value == value) > 0;
}
