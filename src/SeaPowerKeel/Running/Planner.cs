using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.Running;

/// <summary>
/// Decides which plugins start and in which order. Every "no" gets a reason a player can act on. Rules, in this order:
/// duplicates (the newest copy wins), already running elsewhere, switched off by the player, wrong process, then
/// dependencies and conflicts until nothing changes, then a start order that keeps every dependency before its user and
/// otherwise follows the game's mod list.
/// </summary>
internal static class Planner
{
    public static List<PluginEntry> Plan(List<PluginEntry> all, ISet<string> runningElsewhere, ISet<string> disabledByPlayer,
                                         string processName)
    {
        List<PluginEntry> live() => all.Where(p => p.State == PluginState.Pending).ToList();

        foreach (PluginEntry p in live().Where(p => string.IsNullOrEmpty(p.Guid)))
            p.Stop(PluginState.NotStarted, "Its plugin attribute has no id.");

        // One GUID, several copies (a Workshop copy and a local one, or two folders shipping the same library): newest
        // version, then the one higher up in the mod list.
        foreach (IGrouping<string, PluginEntry> g in live().GroupBy(p => p.Guid).Where(g => g.Count() > 1))
        {
            PluginEntry keep = g.OrderByDescending(p => p.Version).ThenBy(p => p.Order).First();
            foreach (PluginEntry other in g.Where(p => p != keep))
            {
                other.Stop(PluginState.Skipped, $"Another copy runs: {keep.Version} from {keep.Folder.Label}.");
                other.DuplicateOf = keep;
            }
        }

        foreach (PluginEntry p in live())
        {
            if (runningElsewhere.Contains(p.Guid))
                p.Stop(PluginState.Skipped, "Already running (installed in BepInEx\\plugins).");
            else if (disabledByPlayer.Contains(p.Guid))
                p.Stop(PluginState.Skipped, "Switched off in Keel's settings (DisabledPlugins).");
            else if (p.Processes.Count > 0 && !p.Processes.Any(n => string.Equals(StripExe(n), processName, StringComparison.OrdinalIgnoreCase)))
                p.Stop(PluginState.Skipped, $"Made for another program ({string.Join(", ", p.Processes)}).");
        }

        Resolve(all, runningElsewhere);
        List<PluginEntry> order = Order(live());
        NoteAcIncompatibilities(order);
        return order;
    }

    /// <summary>
    /// The plan again after plugins dropped out since <see cref="Plan"/> (one that could not be loaded or created takes the
    /// plugins that need it with it): dependencies and conflicts until stable, then the start order of what is left.
    /// </summary>
    public static List<PluginEntry> Replan(List<PluginEntry> all, ISet<string> runningElsewhere)
    {
        Resolve(all, runningElsewhere);
        return Order(all.Where(p => p.State == PluginState.Pending).ToList());
    }

    /// <summary>
    /// After the player switched folders off while mods were waiting to start: the plugins that an earlier plan kept out because of a mod
    /// in such a folder wait again, and <see cref="Plan"/> then decides as if those folders had been off from the start. A copy
    /// whose other copy is already in the game stays out: its code cannot be unloaded.
    /// </summary>
    public static List<PluginEntry> Reconsider(List<PluginEntry> all, Func<PluginEntry, bool> isOn, Func<PluginEntry, bool> isLoaded)
    {
        var again = new List<PluginEntry>();
        foreach (PluginEntry p in all.Where(isOn).ToList())
        {
            PluginEntry other = p.DuplicateOf;
            if (other != null && !isOn(other) && isLoaded(other))
            {
                p.Stop(PluginState.NotStarted, $"The copy from {other.Folder.Label} was already loaded when you switched it off: this one starts after a restart.");
                p.NeedsRestart = true;
                continue;
            }
            if (other != null ? isOn(other) : !p.StoppedByPlan || isLoaded(p))
                continue;
            p.Stop(PluginState.Pending, "");
            p.MissingItem = null;
            again.Add(p);
        }
        return again;
    }

