using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// The game's mixer (Resources "audio/Master", the one every game part loads) and its groups and slider values. The game writes
/// each slider as 20 log10(v) dB into an exposed parameter on Apply; Keel reads it back from there.
/// </summary>
internal static class GameMixer
{
    private static AudioMixer mixer;
    private static readonly Dictionary<GameBus, AudioMixerGroup> groups = new();

    private static readonly (GameBus bus, string group, string volume)[] layout =
    {
        (GameBus.Master, "Master", "MasterVolume"),
        (GameBus.Music, "Music", "MusicVolume"),
        (GameBus.Voice, "Voice", "VoiceVolume"),
        (GameBus.Effects, "Sfx", "SfxVolume"),
        (GameBus.Environment, "Environment", "EnvironmentVolume"),
        (GameBus.Sonar, "NoLowPass", "SfxNoLowPassVolume"),
    };

    public static AudioMixer Mixer => mixer != null ? mixer : mixer = Resources.Load<AudioMixer>("audio/Master");

    public static AudioMixerGroup Group(GameBus bus)
    {
        if (groups.TryGetValue(bus, out AudioMixerGroup g) && g != null)
            return g;
        AudioMixer m = Mixer;
        if (m == null)
            return null;
        AudioMixerGroup[] hits = m.FindMatchingGroups(Row(bus).group);
        g = hits.Length > 0 ? hits[0] : null;
        if (g != null)
            groups[bus] = g;
        return g;
    }

    /// <summary>The game's slider for a bus, 0 to 1 and more (the game allows up to 10): 1 while the mixer is not found.</summary>
    public static float SliderValue(GameBus bus)
    {
        AudioMixer m = Mixer;
        return m != null && m.GetFloat(Row(bus).volume, out float db) ? Mathf.Pow(10f, db / 20f) : 1f;
    }

    /// <summary>The bus of one of the game's groups (Effects for a group Keel does not know or none).</summary>
    public static GameBus BusOf(AudioMixerGroup group)
    {
        if (group != null)
            foreach ((GameBus bus, string name, _) in layout)
                if (group.name == name)
                    return bus;
        return GameBus.Effects;
    }

    /// <summary>Null when the mixer and all its groups and sliders are there, else what is missing.</summary>
    public static string Missing()
    {
        if (Mixer == null)
            return "the game's mixer audio/Master is not in its resources";
        foreach ((GameBus bus, string group, string volume) in layout)
        {
            if (Group(bus) == null)
                return $"the game's mixer has no group {group}";
            if (!Mixer.GetFloat(volume, out _))
                return $"the game's mixer has no parameter {volume}";
        }
        return null;
    }

    private static (GameBus bus, string group, string volume) Row(GameBus bus) => Array.Find(layout, r => r.bus == bus);
}
