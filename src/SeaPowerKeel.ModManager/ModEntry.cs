using System;
using System.Collections.Generic;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

/// <summary>Another mod a mod needs. The Workshop names it by item, a mod's code by plugin id: either one finds it.</summary>
internal sealed class Need
{
    public ulong WorkshopId;
    public string PluginId = "";
    public string Name = "";
    /// <summary>The version its code asks for: at least this one, and in words ("1.1.0 or newer"). Null when any will do.</summary>
    public Version Min;
    public string Range = "";
}

/// <summary>One plugin of a mod as Keel started it (or not).</summary>
internal sealed class ModCode
{
    public string Id = "", Name = "", Version = "", File = "", StatusText = "", Reason = "", ConfigFile = "";
    public PluginStatus Status;
    public bool IsRunning, IsProblem;
}

/// <summary>A mod as Keel's Mods menu shows it: one entry of the game's list with what Keel knows about it.</summary>
internal sealed class ModEntry
{
    public object Item;                 // the game's own entry
    public string Folder = "";
    public ulong SteamId;               // 0 = a local mod
    public string Name = "", Description = "";
    public bool On;
    public bool OtherGameVersion;       // its _info.ini names other game versions than this one
    public readonly List<Need> Needs = new();
    /// <summary>Plugin ids that belong above it in the list when they are there: its code's dependencies, optional ones too, and mods that asked to load before it.</summary>
    public readonly HashSet<string> LoadsAfter = new();
    public readonly List<ModCode> Code = new();
    public FolderFacts Facts;           // null until its folder was read
    public WorkshopItem Steam;          // null until Steam answered, or for a local mod

    public string Version => Code.Count > 0 ? Code[0].Version : Facts?.Version ?? "";

    public DateTime? Updated => Steam?.Updated ?? Facts?.Changed;

    /// <summary>It is what is needed, but in an older version than the one asked for.</summary>
    public bool TooOldFor(Need need) => VersionOf(need) is { } here && need.Min != null && here < need.Min;

    /// <summary>The version of the needed plugin in this mod, null while its code is not known.</summary>
    public Version VersionOf(Need need) => System.Version.TryParse(Code.Find(c => c.Id == need.PluginId)?.Version, out Version v) ? v : null;

    public bool Provides(Need need) =>
        need.WorkshopId != 0 && need.WorkshopId == SteamId
        || need.PluginId.Length > 0 && Code.Exists(c => c.Id == need.PluginId)
        // A local copy has no Workshop id, and no plugin id while it is off.
        || SteamId == 0 && need.Name.Length > 0 && string.Equals(need.Name, Name, StringComparison.OrdinalIgnoreCase);
}
