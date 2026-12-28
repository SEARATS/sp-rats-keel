using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.ModManager;

/// <summary>Order: only the place is not what the authors declared, nothing it needs is missing.</summary>
internal enum IssueKind { Missing, Off, TooOld, Below, Order }

/// <summary>Something a switched-on mod needs that is not there, not on, too old, or below it in the list; or a declared order the list does not have.</summary>
internal sealed class Issue
{
    public IssueKind Kind;
    public ModEntry Mod;
    public Need Need;           // null for Order
    public ModEntry Other;      // the mod that has it, null when missing

    public string Text => Kind switch
    {
        IssueKind.Missing => $"Needs {Name}, which is not installed",
        IssueKind.Off => $"Needs {Name}, which is off",
        IssueKind.TooOld => $"{Name} {Other.VersionOf(Need)} is too old, needs {Need.Range}",
        IssueKind.Below => $"Has to be below {Name}",
        _ => $"Better below {Name}: it loads after that mod",
    };

    /// <summary>Keel can get it from the Workshop.</summary>
    public bool CanGet => Kind is IssueKind.Missing or IssueKind.TooOld && Need.WorkshopId != 0;

    /// <summary>Asked for already: on its way, or here and waiting for the restart.</summary>
    public bool IsComing => CanGet && ItemGet.Of(Need.WorkshopId) is { Problem: null };

    public string Name => Other?.Name ?? (Need.Name.Length > 0 ? Need.Name : $"Workshop item {Need.WorkshopId}");
}

/// <summary>What a repair or a sort would do, shown to the player before anything changes.</summary>
internal sealed class ModPlan
{
    public readonly List<(ModEntry mod, ModEntry neededBy)> TurnOn = new();
    /// <summary>Goes above <c>other</c>, which needs it or only loads after it.</summary>
    public readonly List<(ModEntry mod, ModEntry other, bool needed)> MoveUp = new();
    public readonly List<Issue> Missing = new();        // or too old
    public List<ModEntry> Order = new();

    public bool ChangesNothing => TurnOn.Count == 0 && MoveUp.Count == 0 && !Missing.Exists(i => i.CanGet && !i.IsComing);
}

/// <summary>
/// The rules of the mod list: what a mod needs has to be on and above it, as the game's own warnings and its Sort have it, and an order
/// its author declared counts when both mods are on. A mod nothing names keeps its place among the others: its order may be on purpose,
/// and Keel cannot know.
/// </summary>
internal static class ModOrder
{
    public static List<Issue> Issues(IList<ModEntry> mods)
    {
        var issues = new List<Issue>();
        var on = new HashSet<ModEntry>(mods.Where(m => m.On));
        for (int i = 0; i < mods.Count; i++)
            if (mods[i].On)
            {
                foreach (Need need in mods[i].Needs)
                {
                    ModEntry other = Find(mods, need, mods[i]);
                    IssueKind? kind = other == null ? IssueKind.Missing : !other.On ? IssueKind.Off
                        : other.TooOldFor(need) ? IssueKind.TooOld : mods.IndexOf(other) > i ? IssueKind.Below : null;
                    if (kind is IssueKind k)
                        issues.Add(new Issue { Kind = k, Mod = mods[i], Need = need, Other = other });
                }
                foreach (ModEntry other in OnlyBefore(mods, mods[i], on).Where(o => mods.IndexOf(o) > i))
                    issues.Add(new Issue { Kind = IssueKind.Order, Mod = mods[i], Other = other });
            }
        return issues;
    }

    /// <summary>The mod that has what is needed; of two copies the one that is on, then one that is new enough.</summary>
    public static ModEntry Find(IEnumerable<ModEntry> mods, Need need, ModEntry asking) =>
        mods.Where(m => m != asking && m.Provides(need)).OrderByDescending(m => m.On).ThenBy(m => m.TooOldFor(need)).FirstOrDefault();

    // The mods that are on and that it needs.
    private static IEnumerable<ModEntry> Needed(IList<ModEntry> mods, ModEntry mod, HashSet<ModEntry> on) =>
        mod.Needs.Select(n => Find(mods, n, mod)).Where(o => o != null && on.Contains(o));

