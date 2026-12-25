using System;
using BepInEx.Configuration;
using UnityEngine.Audio;

namespace SeaPowerKeel.Audio;

/// <summary>The game's own mixer groups, each with its slider in the game's audio options.</summary>
public enum GameBus
{
    Master,
    Music,
    Voice,
    /// <summary>The game's Sfx group: units, weapons, effects. Muffled under water.</summary>
    Effects,
    /// <summary>The sea and the weather. Muffled under water.</summary>
    Environment,
    /// <summary>
    /// The game's NoLowPass group: sonar, noisemakers, whales, never muffled under water. The game sets its volume from the
    /// Environment slider.
    /// </summary>
    Sonar,
}

/// <summary>
/// How important a bus's sounds are when more sounds play than the engine can mix at once (32): the least important ones go
/// quiet first. The game's own sounds sit between <see cref="High"/> and <see cref="Normal"/>.
/// </summary>
public enum BusPriority
{
    /// <summary>Never pushed out by the game's sounds (warnings a player must hear).</summary>
    Critical,
    /// <summary>Before the game's own sounds.</summary>
    High,
    /// <summary>After the game's own sounds: a mod's sounds never push out the game's.</summary>
    Normal,
    /// <summary>Background that may go first.</summary>
    Low,
}

/// <summary>
/// A mod's own bus: its sounds play through a game group (<see cref="Parent"/>, so the game's slider and the underwater muffling
/// apply) and on top of that through this bus's own slider, which Keel keeps and shows on its Options tab.
/// </summary>
public sealed class SoundBus
{
    private readonly ConfigEntry<float> volume;

    internal SoundBus(string id, string name, GameBus parent, BusPriority priority, string owner, ConfigEntry<float> volume)
    {
        Id = id;
        Name = name;
        Parent = parent;
        Priority = priority;
        Owner = owner;
        this.volume = volume;
        volume.SettingChanged += (s, e) => VolumeChanged?.Invoke(this);
    }

    public string Id { get; }

    /// <summary>The slider's label on Keel's Options tab.</summary>
    public string Name { get; }

    public GameBus Parent { get; }

    public BusPriority Priority { get; }

    internal string Owner { get; }

    /// <summary>The bus's saved volume setting, for a mod that shows the slider on its own page too (Keel's tab has it anyway).</summary>
    public ConfigEntry<float> Setting => volume;

    internal ConfigEntry<float> Entry => volume;

    /// <summary>The player's setting for this bus, 0 to 1. A mod may set it (its own default, a reset); Keel saves it.</summary>
    public float Volume
    {
        get => volume.Value;
        set => volume.Value = Math.Max(0f, Math.Min(1f, value));
    }

    /// <summary>The game's mixer group its sounds go to (null until the game's mixer is found).</summary>
    public AudioMixerGroup Group => KeelAudio.Buses.Group(Parent);

    /// <summary>Times its volume while the speech net has a line on air (1 = no ducking, 0.3 = well under the voice).</summary>
    public float Duck
    {
        get => duck;
        set
        {
            duck = Math.Max(0f, Math.Min(1f, value));
            VolumeChanged?.Invoke(this);
        }
    }

    private float duck = 1f;

    /// <summary>Called when its volume or ducking changes.</summary>
    public event Action<SoundBus> Changed
    {
        add => VolumeChanged += value;
        remove => VolumeChanged -= value;
    }

    internal event Action<SoundBus> VolumeChanged;

    /// <summary>Unity's source priority for this bus (0 = most important, 256 = least; the game's sources use 128).</summary>
    internal static int SourcePriority(BusPriority p) => p switch
    {
        BusPriority.Critical => 16,
        BusPriority.High => 96,
        BusPriority.Low => 224,
        _ => 160,
    };

    public override string ToString() => $"{Name} ({Id}, on {Parent})";
}
