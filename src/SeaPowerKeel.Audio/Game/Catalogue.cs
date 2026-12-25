using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SeaPowerKeel.Audio.Observing;

namespace SeaPowerKeel.Audio.Game;

/// <summary>
/// Every hook and watcher Keel Audio has, and which names they serve. At start each is looked up in the running game without
/// patching it, so every point and event knows whether this build has it; a hook is placed only when a mod first wants a name
/// it serves (costs only what is used).
/// </summary>
internal sealed class Catalogue
{
    internal const string HarmonyId = "dev.sewerlabs.seapowerkeel.audio";

    private readonly Harmony harmony = new(HarmonyId);

    public List<Hook> Hooks { get; } = UnitHooks.Hooks().Concat(WeaponHooks.Hooks()).Concat(EffectHooks.Hooks()).Concat(ScreenHooks.Hooks())
        .Concat(VoiceHooks.Hooks())
        .Concat(EventHooks.Hooks()).Concat(DamageHooks.Hooks()).ToList();

    public List<Watcher> Watchers { get; } = new() { new EnvironmentWatcher(), new WeatherWatcher(), new VoiceWatcher() };

    public void Resolve()
    {
        foreach (Hook h in Hooks)
            h.Resolve();
        Mark();
    }

    /// <summary>Places the hooks a new pattern needs: sound names, game event names (<c>event.</c>) and volume changes each their own.</summary>
    public void Need(string pattern)
    {
        bool placed = false;
        foreach (Hook h in Hooks)
        {
            if (h.Placed || h.Missing != null || !h.Serves.Any(s => Serves(pattern, s)))
                continue;
            h.Place(harmony);
            placed = true;
        }
        if (placed)
            Mark();
    }

    /// <summary>Null when some hook or watcher serving the name works on this build, else why none does.</summary>
    public string WhyNot(string name)
    {
        string why = null;
        foreach (Hook h in Hooks.Where(h => h.Serves.Contains(name)))
        {
            if (h.Missing == null)
                return null;
            why ??= h.Missing;
        }
        foreach (Watcher w in Watchers.Where(w => w.Serves.Contains(name)))
        {
            string missing = w.Missing();
            if (missing == null)
                return null;
            why ??= missing;
        }
        return why ?? "Keel Audio has no way to it yet";
    }

    public IEnumerable<string> Describe() =>
        Hooks.Where(h => h.Placed).Select(h => "hooked: " + h.Where)
            .Concat(Hooks.Where(h => h.Missing != null).Select(h => "missing: " + h.Missing))
            .Concat(Watchers.Select(w => w.Missing() is string m ? "missing: " + m : "watcher: " + w.GetType().Name + (w.Wanted() ? " (on)" : "")));

    private static bool Serves(string pattern, string name)
    {
        bool isEvent = name.StartsWith("event."), isBuses = name == ScreenHooks.Buses;
        if (isEvent != pattern.StartsWith("event.") || isBuses != (pattern == ScreenHooks.Buses))
            return false;
        return PointNames.Related(pattern, name);
    }

    private void Mark()
    {
        foreach (SoundPoint p in SoundPoints.All)
            p.Unavailable = WhyNot(p.Name);
        foreach (GameEventKind k in System.Enum.GetValues(typeof(GameEventKind)))
            KeelAudio.Events.SetUnavailable(k, WhyNot(GameEvents.NameOf(k)));
    }
}
