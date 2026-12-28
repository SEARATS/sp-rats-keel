using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeaPowerKeel.Audio.Game;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>
/// Keel Audio: the game's whole sound for mods, by Keel's names (docs/audio.md in Keel's repo).
/// - Sound points: every sound of the game by name (<see cref="SoundPoints"/>), with verbs (<see cref="SoundVerb"/>) a mod uses on
///   them (<see cref="SoundPoint.Verbs"/> says which a point takes).
/// - Services: buses and volumes, the game's state, clips, playing, the speech net, game events.
/// Keel starts it before any mod. Every call is safe on any game build: a part Keel cannot reach there says so
/// (<see cref="SoundPoint.Unavailable"/>, <see cref="GameEvents.Unavailable"/>) and simply never fires.
/// Call it from the main thread.
/// </summary>
public static class KeelAudio
{
    /// <summary>
    /// The API level: 1 = model, services and Observe; 2 = speech net, voice lines and radio sequences (Replace, Mute, Take
    /// over); 3 = Replace, Mute, Shape, Layer and Take over on units, weapons, effects and environment; 4 = the same on music and
    /// the screens. A mod built for a higher level checks it before using newer parts.
    /// </summary>
    public const int Level = 4;

    internal static readonly Action<string> Warn = text => AudioPart.Host?.Log.Warn("Audio: " + text);

    internal static readonly Observers<SoundEvent> Sounds = new(Warn);

    public static SoundBuses Buses { get; } = new(Warn);

    public static SoundState State { get; } = new(Warn);

    public static SoundClips Clips { get; } = new(Warn);

    public static GameEvents Events { get; } = new(Warn);

    /// <summary>One net for every spoken line: the game's voice lines and radio sequences and every mod's lines (stage 2).</summary>
    public static SpeechNet Speech { get; } = new(Warn);

    /// <summary>True once Keel started Keel Audio on this game (false only when it could not, see Keel's report).</summary>
    public static bool Running => AudioHost.Current != null;

    /// <summary>Every sound point of the model, also those this game build lacks.</summary>
    public static IReadOnlyList<SoundPoint> Points => SoundPoints.All;

    /// <summary>A point by name (a family member such as <c>effect.explosion-large</c> gives its family), or null.</summary>
    public static SoundPoint Point(string name) => SoundPoints.Find(name);

    /// <summary>
    /// Calls <paramref name="handler"/> for every sound under <paramref name="name"/>: one point (<c>unit.vessel.engine</c>), a
    /// branch (<c>unit</c>, <c>unit.vessel</c>, <c>effect</c>) or <c>*</c>. Dispose the result to stop. Subscribe at your mod's
    /// start: Keel hooks the game parts a name needs only now, and sounds that started before are not reported.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable Observe(string name, Action<SoundEvent> handler)
    {
        string pattern = PointNames.Normalize(name) ?? throw new ArgumentException($"'{name}' is not a sound point name.", nameof(name));
        if (pattern != PointNames.All && !SoundPoints.Covers(pattern))
            Warn($"{Owner(Assembly.GetCallingAssembly())} observes '{name}', which names no sound point of Keel Audio level {Level}.");
        return Sounds.Add(pattern, handler, Owner(Assembly.GetCallingAssembly()));
    }

    /// <summary>
    /// Plays a clip on a bus, without a place or at one (a position or a unit to follow), and returns its handle. Returns null and
    /// logs why when Keel Audio is not running or the request has no clip.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static SoundHandle Play(SoundRequest request)
    {
        if (request == null || (request.Clip == null && request.Resource == null))
        {
            Warn($"{Owner(Assembly.GetCallingAssembly())} asked to play nothing (no clip).");
            return null;
        }
        if (AudioHost.Current == null)
        {
            Warn($"{Owner(Assembly.GetCallingAssembly())} asked to play {request.Clip?.name ?? request.Resource.name}, but Keel Audio is not running.");
            return null;
        }
        return AudioHost.Current.Play(request, Owner(Assembly.GetCallingAssembly()));
    }

