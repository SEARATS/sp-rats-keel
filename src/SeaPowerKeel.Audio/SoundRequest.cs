using UnityEngine;
using UnityEngine.Audio;

namespace SeaPowerKeel.Audio;

/// <summary>What <see cref="KeelAudio.Play"/> should play, and how. Only <see cref="Clip"/> (or <see cref="Resource"/>) is needed.</summary>
public sealed class SoundRequest
{
    public AudioClip Clip;

    /// <summary>Instead of a clip: any Unity audio resource, such as an Audio Random Container.</summary>
    public AudioResource Resource;

    /// <summary>The game group it plays through, when no <see cref="ModBus"/> is given.</summary>
    public GameBus Bus = GameBus.Effects;

    /// <summary>A mod's own bus: its game group, its slider and its priority apply.</summary>
    public SoundBus ModBus;

    public float Volume = 1f;

    public float Pitch = 1f;

    public bool Loop;

    /// <summary>A place in the world; with neither this nor <see cref="Follow"/> it plays without a place (2D).</summary>
    public Vector3? Position;

    /// <summary>A transform to stay on (a unit). When it goes away the sound stays where it was last.</summary>
    public Transform Follow;

    /// <summary>Up to here the sound is at full volume (metres).</summary>
    public float MinDistance = 10f;

    /// <summary>From here on it does not get quieter (metres).</summary>
    public float MaxDistance = 2000f;

    /// <summary>
    /// Arrive late by the distance to the listener, as sound in air does (343 m/s): a far gun is seen first, heard after. Only
    /// with a place.
    /// </summary>
    public bool SpeedOfSound;

    /// <summary>Plays on while the game is paused (a radio call, a menu sound) instead of pausing with it.</summary>
    public bool ThroughPause;

    /// <summary>Left (-1) to right (1), for a sound without a place.</summary>
    public float Pan;

    internal SoundRequest Copy() => (SoundRequest)MemberwiseClone();
}
