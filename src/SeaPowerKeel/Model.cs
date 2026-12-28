using System;
using System.Collections.Generic;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel;

internal enum PluginKind
{
    BepInEx,        // a plain BepInEx plugin ([BepInPlugin] on a BaseUnityPlugin) in a mod folder
    AnchorChain,    // an Anchor Chain mod ([ACPlugin] on an IAnchorChainMod)
}

internal sealed class Dependency
{
    public string Guid;
    public Version Min;
    public Version Max;     // inclusive upper bound (Anchor Chain's ranges); null = any
    public bool Hard = true;

    public bool Accepts(Version v) => (Min == null || v >= Min) && (Max == null || v <= Max);

    public string Range => Min == null && Max == null ? "" : Max == null ? $" {Min} or newer" : Min == null ? $" up to {Max}" : $" {Min} to {Max}";
}

internal sealed class PluginEntry
{
    public string Guid;
    public string Name;
    public Version Version = new(1, 0);
    public PluginKind Kind;
    public string TypeName;
    public string Dll;
    public string AssemblyName;
    public ModFolder Folder;
    public int Order;                       // folder position, then file, then type: the tie-breaker everywhere

    public readonly List<Dependency> Dependencies = new();
    public readonly List<string> LoadBefore = new();   // plugins that must start after this one (Anchor Chain "before")
    public readonly List<string> Incompatible = new();
    public readonly List<string> Processes = new();    // [BepInProcess]: empty = any
    public bool UsesAcConfig;
    public bool AcConfigRequired = true;               // [ACConfig(required)]: a config file that cannot be made keeps the mod from starting
    public bool Exported = true;                        // Anchor Chain only sees public (exported) plugin classes
    public bool StartEarly;                             // asked to start before the load screen ends (EarlyStart)
    public bool BlockingStart;                          // asked to start before the game's first frame, holding the game up (EarlyStart)
    /// <summary>The Workshop items the mod's folder names as required in its _info.ini (RequiredItems).</summary>
    public readonly List<RequiredItem> RequiredItems = new();
    /// <summary>Set when the mod is kept out because a plugin it needs is missing or too old and that plugin comes from a required item: the card offers it.</summary>
    public RequiredItem MissingItem;
    /// <summary>GUIDs of the same DLL's backup entries (a BepInEx entry next to the Anchor Chain one): a dependency on one of them
    /// counts as met by this entry. The backup entry itself is not listed (rgreat 2026-11-12: a second entry is by design).</summary>
    public readonly List<string> AlsoKnownAs = new();

    public PluginState State = PluginState.Pending;
    public string Reason = "";
    /// <summary>The copy of the same plugin that runs instead of this one, or null (Planner).</summary>
    public PluginEntry DuplicateOf;
    /// <summary>Kept out because of another mod (a dependency, a conflict): decided anew when the player switches mods off (Planner).</summary>
    public bool StoppedByPlan;
    /// <summary>Another copy's code, or its own from before, is in the game: it starts after a restart (Planner.SettleCopies).</summary>
    public bool NeedsRestart;
    public readonly List<string> Warnings = new();
    public string LoadOrderWarning;
    /// <summary>Why the mod says it does nothing for now (<see cref="Keel.StandDown"/>), or null.</summary>
    public string StandDownReason { get; private set; }
    /// <summary>Every game method/field/type the DLL uses that this build lacks, as <c>Namespace.Type::Member(args)</c> (the preflight check).</summary>
    public readonly List<string> MissingUses = new();
    /// <summary>Set when this DLL is the other map kind's build of a mod whose matching build sits in the same folder (XFlat.dll beside X.dll): its missing parts are expected.</summary>
    public string OtherMapBuildOf;
    public int LaterErrors;
    public string FirstStartupError;
    public string FirstLaterError;
    public float StartMs;
    public object Instance;

    public string Display => string.IsNullOrEmpty(Name) ? Guid : Name;

    /// <summary>This plugin in this file: two folders can ship the same one.</summary>
    public string Id => $"{Guid}\n{System.IO.Path.GetFullPath(Dll)}";

    private string sha256;
    /// <summary>The DLL's SHA-256 as lowercase hex, read once when first asked: players compare it with the release's checksum list
    /// to see that the file is the one that was published and scanned (roadmap 2026-11-26). Empty when the file cannot be read.</summary>
    public string Sha256 => sha256 ??= FileHash.Sha256(Dll);

    /// <summary>The image a compat pack made for this DLL in Keel's cache (CompatPackPass), or null: <see cref="Dll"/> and
    /// <see cref="Sha256"/> stay the original's, so the report, the crash hold and the turn-off still name the published file.</summary>
    public string PreparedDll;
    /// <summary>The author opted out of copies (<c>Keel.NoCompatPack</c>): no compat pack may replace this DLL.</summary>
    public bool NoCompatPack;
    public string PreparedBy;
    public string PreparedSha256;
    public string PreparedAudit;
    /// <summary>Validated images Keel loads right before this DLL (a compat pack's LoadFirst).</summary>
    public readonly List<string> LoadFirst = new();
    /// <summary>The SHA-256 of each <see cref="LoadFirst"/> file when Keel validated it.</summary>
    public readonly Dictionary<string, string> LoadFirstSha256 = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The file Keel loads: the copy when there is one, else the DLL itself.</summary>
    public string LoadPath => PreparedDll ?? Dll;

    /// <summary>The start went well. The mod may have said during it that it stands down.</summary>
    public void Started()
    {
        if (StandDownReason != null)
            Stop(PluginState.StandingDown, StandDownReason);
        else
            State = PluginState.Running;
    }

    /// <summary>The mod stands down (null: goes on). Errors stay the state shown; a start still running is judged by <see cref="Started"/>.</summary>
    public void SetStandDown(string reason)
    {
        if (StandDownReason != null && Reason == StandDownReason)
            Reason = "";
        StandDownReason = reason;
        if (State is PluginState.Running or PluginState.StandingDown)
            Started();
    }

    public void Stop(PluginState state, string reason)
    {
        State = state;
        Reason = reason;
        DuplicateOf = null;
        StoppedByPlan = false;
        NeedsRestart = false;
    }
}

/// <summary>A DLL the scanner did not read as a plugin source, and why (shown in the report).</summary>
internal sealed class SkippedDll
{
    public string Path;
    public ModFolder Folder;
    public string Reason;
    public bool VersionFiltered;
}
