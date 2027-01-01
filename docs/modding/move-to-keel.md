# Move your mod to Keel

For a mod that already exists. Step 1 is enough to run under Keel; the rest makes the next game update easier.

## 1. Run under Keel

- [ ] List Keel (`3835527459`) as your Workshop item's required item, and take the Anchor Chain item out of it
- [ ] Take the install steps for Anchor Chain out of your page: your players subscribe and run `KeelSetup.exe` once
- [ ] Start the game with your mod and read the report (Ctrl+Shift+K): `RUNNING`, and no warning you cannot explain

The DLL stays as it is. What behaves differently for an Anchor Chain mod:

| | Keel | Anchor Chain |
|---|---|---|
| `before` / `after` names a plugin that is not there | your mod still starts, they only set the order | your mod does not start |
| `[ACIncompatibility]` | keeps your mod out only when the named mod is installed | drops every mod that declares one (a bug there) |
| Mod folders that are switched off | not loaded | loaded |

The same: every mod is created before the first one starts, `TriggerEntryPoint` through the interface, `AnchorChainLoader.FindFile`, `[ACConfig]`.
A DLL with both `[ACPlugin]` and `[BepInPlugin]` runs through its Anchor Chain entry only. More: [differences](../how-it-works.md#differences-from-anchor-chains-loader).

## 2. Say what you need

- [ ] Name the mods you need in code and in `_info.ini` ([how](how-to.md#need-another-mod))
- [ ] You told players to put your mod above or below another one? [Declare it](how-to.md#set-an-optional-order) instead
- [ ] Set `[Compatibility]` in `_info.ini` to the game versions you tested

## 3. Build from packages

- [ ] Replace the copied DLLs with the NuGet packages ([how](how-to.md#build-on-github)). A new game version is then one number in the project

## 4. Give patches back

Go through your Harmony patches and lookups by name. Each one Keel does for you is one less to repair.

| Your mod does today | With Keel |
|---|---|
| patches `AudioSource` or the game's sound classes to hear, mute or replace a sound | `KeelAudio.Observe`, `Mute`, `Replace`, `Shape`, `Layer`, `TakeOver` ([verbs](../audio.md#change-the-games-sounds-verbs)) |
| loads sound files itself, or has its own volume setting | `KeelAudio.Clips.Load`, `KeelAudio.Buses.Register` ([services](../audio.md#services)) |
| plays spoken lines and hopes nothing else talks | `KeelAudio.Speech.Say` ([speech net](../audio.md#speech-net)) |
| patches the game to play a sound at a hit, an alert or a launch | `KeelAudio.Events.On` ([events](../audio.md#game-events)) |
| switches itself off when another mod is there, and players wonder why | `Keel.StandDown` ([how](how-to.md#say-that-your-mod-does-nothing-for-now)) |
| has to run before the game has loaded, or reads big files while it loads | `StartEarly` or `Prepare` ([how](how-to.md#start-while-the-game-loads)) |
| builds its own settings page, listens for keys, patches the game for missions or the selected unit | keep it for now: planned, see [Interfaces](interfaces.md#what-is-there-and-what-is-coming) |

- One at a time, each tried in the game, so you know which one broke something
- Keep the patches that stay in one file: they are your list for the next game update
- Something in your list that nothing here covers? Tell us in `#modding-forum` on the [R.A.T.S. Discord](https://discord.gg/CzuHd4f8Yf). That list
  decides what Keel offers next
