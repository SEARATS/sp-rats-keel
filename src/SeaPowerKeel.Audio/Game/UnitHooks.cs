using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Unit loops: each unit type's init has built its sources into its parameters object; a postfix there names them. The
/// game plays, mutes and fades them every frame from many places, which the registry follows (<see cref="SourceRegistry"/>).
/// </summary>
internal static class UnitHooks
{
    private sealed class Kind(string type, string init, string[] args, string parameters, params (string field, string point, GameBus bus)[] sources)
    {
        public readonly string Type = type, Init = init, Parameters = parameters;
        public readonly string[] Args = args;
        public readonly (string field, string point, GameBus bus)[] Sources = sources;
    }

    private static readonly Kind[] kinds =
    {
        new("SeaPower.Vessel", "init", new[] { "SeaPower.VesselParameters" }, "VP",
            ("_engineAudioSource", SoundPoints.VesselEngine, GameBus.Effects), ("_propAudioSource", SoundPoints.VesselProp, GameBus.Effects),
            ("_flowAudioSource", SoundPoints.VesselFlow, GameBus.Effects), ("_sonarAudioSource", SoundPoints.VesselSonar, GameBus.Sonar)),
        new("SeaPower.Submarine", "init", new[] { "SeaPower.SubmarineParameters" }, "SP",
            ("_engineAudioSource", SoundPoints.SubEngine, GameBus.Effects), ("_auxEngineAudioSource", SoundPoints.SubAuxEngine, GameBus.Effects),
            ("_propAudioSource", SoundPoints.SubProp, GameBus.Effects), ("_flowAudioSource", SoundPoints.SubFlow, GameBus.Effects),
            ("_sonarAudioSource", SoundPoints.SubSonar, GameBus.Sonar)),
        new("SeaPower.Aircraft", "init", new[] { "SeaPower.AircraftParameters" }, "Ap",
            ("_engineAudioSource", SoundPoints.AircraftEngine, GameBus.Effects), ("_exhaustAudioSource", SoundPoints.AircraftExhaust, GameBus.Effects),
            ("_farAudioSource", SoundPoints.AircraftFar, GameBus.Effects), ("_afterburnerAudioSource", SoundPoints.AircraftAfterburner, GameBus.Effects),
            ("_gearsAudioSource", SoundPoints.AircraftGears, GameBus.Effects), ("_flapsAudioSource", SoundPoints.AircraftFlaps, GameBus.Effects)),
        new("SeaPower.Helicopter", "init", Array.Empty<string>(), "_hp",
            ("_enginePowerUpAudioSource", SoundPoints.HelicopterPowerUp, GameBus.Effects), ("_engineLoopAudioSource", SoundPoints.HelicopterEngine, GameBus.Effects),
            ("_rotorsIdleLoopAudioSource", SoundPoints.HelicopterRotorIdle, GameBus.Effects), ("_rotorsFlightLoopAudioSource", SoundPoints.HelicopterRotorFlight, GameBus.Effects),
            ("_sonarAudioSource", SoundPoints.HelicopterSonar, GameBus.Sonar)),
        new("SeaPower.LandUnit", "init", new[] { "SeaPower.LandUnitParameters" }, "LandUnitParams",
            ("_ambientAudioSource", SoundPoints.LandAmbient, GameBus.Effects)),
        // The loader puts the song on Sfx; the game's sound handler moves it to NoLowPass.
        new("SeaPower.Biologic", "init", new[] { "SeaPower.BiologicParameters" }, "BP",
            ("_singingAudioSource", SoundPoints.BiologicSong, GameBus.Sonar)),
    };

    private static readonly Dictionary<Type, Kind> byType = new();

    public static IEnumerable<Hook> Hooks() => kinds.Select(k => new Hook(k.Type, k.Init, k.Args, typeof(UnitHooks), null, nameof(Spawned),
        k.Sources.Select(s => s.point).ToArray(), () => Adopt(k)));

    private static void Spawned(Component __instance)
    {
        try
        {
            Kind k = KindOf(__instance.GetType());
            if (k != null)
                Register(k, __instance);
        }
        catch (Exception ex)
        {
            AudioPart.Host.Log.Warn($"Audio: unit sounds of {__instance?.name} not watched: {ex.Message}");
        }
    }

    private static void Register(Kind k, Component unit)
    {
        object parameters = GameTypes.Member(unit, k.Parameters);
        foreach ((string field, string point, GameBus bus) in k.Sources)
            AudioHost.Registry.Add(GameTypes.Source(parameters, field), new SourceTag(point, unit, bus));
    }

    private static void Adopt(Kind k)
    {
        foreach (UnityEngine.Object o in GameTypes.Live(k.Type))
            if (o is Component c && KindOf(c.GetType()) == k)
                Register(k, c);
    }

    // The most derived kind: a Submarine is no Vessel in the game, but a mod's subclass of one still finds it.
    private static Kind KindOf(Type t)
    {
        if (byType.TryGetValue(t, out Kind k))
            return k;
        for (Type b = t; b != null && k == null; b = b.BaseType)
            k = kinds.FirstOrDefault(x => x.Type == b.FullName);
        byType[t] = k;
        return k;
    }
}
