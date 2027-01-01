# Compat packs

A compat pack is a mod pack that keeps other authors' DLLs working on a new game build: its code looks at every DLL of a pass
before Keel checks, plans or loads anything, and keeps a DLL out, or hands Keel an adapted copy of a DLL it claimed. The published
file is never changed. (Not to be mixed up with a mod's startup helper, [`Prepare=`](how-to.md#read-files-during-the-splash).)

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
    **Trust** and **Play without** (the game starts again once without the pack)
  - **Trust** writes `CompatPackId=SHA-256` into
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

