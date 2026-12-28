# Writing a mod for Keel

Keel runs two kinds of plugins from the game's mod folders (Workshop items and `Sea Power_Data\StreamingAssets\<folder>`).
You do not need to reference Keel; to build without copied DLLs, on any PC and in GitHub CI, there is a [NuGet package](#build-your-mod-in-ci).

**Your mod loads as built.** Nothing to recompile, nothing to add.

- **List Keel as your Workshop item's required item** (Steam: your item, *Add/Remove Required Items*, Workshop item
  3835527459). Keel brings Anchor Chain's library, so your players need no Anchor Chain item and none of its manual install
  steps: subscribe, run `KeelSetup.exe` once, play.
- **Anchor Chain mods and plain BepInEx plugins run as they are** (sections 1 and 2).
- **Bug reports that say what broke.** When a game update breaks your mod, Keel's report (`BepInEx\Keel-report.txt`) names
  the missing method, field or type and the Harmony patch whose target is gone; *Save logs* gives players one zip to attach.
- **Multiple game builds in one Workshop item.** Use `keel.ini` to select DLLs by game version or game assembly hash.
- **While Keel is on, it is the only loader:** an Anchor Chain or Alpine preloader that is still installed does not start, so
  your mod is never started twice.

## 1. A plain BepInEx plugin (recommended)

```csharp
[BepInPlugin("com.you.mymod", "My Mod", "1.2.0")]
[BepInDependency("com.someone.library", "2.0.0")]          // hard dependency, 2.0.0 or newer
[BepInDependency("com.someone.extras", BepInDependency.DependencyFlags.SoftDependency)]
[BepInIncompatibility("com.someone.othermod")]
public class Plugin : BaseUnityPlugin
{
    private void Awake() { /* ... */ }
}
```

The same DLL works when a player copies it into `BepInEx\plugins` instead; Keel then sees the id is already running and
leaves the mod-folder copy alone. `Logger`, `Config` (`BepInEx\config\<id>.cfg`) and `Info` work as usual, and Keel adds
the plugin to `Chainloader.PluginInfos`, so other plugins find it the BepInEx way.

## 2. An Anchor Chain mod

Write it as Anchor Chain describes: `[ACPlugin]` on an `IAnchorChainMod`, with `[ACDependency]` / `[ACIncompatibility]`. Keel starts it.

**Same as under Anchor Chain**

- Every DLL is loaded and every mod created before the first one starts
- Only public plugin classes count
- `TriggerEntryPoint` is called through the interface, so an explicit implementation works
- `AnchorChainLoader.FindFile` works
- `[ACConfig]` works:
  - your defaults: `<id>.ini` in your mod folder; without that file the mod does not start
  - the player's copy: `<id>_user.ini` in `StreamingAssets/ACConfigs`; new keys are merged in
  - `[AnchorChain.ResetValues]` is applied once

**Different under Keel**

| | Keel | Anchor Chain |
|---|---|---|
| `before` / `after` names a plugin that is not there | your mod still starts, they only set the order | your mod does not start |
| `[ACIncompatibility]` | keeps your mod out only when the named mod is installed | drops every mod that declares one (a bug there) |

- Only mod folders that are switched on are loaded

**Good to know**

