using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.ModManager;

/// <summary>What a mod's folder says about it. Reading it can take a while (voice packs have 100 000 files): never on the game's thread.</summary>
internal sealed class FolderFacts
{
    public int FileCount;
    public long Bytes;
    public DateTime Changed;
    public string Version = "";
    public string Picture;                              // the mod's own Workshop picture, null = none
    public readonly List<string> Dlls = new();
    public List<ChangeNote> Notes = new();              // from its CHANGELOG
    public readonly HashSet<string> GameFiles = new(StringComparer.OrdinalIgnoreCase);     // files the game may take from it, relative

    private static readonly string[] Pictures = { "preview.jpg", "preview.png", "thumbnail.jpg", "thumbnail.png" };
    private static readonly string[] NotForTheGame = { ".dll", ".pdb", ".md", ".cfg", ".zip" };

    public static FolderFacts Read(string folder)
    {
        var facts = new FolderFacts();
        var root = new DirectoryInfo(folder);
        if (!root.Exists)
            return facts;
        int cut = root.FullName.TrimEnd('\\', '/').Length + 1;
        foreach (FileInfo file in root.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            facts.FileCount++;
            facts.Bytes += file.Length;
            if (file.LastWriteTimeUtc > facts.Changed)
                facts.Changed = file.LastWriteTimeUtc;
            string relative = file.FullName.Substring(cut).Replace('\\', '/');
            if (file.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase))
                facts.Dlls.Add(relative);
            // Files at the top (_info.ini, pictures, readme) are the mod's own, the game's lie in its folders.
            else if (relative.Contains('/') && !NotForTheGame.Contains(file.Extension.ToLowerInvariant()))
                facts.GameFiles.Add(relative);
        }
        facts.Picture = Pictures.SelectMany(p => ModFolders.FindFile(folder, p)).FirstOrDefault();
        string changelog = ModFolders.FindFile(folder, "CHANGELOG.md").FirstOrDefault();
        if (changelog != null)
            facts.Notes = ChangeNote.FromChangelog(File.ReadLines(changelog));
        facts.Version = facts.Notes.Select(n => n.Version).FirstOrDefault(v => v.Length > 0) ?? "";
        return facts;
    }
}

/// <summary>Two mods that bring the same files: the game takes each from the upper one.</summary>
internal sealed class SameFiles
{
    public ModEntry Upper, Lower;
    public int Count;
    public string Example;

    /// <summary>The pairs among the switched-on mods whose folders were read. Opens files both have: not on the game's thread.</summary>
    public static List<SameFiles> Among(IEnumerable<ModEntry> mods)
    {
        var pairs = new Dictionary<(ModEntry, ModEntry), SameFiles>();
        var first = new Dictionary<string, List<ModEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModEntry mod in mods.Where(m => m.On && m.Facts != null))
            foreach (string file in mod.Facts.GameFiles)
            {
                if (!first.TryGetValue(file, out List<ModEntry> above))
                {
                    first[file] = new List<ModEntry> { mod };
                    continue;
                }
                if (AddsOnly(mod, file))
                    continue;
                foreach (ModEntry upper in above.Where(u => !AddsOnly(u, file)))
                {
                    if (!pairs.TryGetValue((upper, mod), out SameFiles pair))
                        pairs[(upper, mod)] = pair = new SameFiles { Upper = upper, Lower = mod, Example = file };
                    pair.Count++;
                }
                above.Add(mod);
            }
        return pairs.Values.ToList();
    }

    // An ini that opens with "#!append", "#!prepend" or "#!copy" changes the file below it instead of replacing it (game's IniHandler).
    private static bool AddsOnly(ModEntry mod, string file)
    {
        if (!file.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            return File.ReadLines(Path.Combine(mod.Folder, file)).TakeWhile(l => !l.TrimStart().StartsWith("[")).Any(l => l.TrimStart().StartsWith("#!"));
        }
        catch (IOException)
        {
            return false;
        }
    }
}
