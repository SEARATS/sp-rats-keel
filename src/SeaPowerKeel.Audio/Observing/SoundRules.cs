using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SeaPowerKeel.Audio.Observing;

/// <summary>
/// The rules mods gave for the verbs that change a sound (Replace, Mute, Shape, Layer, Take over). The places that play the
/// game's sounds ask here when a sound starts; a sound no rule names runs exactly as without Keel.
/// </summary>
internal static class SoundRules
{
    public static readonly Rules<SoundEvent, AudioClip> Replace = new(KeelAudio.Warn);
    public static readonly Rules<SoundEvent, bool> Mute = new(KeelAudio.Warn);
    public static readonly Rules<SoundEvent, SoundShape> Shape = new(KeelAudio.Warn);
    public static readonly Rules<SoundEvent, SoundRequest> Layer = new(KeelAudio.Warn);
    public static readonly Rules<SoundEvent, Action<TakenSound>> TakeOver = new(KeelAudio.Warn);

    /// <summary>Called when a rule comes or goes: sounds playing now are decided again.</summary>
    public static Action Changed;

    // Declared after the lists, so they exist when it is built; asked on every sound start, so built once.
    private static readonly (SoundVerb verb, ISubscriptions list)[] All =
    {
        (SoundVerb.Replace, Replace), (SoundVerb.Mute, Mute), (SoundVerb.Shape, Shape), (SoundVerb.Layer, Layer), (SoundVerb.TakeOver, TakeOver),
    };

    public static int Count => All.Sum(r => r.list.Count);

    /// <summary>True when any rule names this sound: the place playing it then asks the rules.</summary>
    public static bool Any(string name)
    {
        foreach ((SoundVerb _, ISubscriptions list) in All)     // a loop: asked for every source that starts
            if (list.Wants(name))
                return true;
        return false;
    }

    /// <summary>True when any rule shares a branch with this name (a watcher serving it is needed).</summary>
    public static bool AnyBranch(string name) => All.Any(r => r.list.WantsBranch(name));

    /// <summary>True when the point behind a name takes this verb (a rule for a verb a point lacks is ignored there).</summary>
    public static bool Takes(string name, SoundVerb verb) => SoundPoints.Find(name)?.Supports(verb) == true;

    public static IEnumerable<string> Describe() => All.SelectMany(r => r.list.Describe().Select(line => $"{r.verb}: {line}"));

    /// <summary>Wires every list to Keel's hooks (a new pattern places what it needs) and to <see cref="Changed"/>.</summary>
    public static void Wire(Action<string> need)
    {
        foreach ((SoundVerb _, ISubscriptions list) in All)
            list.Wire(pattern =>
            {
                need(pattern);
                Changed?.Invoke();
            }, () => Changed?.Invoke());
    }

    /// <summary>Every pattern given so far, for the hooks at start.</summary>
    public static IEnumerable<string> Patterns => All.SelectMany(r => r.list.Patterns);
}
