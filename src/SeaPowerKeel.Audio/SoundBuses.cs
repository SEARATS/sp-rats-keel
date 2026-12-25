using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using SeaPowerKeel.Audio.Game;
using SeaPowerKeel.Audio.Observing;
using UnityEngine.Audio;

namespace SeaPowerKeel.Audio;

/// <summary>The game's mixer groups and their sliders, and the buses mods add on top (<see cref="KeelAudio.Buses"/>).</summary>
public sealed class SoundBuses
{
    internal const string ConfigFile = "dev.sewerlabs.seapowerkeel.audio.cfg";
    private const string Section = "Buses";

    private readonly List<SoundBus> buses = new();
    private readonly Observers<SoundBuses> changes;
    private ConfigFile config;

    internal SoundBuses(Action<string> warn) => changes = new Observers<SoundBuses>(warn);

    /// <summary>Every bus mods registered, in order.</summary>
    public IReadOnlyList<SoundBus> All => buses;

    /// <summary>The game's mixer group for a bus, or null while the game's mixer is not found.</summary>
    public AudioMixerGroup Group(GameBus bus) => GameMixer.Group(bus);

    /// <summary>The game's slider for a bus as the player set it, 0 to 1 (1 while the game's options are not found).</summary>
    public float Volume(GameBus bus) => GameMixer.SliderValue(bus);

    /// <summary>
    /// Adds a bus with its own slider on Keel's Options tab, or returns the one already registered under this id (by any mod).
    /// The id is kept in Keel's settings file: give it once and keep it (<c>yourmod.alarms</c>); letters, digits, '.', '-', '_'.
    /// </summary>
    /// <summary>Keel Audio's settings file: the buses' volumes and Keel's sound extras.</summary>
    internal ConfigFile Config => config ??= new ConfigFile(Path.Combine(Paths.ConfigPath, ConfigFile), true);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public SoundBus Register(string id, string name, GameBus parent, float defaultVolume = 1f, BusPriority priority = BusPriority.Normal)
    {
        string bad = BadId(id);
        if (bad != null)
            throw new ArgumentException(bad, nameof(id));
        SoundBus known = Find(id);
        if (known != null)
            return known;
        ConfigEntry<float> entry = Config.Bind(Section, id, Math.Max(0f, Math.Min(1f, defaultVolume)),
            new ConfigDescription($"{name}: on top of the game's {parent} slider.", new AcceptableValueRange<float>(0f, 1f)));
        var bus = new SoundBus(id, string.IsNullOrWhiteSpace(name) ? id : name.Trim(), parent, priority, KeelAudio.Owner(Assembly.GetCallingAssembly()), entry);
        bus.VolumeChanged += b =>
        {
            AudioHost.Current?.BusChanged(b);
            Changed();
        };
        buses.Add(bus);
        return bus;
    }

    public SoundBus Find(string id) => buses.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Calls the handler whenever a game slider is applied or a mod bus's slider moves. Dispose to stop.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable OnChange(Action handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));
        return changes.Add(PointNames.All, _ => handler(), KeelAudio.Owner(Assembly.GetCallingAssembly()));
    }

    internal Observers<SoundBuses> Handlers => changes;

    internal void Changed() => changes.Raise("buses", this);

    internal IEnumerable<string> Describe() => changes.Describe().Select(d => "volume changes: " + d)
        .Concat(buses.Select(b => $"bus {b} by {b.Owner}, volume {b.Volume:0.00}"));

    internal static string BadId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return "A bus needs an id.";
        foreach (char c in id)
            if (!(char.IsLetterOrDigit(c) || c is '.' or '-' or '_'))
                return $"Bus id '{id}': only letters, digits, '.', '-' and '_' (it is a key in Keel's settings file).";
        return null;
    }
}
