using System;
using System.Collections.Generic;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.ModsMenu;

/// <summary>Another mod a mod needs. The Workshop names it by item, a mod's code by plugin id: either one finds it.</summary>
internal sealed class Need
{
    public ulong WorkshopId;
    public string PluginId = "";
    public string Name = "";
}

/// <summary>One plugin of a mod as Keel started it (or not).</summary>
internal sealed class ModCode
{
    public string Id = "", Name = "", Version = "", File = "", Reason = "", ConfigFile = "";
    public PluginState State;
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
    public readonly List<ModCode> Code = new();
    public FolderFacts Facts;           // null until its folder was read
    public WorkshopItem Steam;          // null until Steam answered, or for a local mod

    public string Version => Code.Count > 0 ? Code[0].Version : Facts?.Version ?? "";

    public DateTime? Updated => Steam?.Updated ?? Facts?.Changed;

    public bool Provides(Need need) =>
        need.WorkshopId != 0 && need.WorkshopId == SteamId
        || need.PluginId.Length > 0 && Code.Exists(c => c.Id == need.PluginId)
        // A local copy has no Workshop id, and no plugin id while it is off.
        || SteamId == 0 && need.Name.Length > 0 && string.Equals(need.Name, Name, StringComparison.OrdinalIgnoreCase);
}
