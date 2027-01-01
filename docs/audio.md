# Keel Audio

The game's whole sound for mods, by name, through Keel: one interface for every sound mod instead of each one patching the game.

| | |
|---|---|
| Level | 4: the model, the services, the speech net and every verb (Observe, Replace, Mute, Shape, Layer, Take over) where the game lets Keel reach the sound |
| DLL | `SeaPowerKeel.Audio.dll`, next to `SeaPowerKeel.dll` in Keel's folder; Keel starts it before any mod |
| Needs | Keel 0.10.0 or newer |
| Costs | nothing until a mod asks: Keel hooks a game part only when a mod first wants a sound or event that needs it |
| Game builds | every lookup is by name; a part a build lacks makes only its sounds unavailable, and Keel's report says which |
| Source | `src/SeaPowerKeel.Audio/` |

## Use it

- Build against the NuGet package [`Keel.ModLoader`](modding/how-to.md#build-on-github), which has Keel Audio from the first version after 0.10.0.
  With 0.10.0: reference `SeaPowerKeel.Audio.dll` from Keel's folder with `<Private>false</Private>`. Never ship a copy
- A whole small mod on it: [examples/missile-bell](../examples/missile-bell)
- List Keel as your Workshop item's required item ([for mod authors](for-mod-authors.md))
- Subscribe in your mod's start: Keel hooks the game parts a name needs only then, and sounds that started before are not reported
- Call it from the main thread
- Keep Keel Audio calls in their own class: a player whose Keel has no Keel Audio then only loses that class, not your mod

```csharp
using System.IO;
using SeaPowerKeel.Audio;
using UnityEngine;

internal static class MySounds
{
    private static SoundBus alarms;
    private static AudioClip alarm;

    public static void Start(string modFolder)
    {
        if (!KeelAudio.Running)
            return;
        KeelAudio.Observe(SoundPoints.VesselEngine, e => Debug.Log($"{e.Kind} {e.Name} on {e.Unit?.name}"));
        KeelAudio.Observe("effect", e => Debug.Log($"{e.Name} ({e.Key}) at {e.Position}"));
        alarms = KeelAudio.Buses.Register("mymod.alarms", "My Mod alarms", GameBus.Effects);
        KeelAudio.Clips.Load(Path.Combine(modFolder, "alarm.ogg"), clip => alarm = clip);
        KeelAudio.Events.On(GameEventKind.MissileInbound, e =>
            KeelAudio.Play(new SoundRequest { Clip = alarm, ModBus = alarms, Follow = e.Unit?.transform }));
    }
}
```

## Sound points

Each sound of the game has one name (`SoundPoints` has them as constants). A mod observes one name, a branch (`unit`,
`unit.vessel`, `effect`) or `*`.

| Name | What | Bus |
|---|---|---|
| `unit.vessel.engine`, `.prop`, `.flow`, `.sonar` | a ship's loops | Effects, sonar on Sonar |
| `unit.sub.engine`, `.aux-engine`, `.prop`, `.flow`, `.sonar` | a submarine's loops | Effects, sonar on Sonar |
| `unit.aircraft.engine`, `.exhaust`, `.far`, `.afterburner`, `.gears`, `.flaps` | an aircraft's loops (the game never plays gears and flaps) | Effects |
| `unit.helicopter.power-up`, `.engine`, `.rotor-idle`, `.rotor-flight`, `.sonar` | a helicopter's loops | Effects, sonar on Sonar |
| `unit.land.ambient` | a land unit's loop | Effects |
| `unit.biologic.song` | whales and other sea life | Sonar |
| `weapon.booster`, `.sustainer`, `.exhaust`, `.far`, `.prop`, `.sonar` | a weapon in flight or in the water; `weapon.booster` only for weapons whose data names a booster clip (sonobuoys and a few drop weapons): a missile's booster is its effect, `effect.<booster effect>` | Effects, sonar on Sonar |
| `weapon.hatch` | a launcher hatch opening | Effects |
| `countermeasure.noisemaker`, `countermeasure.chaff` | decoys | Sonar, Effects |
| `effect.<class>` | one-shots and effect loops: explosions, guns, fires, splashes (`<class>` = the effect's class in the game's data, else its prefab) | Effects |
| `effect.far` | the far version of a distant effect | Effects |
| `environment.sea`, `environment.underwater` | the ambience | Environment |
| `weather.thunder` | thunder | Effects |
| `weather.rain`, `weather.snow` | start and stop only: the game has no sound for them | - |
| `voice.line` | a voice line (Key: its voice.ini key); Queued, then Started at its first clip, Stopped at its end | Voice |
| `radio.sequence` | a mission's radio message (Key: the sequence) | Voice |
| `music.track` | a music track (Key: side/name) | Music |
| `ui.teletype`, `ui.sensor-filter`, `ui.editor-audition` | interface sounds (the filter click comes as Started only) | Effects, Master |
| `video.tutorial` | the tutorial video plays or stops (its sound runs outside the game's mixer) | - |

- `KeelAudio.Point(name)` gives a point with `Available` and, when not, `Unavailable` (why)
- A sound counts as playing while its source plays, unmuted, above zero volume: the game mutes many loops instead of stopping them

## Observe

| `SoundEvent` | |
|---|---|
| `Kind` | Queued (voice), Started, Changed (another clip on the same source), Stopped |
| `ClipName` | the clip's name, also for a voice file not loaded yet |
| `Line`, `Message` | a voice line's key, nation, number; a radio message's sequence, speaker, text |
| `Name`, `Point` | the full name (`effect.explosion-large`) and its point (`effect`) |
| `Key` | the game's key (voice line, effect class, sequence, track), else the clip's name |
| `Source`, `Clip`, `Bus` | the game's source (null for a queued line), its clip, its bus |
| `Position`, `Unit` | where it sounds (world space), the unit or weapon it belongs to (a Unity component, or null) |
| `Replay` | the game plays a replay |

## Change the game's sounds (verbs)

Every verb takes a name or branch like `Observe` and a rule that looks at each sound as it starts; return null (or false)
to leave a sound alone. The first mod with an answer wins. Dispose the result to give the game its sound back.

| Call | What |
|---|---|
| `KeelAudio.Replace(name, sound => clip)` | another clip; variants: return a different one each time |
| `KeelAudio.Mute(name, sound => bool)` | silent; the game's logic keeps running, observers still hear of it; a muted voice line is never spoken |
| `KeelAudio.Shape(name, sound => SoundShape)` | volume and pitch times the game's (frame by frame), distances in metres, a mod bus |
| `KeelAudio.Layer(name, sound => SoundRequest)` | a mod's sound on top: starts, follows, stops with it; volume = request times the game's |
| `KeelAudio.TakeOver(name, accept, taken)` | the mod plays it: the game's source goes silent, `TakenSound` hands over clip, volume, pitch, playing, ended |

| Points | Verbs |
|---|---|
| `unit.*`, `weapon.*`, `countermeasure.*` | all |
| `effect.*`, `environment.*`, `weather.thunder` | all but Take over |
| `weather.rain`, `weather.snow` (the game plays nothing) | Observe, Layer |
| `voice.line` | Observe, Replace (each clip of a line), Mute, Take over (the game never queues it; `SoundEvent.Line` has key, nation, number) |
| `radio.sequence` | Observe, Replace, Mute, Take over (the game still shows the subtitle; `SoundEvent.Message` has text and speaker) |
| `music.track` | all but Layer |
| `ui.teletype`, `ui.editor-audition` | Observe, Replace, Mute, Shape |
| `ui.sensor-filter` | Observe, Replace, Mute |
| `video.tutorial` | Observe (the UI plays it outside the game's mixer) |

- `SoundPoint.Verbs` lists them per point; a rule for a verb a point lacks is ignored there and warned of.
- Keel writes its rule on top of what the game sets each frame: when the game changes a value itself, Keel takes the new one as the base.
- Replace stands down on a sound whose clip the game keeps setting back (logged once).
- A pooled effect copy gets its new clip before the game copies it, so the game's arrival delay stays.

## Speech net

`KeelAudio.Speech.Say(new SpeechLine { Clips = ..., Priority = 3 })` puts a line on the one net for everything spoken.

| `SpeechLine` | |
|---|---|
| `Clips`, `Gap` | played one after another; a null entry is a short pause |
| `Priority` | 1 most urgent ... 7 an acknowledgement (the game's scale) |
| `CutIn` | may stop a less urgent line on air |
| `StaleAfter` | seconds it may wait before it is dropped |
| `RepeatKey` | a newer line with the same key takes the waiting one's place |
| `WaitForGame` | waits while the game speaks a voice line or plays a radio sequence (default on) |
| `Speaker`, `AtSpeaker`, `Bus`, `ModBus`, `Volume`, `Pan` | who and how it sounds |
| `Channel` | the channel it goes on (null: `main`) |
| `PauseAfter` | seconds of quiet after it, still on air: nothing else starts on its channel before |

- **Channels**: `KeelAudio.Speech.Channel("radionet.left", pan: -0.8f, lines: 2)` makes or sets a channel: its side (left -1 to
  right 1), how many lines are on air on it at once, `spread` (lines on air together move apart left and right) and `stagger`
  (seconds before a line may join one on air); `main` (middle, one line) takes lines that name none. A cut-in line
  cuts only on its own channel, or its own speaker's line; one speaker is never on air twice.
- `SpeechHandle` tells its state (Waiting, Speaking, Spoken, Dropped, Cut, Cancelled), `OnAir`, `OnDone`; `Volume` changes it
  also while on air.
- A mod bus with `Duck` below 1 gets quieter while a line is on air.
- The game's own lines are not held back: a mod that wants them on its net takes `voice.line` over and says them itself.
- `Duck` applies while a mod's line is on air, not while the game speaks its own.
- A taken voice line hands over its key, nation and number, not clips: the mod says it with its own voices.

## Services

| Service | What |
|---|---|
| `KeelAudio.Buses` | the game's groups (`Group(GameBus)`), its sliders (`Volume(GameBus)`), `Register` a bus of your own with a slider on Keel's Options tab, `OnChange` |
| `KeelAudio.State` | `Paused`, `Underwater`, `TimeCompression`, `Replay`, `InMission`, `Listener`, `ListenerUnit`; `OnChange` |
| `KeelAudio.Clips` | `Game(path)` the game's clips (also the ones it ships and never plays), `Load` a .wav/.ogg/.mp3 once for all mods (256 MB cache), `Add`/`Get` clips a mod made |
| `KeelAudio.Play` | a `SoundRequest` on a bus: 2D (with `Pan`), at a position or following a unit; distances in metres; `SpeedOfSound` delays it like the game's own distant sounds; returns a `SoundHandle` (volume, pitch, stop, `OnEnd`) |
| `KeelAudio.Events` | game events (below); `Unavailable(kind)` says why one is off on this build |

## Game events

`KeelAudio.Events.On(kind, handler)`: `Unit` is who it happened to, `Other` the other side, `Detail` the game's word.

| Group | Events |
|---|---|
| Mission | MissionStarted, MissionEnded, MissionUnloaded |
| Alert and orders | AlertRaised, AlertCancelled (computer sides), EmconChanged (on/off), EngageOrder (Other: target), WeaponStatusChanged (Free/Tight/Hold) |
| Air operations | AirOpsStarted, AirOpsEnded, AircraftLaunched, AircraftRecovered (Unit: aircraft, Other: ship) |
| Weapons | WeaponFired (Other: weapon, Detail: type), GunFired (one round), CiwsFired, Hit (Other: shooter, Position: hit point) |
| Threats | UnderFire (Other: shooter), MissileInbound, TorpedoInbound (Other: the weapon) |
| Damage | FireStarted (Detail: size), FireOut, FloodingStarted (Detail: how bad), FloodingStopped, RepairStarted, RepairFinished (3 s without work) |
| Loss | CollisionAvoidance (Other: the unit avoided; the game has no ship collisions), AbandonShip, Destroyed |

## When a game update breaks a part

- `dotnet run -c Release --project tools/offline-check -- --audiocheck "<Managed>"` looks up every game part Keel Audio hooks or
  reads, without the game; a FAIL names the sound points and events that build loses
- In the game, Keel's report has a Keel Audio section: points and events that are off and why, what mods observe, the hooks placed

## Keel extras (for players, Options > Keel > Sound extras)

The game's sound quirks stay the game's until a player switches a fix on.

| Extra | What |
|---|---|
| Everything goes quiet in pause | while the game is paused no sound plays, and each goes on where it stopped; the game's own *Mute Sound When Paused* leaves its voice lines and radio sequences and every `ThroughPause` sound of a mod playing |
| Music from mod folders | tracks in a mod's `keel-music/<group>/` folder (nato, wp, night, victory, defeat, strategicmap, mainmenu; .ogg, .wav, .mp3) play among the game's own, streamed from disk |
| Own slider for sonar and sea life | the game ties sonar, noisemakers and whales to its Environment slider; on: a slider of their own |

## For mods that build sounds from files

- `KeelAudio.Clips.Load` gives decoded clips: `GetData` works (a radio effect on the samples).
- `KeelAudio.Clips.Hold(clip)` keeps a loaded clip until the result is disposed: none goes while the other parts of a call load.
- `SoundRequest.ThroughPause`, `SpeechLine.ThroughPause`: plays on while the game is paused (unless the player switched *Everything goes quiet in pause* on; the speech net then stands still too and no line goes stale).
- `SpeechLine.Shielded`: never cut by a cut-in line.
- `SoundBus.Setting` (the saved volume) and `SoundBus.Changed`: show a bus's slider on the mod's own page too.
- `VoiceLine.Weapon`: the weapon whose launch a voice line calls out.
