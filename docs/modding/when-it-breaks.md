# When something breaks

Start with Keel's report: Ctrl+Shift+K in the game, or `BepInEx\Keel-report.txt`. It has every mod, its state and the reason.

## My mod does not start

| The report says | Means | Look at |
|---|---|---|
| nothing, your mod is not in it | its folder is not ticked in *Mods*, or the DLL has no public plugin class | the mod list, `[BepInPlugin]` or `[ACPlugin]` on a `public` class |
| `NOT STARTED` | a dependency is missing or too old, another mod excludes it, or the DLL would stop missions from loading | the reason next to it |
| `SKIPPED` | left out on purpose: a second copy, or switched off | is an older copy in another folder or in `BepInEx\plugins`? |
| `FAILED` | it threw while it started | the exception in `BepInEx\Keel-log.txt` |
| `ERRORS` | it runs, but it threw once or more | the same log; Keel names your mod at each exception |
| `STANDING DOWN` | the mod says itself that it does nothing for now | its reason |
| `RUNNING`, but nothing happens | your patch is on a method the game does not call there | log a line in the patch and see whether it comes |

- One mod that fails does not stop the others
- Exceptions thrown later, in `Update` or a patch, count against the mod whose namespace is in the stack trace: give your mod a namespace of its own

## The logs

| File in `BepInEx` | What |
|---|---|
| `Keel-log.txt` | every line of the game, BepInEx and all mods, with the time and the seconds since the start; `Keel-log.1.txt` is the session before |
| `LogOutput.log` | BepInEx's own log, without times. Lines from Unity's `Debug.Log` may be missing there: look for those in `Keel-log.txt` |
| `Keel-report.txt` | the report |
| `Keel-crash.txt` | after a crash: what ran, and which mod it points to |

Ask players for *Save logs* in the report window: one zip on their desktop with all of it. Its paths contain their Windows user name.

## A new game version is out

1. Build against the new [`SeaPower.GameLibs`](https://www.nuget.org/packages/SeaPower.GameLibs). The compiler finds what is gone from the code you call
2. Start the game and read the report. It finds what the compiler cannot: Harmony targets and names looked up as text
3. Does your `_info.ini` still name the older version? Then the report can also name the patched methods whose code changed
   ([method history](../method-history.md)). Check those first
4. Play a mission, then raise `[Compatibility]` in `_info.ini` and upload

## What Keel checks before it loads your DLL

Keel looks up every type, method and field your DLL uses from the game:

| This build lacks | What happens |
|---|---|
| a type yours derives from, implements or has as a field | the DLL is not loaded: loading it would keep every mission from loading, for everyone. Put such types into a [DLL of their own per game version](how-to.md#ship-one-dll-per-game-version) |
| a method or field you call | a warning. Fine when your mod checks the version first, otherwise that part throws |
| a type or method you look up by name | a warning. A mod that tries several names on purpose shows one for each miss |

- By name means `[HarmonyPatch(typeof(X), "Name", ...)]`, `AccessTools.Method/Field/...(typeof(X), "Name")`, `AccessTools.Method("Ns.X:Name")`, and
  the text in `AccessTools.TypeByName`, `Type.GetType` and `Assembly.GetType`, also when the type goes through a local variable or a static field
- Not checked: names put together while running, `TargetMethod()`, and whether a transpiler still fits the code it changes
- Players can choose `Strict` (anything missing keeps the DLL out) or `Off` ([settings](../settings.md))

## The game crashed

- The next start names the mod whose code was running and keeps it out until its DLL changes. So a new build of yours starts again by itself
- That can hit the wrong mod: it is the one whose code was on the stack, not always the one at fault
- While you test on purpose: *Let held mods run* in the report window, or `Loading.HoldOutCrashers = false`

## Leave a note for the crash report

A crash in the engine often leaves no stack. Note what your mod is doing before something rare and risky, and the report shows the last notes:

```csharp
var plugin = Keel.ForPlugin(new PluginId("com.you.mymod"));
using (plugin.BeginActivity(ActivityKind.SettingsRebuild, "Advanced page", "Refresh interval"))
{
    RebuildPage();
}
```

- Take an `ActivityKind` or an enum of your own, then any number of short texts, each cut at 200 characters
- For rare things: a page rebuilt, a menu action, a scene change. Not every frame: Keel writes at most 20 a second and 5000 a session
- It never throws and never holds your mod out by itself. Nested notes keep both owners; `Keel.TrackActivity(ActivityContext)` is the same for
  lower-level callers
- Nothing private in it: no text the player typed, no passwords
