using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel;

/// <summary>
/// What Keel needs to know about the running game, read by name so that one Keel DLL works on every game build: which
/// map the game has, its own mod list, and whether start-up has finished.
/// </summary>
internal static class GameState
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>The game build Keel runs on: the 3D globe map, the game's current main version. No other build is supported.</summary>
    public static string BuildName => "3D globe map";

    // Steam records the player's selection in UserConfig. MountedConfig can still describe the previous build.
    internal static string SteamBranchLabel(string gameRoot)
    {
        const string undetected = "Steam game branch version selection not detected";
        try
        {
            string manifest = Path.Combine(gameRoot, "..", "..", $"appmanifest_{KeelNames.SteamAppId}.acf");
            const string betaKey = @"""UserConfig""\s*\{[^{}]*?""BetaKey""\s*""(?<branch>[^""\r\n]*)""[^{}]*\}";
            string branch = Regex.Match(File.ReadAllText(manifest), betaKey, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                .Groups["branch"].Value.Trim();
            return branch.ToLowerInvariant() switch
            {
                "public" => "Default Public Version",
                "stable" => "Public Beta",
                "" => undetected,
                _ => branch
            };
        }
        catch (Exception)
        {
            return undetected;
        }
    }

    private static Type T(string name) => Type.GetType(name + ", Seapower-Scripts");

    // The game's singletons (FileManager, LoadScreen, the menu view model ...) are looked up by type. A search walks every
    // Unity object, costs a frame hitch, and is the call on top of the stack when a crash in the game's object list hits
    // (reports 21-150, issues keel-findobject-blame and keel-menu-stutter). So: a found object is kept until Unity destroys
    // it, and a type that is not there is searched again at most once per second.
    private static readonly Dictionary<Type, UnityEngine.Object> found = new();
    private static readonly Dictionary<Type, float> missedAt = new();

    internal static UnityEngine.Object Find(Type type)
    {
        if (type == null)
            return null;
        if (found.TryGetValue(type, out UnityEngine.Object kept) && kept != null)   // Unity's != : false once destroyed
            return kept;
        float now = Time.unscaledTime;
        if (missedAt.TryGetValue(type, out float at) && now - at < 1f && now >= at)
            return null;
        try
        {
#pragma warning disable CS0618 // FindObjectOfType: the one both game builds' Unity versions have
            UnityEngine.Object hit = UnityEngine.Object.FindObjectOfType(type);
#pragma warning restore CS0618
            if (hit != null)
            {
                found[type] = hit;
                missedAt.Remove(type);
            }
            else
            {
                found.Remove(type);
                missedAt[type] = now;
            }
            return hit;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The game's own mod list once it has made one (the private <c>directories</c> field of <c>FileManager</c> on both
    /// builds; reading the <c>Directories</c> property would make the game build it early). Null while there is none.
    /// </summary>
    public static List<ModFolder> GameModList()
    {
        if (GameEntries() is not { } dirs)
            return null;
        var list = new List<ModFolder>();
        string streaming = Path.GetFullPath(Application.streamingAssetsPath).TrimEnd('\\', '/');
        foreach (object d in dirs)
        {
            ModFolder folder = d == null ? null : ModOf(d, streaming);
            if (folder == null)
                continue;
            folder.Order = list.Count;
            list.Add(folder);
        }
        return list.Count > 0 ? list : null;
    }

    /// <summary>The Workshop items the game lists in this start (none is an answer too); null while it has made no list.</summary>
    public static HashSet<ulong> ListedWorkshopItems() =>
        GameEntries() == null ? null : new HashSet<ulong>((GameModList() ?? new()).Where(f => f.SteamId != 0).Select(f => f.SteamId));

    private static IEnumerable GameEntries()
    {
        UnityEngine.Object fileManager = Find(T("SeaPower.FileManager"));
        return fileManager == null ? null : fileManager.GetType().GetField("directories", Any)?.GetValue(fileManager) as IEnumerable;
    }

    // One entry of the game's list as a mod folder; null for the game's own folders.
    private static ModFolder ModOf(object d, string streaming)
    {
        Type t = d.GetType();
        if (t.GetProperty("DirectoryInfo", Any)?.GetValue(d) is not DirectoryInfo info)
            return null;
        // The game lists its base data, the user layer and runtime mounts (missions, overlays) too: no mods.
        string kind = t.GetProperty("Kind", Any)?.GetValue(d)?.ToString();
        if ((kind != null && kind != "Mod") || IsGameOwn(info, streaming))
            return null;
        object id = t.GetField("steamId", Any)?.GetValue(d);
        ulong steamId = id?.GetType().GetField("m_PublishedFileId", Any)?.GetValue(id) is ulong u ? u : 0;
        bool on = t.GetProperty("IsChecked", Any)?.GetValue(d) is bool b && b;
        return new ModFolder { Path = info.FullName, Name = info.Name, SteamId = steamId, Enabled = on };
    }

    private static bool IsGameOwn(DirectoryInfo info, string streaming) =>
        string.Equals(info.FullName.TrimEnd('\\', '/'), streaming, StringComparison.OrdinalIgnoreCase) || info.Name == "original" || info.Name == "user";

    /// <summary>
    /// Start-up done: the unit data is loaded and the start-up load screen says "Done". Mods started in the middle of it
    /// can keep the unit data from loading on the globe build. True when the game has none of these types.
    /// </summary>
    public static bool StartupDone()
    {
        try
        {
            Type unitsType = T("SeaPower.UnitMetadataProvider");
            Type screenType = T("SeaPower.LoadScreen");
            if (unitsType == null || screenType == null)
                return true;
            UnityEngine.Object units = Find(unitsType);
            UnityEngine.Object screen = Find(screenType);
            if (units == null || screen == null)
                return false;
            object data = unitsType.GetProperty("UnitData", Any)?.GetValue(units) ?? unitsType.GetField("UnitData", Any)?.GetValue(units);
            object text = screenType.GetProperty("LoadText", Any)?.GetValue(screen) ?? screenType.GetField("LoadText", Any)?.GetValue(screen);
            return data != null && text as string == "Done";
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>
    /// The last start did not finish: the game asks in this one whether to disable all mods (<c>FileManager.CheckSafeMode</c>). It goes by
    /// this file, which it writes anew in its first scene, so only Keel's first step still sees what the last start left.
    /// </summary>
    public static bool LastStartUnfinished() => File.Exists(Path.Combine(Application.persistentDataPath, "launch_incomplete.marker"));

    /// <summary>The load screen shows a box (a question to the player, the progress of a Workshop update): the game goes on only after it.</summary>
    public static bool LoadScreenHasBox() => LoadScreenBoxes() is { Count: > 0 };

    /// <summary>One of those boxes waits for the player. The progress of a Workshop update does not: the game is at work behind it.</summary>
    public static bool LoadScreenAsks() => LoadScreenBoxes()?.Cast<object>().Any(b => b?.GetType().Name == "MessageBoxViewModel") == true;

    // Read from the field, because the property would look for the boxes' place on a load screen that has none yet.
    private static ICollection LoadScreenBoxes()
    {
        try
        {
            object screen = Find(T("SeaPower.LoadScreen"));
            object host = screen?.GetType().GetField("windowHost", Any)?.GetValue(screen);
            return host?.GetType().GetProperty("Windows")?.GetValue(host) as ICollection;
        }
        catch (Exception) { return null; }
    }

    private static System.Reflection.FieldInfo playerTaskforce;
    /// <summary>A mission is running: the player's taskforce exists (<c>Globals._playerTaskforce</c>).</summary>
    public static bool InMission()
    {
        try
        {
            playerTaskforce ??= T("SeaPower.Globals")?.GetField("_playerTaskforce", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            return playerTaskforce != null && playerTaskforce.GetValue(null) != null;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// True while the main menu shows a page other than its top one (Scenarios, Options, Campaign ...): the game keeps one
    /// <c>MenuSystemViewModel</c> whose <c>CurrentWindow</c> is the page. False on the top page, on a blank page and when unknown.
    /// </summary>
    public static bool OnMenuSubPage()
    {
        try
        {
            object menu = Find(T("SeapowerUI.ViewModels.MenuSystemViewModel"));
            object page = menu?.GetType().GetProperty("CurrentWindow", Any)?.GetValue(menu);
            string name = page?.GetType().Name;
            return name != null && name != "MainMenuView" && name != "BlankMenuView";
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// A campaign screen (intro, newspaper, campaign map: scene "linear-campaign") or a mission scene is loaded: the main menu's cards
    /// do not belong there (test 2026-11-18: the Keel card covered the campaign map's mission strip). The game's menu view model can
    /// outlive the main menu, so it cannot tell this on its own.
    /// </summary>
    public static bool InCampaignOrMission()
    {
        try
        {
            return UnityEngine.SceneManagement.SceneManager.GetSceneByName("linear-campaign").isLoaded
                || UnityEngine.SceneManagement.SceneManager.GetSceneByName("mission").isLoaded;
        }
        catch (Exception) { return false; }
    }

    /// <summary>True once the game's menu system exists, so its UI (Noesis) is up.</summary>
    public static bool MenuUp()
    {
        try { return Find(T("SeapowerUI.ViewModels.MenuSystemViewModel")) != null; }
        catch (Exception) { return false; }
    }

    /// <summary>Opens the Mods menu as its button on the main menu does.</summary>
    public static void OpenModsMenu()
    {
        object menu = Find(T("SeapowerUI.ViewModels.MenuSystemViewModel")) ?? throw new InvalidOperationException("the main menu is not there");
        Type page = T("SeapowerUI.ModMenuView") ?? throw new MissingMemberException("SeapowerUI.ModMenuView");
        PropertyInfo window = menu.GetType().GetProperty("CurrentWindow", Any) ?? throw new MissingMemberException("CurrentWindow");
        window.SetValue(menu, Activator.CreateInstance(page));
    }

    /// <summary>The game's <c>SeaPower.IniHandler</c> type (null if this build has none under that name).</summary>
    public static Type IniHandlerType => T("SeaPower.IniHandler");

    /// <summary>
    /// The game's StreamingAssets folder as the game itself has it (<c>Globals._streamingAssetsPath</c>, which Anchor Chain
    /// builds its <c>ACConfigs</c> folder on), else Unity's path.
    /// </summary>
    public static string StreamingAssets(out string how)
    {
        try
        {
            object path = T("SeaPower.Globals")?.GetField("_streamingAssetsPath", Any)?.GetValue(null);
            if (path is DirectoryInfo info)
            {
                how = "Globals._streamingAssetsPath";
                return info.FullName;
            }
        }
        catch (Exception)
        {
            // fall through
        }
        how = "Application.streamingAssetsPath (Globals._streamingAssetsPath not found)";
        return Path.GetFullPath(Application.streamingAssetsPath);
    }

    /// <summary>
    /// Anchor Chain's loader is in the game (its preloader found and started it): an assembly named AnchorChain that
    /// <paramref name="ours"/> does not claim. Keel's own load of Anchor Chain's DLL as a library does not count.
    /// </summary>
    public static bool AnchorChainRunning(Func<Assembly, bool> ours) => OtherLoader(ours) != null;

    private static bool AlpineActive()
    {
        try
        {
            return BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(KeelNames.AlpineGuid);
        }
        catch (TypeInitializationException)
        {
            return false;   // outside the game (the offline checks): BepInEx has not started
        }
    }

    /// <summary>
    /// The loader other than Keel that is starting mods in this game, or null. Alpine's Mod Loader sits where Anchor Chain's preloader
    /// does (BepInEx\plugins\AnchorChain.Preloader.dll) and registers as a BepInEx plugin with its own id, so it is asked for first.
    /// </summary>
    public static string OtherLoader(Func<Assembly, bool> ours)
    {
        if (AlpineActive())
            return "Alpine's Mod Loader";
        return AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "AnchorChain" && (ours == null || !ours(a))) ? "Anchor Chain" : null;
    }
}
