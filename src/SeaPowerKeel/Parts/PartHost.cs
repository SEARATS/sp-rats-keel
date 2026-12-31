using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.UI;

namespace SeaPowerKeel.Parts;

/// <summary>Keel's side of the contract. The parts see nothing else of Keel.</summary>
internal sealed class PartHost : IKeelHost, IKeelLog, IGameState, IKeelSettings
{
    private static readonly PluginId Owner = new(Keel.Guid);

    private readonly ConfigFile config;

    private List<Action> pending = new();
    private bool running;

    internal PartHost(ConfigFile config, Func<IEnumerable<string>, ProfileStart> startChoice)
    {
        this.config = config;
        Mods = new PartMods(Register);
        Profiles = new PartProfiles(startChoice);
    }

    // A part can keep its host. Publish its callbacks only on success, and ignore later additions from a failed start.
    internal static void Start(IKeelPart part, ConfigFile config, Func<IEnumerable<string>, ProfileStart> startChoice)
    {
        var host = new PartHost(config, startChoice);
        try
        {
            part.Start(host);
            foreach (Action register in host.pending)
                register();
            host.running = true;
        }
        finally
        {
            host.pending = null;
        }
    }

    private void Register(Action add)
    {
        if (running)
            add();
        else
            pending?.Add(add);
    }

    public Version Contract => KeelParts.ContractVersion;
    public IKeelLog Log => this;
    public IGameState Game => this;
    public IKeelSettings Settings => this;
    public IKeelMods Mods { get; }
    public IModProfiles Profiles { get; }
    public IWorkshop Workshop { get; } = new PartWorkshop();

    public void AddReport(Func<string> section) => Register(() => KeelParts.AddReport(section));
    public void AddOptions(Action<IOptionsRows> rows) => AddOptions(null, rows);
    public void AddOptions(string heading, Action<IOptionsRows> rows) => Register(() => KeelParts.AddOptions(heading, rows));
    public void EveryFrame(Action update) => Register(() => KeelParts.AddUpdate(update));
    public IDisposable Activity(string what) => Keel.TrackActivity(new ActivityContext(Owner, ActivityKind.Other, what));
    public IReadOnlyList<INoteLine> ReadNotes(IEnumerable<string> lines) => NoteReader.Read(lines);
    public string CleanNote(string line) => NoteReader.Clean(line);

    void IKeelLog.Info(string text) => Keel.Log.LogInfo(text);
    void IKeelLog.Warn(string text) => Keel.Log.LogWarning(text);
    void IKeelLog.Error(string text) => Keel.Log.LogError(text);

    bool IGameState.InMission => GameState.InMission();
    bool IGameState.MenuUp => GameState.MenuUp();
    void IGameState.OpenModsMenu() => GameState.OpenModsMenu();

    IKeelSetting<bool> IKeelSettings.Switch(string section, string key, bool standard, string description) => Bind(section, key, standard, description);
    IKeelSetting<float> IKeelSettings.Number(string section, string key, float standard, string description) => Bind(section, key, standard, description);
    IKeelSetting<string> IKeelSettings.Text(string section, string key, string standard, string description) => Bind(section, key, standard, description);

    private Setting<T> Bind<T>(string section, string key, T standard, string description) => new(config.Bind(section, key, standard, description));

    private sealed class Setting<T> : IKeelSetting<T>
    {
        private readonly ConfigEntry<T> entry;
        public Setting(ConfigEntry<T> entry) => this.entry = entry;
        public T Value { get => entry.Value; set => entry.Value = value; }
    }
}

/// <summary>The mods, for the parts.</summary>
internal sealed class PartMods : IKeelMods
{
    private readonly ConditionalWeakTable<PluginEntry, PluginView> views = new();
    private readonly Action<Action> register;

    public PartMods(Action<Action> register) => this.register = register;

    public IReadOnlyList<IKeelPlugin> Plugins => SeaPowerKeel.Keel.Plugins.ConvertAll(p => views.GetValue(p, e => new PluginView(e)));
    public IKeelPlugin Keel { get; } = new KeelItself();

    public IReadOnlyList<string> SwitchedOnFolders() => ModFolders.FromDisk().Where(m => m.Enabled).Select(m => m.Path).ToList();
    public IReadOnlyList<IRequiredItem> RequiredItems(string folder) =>
        Discovery.RequiredItems.OfFolder(folder).Select(i => new Required { WorkshopId = i.WorkshopId, PluginId = i.PluginId, Name = i.Name }).ToList();
    public bool IsOtherLoader(ulong workshopId) => KeelNames.OtherLoaders.Contains(workshopId);
    public bool SameFolder(string a, string b) => ModFolders.SamePath(a, b);
    public IEnumerable<string> FindFile(string folder, string fileName) => ModFolders.FindFile(folder, fileName);
    public void OfferSort(Func<bool> ready, Action open) => register(() => KeelParts.Sort = (ready, open));

    private sealed class Required : IRequiredItem
    {
        public ulong WorkshopId { get; set; }
        public string PluginId { get; set; }
        public string Name { get; set; }
    }
}
