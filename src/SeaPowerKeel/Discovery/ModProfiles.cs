using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// The profiles a player saves in the game's Mods menu: whole mod lists, each in its own section of usersettings.ini
/// (<c>[LoadOrderProfile_name]</c>, same keys as <c>[LoadOrder]</c>). The game only loads one by hand in that menu; Keel can start with
/// one. Kept apart from Unity and files so it can be tested offline.
/// </summary>
internal static class ModProfiles
{
    /// <summary>What happens at the game's start (the ProfileAtStart setting): the list stays, Keel asks, or one profile is always used.</summary>
    internal const string Keep = "Keep", Ask = "Ask", Default = "Default";

    /// <summary>The section of a profile is this and its name.</summary>
    internal const string Prefix = "LoadOrderProfile_";

    /// <summary>Keep the folder that supplied Keel on, whether the stub found the DLL in it or one level below.</summary>
    internal static bool IsLoader(string path, (string Dir, bool On, ulong Id) mod, string localRoot, string workshopRoot)
    {
        // A local copy can have the same folder name as a Workshop item.
        string root = mod.Id == 0 ? localRoot : workshopRoot;
        string name = mod.Id == 0 ? mod.Dir : mod.Id.ToString();
        bool Matches(string folder) => string.Equals(Path.GetFileName(folder), name, StringComparison.OrdinalIgnoreCase)
            && ModFolders.SamePath(Path.GetDirectoryName(folder), root);

        string directory = Path.GetDirectoryName(path);
        return Matches(directory) || Matches(Path.GetDirectoryName(directory));
    }

    /// <summary>The saved profiles in <paramref name="settings"/> (the lines of usersettings.ini), by name as the game lists them.</summary>
    internal static List<(string Name, List<(string Dir, bool On, ulong Id)> Mods)> Read(IList<string> settings) =>
        settings.Select(line => line.Trim())
            .Where(line => line.StartsWith("[" + Prefix, StringComparison.Ordinal) && line.EndsWith("]"))
            .Select(line => line.Substring(Prefix.Length + 1, line.Length - Prefix.Length - 2))
            .Where(name => name.Trim().Length > 0)
            .Distinct()
            .OrderBy(name => name)
            .Select(name => (name, ModFolders.ParseLoadOrder(settings, $"[{Prefix}{name}]", StringComparison.Ordinal)))
            .ToList();

    /// <summary>
    /// The mod list with <paramref name="profile"/> loaded, as the game's own Load does it: the profile's mods first, in its order and
    /// with its ticks, then every other mod of <paramref name="now"/>, off. A mod of the profile the list does not have stays in: Steam
    /// may still be downloading it. <paramref name="keepOn"/> names what stays on whatever the profile says (Keel itself).
    /// </summary>
    internal static List<(string Dir, bool On, ulong Id)> Apply(IList<(string Dir, bool On, ulong Id)> profile,
        IList<(string Dir, bool On, ulong Id)> now, Func<(string Dir, bool On, ulong Id), bool> keepOn) =>
        profile.Concat(Outside(profile, now).Select(m => (m.Dir, On: false, m.Id)))
            .Select(m => (m.Dir, m.On || keepOn(m), m.Id))
            .ToList();

    /// <summary>The mods of <paramref name="now"/> the profile does not know: installed after it was saved.</summary>
    internal static IEnumerable<(string Dir, bool On, ulong Id)> Outside(IList<(string Dir, bool On, ulong Id)> profile,
        IList<(string Dir, bool On, ulong Id)> now) => now.Where(m => !ModListGuard.Has(profile, m));

    /// <summary>The same mods are on, in the same order. Where the others stand makes no difference to the game.</summary>
    internal static bool SameMods(IList<(string Dir, bool On, ulong Id)> a, IList<(string Dir, bool On, ulong Id)> b)
    {
        List<(string Dir, bool On, ulong Id)> onA = a.Where(m => m.On).ToList(), onB = b.Where(m => m.On).ToList();
        return onA.Count == onB.Count && onA.Zip(onB, ModListGuard.Same).All(same => same);
    }
}