    /// <summary>
    /// Gives other clips for sounds under <paramref name="name"/>: <paramref name="choose"/> sees each sound as it starts and
    /// returns the clip to play instead, or null to leave it to the game (or the next mod). Variants: return a different clip
    /// each time. Dispose the result to give the game its clips back.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable Replace(string name, Func<SoundEvent, AudioClip> choose) =>
        SoundRules.Replace.Add(Pattern(name, SoundVerb.Replace, Assembly.GetCallingAssembly()), choose, Owner(Assembly.GetCallingAssembly()));

    /// <summary>
    /// Silences sounds under <paramref name="name"/> (all of them, or those <paramref name="when"/> picks); the game's logic around
    /// them keeps running and observers still hear of them. A muted voice line is never spoken.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable Mute(string name, Func<SoundEvent, bool> when = null) =>
        SoundRules.Mute.Add(Pattern(name, SoundVerb.Mute, Assembly.GetCallingAssembly()), when ?? (_ => true), Owner(Assembly.GetCallingAssembly()));

    /// <summary>Changes volume, pitch, distance or bus of sounds under <paramref name="name"/>; return null to leave one as it is.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable Shape(string name, Func<SoundEvent, SoundShape> shape) =>
        SoundRules.Shape.Add(Pattern(name, SoundVerb.Shape, Assembly.GetCallingAssembly()), shape, Owner(Assembly.GetCallingAssembly()));

    /// <summary>
    /// Adds a mod's own sound to sounds under <paramref name="name"/>: it starts with the game's sound, stays on it (unless the
    /// request names a place), stops with it, and its volume is the request's times the game's volume for the sound now. Return
    /// null to add nothing to one.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable Layer(string name, Func<SoundEvent, SoundRequest> layer) =>
        SoundRules.Layer.Add(Pattern(name, SoundVerb.Layer, Assembly.GetCallingAssembly()), layer, Owner(Assembly.GetCallingAssembly()));

    /// <summary>
    /// Plays sounds under <paramref name="name"/> the mod's own way: for each sound <paramref name="accept"/> says yes to, the
    /// game's source goes silent and <paramref name="taken"/> gets a <see cref="TakenSound"/> that hands over what the game would
    /// play (clip, volume, pitch, playing) until it ends. A taken voice line is not spoken by the game at all.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IDisposable TakeOver(string name, Func<SoundEvent, bool> accept, Action<TakenSound> taken)
    {
        if (accept == null || taken == null)
            throw new ArgumentNullException(accept == null ? nameof(accept) : nameof(taken));
        return SoundRules.TakeOver.Add(Pattern(name, SoundVerb.TakeOver, Assembly.GetCallingAssembly()), sound => accept(sound) ? taken : null,
            Owner(Assembly.GetCallingAssembly()));
    }

    // A rule's pattern, checked: a name that reaches no point taking the verb is allowed (a later Keel may add it) and warned of.
    private static string Pattern(string name, SoundVerb verb, Assembly caller)
    {
        string pattern = PointNames.Normalize(name) ?? throw new ArgumentException($"'{name}' is not a sound point name.", nameof(name));
        if (!SoundPoints.Covers(pattern, verb))
            Warn($"{Owner(caller)} asks for {verb} on '{name}', which names no sound point taking it in Keel Audio level {Level}.");
        return pattern;
    }

    private static readonly Dictionary<Assembly, string> owners = new();

    /// <summary>
    /// The mod behind a call, for the report and for warnings. Every public entry passes Assembly.GetCallingAssembly() and is
    /// NoInlining, so the caller is the mod's own code.
    /// </summary>
    internal static string Owner(Assembly caller)
    {
        if (caller == null)
            return "unknown";
        if (!owners.TryGetValue(caller, out string name))
            owners[caller] = name = caller.GetName().Name;
        return name;
    }
}
