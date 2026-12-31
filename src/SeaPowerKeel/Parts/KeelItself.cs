using System;
using System.Collections.Generic;
using System.IO;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.Parts;

/// <summary>Keel as one of the plugins, for a part that lists the mods: Keel does not start itself, so it is in no list of its own.</summary>
internal sealed class KeelItself : IKeelPlugin
{
    public string Id => Keel.Guid;
    public IReadOnlyCollection<string> AlsoKnownAs => Array.Empty<string>();
    public string Name => Keel.Name;
    public Version Version { get; } = Version.Parse(Keel.Version);
    public string File => typeof(Keel).Assembly.Location;
    public string Folder => Path.GetDirectoryName(File);
    public ulong WorkshopId => KeelNames.KeelWorkshopId;
    public PluginStatus Status => PluginStatus.Running;
    public string StatusText => ReportFormat.Tag(PluginState.Running);
    public bool IsRunning => true;
    public bool IsProblem => false;
    public string Reason => "";
    public IReadOnlyList<IPluginNeed> Needs => Array.Empty<IPluginNeed>();
    public IReadOnlyCollection<string> LoadsBefore => Array.Empty<string>();
}
