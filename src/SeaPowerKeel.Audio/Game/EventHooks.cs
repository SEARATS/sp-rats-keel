using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Game events of missions, orders and weapons (GameEvents): one hook each, at the moment the game decides it. Where the game
/// has no such moment (alerts, air operations) the hook compares the state before and after the game's own check.
/// </summary>
internal static class EventHooks
{
    private const string Ob = "SeaPower.ObjectBase";
    private static readonly ConditionalWeakTable<object, StrongBox<bool>> airOps = new();
    private static readonly HashSet<int> recovered = new();

    public static IEnumerable<Hook> Hooks()
    {
        Type me = typeof(EventHooks);
        yield return On(me, "SeapowerUI.ViewModels.MainGameViewModel", "OnStart", Array.Empty<string>(), null, nameof(MissionStarted), GameEventKind.MissionStarted);
        yield return On(me, "SeaPower.MissionManager", "BeginAcceptedExit", null, null, nameof(MissionEnded), GameEventKind.MissionEnded);
        yield return On(me, "SeaPower.MissionManager", "SceneManager_missionUnloaded", null, null, nameof(MissionUnloaded), GameEventKind.MissionUnloaded);
        yield return On(me, "SeaPower.AI", "CheckForRaiseAlert", new[] { "System.Boolean" }, nameof(AlertBefore), nameof(AlertRaised), GameEventKind.AlertRaised,
            ("SeaPower.AI", "_onAlert"), ("SeaPower.AI", "_baseObject"));
        yield return On(me, "SeaPower.AI", "CancelAlert", new[] { "System.Boolean", "System.Boolean" }, nameof(AlertBefore), nameof(AlertCancelled), GameEventKind.AlertCancelled,
            ("SeaPower.AI", "_onAlert"), ("SeaPower.AI", "_baseObject"));
        yield return On(me, Ob, "setEMCON", new[] { "System.Boolean", "System.Boolean" }, null, nameof(Emcon), GameEventKind.EmconChanged);
        yield return new Hook("SeaPower.FlightDeck", "OnUpdate", Array.Empty<string>(), me, null, nameof(DeckUpdated),
            new[] { GameEvents.NameOf(GameEventKind.AirOpsStarted), GameEvents.NameOf(GameEventKind.AirOpsEnded) })
        { Needs = new[] { ("SeaPower.FlightDeck", "_baseObject"), (Ob, "_performingAirOps") } };
        yield return On(me, "SeaPower.FinishFlightDeckTask", "onEnter", Array.Empty<string>(), null, nameof(Launched), GameEventKind.AircraftLaunched,
            ("SeaPower.FinishFlightDeckTask", "_flightDeckTask"), ("SeaPower.FinishFlightDeckTask", "_isRecoveryTask"), ("SeaPower.FlightDeckTask", "Vehicle"),
            ("SeaPower.FlightDeckTask", "_flightDeck"));
        yield return On(me, "SeaPower.FlightDeck", "RegisterAircraftRecovery", new[] { Ob, "System.Boolean" }, null, nameof(Recovered), GameEventKind.AircraftRecovered);
        yield return On(me, Ob, "AddEngageTask", new[] { "SeaPower.EngageTask" }, null, nameof(Engage), GameEventKind.EngageOrder, ("SeaPower.EngageTask", "_targetObject"));
        yield return On(me, Ob, "SetWeaponStatus", null, null, nameof(WeaponStatus), GameEventKind.WeaponStatusChanged);
        yield return On(me, "SeaPower.WeaponBase", "CommonLaunchSettings", null, null, nameof(Fired), GameEventKind.WeaponFired,
            ("SeaPower.WeaponBase", "_launchPlatform"), ("SeaPower.WeaponBase", "_ap"), ("SeaPower.AmmunitionParameters", "_type"));
        yield return On(me, "SeaPower.GunBarrel", "LaunchProjectile", null, null, nameof(GunFired), GameEventKind.GunFired,
            ("SeaPower.GunBarrel", "_vwsg"), ("SeaPower.WeaponSystem", "_baseObject"), ("SeaPower.Ammunition", "_ap"));
        yield return On(me, "SeaPower.WeaponSystemCIWS", "StartFire", Array.Empty<string>(), null, nameof(CiwsFired), GameEventKind.CiwsFired,
            ("SeaPower.WeaponSystem", "_baseObject"), ("SeaPower.WeaponSystem", "_targetObject"));
        yield return On(me, Ob, "ReportUnderFireFrom", new[] { Ob }, null, nameof(UnderFire), GameEventKind.UnderFire);
        // Vessel and Aircraft override it without calling the base: each is hooked.
        foreach (string type in new[] { Ob, "SeaPower.Vessel", "SeaPower.Aircraft" })
            yield return On(me, type, "RaiseMissileAlert", Array.Empty<string>(), null, nameof(MissileInbound), GameEventKind.MissileInbound, (Ob, "ThreateningMissile"));
        yield return On(me, Ob, "set_ThreatingTorpedo", null, nameof(TorpedoBefore), nameof(TorpedoInbound), GameEventKind.TorpedoInbound, (Ob, "_reportedWeapons"));
    }

    internal static Hook On(Type patches, string type, string method, string[] args, string prefix, string postfix, GameEventKind kind, params (string, string)[] needs) =>
        new(type, method, args, patches, prefix, postfix, new[] { GameEvents.NameOf(kind) }) { Needs = needs };

    internal static void Raise(GameEventKind kind, object unit, object other = null, string detail = null, Vector3? at = null)
    {
        if (!KeelAudio.Events.Wants(kind))
            return;
        var e = new GameEvent(kind, unit as Component) { Other = other as Component, Detail = detail };
        if (at.HasValue && at.Value != Vector3.zero)
            e.Position = at.Value;
        KeelAudio.Events.Raise(e);
    }

