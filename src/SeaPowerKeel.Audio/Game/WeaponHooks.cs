using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Weapon loops, launcher hatches, noisemakers and ship fires. The game clones a weapon's sources from templates on its
/// resource loader (never played) and hands the clone to the weapon right after: that hand-over is hooked. These hooks are
/// placed for the effect family too: the game often plays a pooled copy of these sources, which Keel names by their tags.
/// </summary>
internal static class WeaponHooks
{
    private static readonly (string field, string point, GameBus bus)[] weaponSources =
    {
        ("_boosterAudioSource", SoundPoints.WeaponBooster, GameBus.Effects), ("_sustainerAudioSource", SoundPoints.WeaponSustainer, GameBus.Effects),
        ("_exhaustAudioSource", SoundPoints.WeaponExhaust, GameBus.Effects), ("_farAudioSource", SoundPoints.WeaponFar, GameBus.Effects),
        ("_propAudioSource", SoundPoints.WeaponProp, GameBus.Effects), ("_sonarAudioSource", SoundPoints.WeaponSonar, GameBus.Sonar),
    };

    public static IEnumerable<Hook> Hooks()
    {
        string[] weapon = weaponSources.Select(s => s.point).Append(SoundPoints.Effect).ToArray();
        yield return new Hook("SeaPower.WeaponBase", "initResources", new[] { "System.String", "SeaPower.WeaponInstance" }, typeof(WeaponHooks), null, nameof(WeaponReady),
            weapon, AdoptWeapons);
        yield return new Hook("SeaPower.Noisemaker", "initResources", new[] { "System.String", "SeaPower.NoisemakerInstance" }, typeof(WeaponHooks), null, nameof(NoisemakerReady),
            new[] { SoundPoints.Noisemaker, SoundPoints.Effect }, AdoptNoisemakers);
        yield return new Hook("SeaPower.WeaponContainer", "addAudioSource", Array.Empty<string>(), typeof(WeaponHooks), null, nameof(HatchReady),
            new[] { SoundPoints.WeaponHatch, SoundPoints.Effect });
        yield return new Hook("SeaPower.Compartments", "CreateFireEffect", null, typeof(WeaponHooks), null, nameof(FireReady),
            new[] { SoundPoints.Effect });
    }

    /// <summary>The fields these hooks read their sources from: a renamed one only shows as silence, so the offline check looks.</summary>
    internal static IEnumerable<(string type, string member)> Reads() =>
        weaponSources.Select(s => ("SeaPower.WeaponInstance", s.field))
            .Append(("SeaPower.NoisemakerInstance", "_noiseAudioSource")).Append(("SeaPower.WeaponContainer", "_audioSource"));

    private static void WeaponReady(Component __instance) => Guard("weapon", () => RegisterWeapon(__instance));

    private static void NoisemakerReady(Component __instance) =>
        Guard("noisemaker", () => RegisterNoisemaker(__instance));

    // Hatch sources are made with the launcher; their clip comes with the first opening.
    private static void HatchReady(object __instance) => Guard("hatch", () =>
        AudioHost.Registry.Add(GameTypes.Source(__instance, "_audioSource"), new SourceTag(SoundPoints.WeaponHatch, GameTypes.Member(__instance, "_baseObject") as Component, GameBus.Effects)));

    // CreateFireEffect(FireEffect fire, int index, Effect effect): the fire loop of one spot on a ship, named by its effect.
    private static void FireReady(object __instance, object[] __args) => Guard("fire", () =>
    {
        string name = EffectHooks.NameOf(__args.Length > 2 ? __args[2] : null, null);
        AudioHost.Registry.Add(GameTypes.Source(__args[0], "_fireEffectAudioSource"), new SourceTag(name, GameTypes.Member(__instance, "_baseObject") as Component, GameBus.Effects));
    });

    private static void RegisterWeapon(Component weapon)
    {
        object instance = GameTypes.Member(weapon, "_weaponInstance");
        foreach ((string field, string point, GameBus bus) in weaponSources)
            AudioHost.Registry.Add(GameTypes.Source(instance, field), new SourceTag(point, weapon, bus));
    }

    // The game's sound handler moves the noise to NoLowPass.
    private static void RegisterNoisemaker(Component noisemaker) =>
        AudioHost.Registry.Add(GameTypes.Source(GameTypes.Member(noisemaker, "_noisemakerInstance"), "_noiseAudioSource"),
            new SourceTag(SoundPoints.Noisemaker, noisemaker, GameBus.Sonar));

    private static void AdoptWeapons()
    {
        foreach (UnityEngine.Object o in GameTypes.Live("SeaPower.WeaponBase"))
            if (o is Component c)
                RegisterWeapon(c);
    }

    private static void AdoptNoisemakers()
    {
        foreach (UnityEngine.Object o in GameTypes.Live("SeaPower.Noisemaker"))
            if (o is Component c)
                RegisterNoisemaker(c);
    }

    internal static void Guard(string what, Action body)
    {
        try
        {
            body();
        }
        catch (Exception ex)
        {
            AudioPart.Host.Log.Warn($"Audio: a {what} sound is not watched: {ex.Message}");
        }
    }
}
