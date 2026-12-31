using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// The rules that keep the player's mod list whole. The game lists only the Workshop mods Steam hands it at that moment, and saves
/// exactly what it lists: a save while Steam still downloads, or is not connected, drops every missing mod with its place and its
/// tick. The hooks into the game are in <see cref="ModListKeeper"/>; nothing here touches Unity or a file, so it is tested offline.
/// </summary>
internal static class ModListGuard
{
    /// <summary>Fewer mods than this are never called a lost list: a player switches one or two off all the time.</summary>
    internal const int FewestLost = 3;

    private static readonly Regex ListLine = new(@"^\s*(Mod\d+Directory|NumberOfModFiles)\s*=", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The list with these items switched on; one it does not have goes to the top, above the mods that need it.</summary>
    internal static List<(string Dir, bool On, ulong Id)> WithItemsOn(IEnumerable<(string Dir, bool On, ulong Id)> mods, IList<ulong> items)
    {
        List<(string Dir, bool On, ulong Id)> list = mods.Select(m => (m.Dir, m.On || items.Contains(m.Id), m.Id)).ToList();
        list.InsertRange(0, items.Where(id => !list.Exists(m => m.Id == id)).Select(id => (id.ToString(), true, id)));
        return list;
    }

    /// <summary>
    /// What the game wrote, with the mods of <paramref name="saved"/> it did not know put back: each below the mod that stood above it,
    /// with the tick it had. <paramref name="gone"/> names the mods that are really gone (unsubscribed and deleted), which stay out.
    /// After the game's "Disable All Mods" (<paramref name="disableAll"/>) they come back switched off, however few the game knew.
    /// </summary>
    internal static List<(string Dir, bool On, ulong Id)> Merge(IList<(string Dir, bool On, ulong Id)> saved,
        IList<(string Dir, bool On, ulong Id)> written, Func<(string Dir, bool On, ulong Id), bool> gone, bool disableAll = false)
    {
        List<(string Dir, bool On, ulong Id)> merged = written.ToList();
        bool allOff = disableAll || SwitchedAllOff(saved, written);
        for (int i = 0; i < saved.Count; i++)
        {
            (string Dir, bool On, ulong Id) mod = saved[i];
            if (Has(merged, mod) || gone(mod))
                continue;
            int above = -1;
            for (int j = i - 1; j >= 0 && above < 0; j--)
                above = merged.FindIndex(m => Same(m, saved[j]));
            merged.Insert(above + 1, (mod.Dir, mod.On && !allOff, mod.Id));
        }
        return merged;
    }

    /// <summary>
    /// The player unticked every mod in the Mods menu: then a mod that was not listed goes off too, or it would come back on by itself
    /// later. Ticks alone do not say so, therefore only when at least half of the mods that were on were there to be unticked.
    /// </summary>
    private static bool SwitchedAllOff(IList<(string Dir, bool On, ulong Id)> saved, IList<(string Dir, bool On, ulong Id)> written)
    {
        List<(string Dir, bool On, ulong Id)> wereOn = saved.Where(s => s.On).ToList();
        int listed = wereOn.Count(s => Has(written, s));
        return listed > 0 && listed * 2 >= wereOn.Count && !written.Any(w => w.On);
    }

    /// <summary>
    /// The folders of <paramref name="on"/> that the saved list has switched off by now. One it does not name stays on: a list that could
    /// not be read, or a mod Steam did not hand over, is no answer from the player.
    /// </summary>
    internal static List<ModFolder> SwitchedOff(IEnumerable<ModFolder> on, IList<(string Dir, bool On, ulong Id)> saved) =>
        on.Where(f => !saved.Where(s => Same(s, (f.Name, true, f.SteamId))).Select(s => s.On).DefaultIfEmpty(true).First()).ToList();

    /// <summary>How many mods that are on in <paramref name="copy"/> are now off or missing.</summary>
    internal static int Lost(IList<(string Dir, bool On, ulong Id)> copy, IList<(string Dir, bool On, ulong Id)> now) =>
        copy.Count(c => c.On && !now.Any(n => n.On && Same(n, c)));

    /// <summary>At least three mods, and at least half of those that were on, are off or missing: that is no everyday change.</summary>
    internal static bool LooksLost(IList<(string Dir, bool On, ulong Id)> copy, IList<(string Dir, bool On, ulong Id)> now)
    {
        int lost = Lost(copy, now);
        return lost >= FewestLost && lost * 2 >= copy.Count(c => c.On);
    }

    /// <summary>The copy as the list again. What was switched on since stays on, and mods the copy does not know follow at the end.</summary>
    internal static List<(string Dir, bool On, ulong Id)> Restored(IList<(string Dir, bool On, ulong Id)> copy,
        IList<(string Dir, bool On, ulong Id)> now) =>
        copy.Select(c => (c.Dir, c.On || now.Any(n => n.On && Same(n, c)), c.Id))
            .Concat(now.Where(n => !Has(copy, n)))
            .ToList();

    /// <summary>
    /// <paramref name="settings"/> (the text of usersettings.ini) with this list in its <c>[LoadOrder]</c>. Every other line stays as it
    /// is, also the lists the player saved as profiles, which use the same keys in sections of their own.
    /// </summary>
    internal static string WithList(string settings, IList<(string Dir, bool On, ulong Id)> mods)
    {
        string newline = settings.Contains("\r\n") || settings.Length == 0 ? "\r\n" : "\n";
        var lines = new List<string>();
        int at = -1;
        bool inList = false;
        foreach (string line in settings.Replace("\r\n", "\n").Split('\n'))
        {
            string text = line.Trim();
            if (text.StartsWith("["))
                inList = text.Equals("[LoadOrder]", StringComparison.OrdinalIgnoreCase);
            if (inList && ListLine.IsMatch(line))
                continue;
            lines.Add(line);
            if (inList && at < 0)
                at = lines.Count;
        }
        if (at < 0)
        {
            while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0)
                lines.RemoveAt(lines.Count - 1);
            lines.Add("[LoadOrder]");
            at = lines.Count;
            lines.Add("");
        }
        lines.InsertRange(at, mods.Select((m, i) => $"Mod{i + 1}Directory={m.Dir},{m.On},{m.Id}").Append($"NumberOfModFiles={mods.Count}"));
        return string.Join(newline, lines);
    }

    internal static bool Has(IEnumerable<(string Dir, bool On, ulong Id)> list, (string Dir, bool On, ulong Id) mod) => list.Any(m => Same(m, mod));

    // A Workshop mod is its item id, a local one its folder name, as in the game.
    internal static bool Same((string Dir, bool On, ulong Id) a, (string Dir, bool On, ulong Id) b) => a.Id == b.Id && (a.Id != 0 || a.Dir == b.Dir);
}
