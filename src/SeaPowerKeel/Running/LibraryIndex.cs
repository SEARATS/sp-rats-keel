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

    public string Find(string name) => files.TryGetValue(name, out string path) ? path : null;

    /// <summary>Null takes the name out.</summary>
    public void Set(string name, string path)
    {
        if (path == null)
            files.Remove(name);
        else
            files[name] = path;
    }

    /// <summary>A compat pack's answer for a published file: the image to use for it, or null to keep it out.</summary>
    public void Replace(string published, string image) => replaced[Path.GetFullPath(published)] = image == null ? null : Path.GetFullPath(image);

    public void Add(IEnumerable<ModFolder> folders, IEnumerable<SkippedDll> skipped)
    {
        List<ModFolder> added = folders.ToList();
        HashSet<string> filtered = VersionFiltered(skipped);
        foreach (string name in files.Where(e => filtered.Contains(Path.GetFullPath(e.Value))).Select(e => e.Key).ToArray())
            files.Remove(name);
        // Scanned anew, so the compat packs decide about these files anew.
        foreach (string old in replaced.Keys.Where(file => added.Any(f => IsIn(file, f))).ToArray())
            replaced.Remove(old);
        foreach (string dll in Dlls(added, filtered))
            files.TryAdd(Path.GetFileNameWithoutExtension(dll), dll);
    }

    /// <summary>Folders switched off: only their names move on to the <paramref name="remaining"/> folders. A name that was out stays out.</summary>
    public void Drop(IReadOnlyCollection<ModFolder> off, IEnumerable<ModFolder> remaining, IEnumerable<SkippedDll> skipped)
    {
        var lost = new HashSet<string>(files.Where(e => ComesFrom(e.Value, off)).Select(e => e.Key), StringComparer.OrdinalIgnoreCase);
        foreach (string name in lost)
            files.Remove(name);
        if (lost.Count == 0)
            return;
        foreach (string dll in Dlls(remaining, VersionFiltered(skipped)))
        {
            string name = Path.GetFileNameWithoutExtension(dll);
            string use = replaced.TryGetValue(Path.GetFullPath(dll), out string image) ? image : dll;
            if (use != null && lost.Contains(name))
                files.TryAdd(name, use);
        }
    }

    // An image lies in Keel's cache: it comes from the folders of the published files it stands for, and goes when all of them are off.
    private bool ComesFrom(string file, IReadOnlyCollection<ModFolder> off)
    {
        string full = Path.GetFullPath(file);
        List<string> published = replaced.Where(r => full.Equals(r.Value, StringComparison.OrdinalIgnoreCase)).Select(r => r.Key).ToList();
        return (published.Count > 0 ? published : [full]).All(p => off.Any(f => IsIn(p, f)));
    }

    private static bool IsIn(string file, ModFolder folder) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(folder.Path).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> VersionFiltered(IEnumerable<SkippedDll> skipped) =>
        new(skipped.Where(d => d.VersionFiltered).Select(d => Path.GetFullPath(d.Path)), StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> Dlls(IEnumerable<ModFolder> folders, HashSet<string> filtered)
    {
        foreach (ModFolder f in folders)
        {
            string[] dlls;
            try
            {
                dlls = Directory.GetFiles(f.Path, "*.dll", SearchOption.AllDirectories);
            }
            catch (Exception)
            {
                continue;   // unreadable folder: the scanner already said so
            }
            foreach (string dll in dlls.Where(d => !filtered.Contains(Path.GetFullPath(d))))
                yield return dll;
        }
    }
}
