using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.Discovery;

/// <summary>A mod that other mods ask for and that is not there, or there in a version too old for them.</summary>
internal sealed class MissingMod
{
    public RequiredItem Item;
    /// <summary>The version that is here and the one needed ("1.1.0 or newer"); null when the mod is not here at all.</summary>
    public string Here, Wanted;
    /// <summary>The DLL of the version that is here: a new one tells that Steam brought an update.</summary>
    public PluginEntry HereEntry;
    public readonly List<string> NeededBy = new();
    /// <summary>Some of them have code Keel did not start for it. False: they only bring data, and the game loads that anyway.</summary>
    public bool Stops;

    public bool TooOld => Here != null;
}

/// <summary>
/// Which required mods are not there, asked of every mod that is on: one with code says it by the dependency that kept it out, one that
/// only brings data by its _info.ini. Without this the player saw nothing of the second kind and one small line about the first.
/// </summary>
internal static class MissingMods
{
    /// <param name="runningElsewhere">Plugin ids that run without Keel having started them.</param>
    /// <param name="requiredBy">The items a folder's _info.ini names.</param>
    public static List<MissingMod> Find(IList<ModFolder> enabled, IList<PluginEntry> all, ICollection<string> runningElsewhere,
        Func<ModFolder, IEnumerable<RequiredItem>> requiredBy)
    {
        var missing = new List<MissingMod>();
        foreach (ModFolder folder in enabled)
        {
            List<PluginEntry> code = all.Where(p => p.Folder != null && ModFolders.SamePath(p.Folder.Path, folder.Path)).ToList();
            foreach (RequiredItem item in requiredBy(folder))
            {
                List<PluginEntry> waiting = code.Where(p => p.MissingItem?.WorkshopId == item.WorkshopId && ReportFormat.IsProblem(p.State)).ToList();
                List<PluginEntry> here = all.Where(p => p.Guid == item.PluginId && p.Folder != null && enabled.Any(f => ModFolders.SamePath(f.Path, p.Folder.Path))).ToList();
                PluginEntry tooOld = waiting.Count == 0 ? null : TooOld(item, waiting, here);
                bool there = here.Count > 0 || runningElsewhere.Contains(item.PluginId) || enabled.Any(f => Is(f, item));
                // There, and in a version that would do: whatever keeps it from starting, getting it again does not help.
                if (there && tooOld == null)
                    continue;
                MissingMod entry = missing.FirstOrDefault(m => m.Item.WorkshopId == item.WorkshopId);
                if (entry == null)
                    missing.Add(entry = new MissingMod { Item = item });
                if (tooOld != null)
                {
                    entry.HereEntry = tooOld;
                    entry.Here = tooOld.Version.ToString();
                    entry.Wanted = Needed(item, waiting).Range.Trim();
                }
                entry.Stops |= waiting.Count > 0;
                foreach (string name in waiting.Count > 0 ? waiting.Select(p => p.Display) : new[] { NameOf(folder) })
                    if (!entry.NeededBy.Contains(name))
                        entry.NeededBy.Add(name);
            }
        }
        return missing;
    }

    // The newest copy that is here, when even that one is older than what a waiting mod asks for.
    private static PluginEntry TooOld(RequiredItem item, List<PluginEntry> waiting, List<PluginEntry> here)
    {
        PluginEntry newest = here.OrderByDescending(p => p.Version).FirstOrDefault();
        return newest != null && Needed(item, waiting) is { Min: { } min } && newest.Version < min ? newest : null;
    }

    private static Dependency Needed(RequiredItem item, List<PluginEntry> waiting) =>
        waiting.SelectMany(p => p.Dependencies).Where(d => d.Hard && d.Guid == item.PluginId).OrderByDescending(d => d.Min ?? new Version(0, 0)).FirstOrDefault();

    // A local copy has no Workshop id: its name has to do.
    private static bool Is(ModFolder folder, RequiredItem item) =>
        folder.SteamId == item.WorkshopId || folder.SteamId == 0 && string.Equals(folder.Title, item.Name, StringComparison.OrdinalIgnoreCase);

    private static string NameOf(ModFolder folder) => folder.Title.Length > 0 ? folder.Title : folder.Name;
}
