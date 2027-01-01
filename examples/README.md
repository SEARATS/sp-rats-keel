# Example mods

Small mods to copy. Every change to Keel builds them, so they fit the Keel you see here.

| Folder | What it does | Shows |
|---|---|---|
| [play-clock](play-clock) | shows how long you have been playing a mission, in real time and without pauses | a BepInEx plugin, settings, two Harmony patches; explained in [Your first mod](../docs/modding/first-mod.md) |
| [missile-bell](missile-bell) | rings a bell when a missile is coming in | an Anchor Chain mod on [Keel Audio](../docs/audio.md), no patch of its own; explained in [Interfaces](../docs/modding/interfaces.md#use-an-interface) |

- Copy the folder, give the mod an id and a name of your own, then `dotnet build -c Release`. The finished mod folder is in `dist`
- With `-p:SeaPowerDir="...\steamapps\common\Sea Power"` it also goes into the game
- Missile Bell needs a package newer than 0.10.0. Until that is out add `-p:KeelDir="...\steamapps\workshop\content\1286220\3835527459"`
