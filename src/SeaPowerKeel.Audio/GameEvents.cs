using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeaPowerKeel.Audio.Observing;
using UnityEngine;

namespace SeaPowerKeel.Audio;

/// <summary>What happened in the game: the moments sounds react to (alarms, announcements, horns).</summary>
public enum GameEventKind
{
    /// <summary>A mission finished loading and runs.</summary>
    MissionStarted,
    /// <summary>The player accepted the mission's end.</summary>
    MissionEnded,
    /// <summary>The mission's scene is gone (back to the menus).</summary>
    MissionUnloaded,
    /// <summary>A unit of a computer side went on alert (the game has no alert levels, only on and off).</summary>
    AlertRaised,
    AlertCancelled,
    /// <summary>A unit's emission control was switched; Detail: on or off.</summary>
    EmconChanged,
    /// <summary>A ship began flight operations (it launches or recovers aircraft).</summary>
    AirOpsStarted,
    AirOpsEnded,
    /// <summary>An aircraft left the deck; Unit: the aircraft, Other: its ship.</summary>
    AircraftLaunched,
    /// <summary>An aircraft landed on its ship; Unit: the aircraft, Other: the ship, Detail: "cancelled launch" when it never left.</summary>
    AircraftRecovered,
    /// <summary>A unit was ordered to engage; Other: the target.</summary>
    EngageOrder,
    /// <summary>A unit's weapon control changed by order; Detail: Free, Tight or Hold.</summary>
    WeaponStatusChanged,
    /// <summary>A missile, torpedo, bomb, rocket, decoy or sonobuoy left its launcher; Other: the weapon, Detail: its type.</summary>
    WeaponFired,
    /// <summary>A gun fired one round; Other: the target, Detail: the ammunition.</summary>
    GunFired,
    /// <summary>A close-in weapon system began a burst.</summary>
    CiwsFired,
    /// <summary>A blast hit a unit; Other: who fired, Detail: the weapon, Position: the hit point.</summary>
    Hit,
    /// <summary>A player unit was shot at; Other: the shooter. Comes with every shot.</summary>
    UnderFire,
    /// <summary>A new missile was found heading for a player unit; Other: the missile.</summary>
    MissileInbound,
    /// <summary>A new torpedo was found heading for a player unit; Other: the torpedo.</summary>
    TorpedoInbound,
    /// <summary>A fire broke out in a compartment; Detail: its size.</summary>
    FireStarted,
    FireOut,
    /// <summary>A compartment began to flood; Detail: how badly.</summary>
    FloodingStarted,
    FloodingStopped,
    /// <summary>Damage control teams went to work.</summary>
    RepairStarted,
    /// <summary>Damage control teams are all back (after a few seconds without work, so recalls do not count).</summary>
    RepairFinished,
    /// <summary>A ship or aircraft began to manoeuvre around another unit; Other: that unit. The game has no ship collisions.</summary>
    CollisionAvoidance,
    /// <summary>A ship began to sink: the crew abandons it.</summary>
    AbandonShip,
    /// <summary>A unit was destroyed.</summary>
    Destroyed,
}

/// <summary>One game event (<see cref="GameEvents"/>). Game objects come as Unity components only; a mod may cast them at its own risk.</summary>
public sealed class GameEvent
{
    internal GameEvent(GameEventKind kind, Component unit)
    {
        Kind = kind;
        Unit = unit;
        Position = unit != null ? unit.transform.position : Vector3.zero;
    }

    public GameEventKind Kind { get; }

    /// <summary>The unit it happened to, or null (mission events).</summary>
    public Component Unit { get; }

    /// <summary>The other side of it (the target, the shooter, the weapon, the ship), or null.</summary>
    public Component Other { get; internal set; }

    /// <summary>The game's word for its kind or state (a weapon type, Free / Tight / Hold, a fire's size), or null.</summary>
    public string Detail { get; internal set; }

    /// <summary>Where it happened, in world space (the unit's position unless the game gives a better one).</summary>
    public Vector3 Position { get; internal set; }

    /// <summary>The game plays a replay.</summary>
    public bool Replay { get; internal set; }

    public override string ToString() => $"{Kind}" + (Detail != null ? $" ({Detail})" : "");
}

/// <summary>Game events for every mod (<see cref="KeelAudio.Events"/>).</summary>
public sealed class GameEvents
{
    private readonly Observers<GameEvent> handlers;
    private readonly Dictionary<GameEventKind, string> unavailable = new();

    internal GameEvents(Action<string> warn)
    {
        handlers = new Observers<GameEvent>(warn);
        foreach (GameEventKind k in Enum.GetValues(typeof(GameEventKind)))
            unavailable[k] = "Keel Audio has not started.";
    }

    /// <summary>Calls the handler each time the event happens. Dispose to stop. Subscribe at your mod's start.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IDisposable On(GameEventKind kind, Action<GameEvent> handler) =>
        handlers.Add(NameOf(kind), handler, KeelAudio.Owner(Assembly.GetCallingAssembly()));

    /// <summary>Why Keel cannot report this event on the running game build, or null when it can.</summary>
    public string Unavailable(GameEventKind kind) => unavailable.TryGetValue(kind, out string why) ? why : null;

    internal Observers<GameEvent> Handlers => handlers;

    internal void SetUnavailable(GameEventKind kind, string why) => unavailable[kind] = why;

    internal bool Wants(GameEventKind kind) => handlers.Wants(NameOf(kind));

    internal void Raise(GameEvent e)
    {
        e.Replay = KeelAudio.State.Replay;
        handlers.Raise(NameOf(e.Kind), e);
    }

    internal IEnumerable<string> Describe() => handlers.Describe();

    internal IEnumerable<string> Missing() => unavailable.Where(u => u.Value != null).Select(u => $"{u.Key}: {u.Value}");

    /// <summary>The event's name as the hooks list it ("event.alertraised").</summary>
    internal static string NameOf(GameEventKind kind) => "event." + kind.ToString().ToLowerInvariant();
}