    private static void MissionStarted() => Raise(GameEventKind.MissionStarted, null);

    private static void MissionEnded() => Raise(GameEventKind.MissionEnded, null);

    private static void MissionUnloaded()
    {
        recovered.Clear();
        Raise(GameEventKind.MissionUnloaded, null);
    }

    // The game checks every frame whether a computer unit should go on alert: only a change counts.
    private static void AlertBefore(object __instance, out bool __state) => __state = GameTypes.Member(__instance, "_onAlert") is true;

    private static void AlertRaised(object __instance, bool __state)
    {
        if (!__state && GameTypes.Member(__instance, "_onAlert") is true)
            Raise(GameEventKind.AlertRaised, GameTypes.Member(__instance, "_baseObject"));
    }

    private static void AlertCancelled(object __instance, bool __state)
    {
        if (__state && GameTypes.Member(__instance, "_onAlert") is false)
            Raise(GameEventKind.AlertCancelled, GameTypes.Member(__instance, "_baseObject"));
    }

    // setEMCON(bool emcon, bool message)
    private static void Emcon(object __instance, object[] __args) => Raise(GameEventKind.EmconChanged, __instance, detail: __args[0] is true ? "on" : "off");

    // Air operations are a flag the flight deck sets each frame; the change is the event.
    private static void DeckUpdated(object __instance)
    {
        if (!KeelAudio.Events.Wants(GameEventKind.AirOpsStarted) && !KeelAudio.Events.Wants(GameEventKind.AirOpsEnded))
            return;
        object ship = GameTypes.Member(__instance, "_baseObject");
        bool now = GameTypes.Member(ship, "_performingAirOps") is true;
        StrongBox<bool> was = airOps.GetValue(__instance, _ => new StrongBox<bool>(false));
        if (was.Value == now)
            return;
        was.Value = now;
        Raise(now ? GameEventKind.AirOpsStarted : GameEventKind.AirOpsEnded, ship);
    }

    // The deck task's last state; a launch reaches it airborne, a recovery or a lost aircraft also comes here.
    private static void Launched(object __instance)
    {
        object task = GameTypes.Member(__instance, "_flightDeckTask");
        if (task == null || task.GetType().Name != "LaunchTask" || GameTypes.Member(__instance, "_isRecoveryTask") is true)
            return;
        Component aircraft = GameTypes.Member(task, "Vehicle") as Component;
        if (aircraft == null || GameTypes.Member(aircraft, "IsDestroyed") is true)
            return;
        recovered.Remove(aircraft.GetInstanceID());
        Raise(GameEventKind.AircraftLaunched, aircraft, GameTypes.Member(GameTypes.Member(task, "_flightDeck"), "_baseObject"));
    }

    // The game calls it when the landing ends and again when the aircraft is stowed: the first one counts.
    private static void Recovered(object __instance, object[] __args)
    {
        if (__args[0] is not Component aircraft || !recovered.Add(aircraft.GetInstanceID()))
            return;
        Raise(GameEventKind.AircraftRecovered, aircraft, GameTypes.Member(__instance, "_baseObject"), __args[1] is true ? "cancelled launch" : null);
    }

    private static void Engage(object __instance, object[] __args) =>
        Raise(GameEventKind.EngageOrder, __instance, GameTypes.Member(__args[0], "_targetObject"));

    private static void WeaponStatus(object __instance, object[] __args) => Raise(GameEventKind.WeaponStatusChanged, __instance, detail: __args[0]?.ToString());

    // CommonLaunchSettings(ObjectBase target, Vector3 targetPosition, WeaponSystem system, bool isSubmunition): once per weapon,
    // also for decoys; a submunition is part of its carrier's launch.
    private static void Fired(object __instance, object[] __args)
    {
        if (__args.Length > 3 && __args[3] is true)
            return;
        Raise(GameEventKind.WeaponFired, GameTypes.Member(__instance, "_launchPlatform"), __instance,
            GameTypes.Member(GameTypes.Member(__instance, "_ap"), "_type")?.ToString());
    }

    // LaunchProjectile(Ammunition ammo, Vector3 worldSpawnPosition): one round.
    private static void GunFired(object __instance, object[] __args)
    {
        if (!KeelAudio.Events.Wants(GameEventKind.GunFired))
            return;
        object gun = GameTypes.Member(__instance, "_vwsg");
        Raise(GameEventKind.GunFired, GameTypes.Member(gun, "_baseObject"), GameTypes.Member(gun, "_targetObject"),
            GameTypes.Member(GameTypes.Member(__args[0], "_ap"), "_displayedName") as string, __args[1] as Vector3?);
    }

    private static void CiwsFired(object __instance) =>
        Raise(GameEventKind.CiwsFired, GameTypes.Member(__instance, "_baseObject"), GameTypes.Member(__instance, "_targetObject"));

    private static void UnderFire(object __instance, object[] __args) => Raise(GameEventKind.UnderFire, __instance, __args[0]);

    private static void MissileInbound(object __instance) =>
        Raise(GameEventKind.MissileInbound, __instance, GameTypes.Member(__instance, "ThreateningMissile"));

    // The setter runs at every check; a torpedo is new when the unit's list of reported weapons grew.
    private static void TorpedoBefore(object __instance, out int __state) => __state = Reported(__instance);

    private static void TorpedoInbound(object __instance, object[] __args, int __state)
    {
        if (__args[0] != null && Reported(__instance) > __state)
            Raise(GameEventKind.TorpedoInbound, __instance, __args[0]);
    }

    private static int Reported(object unit) => GameTypes.Items(unit, "_reportedWeapons").Count();
}
