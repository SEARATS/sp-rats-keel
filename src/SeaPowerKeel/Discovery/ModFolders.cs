using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
#if !KEEL_NO_UNITY
using UnityEngine;
#endif

namespace SeaPowerKeel.Discovery;

/// <summary>One mod folder as the game's mod list has it: a StreamingAssets sub folder or a Workshop item.</summary>
internal sealed class ModFolder
{
    public string Path;
    public string Name;           // folder name: the Workshop item id or the StreamingAssets folder
    public ulong SteamId;
    public bool Enabled;
    public int Order;             // position in the game's mod list, 0 = top

    private string[] infoLines;
    public string[] InfoLines => infoLines ??= ReadInfoLines(Path);

    private static string[] ReadInfoLines(string folder)
    {
        try
        {
            string path = System.IO.Path.Combine(folder, "_info.ini");
            return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private string title;
    public string Title => title ??= ReadTitle(Path) ?? "";
    public string Label => SteamId == 0 ? Name
        : Title.Length == 0 ? $"Workshop {SteamId}" : $"{Title} (Workshop {SteamId})";

    /// <summary>The mod's own name from its _info.ini (<c>Name=</c>, English section first), or null.</summary>
    public static string ReadTitle(string folder)
    {
        try
        {
            string ini = System.IO.Path.Combine(folder, "_info.ini");
            if (!File.Exists(ini))
                return null;
            string first = null;
            bool english = false;
            foreach (string raw in File.ReadLines(ini))
            {
                string line = raw.Trim();
                if (line.StartsWith("["))
                {
                    english = line.Equals("[Language_en]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!line.StartsWith("Name=", StringComparison.OrdinalIgnoreCase))
                    continue;
                string value = line.Substring(5).Trim();
                if (value.Length == 0)
                    continue;
                if (english)
                    return value;
                first ??= value;
            }
            return first;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>
/// The game's mod list read from disk, the way the game builds it (StreamingAssets sub folders and Workshop items, ordered
/// and switched on or off by <c>usersettings.ini</c> <c>[LoadOrder]</c>; folders not in that list are off). Used by the
/// stub, which runs before the game has listed anything, and by the loader when the game's own list does not show up.
/// Shared source: compiled into both the stub and the loader.
/// </summary>
internal static class ModFolders
{
    public const ulong SteamAppId = KeelNames.SteamAppId;

    // StreamingAssets folders that are the game's own, never mods (the game skips the same names).
    private static readonly string[] GameFolders = { "original", "user", "EntityScenes" };

    public static string WorkshopRoot =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(Paths.GameRootPath, "..", "..", "workshop", "content", SteamAppId.ToString()));

#if KEEL_NO_UNITY
    // The takeover patcher may not touch UnityEngine (see its project file): the same two folders from BepInEx's paths and the
    // company and product names Unity reads from <Data>\app.info (persistentDataPath = LocalLow\<company>\<product>).
    private static string DataFolder => System.IO.Path.Combine(Paths.GameRootPath, Paths.ProcessName + "_Data");
    private static string StreamingAssetsPath => System.IO.Path.Combine(DataFolder, "StreamingAssets");

    private static string PersistentDataPath
    {
        get
        {
            string[] info = File.ReadAllLines(System.IO.Path.Combine(DataFolder, "app.info"));
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return System.IO.Path.Combine(profile, "AppData", "LocalLow", info[0].Trim(), info[1].Trim());
        }
    }
#else
    private static string StreamingAssetsPath => Application.streamingAssetsPath;
    private static string PersistentDataPath => Application.persistentDataPath;
#endif

    public static string UserSettings => System.IO.Path.Combine(PersistentDataPath, "usersettings.ini");

    public static List<ModFolder> FromDisk()
    {
        var found = new List<ModFolder>();
        try
        {
            foreach (string dir in Directory.GetDirectories(StreamingAssetsPath))
            {
                string name = System.IO.Path.GetFileName(dir);
                if (!GameFolders.Any(g => name.EndsWith(g, StringComparison.Ordinal)))
                    found.Add(new ModFolder { Path = dir, Name = name });
            }
        }
        catch (Exception)
        {
            // no StreamingAssets: nothing local
        }
        try
        {
            if (Directory.Exists(WorkshopRoot))
            {
                foreach (string dir in Directory.GetDirectories(WorkshopRoot))
                {
                    string name = System.IO.Path.GetFileName(dir);
                    if (ulong.TryParse(name, out ulong id))
                        found.Add(new ModFolder { Path = dir, Name = name, SteamId = id });
                }
            }
        }
        catch (Exception)
        {
            // no Workshop folder: nothing subscribed
        }

        var ordered = new List<ModFolder>();
        foreach ((string dirName, bool on, ulong id) in ReadLoadOrder())
        {
            ModFolder match = (id != 0 ? found.FirstOrDefault(f => f.SteamId == id) : null)
                              ?? found.FirstOrDefault(f => f.Name == dirName);
            if (match == null)
                continue;
            match.Enabled = on;
            ordered.Add(match);
            found.Remove(match);
        }
        ordered.AddRange(found);          // not in the game's list yet: off, like the game treats them
        for (int i = 0; i < ordered.Count; i++)
            ordered[i].Order = i;
        return ordered;
    }

    /// <summary><c>[LoadOrder]</c> of usersettings.ini: <c>ModNDirectory=folder,enabled,steamId</c>.</summary>
    internal static IList<(string Dir, bool On, ulong Id)> ReadLoadOrder()
    {
        try
        {
            return ParseLoadOrder(File.ReadAllLines(UserSettings));
        }
        catch (Exception)
        {
            return Array.Empty<(string, bool, ulong)>();
        }
    }

    /// <summary>
    /// The game's mod list as the game itself reads it (FileManager): <c>NumberOfModFiles</c> first, then exactly
    /// <c>Mod1Directory</c> to <c>ModNDirectory</c>. Lines past that count are left over from a longer list, and the game
    /// never reads them, so Keel must not either; without the count the game reads no list at all.
    /// </summary>
    /// <param name="lines">The lines of the file.</param>
    /// <param name="section">The section to read: the mod list, or one of the player's profiles, which have the same keys.</param>
    /// <param name="how">How the section's name is compared.</param>
    internal static List<(string Dir, bool On, ulong Id)> ParseLoadOrder(IEnumerable<string> lines, string section = "[LoadOrder]",
        StringComparison how = StringComparison.OrdinalIgnoreCase)
    {
        var values = new Dictionary<string, string>();
        bool inSection = false;
        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.StartsWith("["))
            {
                inSection = line.Equals(section, how);
                continue;
            }
            int eq = line.IndexOf('=');
            if (inSection && eq > 0)
                values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1);
        }

        var list = new List<(string, bool, ulong)>();
        if (!values.TryGetValue("NumberOfModFiles", out string countText) || !int.TryParse(countText.Trim(), out int count))
            return list;
        for (int n = 1; n <= count; n++)
        {
            if (!values.TryGetValue($"Mod{n}Directory", out string value))
                continue;
            string[] parts = value.Split(',');
            string dirName = parts[0].Trim();
            bool on = true;
            if (parts.Length > 1)
                bool.TryParse(parts[1].Trim(), out on);
            ulong id = 0;
            if (parts.Length > 2)
                ulong.TryParse(parts[2].Trim(), out id);
            if (dirName.Length > 0 || id != 0)
                list.Add((dirName, on, id));
        }
        return list;
    }

    /// <summary>Do the two paths name the same folder (full paths, any case, with or without a closing slash)?</summary>
    public static bool SamePath(string a, string b) =>
        a != null && b != null && string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase);

    private static string Full(string path) => System.IO.Path.GetFullPath(path).TrimEnd('\\', '/');

    /// <summary>A file in the mod folder or one level below (some mods keep their DLL in a sub folder).</summary>
    public static IEnumerable<string> FindFile(string folder, string fileName)
    {
        string top = System.IO.Path.Combine(folder, fileName);
        if (File.Exists(top))
            yield return top;
        string[] subs;
        try
        {
            subs = Directory.GetDirectories(folder);
        }
        catch (Exception)
        {
            yield break;
        }
        foreach (string sub in subs)
        {
            string inSub = System.IO.Path.Combine(sub, fileName);
            if (File.Exists(inSub))
                yield return inSub;
        }
    }
}
