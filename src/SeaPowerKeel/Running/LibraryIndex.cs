using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.Running;

/// <summary>
/// Assembly name -> file for the libraries mods ship: the first in mod-list order wins. A folder the player switches off gives its names to
/// the next folder that has them. Files a compat pack changed or kept out are remembered by their published path, so the next copy is
/// never a held one. Not locked: <see cref="Runner"/> does that. No Unity in here, so it can be tested offline.
/// </summary>
internal sealed class LibraryIndex
{
    private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> replaced = new(StringComparer.OrdinalIgnoreCase);     // published file -> its image; null: kept out
    // An image lies in Keel's cache: the published files it stands for whose folders are on. None left: it is not used any more.
    private readonly Dictionary<string, HashSet<string>> sources = new(StringComparer.OrdinalIgnoreCase);

    public string Find(string name) => files.TryGetValue(name, out string path) ? path : null;

    /// <summary>Null takes the name out.</summary>
    public void Set(string name, string path)
    {
        if (path == null)
            files.Remove(name);
        else
            files[name] = path;
    }

    /// <summary>
    /// A compat pack's answer for a published file: the image to use for it, or null to keep it out. A file that is kept out but has an
    /// image (a companion the pack loads itself) stays with the image.
    /// </summary>
    public void Replace(string published, string image)
    {
        string file = Path.GetFullPath(published);
        if (image == null)
        {
            replaced.TryAdd(file, null);
            return;
        }
        string full = Path.GetFullPath(image);
        replaced[file] = full;
        if (!sources.TryGetValue(full, out HashSet<string> from))
            sources[full] = from = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        from.Add(file);
    }

    /// <summary>
    /// Folders switched off and on, in one step: a name that lost its file, and every name in an added folder, gets the first copy among the
    /// folders that are <paramref name="on"/> now, in mod-list order. A name that has its file keeps it, one that was taken out stays out.
    /// </summary>
    public void Change(IReadOnlyCollection<ModFolder> off, IReadOnlyCollection<ModFolder> added, IEnumerable<ModFolder> on, IEnumerable<SkippedDll> skipped)
    {
        HashSet<string> filtered = VersionFiltered(skipped);
        foreach (HashSet<string> from in sources.Values)
            from.RemoveWhere(file => IsInAny(file, off) || IsInAny(file, added));
        // Scanned anew, so the compat packs decide about these files anew.
        foreach (string old in replaced.Keys.Where(file => IsInAny(file, added)).ToArray())
            replaced.Remove(old);
        var open = new HashSet<string>(files.Where(e => filtered.Contains(Path.GetFullPath(e.Value)) || !HasSource(e.Value, off)).Select(e => e.Key),
                                       StringComparer.OrdinalIgnoreCase);
        foreach (string name in open)
            files.Remove(name);
        foreach (string dll in on.SelectMany(Dlls))
        {
            string full = Path.GetFullPath(dll), name = Path.GetFileNameWithoutExtension(dll);
            if (filtered.Contains(full) || !(open.Contains(name) || IsInAny(full, added)))
                continue;
            string use = replaced.TryGetValue(full, out string image) ? image : dll;
            if (use != null)
                files.TryAdd(name, use);
        }
    }

    /// <summary>False when a file comes only from folders that are <paramref name="off"/>, an image also when it was made from such a file.</summary>
    public bool HasSource(string file, IReadOnlyCollection<ModFolder> off) =>
        sources.TryGetValue(Path.GetFullPath(file), out HashSet<string> from) ? from.Count > 0 : !IsInAny(file, off);

    private static bool IsInAny(string file, IReadOnlyCollection<ModFolder> folders) => folders.Any(f => IsIn(file, f));

    private static bool IsIn(string file, ModFolder folder) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(folder.Path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> VersionFiltered(IEnumerable<SkippedDll> skipped) =>
        new(skipped.Where(d => d.VersionFiltered).Select(d => Path.GetFullPath(d.Path)), StringComparer.OrdinalIgnoreCase);

    private static string[] Dlls(ModFolder folder)
    {
        try
        {
            return Directory.GetFiles(folder.Path, "*.dll", SearchOption.AllDirectories);
        }
        catch (Exception)
        {
            return [];      // unreadable folder: the scanner already said so
        }
    }
}
