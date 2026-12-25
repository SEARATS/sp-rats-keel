using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Game events of damage and loss: hits, fire, flooding, repair, collision avoidance, abandon ship, destruction. Fire and loss
/// have a moment in the game; flooding and repair are counts the game updates every frame, so their changes are the events.
/// </summary>
internal static class DamageHooks
{
    private const string Comp = "SeaPower.Compartments", Ob = "SeaPower.ObjectBase";
    private const float RepairQuiet = 3f;     // seconds without teams at work before the repair counts as finished
    private static readonly string[] floodNames = { "No", "Minor", "Moderate", "Severe" };
    private static readonly ConditionalWeakTable<object, int[]> floods = new();
    private static readonly ConditionalWeakTable<object, Hold> repairs = new();
    private static readonly ConditionalWeakTable<object, HashSet<int>> hits = new();

    public static IEnumerable<Hook> Hooks()
    {
        Type me = typeof(DamageHooks);
        yield return EventHooks.On(me, "SeaPower.Blastzone", "OnHitUnit", null, null, nameof(Hit), GameEventKind.Hit,
            ("SeaPower.Blastzone", "_launchPlatform"), ("SeaPower.Blastzone", "_ap"), ("SeaPower.AmmunitionParameters", "_displayedName"));
        yield return new Hook("SeaPower.SystemCompartment", "set_FireState", null, me, nameof(FireBefore), nameof(Fire),
            new[] { GameEvents.NameOf(GameEventKind.FireStarted), GameEvents.NameOf(GameEventKind.FireOut) })
        { Needs = new[] { ("SeaPower.SystemCompartment", "_compartments"), ("SeaPower.SystemCompartment", "FireState"), (Comp, "_baseObject") } };
        yield return new Hook(Comp, "OnUpdate", Array.Empty<string>(), me, null, nameof(Flooding),
            new[] { GameEvents.NameOf(GameEventKind.FloodingStarted), GameEvents.NameOf(GameEventKind.FloodingStopped) })
        { Needs = new[] { (Comp, "floodStates"), ("SeapowerUI.ViewModels.DamageSummary", "DamageIntensity") } };
        yield return new Hook(Comp, "OnFixedUpdate", new[] { "System.Single", "System.Single" }, me, null, nameof(Repair),
            new[] { GameEvents.NameOf(GameEventKind.RepairStarted), GameEvents.NameOf(GameEventKind.RepairFinished) })
        { Needs = new[] { (Comp, "DamageControlTeamsNumbers") } };
        foreach (string state in new[] { "VesselStates", "SubmarineStates", "AircraftStates", "HelicopterStates" })
            yield return EventHooks.On(me, state + ".AvoidingCollision", "onEnter", Array.Empty<string>(), null, nameof(Avoiding), GameEventKind.CollisionAvoidance,
                (Ob, "CollisionAvoidance"), ("SeaPower.ObjectCollisionAvoidance", "UnitToAvoid"));
        yield return EventHooks.On(me, Comp, "Sink", null, nameof(SinkingBefore), nameof(Sinking), GameEventKind.AbandonShip, (Comp, "_isSinking"));
        yield return EventHooks.On(me, Ob, "setDestroyedFlag", null, nameof(DestroyedBefore), nameof(Destroyed), GameEventKind.Destroyed,
            (Ob, "IsDestroyed"), (Ob, "isUnit"));
    }

    // OnHitUnit(ObjectBase unit, Collider part, Vector3 at) runs for each part a blast reaches: the unit counts once per blast.
    private static void Hit(object __instance, object[] __args)
    {
        if (__args[0] is not Component unit || !KeelAudio.Events.Wants(GameEventKind.Hit) || !hits.GetOrCreateValue(__instance).Add(unit.GetInstanceID()))
            return;
        EventHooks.Raise(GameEventKind.Hit, unit, GameTypes.Member(__instance, "_launchPlatform"),
            GameTypes.Member(GameTypes.Member(__instance, "_ap"), "_displayedName") as string, __args[2] as Vector3?);
    }

    private static void FireBefore(object __instance, out string __state) => __state = GameTypes.Member(__instance, "FireState")?.ToString();

