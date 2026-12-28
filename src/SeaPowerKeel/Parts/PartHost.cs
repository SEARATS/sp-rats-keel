using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.Parts;

/// <summary>Keel's side of the contract. The parts see nothing else of Keel.</summary>
internal sealed class PartHost : IKeelHost, IKeelLog, IGameState, IKeelSettings, IKeelMods
{
    private static readonly PluginId Owner = new(Keel.Guid);

    private readonly ConfigFile config;

    public PartHost(ConfigFile config) => this.config = config;

    public Version Contract => KeelParts.ContractVersion;
    public IKeelLog Log => this;
    public IGameState Game => this;
    public IKeelSettings Settings => this;
    public IKeelMods Mods => this;

    public void AddReport(Func<string> section) => KeelParts.AddReport(section);
    public void AddOptions(Action<IOptionsRows> rows) => KeelParts.AddOptions(rows);
    public void EveryFrame(Action update) => KeelParts.AddUpdate(update);
    public IDisposable Activity(string what) => Keel.TrackActivity(new ActivityContext(Owner, ActivityKind.Other, what));

    void IKeelLog.Info(string text) => Keel.Log.LogInfo(text);
    void IKeelLog.Warn(string text) => Keel.Log.LogWarning(text);
    void IKeelLog.Error(string text) => Keel.Log.LogError(text);

    bool IGameState.InMission => GameState.InMission();
    bool IGameState.MenuUp => GameState.MenuUp();

    IReadOnlyList<string> IKeelMods.SwitchedOnFolders() => ModFolders.FromDisk().Where(m => m.Enabled).Select(m => m.Path).ToList();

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
