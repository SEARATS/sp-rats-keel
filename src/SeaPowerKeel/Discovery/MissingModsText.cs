using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Discovery;

/// <summary>What Keel says about required mods that are missing. Facts, one per line; the box's top bar already says Keel.</summary>
internal static class MissingModsText
{
    // More would push the buttons of the game's box off a small screen.
    private const int MostItems = 5, MostNames = 3;

    /// <summary>Get it (0), Not now (1), Don't ask again (2).</summary>
    public static string Question(IList<MissingMod> missing)
    {
        var lines = new List<string> { Title(missing), "" };
        foreach (MissingMod m in missing.Take(MostItems))
        {
            string label = missing.Count(other => other.Item.Name == m.Item.Name) > 1 ? $"{m.Item.Name} ({m.Item.WorkshopId})" : m.Item.Name;
            lines.Add(missing.Count == 1 ? "Needed by:  " + Names(m.NeededBy)
                : $"{label}{(m.TooOld ? $" {m.Here}, too old" : "")}  -  {(m.TooOld ? $"{m.Wanted} " : "")}needed by {Names(m.NeededBy)}");
            if (m.TooOld && missing.Count == 1)
                lines.Add($"Version:  {m.Here} is here, {m.Wanted} is needed");
        }
        if (missing.Count > MostItems)
            lines.Add($"and {missing.Count - MostItems} more, all in Keel's report");
        lines.Add("");
        lines.Add(missing.Any(m => m.Stops) ? "Mods with code do not start until then." : "Without it they may not work as meant.");
        lines.Add($"{GetLabel(missing)}: Keel gets {(missing.Count == 1 ? "it" : "them")} from the Steam Workshop and switches {(missing.Count == 1 ? "it" : "them")} on.");
        return string.Join("\n", lines);
    }

    public static string GetLabel(ICollection<MissingMod> missing) =>
        missing.Count > 1 ? "Get all" : missing.All(m => m.TooOld) ? "Update it" : "Get it";

    private static string Title(IList<MissingMod> missing) =>
        missing.Count > 1 ? $"{missing.Count} mods that your mods need are missing or too old"
        : missing[0].TooOld ? $"{missing[0].Item.Name} is too old for your mods"
        : $"{missing[0].Item.Name} is missing";

    /// <summary>Hide (0): the download goes on.</summary>
    public static string Progress(IEnumerable<ItemGet> gets) =>
        "Getting it from the Steam Workshop\n\n" + string.Join("\n", gets.Select(g => $"{g.Name}:  {g.Text}"));

    /// <summary>Restart (0), Later (1).</summary>
    public static string Done(IList<MissingMod> got)
    {
        string names = Names(got.Select(m => m.Item.Name).ToList());
        return string.Join("\n",
            $"{names} {(got.Count == 1 ? "is" : "are")} here and switched on",
            "",
            "Restart the game to use " + (got.Count == 1 ? "it" : "them") + " with:  " + Names(got.SelectMany(m => m.NeededBy).Distinct().ToList()));
    }

    /// <summary>OK (0), Workshop page (1).</summary>
    public static string Failed(IEnumerable<ItemGet> failed) =>
        "Keel could not get it from the Steam Workshop\n\n" + string.Join("\n", failed.Select(g => $"{g.Name}:  {g.Text}"));

    /// <summary>For the report, about a mod without code: one with code says it in its own row.</summary>
    public static string Note(MissingMod m) => $"{Names(m.NeededBy)}: needs {m.Item.Name} (Workshop {m.Item.WorkshopId}), which is not installed or switched off in the mod list.";

    private static string Names(ICollection<string> names) =>
        string.Join(", ", names.Take(MostNames)) + (names.Count > MostNames ? $" and {names.Count - MostNames} more" : "");
}