    // The mods that are on and that it loads after, needed or not.
    private static IEnumerable<ModEntry> Before(IList<ModEntry> mods, ModEntry mod, HashSet<ModEntry> on) =>
        mods.Where(o => o != mod && on.Contains(o) && o.Code.Exists(c => mod.LoadsAfter.Contains(c.Id)));

    // The declared order alone: what it needs has its own rule, and an order that runs in a circle can never be met.
    private static List<ModEntry> OnlyBefore(IList<ModEntry> mods, ModEntry mod, HashSet<ModEntry> on)
    {
        List<ModEntry> needed = Needed(mods, mod, on).ToList();
        return Before(mods, mod, on).Where(o => !needed.Contains(o) && !Reaches(mods, o, mod, on)).ToList();
    }

    // Does "from" have to come after "to", directly or through other mods?
    private static bool Reaches(IList<ModEntry> mods, ModEntry from, ModEntry to, HashSet<ModEntry> on)
    {
        var seen = new HashSet<ModEntry>();
        var open = new Queue<ModEntry>(new[] { from });
        while (open.Count > 0)
        {
            ModEntry now = open.Dequeue();
            if (now == to)
                return true;
            if (seen.Add(now))
                foreach (ModEntry next in Needed(mods, now, on).Concat(Before(mods, now, on)))
                    open.Enqueue(next);
        }
        return false;
    }

    /// <summary>The switched-on mods that need this one, directly or through another mod.</summary>
    public static List<ModEntry> NeededBy(IList<ModEntry> mods, ModEntry mod)
    {
        var found = new List<ModEntry>();
        var open = new Queue<ModEntry>(new[] { mod });
        while (open.Count > 0)
        {
            ModEntry now = open.Dequeue();
            foreach (ModEntry m in mods)
                if (m.On && m != mod && !found.Contains(m) && m.Needs.Any(n => Find(mods, n, m) == now))
                {
                    found.Add(m);
                    open.Enqueue(m);
                }
        }
        return mods.Where(found.Contains).ToList();
    }

    /// <summary>Only the order: a mod goes right above the first mod that needs it or loads after it.</summary>
    public static ModPlan Sort(IList<ModEntry> mods) => Plan(mods, turnOn: false);

    /// <summary>Also switches on what is needed and installed, and names what is missing or too old.</summary>
    public static ModPlan Fix(IList<ModEntry> mods) => Plan(mods, turnOn: true);

    private static ModPlan Plan(IList<ModEntry> mods, bool turnOn)
    {
        var plan = new ModPlan();
        var on = new HashSet<ModEntry>(mods.Where(m => m.On));
        if (turnOn)
        {
            var open = new Queue<ModEntry>(mods.Where(m => m.On));
            while (open.Count > 0)
            {
                ModEntry mod = open.Dequeue();
                foreach (Need need in mod.Needs)
                {
                    ModEntry other = Find(mods, need, mod);
                    if (other == null)
                        plan.Missing.Add(new Issue { Kind = IssueKind.Missing, Mod = mod, Need = need });
                    else
                    {
                        if (other.TooOldFor(need))
                            plan.Missing.Add(new Issue { Kind = IssueKind.TooOld, Mod = mod, Need = need, Other = other });
                        if (!on.Add(other))
                            continue;
                        plan.TurnOn.Add((other, mod));
                        open.Enqueue(other);
                    }
                }
            }
        }
        var placed = new HashSet<ModEntry>();
        foreach (ModEntry mod in mods)
            Place(mod, null, false, mods, on, placed, plan);
        return plan;
    }

    // Mods that need each other in a circle: the one met first stays above, and the walk ends.
    private static void Place(ModEntry mod, ModEntry above, bool needed, IList<ModEntry> mods, HashSet<ModEntry> on, HashSet<ModEntry> placed, ModPlan plan)
    {
        if (!placed.Add(mod))
            return;
        if (on.Contains(mod))
        {
            foreach (ModEntry other in Needed(mods, mod, on))
                Place(other, mod, true, mods, on, placed, plan);
            foreach (ModEntry other in OnlyBefore(mods, mod, on))
                Place(other, mod, false, mods, on, placed, plan);
        }
        plan.Order.Add(mod);
        if (above != null && mods.IndexOf(mod) > mods.IndexOf(above))
            plan.MoveUp.Add((mod, above, needed));
    }
}
