# Interfaces

What Keel does for your mod, so your mod does not have to change the game itself. When a game update changes something behind an interface,
Keel is fixed once and the mods on it keep running.

## What is there, and what is coming

| Interface | What it gives your mod | State |
|---|---|---|
| [Keel Audio](../audio.md) | every sound of the game by name, your own sounds with a volume slider, one speech net | since Keel 0.10.0 |
| [Keel's own functions](#keels-own-functions) | is a mod running, standing down, notes for the crash report | since Keel 0.9.0 and 0.10.0 |
| Settings and UI | a settings page in the game's Options without UI code, windows and controls in the game's look, one bar with an icon per mod | planned, from [Controls & Settings](https://github.com/SEARATS/sp-controls) ([sp-controls#9](https://github.com/SEARATS/sp-controls/issues/9)) |
| Game events | mission start and end, unit selected, contact detected, time compression | planned ([#73](https://github.com/SEARATS/sp-rats-keel/issues/73)) |
| Hotkeys | one page for every mod's keys, clashes shown | planned ([#74](https://github.com/SEARATS/sp-rats-keel/issues/74)) |
| Logging | one log with times, each line with its mod | planned ([#75](https://github.com/SEARATS/sp-rats-keel/issues/75)) |
| Visuals | layers on the map, effects | planned ([#79](https://github.com/SEARATS/sp-rats-keel/issues/79)) |
| Game data | ship, weapon and sensor values | planned ([#86](https://github.com/SEARATS/sp-rats-keel/issues/86)) |

- A planned one has no code yet, and its name and shape can still change. Each gets its own page once you can build on it
- Missing something, or want one sooner? Say so in `#modding-forum` on the [R.A.T.S. Discord](https://discord.gg/CzuHd4f8Yf): what the first
  mods need decides the order ([roadmap](../community/ROADMAP.md))

**Needed today, but only planned?**

- Settings: [`Config.Bind` or `[ACConfig]`](how-to.md#settings-of-your-own)
- Game events: a patch of your own, as in [Play Clock](../../examples/play-clock/Patches.cs). Keep such patches in one file, then moving is
  one file's work. Keel Audio has events too, made for mods that play sounds; how they fit with the planned ones is not decided yet

## Use an interface

Missile Bell, the whole use of Keel Audio in one file. It has no patch of its own:

<!-- from examples/missile-bell/Bell.cs -->
```csharp
public static void Start()
{
    if (!KeelAudio.Running)
    {
        Debug.LogWarning("Missile Bell: Keel Audio is not running, no bell");
        return;
    }
    bus = KeelAudio.Buses.Register("com.you.missilebell.bell", "Missile Bell", GameBus.Effects);
    bell = MakeBell();
    KeelAudio.Events.On(GameEventKind.MissionStarted, _ => nextRing = 0f);
    KeelAudio.Events.On(GameEventKind.MissileInbound, Ring);
    Debug.Log("Missile Bell is ready");
}
```

<!-- from examples/missile-bell/Bell.cs -->
```csharp
// A salvo raises one alert per missile: one bell is enough for all of them.
private static void Ring(GameEvent alert)
{
    if (Time.realtimeSinceStartup < nextRing)
        return;
    nextRing = Time.realtimeSinceStartup + QuietSeconds;
    KeelAudio.Play(new SoundRequest { Clip = bell, ModBus = bus });
    Debug.Log($"Missile Bell rings for {(alert.Unit != null ? alert.Unit.name : "a unit")}");
}
```

- **Ask first if it runs** (`KeelAudio.Running`): a player can have an older Keel, and a game update can switch one interface off
- **Keep its calls in a class of their own, and start that class last**: where the interface's DLL is not there, the rest of your mod is already set up
- **Never ship its DLL**: the [NuGet package](how-to.md#build-on-github) is for building only, players get the real one from Keel

## Keel's own functions

In `SeaPowerKeel.Keel`. Call them on the game's main thread.

| Call | What |
|---|---|
| `Keel.Version` | the running Keel |
| `Keel.IsRunning(guid)` | the mod with this id runs (false while it stands down) |
| `Keel.StandDown(guid, reason)`, `Keel.Resume(guid)` | [your mod does nothing for now](how-to.md#say-that-your-mod-does-nothing-for-now), since 0.10.0 |
| `Keel.ForPlugin(id).BeginActivity(...)` | [a note for the crash report](when-it-breaks.md#leave-a-note-for-the-crash-report), since 0.9.0 |
| `Keel.WhenPrepared(modFolder)`, `Keel.HandOffStartupWindow()` | [files read during the splash](how-to.md#read-files-during-the-splash), since 0.9.0 |
| `Keel.SourceOf(assembly)` | the published file of a DLL a [compat pack](compat-packs.md) changed |

For tools such as a test driver:

- `Keel.GetUiState()` returns `Version`, `StartupComplete`, `ReportOpen` and `WaitingFor`
- `Keel.SetReportOpen(bool)` opens or closes the report window (several calls in one frame all count)
- `Keel.GetReport()` returns the report's text, without writing `Keel-report.txt`
- Reading is fine at any time. Do not change the UI while the start is not complete or the report is open

## What you can rely on

- An interface grows; what it offers today stays
- Has something to go after all, it is marked old first, announced, and keeps working for at least two more game updates
- A part the running game build does not have is switched off on its own, and Keel's report says which and why
