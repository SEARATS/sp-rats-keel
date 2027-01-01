# How do I ...

One task per section, each on its own. New to this? Start with [your first mod](first-mod.md).

| | |
|---|---|
| Other mods | [need another mod](#need-another-mod) · [set an optional order](#set-an-optional-order) · [not run next to another mod](#not-run-next-to-another-mod) · [say that your mod does nothing for now](#say-that-your-mod-does-nothing-for-now) |
| Settings | [settings of your own](#settings-of-your-own) |
| Building | [build on GitHub](#build-on-github) · [let others check your DLL](#let-others-check-your-dll) · [ship one DLL per game version](#ship-one-dll-per-game-version) |
| Starting | [start while the game loads](#start-while-the-game-loads) · [read files during the splash](#read-files-during-the-splash) |
| Keel | [call Keel without needing it](#call-keel-without-needing-it) |

## Need another mod

Two places: your code says it, so your mod never starts without the other one, and `_info.ini` says where to get it.

```csharp
[BepInDependency("com.someone.library", "2.0.0")]      // BepInEx plugin: 2.0.0 or newer
[ACDependency("com.someone.library", "2.0.0", null)]   // Anchor Chain mod: from 2.0.0, no upper end
```

```ini
[Keel]
Requires=3840000000, com.you.library, My Library
```

- The three values: the item's Workshop id, the plugin id your `[ACDependency]` / `[BepInDependency]` names, and a name for the card.
- **Steam gives a new required item to new subscribers only**, and a newly subscribed item is not switched on in the game's mod list.
  Keel closes that gap for any mod:
  - **Switched on at a start:** an item that is installed but off in the mod list is switched on when a mod that is on names it (the
    log says so).
  - **Asked at the main menu:** an item that is not there, or too old for your dependency, is named in a message box with the mods
    that need it. **Get it** subscribes, downloads it, switches it on and offers the restart. The Keel card, the report and Keel's
    Mods menu page have the same button.
  - **Also without code:** a mod that only brings data and names an item gets the box too. The game still loads the mod.
- A copy of the plugin that comes inside another mod counts as there, as long as it is new enough.
- A mod that names no item gets the plain reason and no button.
- The dependency itself is still what keeps the mod out or lets it start; `Requires` only adds the offer.

*Get it* comes with the first Keel release after 0.10.0. Until then the report says what is missing; switching on works today.

Also add the other mod to your Workshop item's required items.

## Set an optional order

Your mod works without the other one, but has to come after (or before) it when both are on:

| Your mod is | After another mod | Before another mod |
|---|---|---|
| a BepInEx plugin | `[BepInDependency("com.someone.extras", BepInDependency.DependencyFlags.SoftDependency)]` | not possible: the other mod has to declare it |
| an Anchor Chain mod | `after` in `[ACPlugin]` | `before` in `[ACPlugin]` |

```csharp
[ACPlugin("com.you.mymod", "My Mod", "1.2.0", before: new[] { "com.someone.addon" }, after: new[] { "com.someone.extras" })]
public class MyMod : IAnchorChainMod
{
    public void TriggerEntryPoint() { /* ... */ }
}
```

- Keel starts the mods in that order, whatever the player's list says, and ignores a named plugin that is not there
- When the list stands the other way round, the report says so with a **Sort** button; *Sort* on Keel's Mods menu page puts it right
- A needed mod always wins over an optional order, and an order that runs in a circle is left alone
- Under Anchor Chain itself `before` and `after` are hard: your mod does not start when the named plugin is missing

The *Sort* buttons come with the first Keel release after 0.10.0; the order at the start works today.

## Not run next to another mod

```csharp
[BepInIncompatibility("com.someone.othermod")]   // BepInEx plugin
[ACIncompatibility("com.someone.othermod")]      // Anchor Chain mod
```

Your mod stays out while the other one is installed, and the report says why.

## Say that your mod does nothing for now

- **Tell Keel when your mod switches itself off** (another mod does the same job, a part it needs is missing). Without it the
  report says `RUNNING` and the player looks for the fault in vain
- Shown as **`STANDING DOWN`** with your reason: the report window and `Keel-report.txt`, the log, and an amber line on the main menu
  card. It is not an error: no crash report names your mod for it

```csharp
Keel.StandDown("your.plugin.guid", "Better Sonar 1.x has this built in. Switch it off to use this mod.");
Keel.Resume("your.plugin.guid");      // works again
```

- One plain sentence that also says what the player can do; call it on the game's main thread, during the start or later
- Decide it when you can really know: a mod that starts after yours is not there yet in your entry point
- `Keel.IsRunning(guid)` is false for a mod that stands down; mods that depend on it still start
- Your mod also runs without Keel? [Call Keel without needing it](#call-keel-without-needing-it)

## Settings of your own

| Your mod is | Write | The player's file |
|---|---|---|
| a BepInEx plugin | `Config.Bind(section, key, default, description)`, as in [Play Clock](../../examples/play-clock/Plugin.cs) | `BepInEx\config\<id>.cfg` |
| an Anchor Chain mod | `[ACConfig]` and your defaults as `<id>.ini` in the mod folder; without that file the mod does not start | `<id>_user.ini` in `StreamingAssets\ACConfigs` |

- `[ACConfig]`: keys you add later are merged into the player's file, `[AnchorChain.ResetValues]` is applied once
- A page in the game's Options for every mod is planned, see [Interfaces](interfaces.md#what-is-there-and-what-is-coming)

## Build on GitHub

The project of [your first mod](first-mod.md#1-the-project) builds on any PC without the game, so GitHub can build it too. Put this into
`.github/workflows/build.yml`:

<!-- from examples/play-clock/.github/workflows/build.yml -->
```yaml
name: Build
on: [push, pull_request]
jobs:
  build:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          global-json-file: global.json
      - run: dotnet build -c Release
      - uses: actions/upload-artifact@v4
        with:
          name: mod
          path: dist/
```

and this into `global.json`:

<!-- from examples/play-clock/global.json -->
```json
{ "sdk": { "version": "8.0.423", "rollForward": "latestFeature" } }
```

| Package | Brings |
|---|---|
| [`Keel.ModLoader`](https://www.nuget.org/packages/Keel.ModLoader) | Anchor Chain's library, Keel's public functions, HarmonyX 2.9.0 (the version players run); [Keel Audio](../audio.md) from the first version after 0.10.0 |
| [`SeaPower.GameLibs`](https://www.nuget.org/packages/SeaPower.GameLibs) | the game's DLLs with Unity and Noesis, by Triassic Games; its version is the game's |
| `BepInEx.Core`, `BepInEx.BaseLib` 5.4.21 | only for a BepInEx plugin; has the same public functions as the 5.4.23.2 Keel installs |

- Your build holds your own DLL and nothing else: never ship Keel's, the game's or BepInEx's DLLs
- Coming from copied DLLs? Remove the old `<Reference>` lines with a `HintPath` to them

## Let others check your DLL

With the project file of [your first mod](first-mod.md#1-the-project), anyone can rebuild your mod from its source and compare the SHA-256 with your DLL. By default they
cannot: even a Release DLL holds the full path of its PDB on the PC that built it, and the Git commit.

- **Same SDK everywhere**: another SDK can bring another compiler, and so other bytes. Name exactly one in `global.json`:
  ```json
  { "sdk": { "version": "8.0.423", "rollForward": "disable" } }
  ```
- **Exact package versions**, no `*` or ranges
- **Release has no PDB** (`DebugType` none): no path and no PDB hash in the DLL. Debug builds keep theirs
- **No Git commit in the DLL** (`IncludeSourceRevisionInInformationalVersion` false): else a build from a source zip or another commit differs
- **Upload the DLL GitHub built**: put the file from the workflow run's `mod` artifact on the Workshop, not one you built again on your PC
- **Check it**: clone your repo into two folders, run `dotnet build -c Release` in each and compare the hashes (`Get-FileHash` or `sha256sum`)

## Ship one DLL per game version

List build-specific DLLs in the mod's `keel.ini`.

```ini
[GameVersions]
MyMod.261116.dll = 0.9.3-261116
MyMod.Future.dll = >=0.9.4 <0.10.0
variants/MyMod.Beta.dll = sha256:REPLACE_WITH_THE_64_HEX_DIGIT_HASH
```

`0.9.3-261116` matches one build. `0.9.3` matches that release, and a range requires every bound to match. Use commas for alternatives. If builds share a version, get the assembly hash from the game folder.

```powershell
Get-FileHash 'Sea Power_Data/Managed/Seapower-Scripts.dll' -Algorithm SHA256
```

A filename matches in any subfolder. A relative path targets one DLL and takes precedence. Use non-overlapping rules for variants with the same plugin ID. Keel scans unlisted DLLs normally and reports listed DLLs that lack a valid match.

Legacy `[Keel]` keys `globe` and `flat` still work with a deprecation note. `[GameVersions]` takes precedence.

## Start while the game loads

Keel starts mods after the game's start-up load screen, because a mod started during it can keep the unit data from loading or crash the
game's UI. If yours is safe there and has to run earlier, ask for it. Either one:

- **`_info.ini`** of your mod folder (every plugin in the folder):
  ```ini
  [Keel]
  StartEarly=true
  ```
- **Your DLL** (every plugin in it), no reference to Keel needed:
  ```csharp
  [assembly: System.Reflection.AssemblyMetadata("Keel.StartEarly", "true")]
  ```

- **What happens:** your mod starts as soon as Keel has checked it, in the game's first frames, one mod per frame next to the game
  (the game does not wait for it); every other mod still waits for the load screen.
- **Right before the first load screen (blocking start):** the game's own start-up holds the main thread for seconds before its
  first frame, so a frame-based start cannot be earlier than the load screen itself. A mod that must run before it shows its first
  picture (it replaces the pictures) adds one more key, in `_info.ini` (`BlockingStart=true`, same `[Keel]` section) or in the DLL
  (`[assembly: System.Reflection.AssemblyMetadata("Keel.BlockingStart", "true")]`); it implies `StartEarly`. Keel starts such a mod at
  the moment the game calls `LoadScreen.ExecuteLoadScreen` for the first time, and **the game waits until it is done**: ask for it
  only when you need it, and keep its start short. (Unity's API belongs to the main thread, so the wait cannot be moved elsewhere.)
- **Dependencies:** a mod that needs (or must load after) a mod that waits starts with the others; the report says why.
- **After a start that did not finish** the game asks whether to disable all mods. No mod starts early then: it starts with the
  others after the load screen, or not at all when the player disables it. The report says so.
- **Seen in the report and log:** "Started before the load screen ended (the mod asked for it): ...".
- **Load-screen hooks:** an early mod sees the real end of the load screen (Keel does not call its postfix again).

## Read files during the splash

Put the helper DLL beside `_info.ini` and opt in there.

```ini
[Keel]
Prepare=MyMod.Prepare.dll
```

Export this method on one public type. The helper can target `netstandard2.1`.

```csharp
public static void Prepare(string streamingAssets, string[] enabledModFolders, Action<string> report)
```

Keel runs helpers one at a time during the splash. Use the worker for file I/O and parsing. Keep Unity, game APIs, and Harmony in the plugin. `report` sets the splash status line. Pass `null` to clear it.

After a start that did not finish, the helpers run only once the player has answered whether to disable all mods: right before the plugins start, not during the splash.

If your plugin needs the result, yield from a Unity coroutine until `Keel.WhenPrepared(modFolder).IsCompleted`, then fall back if the helper produced no data. With `HoldOutCrashers` enabled, a helper that crashes the game stays out until its DLL changes or you clear `BepInEx/Keel-prepare.txt`.

For custom progress UI, call `Keel.HandOffStartupWindow()` to hide Keel's loading window and keep its summary card.

## Call Keel without needing it

Your mod has to run without Keel, or with an older one? Look the function up by name; nothing happens when it is not there.

```csharp
Type keel = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SeaPowerKeel")?.GetType("SeaPowerKeel.Keel");
keel?.GetMethod("StandDown", new[] { typeof(string), typeof(string) })?.Invoke(null, new object[] { guid, reason });
```
