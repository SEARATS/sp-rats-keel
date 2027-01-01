# Keel: building and layout

How to test a change (offline checks, test VM, game run): [how-to-test.md](how-to-test.md).

```
dotnet build src/SeaPowerKeel/SeaPowerKeel.csproj -c Release          # -p:Deploy=true copies it into StreamingAssets\SeaPowerKeel
dotnet build src/SeaPowerKeel.Audio/SeaPowerKeel.Audio.csproj -c Release  # a part of Keel; -p:Deploy=true puts it next to SeaPowerKeel.dll
dotnet build src/SeaPowerKeel.Stub/SeaPowerKeel.Stub.csproj -c Release
```

- `-p:GameDir=...` for another install.
- Run `git submodule update --init` first: Keel is built against [its contract with the parts](keel-parts.md) in `external/keel-contract`.
  Packaging also takes the parts and the [method history snapshots](method-history.md) from there; what is not cloned is skipped with a warning.
- `tools/package.ps1` (or `python tools/modtool.py package keel --yes` in the workspace) stages `dist\SeaPowerKeel\` for the Workshop. Page text and picture are in `workshop/`.
- Local packaging and GitHub's release check use the same SHA-256 pins in
  `tools/refs.ps1`. Packaging generates a compile-time Noesis reference from the
  official `Noesis.GUI` 4.0.1 NuGet package with Sea Power's Unity assembly
  identity. The reference stays under `obj/`. The Options tab uses the game's
  Noesis runtime.
- `tools/pack-nuget.ps1` builds the NuGet package `Keel.ModLoader` into `dist\nuget` and a sample mod against it; it publishes nothing
  (`.github/workflows/nuget.yml` does, with each GitHub release).
- `tools/offline-check` runs Keel's scanner, game-version check and planner over mod folders on disk against a game build's `Managed` folder, without the game:

```
dotnet run -c Release --project tools/offline-check -- "<Managed>" "<Sea Power>\BepInEx\core" "<steamapps>\workshop\content\1286220"
```

Pass `--game-version 0.9.3-261116` before the folders to check version rules.
Hash rules use `Seapower-Scripts.dll` from the supplied `Managed` folder.

Keel's own tests (the scanner, entry point, start order, `[ACConfig]`, Anchor Chain hand-over ... on stand-in mods and a stand-in `IniHandler`; no game needed), and the check that the game's real `IniHandler` has what `[ACConfig]` needs (one build per run):

```
dotnet run -c Release --project tools/offline-check -- --selftest "<Managed>" "<Sea Power>\BepInEx\core"
dotnet run -c Release --project tools/offline-check -- --inicheck "<Managed>"
```

Whether a game build still has every game part [Keel Audio](audio.md) hooks or reads (run it after each game update):

```
dotnet run -c Release --project tools/offline-check -- --audiocheck "<Managed>"
```

## Layout

| Path | What |
|---|---|
| `src/SeaPowerKeel/` | The loader (`SeaPowerKeel.dll`) |
| `src/SeaPowerKeel/<Topic>/` | The loader's parts, one folder and namespace each (below) |
| `external/keel-contract/` | What Keel and [its parts](keel-parts.md) build against (`SeaPowerKeel.Contract.dll`), its own repository |
| `external/keel-mod-manager/` | A part: the mod manager (`SeaPowerKeel.ModManager.dll`), Keel's page for the game's Mods menu, [its own repository](https://github.com/SEARATS/keel-mod-manager) with its own tests |
| `src/SeaPowerKeel.Audio/` | A part: [Keel Audio](audio.md) (`SeaPowerKeel.Audio.dll`): the model and services at the root, `Game/` every hook and lookup in the game, `Observing/`, `Playing/`, `Clips/` |
| `src/SeaPowerKeel.Stub/` | The starter file for `BepInEx\plugins` |
| `src/SeaPowerKeel.Patcher/` | The takeover patcher |
| `src/SeaPowerKeel.Setup/` | `KeelSetup.exe` |
| `src/SeaPowerKeel.Watcher/` | `KeelWatcher.exe`, the crash window |
| `anchor-chain/`, `lib/` | Anchor Chain's source and library (MIT) |
| `nuget/` | The NuGet package for mod authors and its sample mod |
| `tests/SeaPowerKeel.Tests/` | Unit tests (xUnit) for the pure logic, folders as in `src/SeaPowerKeel/`; `dotnet test tests/SeaPowerKeel.Tests` |
| `tools/` | Packaging, BepInEx download, offline check, loading-window preview |
| `examples/` | Small mods to copy; `docs/modding/` takes its code from them. `tools/build-examples.ps1` builds them against the package, `tools/check-guides.ps1` checks the guides' links and code |
| `docs/` | Loading window, code signing policy, [for mod authors](for-mod-authors.md) |
| `workshop/` | Workshop page text and pictures |

## The loader's folders

One folder per topic, its namespace named after it (`SeaPowerKeel.Crash` ...). `KeelHost`, the public API (`Keel`, `ActivityContext`, `KeelUiState`) and `Loading/` keep their namespaces.

| Folder | What |
|---|---|
| *(root)* | `Keel.cs` (public API, KeelHost's fields, Awake, Update), `KeelHost.<Topic>.cs` (its parts), `MenuCards.cs`, log, names, model, game state |
| `Startup/` | Early start, load-screen gate and end, takeover, Mods menu restart |
| `Discovery/` | Mod folders, the mod list and its guard, the scan, manifests, versions, required items, mod profiles, Steam's pages, pack check |
| `Checks/` | Each DLL against the game build: preflight, method history, preparations |
| `Running/` | Start order (planner, sequencer) and the runner |
| `Parts/` | Keel's parts: their manifests, their order, their start, and what Keel lends them (`PartHost`) |
| `AcBridge/` | Anchor Chain mods: entry, configs, loader shim |
| `Crash/` | Crash catcher, guard, crash text and JSON |
| `Reporting/` | The report's facts and format |
| `UI/` | What's new, compat dialog, Options tab, palette, device input |
| `Loading/` | The loading window |
