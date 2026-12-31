using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.Parts;

/// <summary>
/// A plugin as Keel's parts see it. Not PluginEntry itself: the runtime loads that type with the class the stub calls (Keel), before
/// Keel can load the contract, and a type that names a missing DLL there ends the start (BootTests).
/// </summary>
internal sealed class PluginView : IKeelPlugin
{
    internal readonly PluginEntry Entry;

    public PluginView(PluginEntry entry)
    {
        Entry = entry;
        Needs = entry.Dependencies.Select(d => new Need(d)).ToList();
    }

    public string Id => Entry.Guid;
    public IReadOnlyCollection<string> AlsoKnownAs => Entry.AlsoKnownAs;
    public string Name => Entry.Display;
    public Version Version => Entry.Version;
    public string File => Entry.Dll;
    public string Folder => Entry.Folder?.Path;
    public ulong WorkshopId => Entry.Folder?.SteamId ?? 0;
    public PluginStatus Status => (PluginStatus)Entry.State;       // the same names in the same order (KeelPartsTests)
    public string StatusText => ReportFormat.Tag(Entry.State);
    public bool IsRunning => ReportFormat.IsRunning(Entry.State);
    public bool IsProblem => ReportFormat.IsProblem(Entry.State);
    public string Reason => Entry.Reason.Length > 0 ? Entry.Reason : Entry.FirstStartupError ?? Entry.FirstLaterError ?? "";
    public IReadOnlyList<IPluginNeed> Needs { get; }
    public IReadOnlyCollection<string> LoadsBefore => Entry.LoadBefore;

    private sealed class Need : IPluginNeed
    {
        private readonly Dependency on;
        public Need(Dependency on) => this.on = on;
        public string Id => on.Guid;
        public bool Required => on.Hard;
        public Version Min => on.Min;
        public string Range => on.Range.Trim();
    }
}
