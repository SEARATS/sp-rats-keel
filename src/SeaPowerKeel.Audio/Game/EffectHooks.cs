using System;
using System.Collections.Generic;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// One-shots and effect loops. The game plays most of them as pooled copies through its distance system (arrival delay,
/// near and far clip, low-pass), some on the effect's own source, and a prefab's play-on-awake sources start by themselves.
/// All three ways are watched; the name comes from the copied source's tag, else from the effect being played around it
/// (its effects.ini class, else its prefab's name).
/// </summary>
internal static class EffectHooks
{
    private static readonly string[] copies =
    {
        SoundPoints.Effect, SoundPoints.EffectFar, SoundPoints.WeaponBooster, SoundPoints.WeaponHatch, SoundPoints.Thunder, SoundPoints.Chaff,
    };

    private static string context;      // the effect the game plays right now, set around its effect calls

    public static IEnumerable<Hook> Hooks()
    {
        Type me = typeof(EffectHooks);
        yield return new Hook("SeaPower.EffectsManager", "spawnEffects", null, me, nameof(EffectIn), nameof(Out), copies);
        yield return new Hook("SeaPower.EffectsManager", "PlayEffectAudio", new[] { "UnityEngine.GameObject", "UnityEngine.GameObject" }, me, nameof(PrefabIn), nameof(Out), copies);
        yield return new Hook("SeaPower.ChaffCloud", "instantiateChaffRound", Array.Empty<string>(), me, nameof(ChaffIn), nameof(Out), copies);
        yield return new Hook("SeaPower.EffectsManager", "SpawnEffectObject",
            new[] { "UnityEngine.GameObject", "UnityEngine.Vector3", "UnityEngine.Quaternion", "UnityEngine.Transform", "System.Boolean" }, me, null, nameof(Spawned), copies);
        yield return new Hook("SeaPower.PlaySoundDistanceBased", "Play", new[] { "UnityEngine.AudioSource", "System.Double", "UnityEngine.Audio.AudioMixerGroup", "System.Boolean" },
            me, nameof(Choosing), nameof(Copied), copies);
        yield return new Hook("SeaPower.EffectsManager", "PlayWorldSound", new[] { "UnityEngine.AudioSource" }, me, null, nameof(PlayedInPlace), copies);
    }

    /// <summary>An effect's sound point name: <c>effect.</c> and its effects.ini class, else its own name, else the prefab's.</summary>
    internal static string NameOf(object effect, GameObject prefab)
    {
        string name = GameTypes.Member(effect, "_effectClassName") as string;
        if (string.IsNullOrEmpty(name))
            name = GameTypes.Member(effect, "_name") as string;
        if (string.IsNullOrEmpty(name) && prefab != null)
            name = Plain(prefab.name);
        return SoundPoints.Effect + "." + PointNames.Segment(name);
    }

    // spawnEffects(Effect effect, ...)
    private static void EffectIn(object[] __args, out string __state)
    {
        __state = context;
        context = NameOf(__args.Length > 0 ? __args[0] : null, null);
    }

    // PlayEffectAudio(GameObject effect, GameObject prefab): inside spawnEffects the class is known already.
    private static void PrefabIn(object[] __args, out string __state)
    {
        __state = context;
        context ??= NameOf(null, __args[1] as GameObject);
    }

    private static void ChaffIn(out string __state)
    {
        __state = context;
        context = SoundPoints.Chaff;
    }

    private static void Out(string __state) => context = __state;

    // Play-on-awake sources of a spawned effect start by themselves; the game's managed ones it switches off for a copy.
    private static void Spawned(GameObject __result) => WeaponHooks.Guard("effect", () =>
    {
        if (__result == null)
            return;
        foreach (AudioSource s in __result.GetComponentsInChildren<AudioSource>())
            if (SourceRegistry.Audible(s))
                AudioHost.Registry.AddOnce(s, TagFor(s, GameBus.Effects));
    });

    // A mod's clip goes into the source the game copies, for the call: the copy then carries it with the game's own arrival
    // delay (swapping it on the copy later would restart it and lose the delay).
    private static void Choosing(object[] __args, out AudioClip __state)
    {
        __state = null;
        if (__args[0] is not AudioSource source || source == null || source.clip == null)
            return;
        SourceTag tag = TagFor(source, GameBus.Effects);
        if (!SoundRules.Replace.Wants(tag.Name) || !SoundRules.Takes(tag.Name, SoundVerb.Replace))
            return;
        AudioClip use = SoundRules.Replace.First(tag.Name, SourceRegistry.Sound(tag, SoundEventKind.Started, source, source.clip, source.transform.position));
        if (use == null || use == source.clip)
            return;
        __state = source.clip;
        source.clip = use;
    }

    // Play(AudioSource source, double emissionTime, AudioMixerGroup mixer, bool loop) returns the game's SoundEvent, whose Near
    // and Far sources play the copy once it has travelled to the listener.
    private static void Copied(object __result, object[] __args, AudioClip __state) => WeaponHooks.Guard("effect", () =>
    {
        if (__args[0] is not AudioSource source)
            return;
        if (__state != null)
            source.clip = __state;
        if (__result == null)
            return;
        SourceTag tag = TagFor(source, GameMixer.BusOf(__args[2] as UnityEngine.Audio.AudioMixerGroup));
        AudioHost.Registry.AddOnce(GameTypes.Source(__result, "Near"), tag, __state);
        AudioSource far = GameTypes.Source(__result, "Far");
        if (far != null && far.clip != null)
            AudioHost.Registry.AddOnce(far, new SourceTag(SoundPoints.EffectFar, tag.Unit, tag.Bus, far.clip.name));
    });

    // PlayWorldSound plays the source itself (under water, loops, quiet sounds) or hands it to the distance system (Copied).
    private static void PlayedInPlace(object[] __args) => WeaponHooks.Guard("effect", () =>
    {
        if (__args[0] is AudioSource source && source != null && SourceRegistry.Audible(source))
            AudioHost.Registry.AddOnce(source, TagFor(source, GameBus.Effects));
    });

    private static SourceTag TagFor(AudioSource source, GameBus bus) =>
        AudioHost.Registry.TagOf(source)
        ?? new SourceTag(context ?? SoundPoints.Effect + "." + PointNames.Segment(Plain(source.gameObject.name)), GameTypes.UnitOf(source), bus,
            source.clip != null ? source.clip.name : null);

    private static string Plain(string objectName) => objectName?.Replace("(Clone)", "").Trim();
}
