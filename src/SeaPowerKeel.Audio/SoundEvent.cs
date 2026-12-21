using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>
/// One piece of news about a sound, for <see cref="KeelAudio.Observe"/>. Game objects are given as Unity types only: a mod that
/// knows the game's own types may cast <see cref="Unit"/>, at its own risk on a new game build.
/// </summary>
public sealed class SoundEvent
{
    internal SoundEvent(SoundPoint point, string name, SoundEventKind kind)
    {
        Point = point;
        Name = name;
        Kind = kind;
    }

    /// <summary>The model's sound point (for a family, the family: <c>effect</c>).</summary>
    public SoundPoint Point { get; }

    /// <summary>The full name of this sound: the point's name, or for a family the member (<c>effect.explosion-large</c>).</summary>
    public string Name { get; }

    public SoundEventKind Kind { get; }

    /// <summary>
    /// What the game calls this sound, when it has a key: the voice.ini line key, the effect class, the music mode, the radio
    /// sequence; else the clip's name.
    /// </summary>
    public string Key { get; internal set; }

    /// <summary>The game's source that plays it, or null (a queued voice line has none yet).</summary>
    public AudioSource Source { get; internal set; }

    public AudioClip Clip { get; internal set; }

    /// <summary>The clip's name, also for a clip the game has not loaded yet (a voice file on disk: its file name).</summary>
    public string ClipName { get; internal set; }

    /// <summary>For a voice line: what the game said about it (key, nation, number), else null.</summary>
    public VoiceLine Line { get; internal set; }

    /// <summary>For a radio sequence message: which one, its speaker and text, else null.</summary>
    public RadioMessage Message { get; internal set; }

    public GameBus Bus { get; internal set; }

    /// <summary>Where it sounds, in world space; for a sound without a place (music, 2D voice) the listener's position.</summary>
    public Vector3 Position { get; internal set; }

    /// <summary>The unit (or weapon) it belongs to: the game's own component, or null when it belongs to none.</summary>
    public Component Unit { get; internal set; }

    /// <summary>The game plays a replay: this sound is a recorded one played back.</summary>
    public bool Replay { get; internal set; }

    public override string ToString() => $"{Name} {Kind}" + (Key != null ? $" ({Key})" : "");
}
