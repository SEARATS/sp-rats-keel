using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SeaPowerKeel.Checks;
using UnityEngine;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// Keeps the game's mod list whole (the rules are in <see cref="ModListGuard"/>): after every save it puts the Workshop mods back that
/// Steam had not handed the game, and it keeps a copy of the last whole list next to usersettings.ini, for the day the list was
/// emptied while Keel did not run. Nothing here throws into the game.
/// </summary>
internal static class ModListKeeper
{
    private const string Settings = "usersettings.ini";

    private static List<(string Dir, bool On, ulong Id)> copy, beforeSave;
    private static bool installed, disableAll;

    // The list looked lost at Keel's start: the copy is the only whole one, so it stays untouched until the player has answered.
    private static bool holdCopy;

    private static string CopyFile => Path.Combine(Path.GetDirectoryName(ModFolders.UserSettings) ?? "", KeelNames.ModListCopyFile);

    /// <summary>Hooks the game's save and looks at the list before the game does. Null when done, else why not.</summary>
    public static string Install()
    {
        try
        {
            MethodInfo save = AccessTools.Method(AccessTools.TypeByName("SeaPower.FileManager"), "SaveDirectories");
            if (save == null || Reopen == null)
                return "the game's save of the mod list is not in this build";
            const BindingFlags own = BindingFlags.NonPublic | BindingFlags.Static;
            new Harmony("dev.sewerlabs.seapowerkeel.modlist").Patch(save,
                prefix: new HarmonyMethod(typeof(ModListKeeper).GetMethod(nameof(BeforeSave), own)),
                postfix: new HarmonyMethod(typeof(ModListKeeper).GetMethod(nameof(AfterSave), own)));
            installed = true;
            copy = Read(CopyFile);
            holdCopy = copy != null && ModListGuard.LooksLost(copy, Read(ModFolders.UserSettings) ?? new());
            return null;
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    private static void BeforeSave()
    {
        beforeSave = Read(ModFolders.UserSettings);
        disableAll = InDisableAll();
    }

    // The game's question after a start that did not finish, answered with "Disable All Mods": it unticks what it lists and saves, from
    // inside that question. Told from the caller, because the written list looks the same as one unticked by hand.
    private static bool InDisableAll() =>
        (new StackTrace(false).GetFrames() ?? Array.Empty<StackFrame>()).Any(f => f.GetMethod()?.Name.Contains("<CheckSafeMode>") == true);

    private static void AfterSave()
    {
        try
        {
            List<(string Dir, bool On, ulong Id)> written = Read(ModFolders.UserSettings);
            if (written == null || beforeSave == null)
                return;
            List<(string Dir, bool On, ulong Id)> merged = ModListGuard.Merge(beforeSave, written, Gone, disableAll);
            int kept = merged.Count - written.Count;
            if (kept > 0)
            {
                Write(merged);
                Keel.Log.LogInfo($"Mod list: the game saved {written.Count} mod(s); Keel kept {kept} more that the game did not list.");
            }
            if (!holdCopy)
                SaveCopy(merged);
        }
        catch (Exception ex)
        {
            Keel.Log.LogWarning($"Mod list: Keel could not check what the game saved: {Reflected.Unwrap(ex).Message}");
        }
    }

    /// <summary>
    /// The copy, when most of it is off or missing in the list the game has now, although no save in a game with Keel did that. Null
    /// when the list is whole; then the copy is brought up to date.
    /// </summary>
    public static (int WereOn, int Lost)? LostList()
    {
        List<(string Dir, bool On, ulong Id)> now = installed ? Read(ModFolders.UserSettings) : null;
        if (now == null)
            return null;
        if (holdCopy)
        {
            // Steam answers by now: what the player unsubscribed is no loss.
            copy = copy.Where(c => !Gone(c)).ToList();
            if (ModListGuard.LooksLost(copy, now))
                return (copy.Count(c => c.On), ModListGuard.Lost(copy, now));
        }
        KeepThisList();
        return null;
    }

    /// <summary>Items that arrived in this game, on in the list for the next start. Null when done, else why not.</summary>
    public static string SwitchOn(IList<ulong> items)
    {
        try
        {
            List<(string Dir, bool On, ulong Id)> list = ModListGuard.WithItemsOn(Read(ModFolders.UserSettings) ?? new(), items);
            Write(list);
            if (!holdCopy)
                SaveCopy(list);
            return null;
        }
        catch (Exception ex)
        {
            return Reflected.Unwrap(ex).Message;
        }
    }

    /// <summary>The list as it is now is the right one.</summary>
    public static void KeepThisList()
    {
        holdCopy = false;
        SaveCopy(Read(ModFolders.UserSettings) ?? new());
    }

    /// <summary>Puts the copy back as the game's mod list; it counts from the next start. Null when done, else why not.</summary>
    public static string Restore()
    {
        try
        {
            List<(string Dir, bool On, ulong Id)> restored = ModListGuard.Restored(copy, Read(ModFolders.UserSettings) ?? new());
            Write(restored);
            holdCopy = false;
            SaveCopy(restored);
            return null;
        }
        catch (Exception ex)
        {
            return Reflected.Unwrap(ex).Message;
        }
    }

    /// <summary>
    /// The Workshop mods that are on in the saved list but that the game does not list in this start, and how many should be there.
    /// Null when the guard is off or the game has no list to compare with.
    /// </summary>
    public static (List<ModFolder> Missing, int On)? MissingNow()
    {
        HashSet<ulong> listed = installed ? GameState.ListedWorkshopItems() : null;
        List<(string Dir, bool On, ulong Id)> saved = listed == null ? null : Read(ModFolders.UserSettings);
        if (saved == null)
            return null;
        List<ulong> wanted = saved.Where(m => m.On && m.Id != 0 && !SteamItems.Unsubscribed(m.Id) && !SteamItems.SwitchedOffInSteam(m.Id))
                                  .Select(m => m.Id).ToList();
        return (wanted.Where(id => !listed.Contains(id)).Select(WorkshopFolder).ToList(), wanted.Count);
    }

    private static ModFolder WorkshopFolder(ulong id) =>
        new() { Path = Path.Combine(ModFolders.WorkshopRoot, id.ToString()), Name = id.ToString(), SteamId = id, Enabled = true };

    // Really gone, not only out of Steam's sight for now: a deleted local folder, or an item that is unsubscribed and off the disk.
    private static bool Gone((string Dir, bool On, ulong Id) mod) => mod.Id == 0
        ? !Directory.Exists(Path.Combine(Application.streamingAssetsPath, mod.Dir))
        : SteamItems.Unsubscribed(mod.Id) && !Directory.Exists(WorkshopFolder(mod.Id).Path);

    private static List<(string Dir, bool On, ulong Id)> Read(string file)
    {
        try { return File.Exists(file) ? ModFolders.ParseLoadOrder(File.ReadAllLines(file)) : null; }
        catch (Exception) { return null; }
    }

    // The game keeps one copy of the file in memory for all its settings, and the next saved option writes that copy's list over the
    // file: after a change the game has to read the file again, or the change is lost.
    internal static void Write(List<(string Dir, bool On, ulong Id)> mods)
    {
        File.WriteAllText(ModFolders.UserSettings, ModListGuard.WithList(File.ReadAllText(ModFolders.UserSettings), mods));
        OpenSettings();
    }

    /// <summary>The game's own handler of usersettings.ini, freshly read from the file.</summary>
    internal static object OpenSettings() => Reopen.Invoke(null, new object[] { "", Settings, true, false });

    private static MethodInfo Reopen => AccessTools.Method(AccessTools.TypeByName("SeaPower.Utils"), "openPersistentIniFile",
        new[] { typeof(string), typeof(string), typeof(bool), typeof(bool) });

    private static void SaveCopy(List<(string Dir, bool On, ulong Id)> mods)
    {
        // An empty list is never worth keeping over a real one.
        if (mods.Count == 0)
            return;
        copy = mods;
        try
        {
            string text = ModListGuard.WithList("; Keel's copy of your mod list, to put it back if the game loses it.", mods);
            if (!File.Exists(CopyFile) || File.ReadAllText(CopyFile) != text)
                File.WriteAllText(CopyFile, text);
        }
        catch (Exception ex)
        {
            Keel.Log.LogWarning($"Mod list: Keel could not write its copy: {ex.Message}");
        }
    }
}
