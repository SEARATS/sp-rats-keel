using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Parts;

/// <summary>
/// Which parts can start, and in which order: a part comes after the ones it requires. One that cannot start gets its
/// <see cref="PartManifest.Problem"/>, and so does every part that requires it; the others are not touched by it.
/// </summary>
internal static class PartOrder
{
    public static List<PartManifest> Of(IEnumerable<PartManifest> parts, Version contract)
    {
        List<PartManifest> all = parts.ToList();
        var known = new Dictionary<string, PartManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (PartManifest part in all)
        {
            if (part.Contract != null && part.Contract > contract)
                part.Problem ??= $"it needs a newer Keel (part contract {part.Contract}, this one has {contract})";
            if (!known.TryAdd(part.Id, part))
                part.Problem ??= $"{System.IO.Path.GetFileName(known[part.Id].Dll)} has the same id";
        }
        var order = new List<PartManifest>();
        foreach (PartManifest part in all)
            Place(part, known, new List<PartManifest>(), order);
        return order;
    }

    private static void Place(PartManifest part, Dictionary<string, PartManifest> known, List<PartManifest> above, List<PartManifest> order)
    {
        int circle = above.IndexOf(part);
        if (circle >= 0)
        {
            string names = string.Join(", ", above.Skip(circle).Select(p => p.Id));
            foreach (PartManifest one in above.Skip(circle))
                one.Problem ??= $"these parts require each other: {names}";
            return;
        }
        if (order.Contains(part))
            return;
        above.Add(part);
        foreach (PartNeed need in part.Requires)
        {
            if (known.TryGetValue(need.Id, out PartManifest other))
                Place(other, known, above, order);
            part.Problem ??= Unmet(part, need, other);
        }
        above.RemoveAt(above.Count - 1);
        order.Add(part);
    }

    private static string Unmet(PartManifest part, PartNeed need, PartManifest other) =>
        other == null ? $"it needs {need.Id}, which is not in Keel's folder"
        : other.Problem != null ? $"it needs {need.Id}, which cannot start"
        : need.Min != null && other.Version < need.Min ? $"it needs {need.Id} {need.Min} or newer, this one is {other.Version}"
        : other.Start > part.Start ? $"it needs {need.Id}, which starts later"
        : null;
}