    // The game sets the state again at each check; a change from or to No is the event.
    private static void Fire(object __instance, string __state)
    {
        string now = GameTypes.Member(__instance, "FireState")?.ToString();
        if (now == __state || now == null)
            return;
        object ship = GameTypes.Member(GameTypes.Member(__instance, "_compartments"), "_baseObject");
        if (__state == "No")
            EventHooks.Raise(GameEventKind.FireStarted, ship, detail: now);
        else if (now == "No")
            EventHooks.Raise(GameEventKind.FireOut, ship);
    }

    // Each section's flooding, the worse of its two sides, as the damage screen shows it.
    private static void Flooding(object __instance)
    {
        if (!KeelAudio.Events.Wants(GameEventKind.FloodingStarted) && !KeelAudio.Events.Wants(GameEventKind.FloodingStopped))
            return;
        if (GameTypes.Member(__instance, "floodStates") is not Array states)
            return;
        int[] was = floods.GetValue(__instance, _ => new int[states.Length]);
        for (int i = 0; i < states.Length && i < was.Length; i++)
        {
            int now = GameTypes.Member(states.GetValue(i), "DamageIntensity") is int n ? n : 0;
            if ((now == 0) != (was[i] == 0))
                EventHooks.Raise(now > 0 ? GameEventKind.FloodingStarted : GameEventKind.FloodingStopped, GameTypes.Member(__instance, "_baseObject"),
                    detail: now > 0 ? floodNames[Math.Min(now, floodNames.Length - 1)] : null);
            was[i] = now;
        }
    }

    // Teams 0 to 4 are at work (fire, flooding, systems); the last number holds the idle ones.
    private static void Repair(object __instance)
    {
        if (!KeelAudio.Events.Wants(GameEventKind.RepairStarted) && !KeelAudio.Events.Wants(GameEventKind.RepairFinished))
            return;
        if (GameTypes.Member(__instance, "DamageControlTeamsNumbers") is not int[] teams)
            return;
        int working = 0;
        for (int i = 0; i < teams.Length - 1; i++)
            working += teams[i];
        int step = repairs.GetValue(__instance, _ => new Hold(RepairQuiet)).Step(working > 0, Time.time);
        if (step != 0)
            EventHooks.Raise(step > 0 ? GameEventKind.RepairStarted : GameEventKind.RepairFinished, GameTypes.Member(__instance, "_baseObject"));
    }

    private static void Avoiding(object __instance)
    {
        object unit = GameTypes.Member(__instance, "_vessel") ?? GameTypes.Member(__instance, "_submarine")
            ?? GameTypes.Member(__instance, "_aircraft") ?? GameTypes.Member(__instance, "_helicopter");
        EventHooks.Raise(GameEventKind.CollisionAvoidance, unit, GameTypes.Member(GameTypes.Member(unit, "CollisionAvoidance"), "UnitToAvoid"));
    }

    private static void SinkingBefore(object __instance, out bool __state) => __state = GameTypes.Member(__instance, "_isSinking") is true;

    private static void Sinking(object __instance, bool __state)
    {
        if (!__state && GameTypes.Member(__instance, "_isSinking") is true)
            EventHooks.Raise(GameEventKind.AbandonShip, GameTypes.Member(__instance, "_baseObject"));
    }

    private static void DestroyedBefore(object __instance, out bool __state) => __state = GameTypes.Member(__instance, "IsDestroyed") is true;

    // Weapons and decoys are game objects of the same kind: only units count.
    private static void Destroyed(object __instance, bool __state)
    {
        if (!__state && GameTypes.Member(__instance, "IsDestroyed") is true && GameTypes.Call(__instance, "isUnit") is true)
            EventHooks.Raise(GameEventKind.Destroyed, __instance);
    }
}

/// <summary>
/// An on/off state that turns off only after it stayed off for a while, so a short gap (a team called back and sent again)
/// does not count as an end.
/// </summary>
internal sealed class Hold(float quiet)
{
    private bool on;
    private float offSince = -1f;

    /// <summary>+1 when it turned on, -1 when it has been off for <c>quiet</c> seconds, else 0.</summary>
    public int Step(bool active, float now)
    {
        if (active)
        {
            offSince = -1f;
            if (on)
                return 0;
            on = true;
            return 1;
        }
        if (!on)
            return 0;
        if (offSince < 0f)
            offSince = now;
        if (now - offSince < quiet)
            return 0;
        on = false;
        offSince = -1f;
        return -1;
    }
}