- Players need no Anchor Chain item: Keel ships its library, and uses a subscribed copy when there is one
- A DLL with both `[ACPlugin]` and `[BepInPlugin]` runs through its Anchor Chain entry only
- The report lists the DLLs Keel left out on purpose (its own and Anchor Chain's `AnchorChain.dll` / `AnchorChain.Preloader.dll`)

## An optional order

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

## Build your mod in CI

[`Keel.ModLoader`](https://www.nuget.org/packages/Keel.ModLoader) on nuget.org brings what a mod compiles against (since Keel 0.9.1):

| Package | Brings |
|---|---|
| `Keel.ModLoader` | Anchor Chain's library (`[ACPlugin]`, `IAnchorChainMod`), Keel's public API, HarmonyX 2.9.0 (the version players run) |
| [`SeaPower.GameLibs`](https://www.nuget.org/packages/SeaPower.GameLibs) | the game's DLLs with Unity and Noesis, by Triassic Games; its version is the game's |

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>10.0</LangVersion>
    <!--Same source, same DLL in every folder and at every commit-->
    <PathMap>$(MSBuildProjectDirectory)=/_/</PathMap>
    <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
    <DebugType Condition="'$(Configuration)' == 'Release'">none</DebugType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Keel.ModLoader" Version="0.10.0" />
    <PackageReference Include="SeaPower.GameLibs" Version="0.9.3" />
  </ItemGroup>
</Project>
```

- **Compile-only**: your build output holds your own DLL, nothing else
- Remove the old `<Reference>` lines with a `HintPath` to these DLLs
- **A plain BepInEx plugin** (`[BepInPlugin]`) also needs BepInEx, which lives on its own feed: `nuget.config` next to your project
  ```xml
  <configuration>
    <packageSources>
      <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
      <add key="BepInEx" value="https://nuget.bepinex.dev/v3/index.json" />
    </packageSources>
  </configuration>
  ```
  and both of these in the project (`BepInEx.Core` alone brings the older `BepInEx.dll` 5.4.20; 5.4.21 has the same public API as
  the 5.4.23.2 Keel installs):
  ```xml
  <PackageReference Include="BepInEx.Core" Version="5.4.21" ExcludeAssets="runtime" />
  <PackageReference Include="BepInEx.BaseLib" Version="5.4.21" ExcludeAssets="runtime" />
  ```

The GitHub workflow, `.github/workflows/build.yml`:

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
          path: "**/bin/Release/netstandard2.1/*.dll"
```

A small working mod: [nuget/sample](../nuget/sample).

### Reproducible builds

With the project file above, anyone can rebuild your mod from its source and compare the SHA-256 with your DLL. By default they
cannot: even a Release DLL holds the full path of its PDB on the PC that built it, and the Git commit.

- **Same SDK everywhere**: another SDK can bring another compiler, and so other bytes. `global.json` next to your project (the workflow
  above reads it) names one:
  ```json
  { "sdk": { "version": "8.0.423", "rollForward": "disable" } }
  ```
- **Exact package versions**, no `*` or ranges
- **Release has no PDB** (`DebugType` none): no path and no PDB hash in the DLL. Debug builds keep theirs
- **No Git commit in the DLL** (`IncludeSourceRevisionInInformationalVersion` false): else a build from a source zip or another commit differs
- **Upload the DLL GitHub built**: put the file from the workflow run's `mod` artifact on the Workshop, not one you built again on your PC
- **Check it**: clone your repo into two folders, run `dotnet build -c Release` in each and compare the hashes (`Get-FileHash` or `sha256sum`)

## Select DLLs by game build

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

## Start early (opt-in)

On the 3D globe build Keel starts mods after the game's start-up load screen (mods started during it can keep the unit data
from loading or crash in Noesis). If your mod is safe there and needs to run while the game loads, ask for it. Either one:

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

## Compat packs

A compat pack is a mod pack that keeps other authors' DLLs working on a new game build: its code looks at every DLL of a pass
before Keel checks, plans or loads anything, and keeps a DLL out, or hands Keel an adapted copy of a DLL it claimed. The published
file is never changed. (Not to be mixed up with a mod's startup helper, `[Keel] Prepare=`, further down.)

- **Declared in the compat pack's DLL** (read by the scanner, nothing of it runs before the player trusts it), no reference to Keel needed:
  ```csharp
  [assembly: AssemblyMetadata("Keel.CompatPack", "MyPack.Compat")]          // public type, public parameterless constructor
  [assembly: AssemblyMetadata("Keel.CompatPackId", "my.pack.compat")]       // letters, digits, '.', '_', '-'
  [assembly: AssemblyMetadata("Keel.CompatPackFailClosed", "true")]           // optional, see below
  [assembly: AssemblyMetadata("Keel.Claim", "<SHA-256 of the published DLL>|native=<SHA-256 of Seapower-Scripts.dll or *>|fallback=hold")]
  ```
  - one `Keel.Claim` per DLL the compat pack may replace; `native=` is the full hash (a short one is refused), `fallback=` is `hold`
    (keep it out) or `original` (load it as published) for when Keel cannot use the compat pack's copy
  - on another game build than `native=` names, Keel applies the fallback itself and does not ask the compat pack about that DLL
- **The player opts in to the exact file, in the game:** before the mods start, a game message box (`MESSAGE · Keel`) names each
  compat pack that is not trusted for this file: its hash, how many DLLs it may change, how many mods wait for it.
  - **Trust**: allows the pack's changes; it runs now. **Play without**: the mods start unchanged, this start only. **Later** or X:
    nothing of it runs (a FailClosed pack's mods stay held).
  - during a blocking start the game cannot draw the box: the pass holds as usual, and the box after the pass says so
  - after the pass a second box says what compat packs changed and held (*Caution: modified mods running*); it shows again only when
    that changes (`BepInEx\Keel-compat-seen.txt`), and every time a FailClosed pack stopped the mods
  - the report (Ctrl+Shift+K) shows a waiting compat pack as a card at the top: what it changes, the mods it holds, its SHA-256,
    **Trust** and **Play without** (the game starts again once without the pack) Trust writes `CompatPackId=SHA-256` into
  `[Loading] TrustedCompatPacks` in `BepInEx\config\dev.sewerlabs.seapowerkeel.cfg`; it runs from the next start or Mods menu reload.
  Every update of the compat pack changes its SHA-256 and needs a new Trust. A pack's installer does not write this entry: the yes is
  the player's. `[Loading] DisabledCompatPacks` takes ids.
- **What players see** (the test pack in the test VM):

  | Before the mods start | In the report |
  |---|---|
  | ![Question box: compat pack not trusted](https://raw.githubusercontent.com/SEARATS/sp-media/main/sp-rats-keel/docs/pictures/compat-packs/question-box.png) | ![Report card: waiting for your OK](https://raw.githubusercontent.com/SEARATS/sp-media/main/sp-rats-keel/docs/pictures/compat-packs/report-card.png) |
  | **After the start, mods changed** | **After the start, the pack did not run** |
  | ![Caution box: modified mods running](https://raw.githubusercontent.com/SEARATS/sp-media/main/sp-rats-keel/docs/pictures/compat-packs/caution-box.png) | ![Held box: a compat pack did not run](https://raw.githubusercontent.com/SEARATS/sp-media/main/sp-rats-keel/docs/pictures/compat-packs/held-box.png) |
- **The contract** (BCL types only, found by reflection):
  ```csharp
  public void BeginPass(IReadOnlyDictionary<string, object> pass);
  public IReadOnlyDictionary<string, object> Prepare(IReadOnlyDictionary<string, object> dll);
  ```
  - `pass`: `ContractVersion` (int, 1), `GameManagedPath`, `GameVersion`, `NativeModuleSha256`, `CacheRoot` (`BepInEx\cache\Keel-compat\<CompatPackId>`,
    made by Keel), `Dlls` (every `dll` of the pass, mod-list order then file name), `LoadedAssemblyNames` (string[]), `Reload` (bool)
  - `dll`: `OriginalPath`, `Sha256OfOriginal`, `FolderPath`, `FolderLabel`, `AssemblyName`, `Claimed` (bool), `IsLibrary` (bool),
    `Plugins` (each `Guid`, `Name`, `Version`, `Kind`, `TypeName`; empty for a library)
  - the answer (null = `Unchanged`): `Decision` = `Unchanged`, `Use`, `KeepOut` or `Skip`; `Path` (for `Use`); `Audit` and `Reason`
    (for the report); `LoadFirst` (string[]: images Keel loads right before this DLL; a validated image in the cache folder also
    replaces its published file in Keel's by-name lookup, even when that DLL's own entry is kept out; when the same claimed DLL
    is in several folders, the copy beside the asking DLL, or the first offered when the copies are the same file, is the source);
    `Warn` (string[]: lines for the report)
  - `BeginPass` runs on the main thread (load what you need here); each `Prepare` runs on a worker while the game keeps drawing
    (during a blocking start the game waits, and so does Keel). A call over 30 s ends the compat pack for that pass: Keel uses none of
    its copies from that pass, because the worker cannot be stopped and may still be writing
  - `Keel.SourceOf(Assembly)` (by reflection) gives the published file an assembly was prepared from, else null
- **What Keel checks before it uses a copy** (`Use`, and every `LoadFirst` file in the cache folder): the DLL was claimed, the copy is
  in `CacheRoot`, the published file did not change, the copy has the same assembly name and version and the same plugins (id,
  kind, class, version, dependencies, early start), it references nothing beyond the published file's references, the game's
  `Managed` folder, BepInEx core and the compat pack's own folder, and no assembly of that name is loaded yet. Any failure applies the
  claim's fallback. `Use` on a DLL that was not claimed is refused (it loads as published, and the report says so).
- **Authors can say no to copies:** a mod DLL with `[assembly: AssemblyMetadata("Keel.NoCompatPack", "true")]` is never replaced by a
  compat pack's copy (a claim on it gets its fallback, a load-first copy of it is refused, and the compat pack is not asked for one). A
  compat pack may still keep it out; the report shows who did and why.
- **Keel checks the copy again when it loads it:** the SHA-256 it validated must still match, else that load fails and the report says the
  file changed after Keel checked it.
- **`KeepOut` and `Skip` work on any DLL**, claimed or not: the plugin is NOT STARTED (or SKIPPED) with "Held by <pack>: <reason>".
  A held DLL, plugin DLL or library, also leaves Keel's by-name lookup, so a mod that references it does not get the held file
  (unless a validated copy already took its place there); a library is also listed with the DLLs left out. The same applies when
  a claim's `fallback=hold` keeps a DLL out.
- **FailClosed:** when a compat pack that declares it does not run (not trusted, switched off, held after a crash, cannot be loaded,
  `BeginPass` threw, a call timed out), no plugin from the mod folders starts in that pass, and the report says how to play
  without the pack (switch its folder off). Without FailClosed only the claims' fallbacks apply.
- **Seen in the report:** a prepared plugin keeps its published SHA-256 line and gets `changed by <pack>: <audit>; image SHA-256 ...,
  from <path>` (without `: <audit>` when there is none), and a `loaded first:` line with the SHA-256 Keel validated for each
  load-first file; each compat pack gets a note with its trust, its time and what it did.
- **Crashes:** Keel marks every compat pack call in its journal. A game that dies inside one is put on the compat pack when no game frame
  ran during the call (`BeginPass`, a call during a blocking start, or any call while no mod runs yet, as at start-up) or when the compat pack's code is the highest mod code on the
  crash's stack; otherwise the usual blame applies, because the game and its running mods go on during a worker call. A held
  compat pack stays out until its file changes; the crash window names it and lets the player keep it on. A mod that crashes while
  running as a copy is held until that copy changes.

## Prepare startup data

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

## Required Workshop items

A mod that needs another Workshop item (a library mod it depends on) names it in its `_info.ini`, one line per item:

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

## The game-version check

- Your `_info.ini` names an older game version: the report can also name your Harmony targets and lookups whose game code changed ([method history](method-history.md))
- Check those lines first when you update a patch for a new game build

Before a DLL is loaded, Keel checks every type, method and field it uses from the game's assemblies against the running
build (the same check as `modtool compat`):

- **A type of your mod derives from, implements or has a field of a type this build lacks**: the DLL is not loaded.
  Loading it would make Unity's ECS start-up throw while it walks all types, and then no mission loads for anyone.
  Keep such types out of the DLL for the other build (see `docs/both-versions.md` in the workspace).
- **A method or field use this build lacks**: a warning in the report. Fine if your mod checks the build before that code
  runs; otherwise that part throws.
- **A type or method looked up by name that this build lacks**: a warning in the report. Keel reads `[HarmonyPatch(typeof(X), "Name", ...)]`,
  `AccessTools.Method/Field/...(typeof(X), "Name")`, `AccessTools.Method("Ns.X:Name")`, and the literal name in
  `AccessTools.TypeByName`, `Type.GetType` and `Assembly.GetType` (an internal class is usually reached this way; the Type is
  followed into later `AccessTools` calls through a local variable or a static field). Names built at run time and
  `TargetMethod()` are not checked, and neither is whether a transpiler still matches the target's code. A mod that tries
  several names on purpose (one per game build) will show a warning for the ones that miss; that is expected.

Players can switch to `Strict` (any missing use or patch target keeps the DLL out) or `Off` in `BepInEx\config\dev.sewerlabs.seapowerkeel.cfg`.

## Audio: Keel Audio

- **Every sound of the game by name, for every mod**: observe ship, aircraft and weapon loops, effects, voice lines, radio,
  music and interface sounds, react to game events (alerts, missiles inbound, hits, fire, flooding), add a bus with its own
  slider, load and play clips; replace, mute, shape, layer or take over the game's own sounds; speak lines on one shared
  speech net. Reference `SeaPowerKeel.Audio.dll` from Keel's folder: [audio.md](audio.md)
- Several sound mods then work side by side, and a game update that moves a sound is fixed once in Keel

## Standing down: your mod runs but does nothing for now

- **Tell Keel when your mod switches itself off** (another mod does the same job, a part it needs is missing). Without it the
  report says `RUNNING` and the player looks for the fault in vain
- Shown as **`STANDING DOWN`** with your reason: the report window and `Keel-report.txt`, the log, and an amber line on the main menu
  card. It is not an error: no crash report names your mod for it

```csharp
Keel.StandDown("your.plugin.guid", "R.A.T.S. Radio 1.x has these features itself. Update it to use this mod.");
Keel.Resume("your.plugin.guid");      // works again
```

- One plain sentence that also says what the player can do; call it on the game's main thread, during the start or later
- Decide it when you can really know: a mod that starts after yours is not there yet in your entry point
- `Keel.IsRunning(guid)` is false for a mod that stands down; mods that depend on it still start
- Keel absent or older: call it by reflection, then nothing happens there

```csharp
Type keel = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "SeaPowerKeel")?.GetType("SeaPowerKeel.Keel");
keel?.GetMethod("StandDown", new[] { typeof(string), typeof(string) })?.Invoke(null, new object[] { guid, reason });
```

## Errors

Keel's next release adds optional runtime diagnostic scopes (on `main` now):

```csharp
var plugin = Keel.ForPlugin(new PluginId("your.plugin.guid"));
using (plugin.BeginActivity(ActivityKind.SettingsRebuild, "Advanced page", "Refresh interval"))
{
    RebuildPage();
}
```

- `PluginActivity` binds the owner once; `BeginActivity` takes an `ActivityKind` (or your own enum, recorded as `Other`
  with its name first in the detail) and any number of detail strings
- `Keel.TrackActivity(ActivityContext)` is the same for lower-level callers
- Never throws: a blank plugin id, an unknown kind or a `null` context gives a scope that writes nothing
- The journal line is flushed before the operation starts and again when the scope is disposed; nested scopes keep both owners
- Tabs, line breaks and backslashes in details are written escaped (`\t`, `\r`, `\n`, `\\`), so a detail cannot fake a record
- Details are cut at 200 characters
- **Meant for rare operations** (a settings page rebuild, a menu action, a scene change), not per-frame code:
  - Keel writes at most 20 activities per second and 5000 per game session; past that a scope writes nothing
  - the crash report shows only the last 32 anyway
- If native code ends the game without a usable stack, the watcher and the next start's report show the last activity
  - context only, not proof of cause: it never holds a mod out by itself
- No player-entered values, credentials or other private data in a detail
- Keel absent or older: find the method by reflection and use a no-op scope

For tools (call on the game's main thread):

- `Keel.GetUiState()` returns a `KeelUiState`: `Version`, `StartupComplete`, `ReportOpen`, `WaitingFor`
- `Keel.SetReportOpen(bool)` opens or closes the report window (several calls in one frame all count)
- `Keel.GetReport()` returns the report text, without writing `Keel-report.txt`
- Keep inspection available, block UI-changing actions while startup is incomplete or the report is open

Keel starts plugins one at a time. One that throws while starting is marked `FAILED` and the next one starts. Exceptions
your mod throws later (from `Update`, Harmony patches ...) are counted against it by its namespaces in the stack trace and
shown in the report (Ctrl+Shift+K, `BepInEx\Keel-report.txt`), and the log gets a line naming your mod with the stack
trace. Ask players for `BepInEx\Keel-log.txt` (or `Keel-log.1.txt` for the session before): every line there has the time
of day and the seconds since the game started.