    /// <summary>
    /// Plugins found again by a reload: each replaces the entry of the same plugin in the same file, copies in other folders keep theirs. One
    /// that is running already stays out.
    /// </summary>
    public static void AddRescanned(List<PluginEntry> all, List<PluginEntry> fresh)
    {
        var again = new HashSet<string>(fresh.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        all.RemoveAll(old => again.Contains(old.Id));
        foreach (PluginEntry p in fresh)
        {
            if (all.FirstOrDefault(x => x.Guid == p.Guid && ReportFormat.IsRunning(x.State)) is not { } running)
                continue;
            p.Stop(PluginState.Skipped, "Already running from another folder.");
            p.DuplicateOf = running;
        }
        all.AddRange(fresh);
    }

    /// <summary>
    /// After folders were switched off or on in the running game: a plugin whose code <paramref name="ranBefore"/> cannot start cleanly again,
    /// and a copy that was skipped behind one that is off now does not start in its place. Of several such copies the one the next
    /// start takes says so, the others are skipped behind it. Returns the plugins whose result changed.
    /// </summary>
    public static List<PluginEntry> SettleCopies(List<PluginEntry> all, Func<PluginEntry, bool> isOn, Func<PluginEntry, bool> ranBefore)
    {
        var changed = new List<PluginEntry>();
        foreach (IGrouping<string, PluginEntry> copies in all.Where(p => !string.IsNullOrEmpty(p.Guid) && isOn(p)).GroupBy(p => p.Guid).ToList())
        {
            if (copies.Any(p => ReportFormat.IsRunning(p.State)))
                continue;
            List<PluginEntry> waiting = copies.Where(p => p.NeedsRestart || (p.State == PluginState.Pending && ranBefore(p)) || (p.DuplicateOf != null && !isOn(p.DuplicateOf)))
                .OrderByDescending(p => p.Version).ThenBy(p => p.Folder.Order).ThenBy(p => p.Order).ToList();
            if (waiting.Count == 0)
                continue;
            var before = waiting.ToDictionary(p => p, p => (p.State, p.Reason));
            // None of them ran, and one can start now: the plan picks among all.
            if (copies.Any(p => p.State == PluginState.Pending && !ranBefore(p)))
            {
                waiting.ForEach(p => p.Stop(PluginState.Pending, ""));
                continue;
            }
            PluginEntry next = waiting[0];
            next.Stop(PluginState.NotStarted, before[next].State == PluginState.Pending
                ? "It ran in this game before and was switched off: its code from the first start is still loaded, so it starts again only after a restart."
                : before[next].State == PluginState.NotStarted ? next.Reason
                : "Its other copy was switched off in the running game: this one starts after a restart.");
            next.NeedsRestart = true;
            foreach (PluginEntry other in waiting.Skip(1))
            {
                other.Stop(PluginState.Skipped, $"Another copy starts after a restart: {next.Version} from {next.Folder.Label}.");
                other.DuplicateOf = next;
            }
            changed.AddRange(waiting.Where(p => before[p] != (p.State, p.Reason)));
        }
        return changed;
    }

    /// <summary>The running plugins that need one of <paramref name="turnedOff"/>, which ran until now, and have no other that runs.</summary>
    public static List<(PluginEntry Mod, PluginEntry Needs)> LostDependencies(List<PluginEntry> all, IReadOnlyCollection<PluginEntry> turnedOff,
                                                                              ISet<string> runningElsewhere)
    {
        List<PluginEntry> on = all.Where(p => ReportFormat.IsRunning(p.State)).ToList();
        Dictionary<string, PluginEntry> running = ByGuid(on);
        var lost = new List<(PluginEntry Mod, PluginEntry Needs)>();
        foreach (PluginEntry p in on)
            foreach (Dependency d in p.Dependencies.Where(d => d.Hard && !running.ContainsKey(d.Guid) && !runningElsewhere.Contains(d.Guid)))
                if (turnedOff.FirstOrDefault(x => x.Guid == d.Guid || x.AlsoKnownAs.Contains(d.Guid)) is { } needs)
                    lost.Add((p, needs));
        return lost;
    }

    // Dependencies and conflicts, with the plugins still to start and those Keel runs already (early mods, a reload); a plugin that cannot
    // start can take others with it, so repeat until stable.
    private static void Resolve(List<PluginEntry> all, ISet<string> runningElsewhere)
    {
        List<PluginEntry> live() => all.Where(p => p.State == PluginState.Pending).ToList();
        Dictionary<string, PluginEntry> running = ByGuid(all.Where(p => ReportFormat.IsRunning(p.State)).ToList());
        for (bool changed = true; changed;)
        {
            changed = false;
            Dictionary<string, PluginEntry> starting = ByGuid(live());
            foreach (PluginEntry p in starting.Values.Distinct())
            {
                string why = null;
                foreach (Dependency d in p.Dependencies.Where(d => d.Hard))
                {
                    // One Keel runs has a version to check; of one another loader runs Keel only knows the id.
                    bool runs = running.TryGetValue(d.Guid, out PluginEntry dep);
                    if (!runs && runningElsewhere.Contains(d.Guid))
                        continue;
                    // A required item the mod's _info.ini names for this plugin: the card offers it.
                    RequiredItem item = p.RequiredItems.FirstOrDefault(r => r.PluginId == d.Guid);
                    if (!runs && !starting.TryGetValue(d.Guid, out dep))
                    {
                        // Of several copies, one that was to start says more than one that was skipped or switched off.
                        PluginEntry known = all.Where(x => x.Guid == d.Guid).OrderBy(x => x.State == PluginState.Skipped).FirstOrDefault();
                        why = known == null
                            ? $"Needs {(item == null ? d.Guid : $"{item.Name} ({d.Guid})")}{d.Range}, which is not installed or switched off in the mod list."
                            : $"Needs {known.Display}{d.Range}, which does not start: {known.Reason}";
                        p.MissingItem = item;
                        break;
                    }
                    if (!d.Accepts(dep.Version))
                    {
                        why = $"Needs {dep.Display}{d.Range}; {(runs ? "running" : "installed")} is {dep.Version}.";
                        p.MissingItem = item;
                        break;
                    }
                }
                if (why == null)
                {
                    string clash = p.Incompatible.FirstOrDefault(g => starting.ContainsKey(g) || running.ContainsKey(g) || runningElsewhere.Contains(g))
                                   ?? running.Values.FirstOrDefault(r => r.Incompatible.Contains(p.Guid))?.Guid;
                    if (clash != null)
                        why = $"Does not work together with {(starting.TryGetValue(clash, out PluginEntry c) || running.TryGetValue(clash, out c) ? c.Display : clash)}, which is running.";
                }
                if (why != null)
                {
                    p.Stop(PluginState.NotStarted, why);
                    p.StoppedByPlan = true;
                    changed = true;
                }
            }
        }

    }

    /// <summary>
    /// Anchor Chain's loader drops every mod that declares <c>[ACIncompatibility]</c>, whether or not the mod it names is
    /// installed (its check <c>toRemove.Add(plugin)</c> sits outside the <c>if</c> that tests for the other mod, in 1.1.0 and
    /// in the current source). That is a mistake upstream; Keel starts such a mod unless a named mod is really there. The report
    /// says so, because the same mod does not start under Anchor Chain.
    /// </summary>
    private static void NoteAcIncompatibilities(IEnumerable<PluginEntry> starting)
    {
        foreach (PluginEntry p in starting.Where(p => p.Kind == PluginKind.AnchorChain && p.Incompatible.Count > 0))
        {
            string note = $"Declares [ACIncompatibility] ({string.Join(", ", p.Incompatible)}), but none of those mods is installed, so Keel starts it. " +
                          "Anchor Chain's loader would not: it drops every mod with an [ACIncompatibility], named mod present or not (an upstream bug).";
            if (!p.Warnings.Contains(note))
                p.Warnings.Add(note);
        }
    }

    // Every plugin by its id and by the ids of its backup entries (AlsoKnownAs), unless a plugin of that id is there itself.
    private static Dictionary<string, PluginEntry> ByGuid(List<PluginEntry> plugins)
    {
        Dictionary<string, PluginEntry> byGuid = plugins.ToDictionary(p => p.Guid);
        foreach (PluginEntry p in plugins)
            foreach (string alias in p.AlsoKnownAs)
                if (!byGuid.ContainsKey(alias))
                    byGuid[alias] = p;
        return byGuid;
    }

    private static Dictionary<PluginEntry, HashSet<PluginEntry>> Prerequisites(List<PluginEntry> plugins)
    {
        Dictionary<string, PluginEntry> byGuid = ByGuid(plugins);
        var after = plugins.ToDictionary(p => p, _ => new HashSet<PluginEntry>());   // p -> must start before p
        foreach (PluginEntry p in plugins)
        {
            foreach (Dependency d in p.Dependencies)
                if (byGuid.TryGetValue(d.Guid, out PluginEntry dep) && dep != p)
                    after[p].Add(dep);
            foreach (string g in p.LoadBefore)
                if (byGuid.TryGetValue(g, out PluginEntry later) && later != p)
                    after[later].Add(p);
        }
        return after;
    }

    internal static void UpdateLoadOrderWarnings(IEnumerable<PluginEntry> all, IEnumerable<ModFolder> folders)
    {
        var enabled = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (ModFolder folder in folders.Where(f => f.Enabled))
            enabled[folder.Path] = folder.Order;
        var active = new List<PluginEntry>();
        foreach (PluginEntry p in all)
        {
            p.LoadOrderWarning = null;
            if (p.State is (PluginState.Running or PluginState.RunningWithErrors) && p.Folder != null && enabled.ContainsKey(p.Folder.Path))
                active.Add(p);
        }

        foreach (var (plugin, dependencies) in Prerequisites(active))
        {
            int position = enabled[plugin.Folder.Path];
            var below = dependencies.Where(dep => enabled[dep.Folder.Path] > position)
                .OrderBy(dep => enabled[dep.Folder.Path]).Select(dep => dep.Display).ToArray();
            if (below.Length > 0)
                plugin.LoadOrderWarning = $"Load order: {plugin.Display} is above {string.Join(", ", below)} in the Mods menu. Move it below {(below.Length == 1 ? "that mod" : "those mods")}.";
        }
    }

    /// <summary>Dependencies (hard and soft) and "load before" first, ties in mod-list order; a cycle is broken in mod-list order.</summary>
    private static List<PluginEntry> Order(List<PluginEntry> plugins)
    {
        var after = Prerequisites(plugins);
        var result = new List<PluginEntry>();
        var done = new HashSet<PluginEntry>();
        var rest = plugins.OrderBy(p => p.Order).ToList();
        while (rest.Count > 0)
        {
            PluginEntry next = rest.FirstOrDefault(p => after[p].All(done.Contains));
            if (next == null)
            {
                next = rest[0];
                string circular = "Its start order is circular with: " +
                                  string.Join(", ", after[next].Where(x => !done.Contains(x)).Select(x => x.Display)) + ". Started in mod-list order.";
                if (!next.Warnings.Contains(circular))
                    next.Warnings.Add(circular);
            }
            result.Add(next);
            done.Add(next);
            rest.Remove(next);
        }
        return result;
    }

    private static string StripExe(string n) => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n;
}
