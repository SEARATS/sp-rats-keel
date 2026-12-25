using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Audio.Clips;

/// <summary>
/// The memory budget of the shared clip cache: which loaded clips to let go first when the budget is full. Pure bookkeeping by
/// key and size, so it is tested without Unity; <see cref="ClipCache"/> does the loading and the letting go.
/// </summary>
internal sealed class ClipBudget(long limitBytes)
{
    private readonly Dictionary<string, (long bytes, long lastUse)> held = new(StringComparer.OrdinalIgnoreCase);
    private long clock;

    public long Limit { get; } = limitBytes;

    public long Used { get; private set; }

    public int Count => held.Count;

    public void Add(string key, long bytes)
    {
        Remove(key);
        held[key] = (bytes, ++clock);
        Used += bytes;
    }

    public void Touch(string key)
    {
        if (held.TryGetValue(key, out var e))
            held[key] = (e.bytes, ++clock);
    }

    public void Remove(string key)
    {
        if (held.TryGetValue(key, out var e))
        {
            Used -= e.bytes;
            held.Remove(key);
        }
    }

    /// <summary>
    /// The keys to let go, least recently used first, until the cache fits again; <paramref name="inUse"/> keys (playing now) are
    /// kept even when that leaves the cache over its budget.
    /// </summary>
    public List<string> Over(Func<string, bool> inUse)
    {
        var drop = new List<string>();
        long used = Used;
        foreach (var e in held.OrderBy(e => e.Value.lastUse))
        {
            if (used <= Limit)
                break;
            if (inUse(e.Key))
                continue;
            drop.Add(e.Key);
            used -= e.Value.bytes;
        }
        return drop;
    }
}
