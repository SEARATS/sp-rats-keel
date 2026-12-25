using System;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>
/// How <see cref="KeelAudio.Shape"/> changes a sound of the game. Volume and pitch multiply what the game sets, frame by frame
/// (an engine still gets louder with thrust); the rest replaces the game's value while the sound plays.
/// </summary>
public sealed class SoundShape
{
    /// <summary>Times the game's volume (0 = silent, 1 = as the game has it; above 1 is capped at full).</summary>
    public float Volume = 1f;

    /// <summary>Times the game's pitch.</summary>
    public float Pitch = 1f;

    /// <summary>Up to here full volume (metres), or null to keep the game's.</summary>
    public float? MinDistance;

    /// <summary>From here on no quieter (metres), or null to keep the game's.</summary>
    public float? MaxDistance;

    /// <summary>A mod's bus to play through instead of the game's group: its slider then applies too.</summary>
    public SoundBus ModBus;
}

/// <summary>
/// A sound of the game a mod took over with <see cref="KeelAudio.TakeOver"/>: the game's source stays silent and keeps running,
/// and this hands over what the game would play, live, until <see cref="Ended"/>. Read it in the mod's own Update.
/// </summary>
public sealed class TakenSound
{
    internal TakenSound(SoundEvent sound) => Sound = sound;

    /// <summary>The sound as it started: name, key, unit, clip.</summary>
    public SoundEvent Sound { get; }

    /// <summary>The game's silenced source (to read its place), or null for a sound without one (a voice line).</summary>
    public AudioSource Source => Sound.Source;

    /// <summary>The volume the game sets now (an engine: by its thrust).</summary>
    public float GameVolume { get; internal set; }

    /// <summary>The pitch the game sets now (an engine: by its revolutions).</summary>
    public float GamePitch { get; internal set; } = 1f;

    /// <summary>The clip the game plays now.</summary>
    public AudioClip GameClip { get; internal set; }

    /// <summary>True while the game would let it be heard (playing, not muted by the game, above zero volume).</summary>
    public bool Playing { get; internal set; }

    /// <summary>True once the game stopped it or its source went away; then nothing changes any more.</summary>
    public bool Ended { get; internal set; }

    /// <summary>Called once when it ends.</summary>
    public event Action<TakenSound> OnEnd;

    internal void End()
    {
        if (Ended)
            return;
        Ended = true;
        Playing = false;
        OnEnd?.Invoke(this);
    }
}

/// <summary>What the game said about a crew or unit voice line (<see cref="SoundPoints.VoiceLine"/>), for <see cref="SoundEvent.Line"/>.</summary>
public sealed class VoiceLine
{
    /// <summary>The voice.ini line key (<c>ContactSurface</c>, <c>MissileLaunched</c> ...).</summary>
    public string Key { get; internal set; }

    /// <summary>The game's nation code the line is spoken in.</summary>
    public string Nation { get; internal set; }

    /// <summary>The number spoken with it (a bearing, an altitude, a count), or -1.</summary>
    public int Number { get; internal set; } = -1;

    /// <summary>How the number is spoken (the game's format string), or empty.</summary>
    public string Format { get; internal set; }

    /// <summary>True when the game adds it to the line before (a sequence of calls).</summary>
    public bool Appended { get; internal set; }

    /// <summary>True for a line the game builds from several clips (key + number words).</summary>
    public bool Sequence { get; internal set; }

    /// <summary>True for an aircraft's altitude call.</summary>
    public bool Altitude { get; internal set; }

    /// <summary>The weapon whose launch the line calls out (a missile away), or null.</summary>
    public Component Weapon { get; internal set; }

    /// <summary>The frame it was said in: lines of one frame belong together (a launch and its call).</summary>
    public int Frame { get; internal set; }

    public override string ToString() => Number >= 0 ? $"{Key} #{Number}" : Key;
}

/// <summary>One message of a mission's radio sequence (<see cref="SoundPoints.RadioSequence"/>), for <see cref="SoundEvent.Message"/>.</summary>
public sealed class RadioMessage
{
    /// <summary>The sequence's name in the mission.</summary>
    public string Sequence { get; internal set; }

    /// <summary>The message's place in the sequence, from 0.</summary>
    public int Index { get; internal set; }

    /// <summary>The speaker's name as the subtitle shows it.</summary>
    public string Speaker { get; internal set; }

    /// <summary>The subtitle text.</summary>
    public string Text { get; internal set; }

    /// <summary>The audio file the mission names, as written there.</summary>
    public string AudioFile { get; internal set; }

    public override string ToString() => $"{Sequence} #{Index}";
}
