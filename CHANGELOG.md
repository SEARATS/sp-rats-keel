# Changelog

## Unreleased

### For players

- **A mod your mods need is missing or too old? Keel says so and gets it**: a message at the main menu, one click on *Get it*
  - why: such a mod just did not start, and one small line on the Keel card was all you saw
  - Keel subscribes, shows how far the download is, switches the mod on and offers the restart
  - names who needs it, and both versions when yours is too old
  - also for mods without code, which said nothing at all before
  - the same button on the Keel card, in the report and in the new Mods menu, where *Fix all* gets everything that is missing
  - *Don't ask again* if you want to play without it
- **Reload in the Mods menu also starts mods that were waiting for the one you just added**
  - why: Keel only looked at the new mod, the one that needed it stayed out until a restart
- **A new Mods menu**: the whole page shows your mods, made for finding, checking and repairing a long list
  - why: the game's list says little about a mod, and what it needs you had to know yourself
  - every row says whether the mod runs, what it needs, its version, date and size; search and filters on top
  - open a row for pictures, change notes, the Workshop page, its files and settings, and who needs it
  - *Fix all* switches on what is needed and moves it above; *Sort* only moves, also by the order mods declare as optional; both show first what they would do, *Undo* takes it back
  - a load order warning in the report has a *Sort* button that opens it
  - drag a mod by its grip, or use Top, Up, Down, Bottom; switching off a mod others need asks first
  - says when two mods bring the same file, and whose the game uses
  - *Folder* on every mod opens its folder; *Mods folder* and *Workshop folder* open the ones all mods are in
  - do not like it? *Normal menu* on the page, or *Use Keel's mod manager* in Options > Keel, brings the game's own page back
- **Start with a mod profile**: Keel uses the profiles you save in the game's Mods menu when the game starts
  - why: the game can save and load them, but only by hand in that menu, after it has loaded your mods once
  - Keel stays on without switching on a local mod that shares its Workshop number or its DLL folder name
  - *Ask me which profile*: a window lists your profiles while the game loads, one click starts with it
  - *Always: <profile>*: every start uses that one, without a question and without a second load
  - choose it under Options > Keel or on the new Mods menu page; off until you do
  - on that page, choosing a profile first shows what it switches on and off and which of its mods are not installed; *Rename* gives it another name
  - after a Restart from the Mods menu the list you just made is kept for that start
  - What's new does not call mods gone or new when you only switched the profile
- **Sliders on Keel's Options tab show their handle at full**
  - why: the slider was wider than its place, so its right end was cut off, and at 100 % the handle with it
- **New sound extra: *Everything goes quiet in pause*** (Options > Keel > Sound extras, off until you tick it)
  - no sound while the game is paused, and each goes on where it stopped
  - why: the game's own *Mute Sound When Paused* leaves voice lines, radio calls and mod sounds playing
- **The Audio section is now two**: *Mod volumes* has one slider per mod with its own sounds, *Sound extras* has Keel's extras
  - why: "Audio" read like the game's own Audio tab, and a mod's slider looked like a second copy of it
- **The tooltip of an added volume slider names the sound**, not the mod's DLL file
- **Mods no longer stay off after a start on Linux**: now and then Keel's start stopped before the first mod, and nothing loaded
  - why: Keel asked the system for the game's program name, and under Proton that can fail; it uses the name BepInEx already has
- **A click no longer hides the loading window**: it stays until every mod has started
  - its setting *ClickHides* is gone

### For mod authors

- **New guides for mod authors** ([start here](docs/for-mod-authors.md)): your first mod step by step, recipes, every interface, moving a mod to Keel, when something breaks
  - why: there was one long page, and nothing that took you from an empty folder to a mod in the game
  - what is planned and not there yet says so
- **Two example mods to copy**: [Play Clock](examples/play-clock), a BepInEx plugin, and [Missile Bell](examples/missile-bell), an Anchor Chain mod on Keel Audio
- **Keel Audio is in the NuGet package**: a mod that uses it builds without a copied DLL, on GitHub too
  - with the texts your editor shows while you type

### Under the hood

- **The guides cannot show code that no longer builds**: every pull request builds the example mods and compares the guides' code and links
- **No release without a clean virus scan**: GitHub checks every release with the one scan all our repos share (sp-actions) and saves the result on the release; if one is flagged or has no result, or there is no file to check, the release becomes a draft again and nothing goes to nuget.org
- **Keel starts its parts by their manifests** ([docs/keel-parts.md](docs/keel-parts.md)): Keel Audio and the mod manager are the first two
  - why: each part was named in the loader's code and used its internals, so none could be built or changed on its own
  - a part knows only the contract (`SeaPowerKeel.Contract.dll`), says what it requires, and starts after it
  - one that cannot start leaves Keel and the other parts running; the report lists the parts and says why
  - the Keel card turns amber and counts the parts that are off
  - a part that fails while starting leaves nothing running in Keel, and a broken report section or options row costs only itself

## 0.10.0 - 2026-12-27 - Keel Audio, a What's New you can skim, Disable All Mods in the same start

### For players

- **Keel's Options tab shows an Audio section** with one slider per sound bus a mod adds, and two extras, off until switched on:
  - music from mod folders: tracks in a mod's `keel-music/<group>/` folder play among the game's own, the first menu track too (it starts before Keel)
  - an own slider for sonar and sea life (the game ties them to its Environment slider)
- **What's New in the report is easier to read**: each point is one short title, its *+* button opens the details
  - why: every note was one flat grey list, a big update was a wall of text
  - a mod shows its first three points, its *Show all* button the rest under the author's headings
  - notes for mod authors stay folded until you open them
  - after several updates each one stands under its version or day
  - `Keel-report.txt` and the log use the same layout
- **A mod that does nothing for now is shown as STANDING DOWN, with its reason**: in the report, the log and as an amber line on the Keel card
- **Disable All Mods works in the same start**: after a start that did not finish, Keel starts none of the mods you just switched off
  - why: Keel read the mod list before the game asked, so the mod that broke the last start ran once more
  - the same for mods you disable in the game's version question
  - the card counts them as skipped, the report names them
  - What's new does not call them gone, and still names an update that may have broken the last start
  - a mod that was already running at your answer is named too: it is fully gone only after a restart
  - Keel no longer starts the mods behind an open question of the game (it did after 3 minutes), also when the game froze for minutes before it asked
  - a mod that shares a library with one you switched off still starts, with its own copy (Sensor Views without Radio)
  - no library is taken from a mod folder that is off, compat packs do not see it either
  - the card counts two copies of one mod as two, and an error of one stays when the other goes off
- **The loading window waits with you**: while the game or Keel asks you something during the start, it says "Waiting for your answer"
  - why: at the question whether to disable all mods it said "Still loading" and counted the seconds since the last message
  - that time no longer counts towards its 5 minutes (`Loading window.LongestSeconds`), so the Keel card comes up also after a long wait
- **A mod that needs an early-starting mod no longer stays out**
  - why: Keel looked for the needed mod only among those still waiting to start
  - a mod that does not work together with a running one stays out, also after a Reload
- **What's new shows a mod's own version**, not the one of a library in its folder
  - why: Keel took the first DLL of the folder; with R.A.T.S. Rigging in it, a mod like RTB Highlight 0.1.0 showed as 1.1.0
- **After a Reload the report and the card say what needs a restart**
  - a mod you switched off and on again counts as a problem on the card, not as skipped
  - switching off a mod that others need names them (Radio off with its copy of Rigging: Sensor Views)
  - switching one mod on again no longer removes another mod's copy from the report
  - a mod that needs a newer version than the one running does not start, the report names both versions

### For mod authors

- **Keel Audio: the game's whole sound for mods, by name** (`SeaPowerKeel.Audio.dll` next to Keel, [docs/audio.md](docs/audio.md))
  - 45 sound points (units, weapons, effects, environment, weather, voice, radio, music, interface, video): observe when each starts, changes and stops
  - 28 game events (alerts, orders, air operations, weapons, hits, threats, fire, flooding, repair, loss)
  - buses with their own slider, the game's sound state, one shared clip cache, playing a clip at a place or on a unit
  - why: sound mods each patched the game on their own; one interface lets them work side by side and survive game updates
  - costs nothing until a mod asks: game parts are hooked only for the names a mod observes
  - replace, mute, shape, layer and take over the game's sounds, per point as far as the game lets Keel reach them
  - one speech net for every spoken line: priority, cut-in, stale lines, repeats, ducking of mod buses
  - speech channels, each with its own side (left, right, middle) and its own number of voices at once
  - a warning cuts a less urgent line, also one of its own speaker
  - `weapon.booster` is the drop weapons' own source (sonobuoys); a missile's booster is an effect, `effect.<booster effect>`
  - decoded clips that stay loaded while a mod builds a sound, sounds that play through pause, lines a cut-in never cuts
  - voice lines and radio sequences: replace their clips, mute them, or take them over and speak them yourself
- **A mod can say that it stands down** (`Keel.StandDown(guid, reason)`, `Keel.Resume(guid)`, [docs/for-mod-authors.md](docs/for-mod-authors.md#standing-down-your-mod-runs-but-does-nothing-for-now))
  - why: a mod that switched itself off was still shown as RUNNING, only the log said otherwise
  - works with any mod, also without a reference to Keel
- **`Keel.GetUiState().WaitingFor` names every open question of the start**, also the game's own message boxes; its texts are new, so test it for null, not for words
- **After a start that did not finish, no mod code runs before the player has answered** the game's question whether to disable all mods
  - `StartEarly` and `BlockingStart` mods start with the others in that one start, `Prepare` helpers and compat packs run after the answer

### Under the hood

- **Keel parts**: Keel loads DLLs next to it (Keel Audio first) before any mod; a missing or failing part is a note in the report, Keel runs on
- **Offline check `--audiocheck`**: every game part Keel Audio hooks or reads, looked up in a game build's `Managed` folder
- **Unity references** for builds and CI include the audio and web request modules (Keel Audio needs them)
- **Unit tests and self-test pass on Linux too**, and every pull request runs the unit tests on both systems
  - why: six tests and seven self-test checks expected Windows paths, and the self-test stopped there before its last 60 checks
  - KeelSetup's file work follows the system it runs on; on Windows and under Proton nothing changes

## 0.9.1 - 2026-12-22 - the mod list stays whole

### For players

- **Your mod list stays whole while Steam downloads**: Workshop mods the game cannot see yet keep their place and their tick (new setting `Loading.KeepModList`, default on)
  - why: the game lists only what Steam has ready at that moment and saves exactly that, so one Reload or Restart during a big download emptied the list
  - Keel's own Restart button and its switching on of required items saved the short list too
  - mods you unsubscribed and Steam deleted still leave the list; when Steam gives no clear answer, a mod stays in it
  - *Disable All Mods* after a start that did not finish switches off the missing mods too, however many are missing
- **Keel offers to put a lost mod list back**: when most of your mods are off or gone at a start, a message box asks *Restore* or *Keep this list*
  - why: a list emptied while Keel did not run was gone for good, order and ticks
  - Keel keeps a copy of the last whole list next to the game's `usersettings.ini` (`Keel-modlist.ini`)
- **Keel says which Workshop mods are missing, and why**: Steam still downloading, or no connection to Steam
  - most of them missing: a message box with what to do; a few: a line in the report
  - why: the report only said that the game did not list its mod folders
- **KeelSetup works from the command line**: `install`, `restore` and `status` (PR #56)
  - install and restore show what they change and ask first; `--yes` skips the question, `--dry-run` only shows
  - starter and patcher DLLs that were there before are kept and come back with restore
  - status says whether the installation is complete

### For mod authors

- **Build your mod with one NuGet package, `Keel.ModLoader`**: no copied DLLs, on any PC and in GitHub CI
  - brings Anchor Chain's library, Keel's public API and the HarmonyX version players run; compile-only
  - the game's DLLs come from Triassic Games' `SeaPower.GameLibs`
  - the license allows mods to reference it; guide: `docs/for-mod-authors.md`, "Build your mod in CI"
  - the guide's project file gives reproducible builds: same source, same DLL

### Under the hood

- **NuGet workflow**: every pull request builds the package and a sample mod against it; a published release puts it on nuget.org
- **Release check result stays in the Actions run**: it no longer writes a block into the release notes; a release text says what changed
- **#releases posts only the notes** (no install steps or checksum table) and can post a release again by hand
- Self-test `--inicheck` also looks for the game and Steam members the mod list guard uses; 47 new unit tests for its rules

## 0.9.0 - 2026-12-03 - just Keel, compat packs, startup prep, start early, Options tab

### For players

- **New name: just Keel** (Steam title *Keel - Sea Power Mod Loader*): shown as Keel in the game, the Mods list, the cards, the report, window titles and message boxes
  - why: the loader is for every Sea Power modder, not only the R.A.T.S. mods
  - plugin ids, folders and DLL names stay, so nothing changes for installs
- **Keel has its own tab in the game's Options menu** (Keel)
  - the settings players change: version question, game version check, broken patches, crashers, What's new, notices, report size, loading window, log
  - most apply at the next start (Keel reads them while the game starts); the rest stays in the config file
- **The game's version question no longer stops every start** (new setting `Loading.VersionQuestion`, default `Auto`)
  - why: most mods never update their `_info.ini` version line, so players clicked Ignore at every start
  - `Auto`: Keel answers Ignore when every listed mod is a code mod; Keel checks those DLLs against the running build and leaves out what does not fit
  - a data mod on the list (units, sounds, missions): the game still asks, Keel cannot check those
  - `Skip`: always Ignore; `Ask`: the game always asks, as before
  - the report names the mods Keel answered for
  - a Workshop item whose metadata misses the game version still gets no updates from the game: only its author can fix that
- **`StartEarly` mods start in the game's first frames**, one per frame, next to the game (they no longer hold it up)
- **The main-menu card no longer hitches the game once a second**
  - the type lookups are made once
  - the menu is measured on a screen-size change or a new scene, then every 10 s (a mod may add an entry later)
  - where the game's UI root has no size, the menu view is the frame
- **Main-menu card is smaller**, shows up to two changed mods
  - its × and a dismissed loading window leave a small Keel report button on the main menu; that button has its own ×
- **Out of memory blames no mod**: a crash with Unity's breakpoint (0x80000003) after the game logged a failed memory allocation holds no mod and says the game ran out of memory
  - why: the mod on top of the stack only asked for memory at that moment; Keel held Topographic Map that way (crash group 43)
- **A mod start fails only when it really broke** (PR #15): the entry point threw, or an exception escaped a plugin's Awake
  - a failed start: Keel takes off the Harmony patches the mod added in its constructor and entry point, and stops it
  - patches a plugin adds later (BepInEx `Start()`, coroutines) stay; restart the game to clear a failed mod fully
  - a mod that catches its own error and logs it (an optional feature) keeps running, marked with errors
  - errors logged during a start count for that mod only when its code is on the stack; game and Unity errors blame nobody
- **Broken patches at runtime also catch missing game types** (`RemoveBrokenPatches`)
  - a patch comes off only when owner and overload are clear; with several patched overloads Keel only names the mod
  - a mod that merely called a patched game method no longer hides the mod whose patch broke
  - mods sharing one DLL can use their plugin ID as Harmony ID so Keel tells their patches apart
- **Mod list read as the game reads it**: Keel now stops at `NumberOfModFiles` in `usersettings.ini`, like the game
  - why: leftover `ModNDirectory` lines past that count made Keel list and start mods the game itself had not loaded
- **The in-game report groups plugins by mod** (PR #13)
  - a mod with one DLL: one compact row
  - a pack with several DLLs: one header row that opens to its plugins; only packs with issues open by themselves
  - a closed pack still shows its issue count
  - Local or the Workshop id after the mod name; DLL names lined up at the right edge
- **The text report names each plugin's Workshop pack** (name and id)
- **Send report shows the board's answer** under the report number: a known problem and the version that fixes it, or a new one
- **Send report says first when a fix is out**: "Known problem, fixed in <mod> <version>: please update"
  - only when the crash is pinned on a mod and the board lists a fix newer than the installed version; sending stays possible
  - only the mod's name goes out for that; offline or slow (4 s) means no hint
- **Restart keeps the Linux launch options** (issue #4): under Proton, Keel's restart now starts the game inside Wine instead of through the steam link
  - why: the steam link started it without `WINEDLLOVERRIDES`, so BepInEx and Keel did not load after a restart
  - the restarted game no longer inherits Doorstop's `DOORSTOP_*` variables: with them Doorstop skipped the new game (also for installs outside Steam)
  - on Windows a Steam install still restarts through Steam
- **New install videos**: with KeelSetup, by hand and on Linux (Steam + Proton), linked from the Workshop page and README
  - why: the old video showed the old name; Linux players had no video

### For mod authors

- **Compat packs keep other authors' mods running on a new game build** ([for mod authors](docs/for-mod-authors.md#compat-packs)): a mod can declare code that looks at every DLL before Keel loads it, keeps DLLs out with a reason, or hands Keel an adapted copy of a DLL it claimed by SHA-256
  - why: a pack can keep other authors' mods working on a new game build without touching their files
  - runs only when the player trusts that exact file: a game message box asks before the mods start (Trust, Play without, Later), also **Trust** in the report; stored in `Loading.TrustedCompatPacks`; an update of the compat pack asks again
  - never a silent hold: a box after the start lists what compat packs changed and held (caution: modified mods may behave differently, bugs go to the pack first)
  - Keel checks every copy itself (same plugins, no new references, made for this game build) and checks its SHA-256 again right before it loads it
  - authors can refuse copies of their DLL (`Keel.NoCompatPack`); keeping a DLL out stays possible and shows in the report
  - the report shows each compat pack and every DLL it changed or kept out; the published file's SHA-256 stays in the report and the crash hold
- **Mods can prepare startup data during the splash** (PR #16 and #31, [guide](docs/for-mod-authors.md#prepare-startup-data))
  - `[Keel] Prepare=<dll>` reads or indexes data on a worker while the game loads; mods wait with `Keel.WhenPrepared`
  - finished background compatibility checks are reused when the DLL hash still matches; pending or changed DLLs get the normal check
  - a mod with its own startup progress can hide Keel's loading window (`Keel.HandOffStartupWindow()`); the summary card still shows
  - a `*Preloader.dll` in an enabled mod folder runs before Keel starts (exported `Preload(...)`), no manifest needed
  - a crash while a helper prepares is pinned on its mod: the crash window and the next start's note name it (they said no mod was to blame)
  - a helper that fails and a standalone preloader that fails now show as notes in the report, not only in the log
  - the splash checks are really used now: the early scan wrote `C:/.../StreamingAssets\Mod\x.dll`, the start asked with backslashes, so every DLL was checked a second time (version check 396 ms down to 19 ms in the test VM)
  - the log says how many DLLs used the check made during the splash, and why the others were checked again
- **Select mod DLLs by game build** ([mod author guide](docs/for-mod-authors.md#select-dlls-by-game-build))
  - Optional `[GameVersions]` rules in `keel.ini` match exact versions, release ranges or the SHA-256 of `Seapower-Scripts.dll`, including beta updates that reuse a version string.
  - Older `globe` and `flat` rules still work and produce a deprecation note. Keel reports why it skipped each DLL.
- **`BlockingStart=true` makes the game wait for a mod** (`_info.ini` `[Keel]`, or `AssemblyMetadata("Keel.BlockingStart", "true")` in the DLL; PR #9): the mod starts right before the game's first load screen, and the game waits for it
  - why: a mod that replaces the load-screen pictures must run before the first one shows
  - implies `StartEarly`
- **The early opt-in is seen in the DLL too**: Keel looks at the plugins of the mod list on disk before the game's first frame
  - the same scan serves the start when the game's list matches it, so no DLL is read twice
- **Early start waits only for what it needs**: only the early mods' DLLs are checked before they start; setup look, What's new, pack check and the other mods' check follow
  - one game-version index serves all three check steps
- **Mods can record what they are doing** (`Keel.ForPlugin(...).BeginActivity(...)`, `Keel.TrackActivity(ActivityContext)`)
  - written to the journal before the operation starts and when it ends, nested scopes included
  - why: a native crash often leaves an empty stack; the last activity gives the next report some context
  - never throws (blank owner, unknown kind: an empty scope); at most 20 per second and 5000 per session, details cut at 200 characters
- **Crash report and watcher show the last activities** apart from the blame
  - context only: an unfinished activity never holds a mod out
- **Keel names game methods that changed under an out-of-date Harmony mod** ([method history](docs/method-history.md))
  - why: a mod whose `_info.ini` names an older game version may patch code that changed since; the report says which targets and lookups
  - compares the installed `Seapower-Scripts.dll` with a bundled snapshot of that older build (first one: 0.9.3-261116, from SEARATS/binaries)
  - names a changed method body, changed callers or changed callees; Standard and Strict still decide whether the mod starts
  - the result is cached per mod DLL and game build, so later starts skip the scan
- **The compatibility check reads Harmony's ref, out and pointer argument kinds** when matching overloads (false warning on UNREP's speed patch)
- **Tools can read the report window and its text**: `Keel.GetUiState()`, `SetReportOpen(bool)`, `GetReport()`
  - why: a tool can see the report window and not click through it
  - `GetReport()` builds the text without writing `Keel-report.txt`

### Under the hood

- **Unit tests**: `tests/SeaPowerKeel.Tests` (xUnit) for start order, versions, mod list, crash text and report states, run on every pull request without game files
  - why: the self-test needs a game folder, so CI never ran it; bugs found the hard way get a test so they stay fixed
- **Source in topic folders**: the loader's 49 files sit in folders with their own namespaces (`Startup`, `Discovery`, `Checks`, `Running`, `Crash` ...), and `Keel.cs` (2,200 lines) is split into one `KeelHost.<Topic>.cs` per part
  - why: one flat folder was hard to find your way in; no change for players or mod authors ([layout](docs/building.md#the-loaders-folders))
- **How to test, for people and AI agents**: `docs/how-to-test.md` (setup, offline checks, test VM, log signals, record), linked from `AGENTS.md` and `CLAUDE.md`
- **The log names the game build and Steam branch** (PR #34): game version, the branch picked in Steam (Default Public Version, Public Beta or an older release) and the SHA-256 of `Seapower-Scripts.dll`, right at Keel's start
  - why: a report shows at once whether a player is on a beta or an old build
- **The BepInEx stub says Keel too**: its log lines and its name in BepInEx's list no longer say R.A.T.S. Keel (the rename had missed it); the crash window's Send report now says the logs go to the Keel developers
- **The report shows each DLL's SHA-256**: short in the report window, full in `Keel-report.txt`
  - why: players can match a file with the checksum list of its release (`SHA256SUMS.txt`, GitHub release notes)
- **Builds come out byte for byte the same**: deterministic build settings and a pinned .NET SDK (`global.json`)
  - why: anyone can rebuild a release and compare the checksums
- **GitHub checks every release by itself**: it rebuilds Keel from the release's source, compares every file with the zip, checks them on VirusTotal and writes the result into the release notes
  - signed build proof per file: `gh attestation verify <file> --repo SEARATS/sp-rats-keel`
  - Keel now compiles against the official BepInEx release and Unity's public reference files, pinned by hash, on every PC alike
- 3 new self-test checks
- 18 new self-test checks
- **Every crash leaves `BepInEx\Keel-crash.json`** next to `Keel-crash.txt`, and *Save logs* / *Send report* pack it
  - the crash as fields: exception or native module and code, managed frames, the mod it is pinned on, Keel's step, the scene
  - why: the feedback board groups reports by these fields instead of guessing from log text
  - no paths, no arguments, no user names ([docs/crash-json.md](docs/crash-json.md))
- `Keel-mods.txt` (the watcher's list) carries each mod's version
- 12 new self-test checks
- Release packaging uses a compile-time Noesis reference generated from the SHA-256-pinned `Noesis.GUI` 4.0.1 NuGet package.
  Sea Power supplies Noesis at runtime.

## 0.8.0 - 2026-11-21 - the loader only: the shared mod skeleton leaves, the 0.8.7 paths go

- **The shared mod skeleton (`shared/`) is no longer in this repository**: Keel never used it; the R.A.T.S. mods get it from a library of their own
- **Only the game's current main version is supported**: the code paths for Sea Power 0.8.7 (flat map) are gone, `_info.ini` declares 0.9.0 up to, not including, 0.10.0
  - a DLL listed under `flat =` in a mod's `keel.ini` is still left out; the partner-build note for older packages stays
- **A mod can name the Workshop items it needs** (`_info.ini`, `[Keel]`, `Requires=<Workshop id>, <plugin id>, <name>`; for any mod and any item)
  - the card at the main menu names the missing item on its last line, with a **Get it** button that opens the item's Workshop page; the report window has the button in the mod's row
  - an item that is installed but switched off in the mod list is switched on at the start when a mod that is on needs it
  - why: Steam gives a new required item to new subscribers only, so players who already had a mod found it stopped after an update
  - 9 new self-test checks

## 0.7.0 - 2026-11-20 - loading window counts errors again, no warning for flat-map builds, Anchor Chain 1.2.0 FindFile

- **No more warning for our flat-map builds on the globe** (Keel reports #13, #16)
  - R.A.T.S. mods ship two builds side by side (`X.dll` for the globe, `XFlat.dll` for the flat map); the one for the other map lacks game parts by design and stands down by itself
  - Players read the warning as "R.A.T.S. mod broken"
  - Now: when a DLL's partner build in the same folder lacks nothing, the report shows a short note instead of a warning, and the card stays green
  - Both builds lacking parts, or no partner in the folder: still a warning, as before
- **The game-version check runs over all DLLs first, then decides** (needed for the partner check); 6 new self-test checks
- **README: one Linux (Steam Proton) section** with every step in order (BepInEx, starter file, launch option, Anchor Chain); a player asked, the steps were spread over two places
- **The loading window counts mods with errors again**
  - It read Keel's log lines back and waited for words Keel no longer wrote (`RUNNING WITH ERRORS`, `LEFT TO ANCHOR CHAIN`)
  - A mod that started with errors was not counted at all: neither counted as running nor as a problem, so the summary card could say "No problems" while a mod threw errors
  - Now Keel hands each result to the window directly; the state words are defined once, for the report, the window and the crash window
- **Anchor Chain 1.2.0's `FindFile` no longer reported as broken**
  - Keel ships Anchor Chain 1.1.0, whose `FindFile` searches a folder list Keel fills; 1.2.0 (a subscribed copy) reads the game's list itself
  - Keel took the newer shape for a fault and said mods using `FindFile` would find nothing; now it sets up both shapes
  - The self-test now primes the real shipped library, so a library of another shape fails there
- **The `NOT STARTED` log line uses " - " like every other result line** (it had a typographic dash)
- **The crash window uses the same "closed normally" test as Keel at the next start** (it now also looks for a crash in Player.log)
- **Changed (internal):** one load pipeline for start-up and the Mods menu reload (a failed load during a reload is now logged like at start-up)
- **Changed (internal):** the game's `_info.ini` version rule as data in `InfoVersion.cs`, a file without Keel dependencies (for Flotilla)
- **Changed (internal):** the offline check judges DLLs with the same verdict and wording as the game
- **Changed (internal):** Keel's file names and ids in one file (`KeelNames.cs`) for the loader, stub, patcher, KeelSetup and KeelWatcher
- **Changed (internal):** keyboard and mouse read through one device reader; the report's buttons register their spot once
- **Changed (internal):** the summary card's layout shared by the loading window and the game-drawn card
- **Changed (internal):** one dialog kit for KeelSetup, the crash window and the send window
- **Changed (internal):** long functions split (start-up, preflight lookups, crash guard, menu cards, overlay, report window, patch guard, watcher); dead code and unused fades removed
- **Changed (internal):** self-test topics apart; a hand-over check that always passed now checks what it says

## 0.6.1 - 2026-11-19 - Hotfix: Restore brings the other loader back; KeelSetup downloads BepInEx

### Restore brings the other loader back

- **Fixed: after Restore no mod started** when Keel had taken over from Anchor Chain or Alpine: Keel's takeover entry stayed in BepInEx's plugin cache, so BepInEx kept skipping the other loader; Restore now removes that cache file (found in the test VM, 2026-11-18)
- **Restore leaves no Keel file behind**: it also removes the old patcher copy (`SeaPowerKeel.Patcher.dll.old`) Keel keeps when it updates its patcher
- **Run in the test VM** (2026-11-19, 2 starts): Keel took over Anchor Chain, Restore removed its files and the cache entry, the next start ran Anchor Chain 1.3 with all mods and no error

### KeelSetup downloads BepInEx

Run in the test VM on 2026-11-18 (fake game folders, no game start): download, network off, offline zip, wrong zip refused, game with BepInEx, Restore; all green.

- **Keel ships no BepInEx any more**: KeelSetup.exe downloads the official BepInEx 5.4.23.2 from its GitHub release only when the game has none
- **Checked before anything is unpacked**: a download whose hash is not the pinned one is refused, nothing is installed
- **No internet on that PC**: put `BepInEx_win_x64_5.4.23.2.zip` from BepInEx's GitHub page next to KeelSetup.exe; the setup checks and uses it
- **Smaller package, fewer program files** for virus scanners to guess at

## 0.6.0 - 2026-11-18 - Keel carries on Anchor Chain, fixes from 183 player reports

Run in the test VM on game 0.9.3, public (Steam build 26712472) and beta (26712879), on 2026-11-18: setup, cards, report, What's new, two
missions, a game ended from outside, the start after it, Restore; every row green (the Falklands land check could not be reached).

- **Keel carries on Anchor Chain**: its history and source are part of Keel's repository, with credit to JustOneOther and agm-114 on top of the README and the Workshop page; Anchor Chain mods run in Keel as before
- **New look** for the cards and the loading window, closer to the game's own panels, and a load-order warning in the report (agm-114)
- **The parts below** were prepared as 0.5.5, which was never released; 0.6.0 carries all of it
- **A normal close without the quit mark** is one info line in the log, no error and no notice

- **KeelSetup.exe carries no other program inside any more**: virus scanners guessed the packed setup of 0.5.4 to be a trojan (6 of 71, all guesses), and Steam took Keel down for it
- **It copies the files that lie next to it** in Keel's folder (starter file, takeover) and unpacks BepInEx from its official release zip, shipped unchanged next to it
- **The official BepInEx 5.4.23.2 download**, checked against its hash at every build and again by the setup before it unpacks: up to 0.5.4 the setup carried the copy from the developer's game folder, a different build of the same version
- **Run it from Keel's folder**: moved somewhere else on its own, it says which files it misses
- **Only what the game needs leaves the zip**: the Doorstop files and BepInEx's core files
- **Mod list text corrected**: it no longer says to delete Anchor Chain's preloader or to keep Anchor Chain subscribed

### Fixes from 183 player reports (11 to 18 November)

- **No innocent mod is held after the most common 0.9.x crash**: a crash inside Unity's object search happens when the game's object list is already damaged; the mod that only called the search (Quick Start, Cities and Borders, Hull Damage) is no longer blamed or held
- **No campaign pack is switched off for being loaded last** before such a crash; for other crashes the "keep it off" box for a pack is no longer ticked by default (the pack is often the campaign being played)
- **A game closed without Keel's quit mark is no crash** when Unity shut it down the normal way: no crash window, no mod named (about a quarter of the reports)
- **The crash window waits until the game has really ended**: it came up while the game still ran
- **The crash window says so when there is no crash record** instead of guessing a cause
- **Report bundles carry this session's files only**: an older Keel-crash.txt or Keel-report.txt is left out, and Keel-crash.txt is written for the session that just ended
- **Keel looks up the game's menu and loader objects once** and keeps them, instead of searching every half second; no search during missions (suspected menu stutter, and Keel's own search showed up on crash stacks)
- **What's new asks Steam for one changelog page at a time** with a pause, and stops after Steam's first "too many requests"; one log line instead of one per page
- **Lettered game builds** (0.9.1-261112b) keep their letter in reports
- **New log**: `BepInEx\Keel-watcher.txt` says how each game ended and what the crash window did
- **The Keel card stays off the campaign screens** (intro, newspaper, campaign map): it covered the mission strip (found in the test)

## 0.5.4 - 2026-11-12 - an × on both cards

- **An × on both cards**: the Keel card has one now, at the same spot as What's new's; it closes the card
- **No right click any more**: the × is easier to find than a hidden right click
- **Cards stay until you close them**: no more fading on their own (0.5.2 faded them after 60 s)
- **`Loading window.SummarySeconds` is gone**: the setting only timed that fade

## 0.5.3 - 2026-11-12 - menu takes clicks after the report (Alternative Game Interface)

- **The menu takes clicks again after the report is closed** with Alternative Game Interface on: Keel closed its window on the mouse press, so its button kept the mouse; AGI then held back every click from the game's menu (board post #3). Keel now lets go of the mouse when its window closes
- **Tested in the game on 0.9.1** with Alternative Game Interface 2.0.0: the menu takes clicks after the report is closed by Close, Esc and the hotkey

## 0.5.2 - 2026-11-12 - player reports: cards go away, start early earlier

- **Keel card and What's new go away again**: a right click hides them, and they fade on their own after `SummarySeconds` (players asked)
- **No SKIPPED row for a mod's backup entry**: a DLL with an Anchor Chain and a BepInEx entry is by design; the backup is left out quietly, dependencies on it still count (rgreat)
- **Start early, earlier**: with a start-early mod on, Keel reads the mod list from `usersettings.ini` at once, so those mods start before the first load-screen picture (rgreat)
- **Right click reaches the cards**: Keel listens for the right button itself, as the game often keeps it from the cards (found in the test run)
- **Tested in the game on 0.9.1**: early start before the load screen ended, no SKIPPED rows (were 5), right click hides both cards, both fade after 60 s, the report opens and closes

## 0.5.1 - 2026-11-12 - loading window at the top right

- **Loading window starts top right** on a new install (was in the middle of the screen)
- **Your own setting stays** (`Loading window.Spot`)
- **Start early, opt-in for mod authors** (asked for by rgreat): `[Keel] StartEarly=true` in `_info.ini`, or `[assembly: AssemblyMetadata("Keel.StartEarly", "true")]`
- **Early mods start before the load screen ends**; all others still wait (unit data, Noesis)
- **An early mod that needs a waiting mod waits too**; the report says why
- How to: `docs/for-mod-authors.md`

## 0.5.0 - 2026-11-12 - takeover, What's new, Euromod stages, better reports

### Keel takes over
- **Anchor Chain's and Alpine's loaders no longer start** while Keel is on: every mod starts once, under Keel
- **Their files stay untouched**: switch Keel off (or `Loading.TakeOver = false`) and they start again
- **Done by a small patcher** in `BepInEx\patchers`; Keel installs and updates it itself, KeelSetup too
- **First start after the update**: the old loader runs once more, Keel asks for one restart
- **The report names the loader kept out** (also `BepInEx\Keel-takeover.txt`)

### What's new since your last game
- **A card on the main menu** lists mods that are new, updated, gone or now broken
- **Born out of the Keel card** with a cell-split animation, at the bottom left
- **Always inside the menu panel**, between EXIT and the version text; fewer mods when tight
- **The author's own words**: Workshop change notes, else the mod's `CHANGELOG.md`
- **Short on the card, full in the report**: one line per mod; a click on a mod shows all its notes
- **Notes as plain text**: Markdown and BBCode marks removed

### Main menu cards drawn by the game
- **Keel card drawn by the game**, not a Windows window; the loading window hands over to it
- **Always visible** on the menu's top page; hides on menu pages and in a mission

### Euromod
- **Report names your stage**: Main Pack, + AC Pack, + Extended Guidance
- **Extended Guidance button** in the report window (AC Pack's own switch, from the next start)
- **Outdated AC Pack flagged** on game 0.9.x

### Reports and dialogs
- **Send report says crash or not**, the game build and a one-line summary
- **Report stays current during a Mods menu reload**
- **Message boxes say R.A.T.S. Keel in their top bar** when Keel adds to them
- **ALTERNATIVE MODS menu entry back on every start** (mods that wait for the end of the load screen)

### Fixes
- **No false UPDATED** for mods that write settings into their own folder, or for a changed `CHANGELOG.md`
- **Keel's own version jump shown**
- **Anchor Chain note once** in the report

### Other
- **For mod authors**: list R.A.T.S. Keel as your required item (`docs/for-mod-authors.md`)
- **License**: code stays MIT; name, logo, pictures and texts are not part of it; no re-uploads

### Tested
- **Game 0.9.1**: 17 and 43 mods, Euromod + AC Pack + Extended Guidance in a mission, Alpine kept out, reload and restart
- **Offline**: 205 checks pass

## 0.4.0 - 2026-11-11 - game 0.9.0, Mods menu Restart and Reload, Send report

- **Declared for game 0.9.0.** The mod's `_info.ini` now says it fits 0.8.7 up to every 0.9.x, so the game no longer lists it as "not declared to be compatible", and Steam hands this and later updates to 0.9.0 players (the game skips Workshop updates whose declaration does not fit its version). Keel references no game assembly; its by-name hooks (the Mods menu dialog, the file trail, the mod list) are all in 0.9.0 (build 261111); run in the game on 0.9.0: start-up with 17 mods, Reload and Restart.
- **Code mods follow the Mods menu without a restart.** After the game's *Reload* (Mods, Apply), Keel starts the code mods in folders you switched on, with the same checks, dependencies and order as at start-up, and takes mods in folders you switched off out as far as the running game allows: their Harmony patches come off and a BepInEx plugin is stopped. The game cannot unload a mod's code, so what a mod set up itself stays until a restart; the report and the dialog say so.
- **Restart from the Mods menu.** The same dialog gets a *Restart* button: it saves the mod list as the game's own button does, closes the game and starts it again, the clean way when a mod only works when started with the game. The report window (Ctrl+Shift+K) has *Restart the game* too (two clicks: a mission in progress is lost).
- **Send report.** A button next to *Save logs* in the crash window and in the report window sends the logs to the R.A.T.S. developer, no account and no file to attach. KeelWatcher.exe packs the same zip as *Save logs* with the Windows user name replaced by `%USERNAME%` in every path (`C:\Users\<name>`, also with forward slashes and as JSON writes it), keeps only the last 6 M characters of a very long log, shows the file list with a box for a short note and asks *Send logs to the R.A.T.S. developer?*. Only on *Send* does it upload to the feedback board (hub.sewerlabs.dev, at most 5 MB), which answers with a report number. Offline: a real bundle from the developer PC went up and arrived on the board as report #1; the user name check passed on every path form. The window itself not clicked yet.
- **A clearer game-version dialog.** Game 0.9.0 asks at every start about mods whose `_info.ini` names another game version, as one long list with full paths. Keel shows short names instead, code mods apart from data mods, with the version each one says it was made for; the game's own question and buttons stay. Keel's loading window says it is waiting for your click instead of counting seconds.
- **Anchor Chain's library is now the official 1.1.0 file**, byte for byte. Some mods (the ROC set) check its SHA-256 before they run and refused Keel's own build of it. Run in the game on 0.9.0: all 17 mods of the test list started, Anchor Chain mods included.
- Send report was run in the game on 0.9.0: the report window's button, the send window, report #2 arrived on the board with no user name in any file.
- A mod switched off and then on again in the same game is not started a second time: its code from the first start is still loaded (Topo said "already loaded, skipping"), so the report says it starts again after a restart.
- Fix: the Mods menu hook is installed once the main menu is up. In `Awake` it ran the menu's static constructor before the game's UI existed and crashed the game at start-up (found in the test).
- Run in the game on build 26103404 on 2026-11-11: the dialog, Reload with a mod switched on and one off, and Restart. The off-and-on-again rule and Restart were run again on game 0.9.0 the same day.
- **README: Linux (Steam Proton).** Switch Anchor Chain off in the game's Mods menu *and* unsubscribe from it on Steam, as a player reported; switched off in the Mods menu alone, Anchor Chain still loads its mods and Keel steps aside. Not run on Linux by us.

## 0.3.1 - 2026-11-09

Run in the game on the globe beta (build 261107) on 2026-11-09 with Alpine's Mod Loader 0.2.1 installed: with Alpine active, Keel started none of the 17 mods and left them to it; after KeelSetup.exe switched over, Keel ran all 17. 0.8.7 not run.

- **Alpine's Mod Loader is recognized.** When it is active, Keel leaves its mods to it and says so, so nothing starts twice. The report calls such mods "left to another loader". KeelSetup.exe sets Alpine's preloader aside, so Keel runs the mods, and Restore switches back.

## 0.3.0 - 2026-11-09

- **KeelSetup.exe.** One window and one file: finds Sea Power, adds BepInEx if the game has none, installs the starter file and sets another loader's preloader aside. Restore undoes exactly what it changed. Run on a clean copy of the game (globe beta 261107) with no BepInEx: Install added it, Keel 0.2.0 started 8 mods, and Restore removed what setup had added.

## 0.2.0 - 2026-11-09

Run in the game on the globe beta (build 261107) on 2026-11-09: named crashes from a mod's code, from a mod starting and from a pack file; the crash window with its tick box and restart; a crash with no mod to name; the patch check; the broken-file list; Save logs; Let held mods run and Restart the game. All with test mods that crash on purpose on 18 mods. Not run: a real crash in Unity or a driver, a large mod list, 0.8.7.

- **Crash catcher and crash window.** Keel catches a native crash as it happens (a Windows unhandled-exception filter, chained to the game's own crash reporter) and writes what crashed and the managed stack to `BepInEx\Keel-crash-stack.txt`. `KeelWatcher.exe`, which Keel starts from its own folder, waits outside the game and shows a window the moment the game dies: which mod did it (or that Keel cannot tell) and a restart. A mod on the stack is held out at the next start. The window has a tick box, 'Keep <mod> switched off for now' (on by default); unticked, the mod runs at the next start. The report window's 'Let held mods run' button releases held mods. Run in the game on the globe beta (build 261107) on 2026-11-09 with a forced native crash: the catcher wrote the test mod's frames, the window named it right away, its restart started the game through Steam, and the mod was held out. Unticking the box left the mod running at the next start, and 'Let held mods run' released a held mod. Not run: a crash inside Unity or the driver with no mod code on the stack (the window's 'cannot tell' text), 0.8.7.
- **Crashes show on the status card.** After a crash the card at the bottom left of the main menu turns amber and says so in one line; a click opens the report with the details. The separate notice box only appears when the loading window is switched off. Run in the game on the globe beta (build 261107) on 2026-11-09 after a forced crash: the card showed the crash and a click opened the report.
- **Save logs.** A button in the crash window and in the report window puts Keel's, BepInEx's and the game's logs into one zip on the Desktop and shows it in Explorer. The logs contain file paths, so also the Windows user name. Run in the game on the globe beta (build 261107) on 2026-11-09: both buttons made the zip while the crash window was open and while the game was running.
- **The report window is redone:** centred, opaque, with a clear header, coloured status labels, mods grouped by what needs attention, and flat buttons. Run in the game on the globe beta (build 261107) on 2026-11-09: Save logs, Let held mods run and Close clicked.
- **Crashes from packs.** Keel remembers the last files the game opened from mod folders. When no mod's code was running but a mod file was opened within 10 seconds before the crash, the crash window names that pack, and its tick box switches the folder off in the game's mod list. The catcher now starts with Keel, so a crash in the game's start-up load is caught too.
- **'Restart the game' restarts the game** after 'Let held mods run'.
- **Checks before loading.** A Harmony patch whose parameters do not fit the game method (an int for a float, a struct for an object) would read or write the wrong memory, so Keel leaves that mod out and says why. Pictures and sounds in mod folders that are empty or not what they claim are listed in the report; that scan runs in the background and remembers clean folders.
- **A mod that takes the game down is named and kept out.** Keel journals each step to `BepInEx\Keel-session.txt`. When the last game did not quit normally, the next start says so in a notice and in the report and writes `BepInEx\Keel-crash.txt` with the crash part of Unity's `Player-prev.log`. If the game died while Keel was loading or starting a mod (the frame after the start included), or a mod's code is on the crash's stack, that mod is named and held out until its DLL changes (`BepInEx\Keel-held.txt`, setting `HoldOutCrashers`). A later crash with no mod code on its stack, or from a pack without code, is reported without a name.

## 0.1.6 - 2026-11-09

Run in the game on the globe beta (build 261107) on 2026-11-09 with a test mod that patches `GameMain.FixedUpdate` with code reading a field the game no longer has (the error a player reported from Dynamic Campaign / Real Air Combat Tactics): Keel named the test mod and took its patch off (the mod's patch count on that method went from 1 to 0). Not run with those two mods themselves; 0.8.7 not run.

- **A mod's broken patch is taken off instead of throwing on every frame.** When the game throws 'Method not found' / 'Field not found' (for example a mod that patches `GameMain.FixedUpdate` and reads a field the new game build turned into a property: a popup on every frame), Keel finds the mod whose patch sits on the failing game method (from the stack's `DMD<Type::Method>` and the patches Harmony holds for it), takes that mod's patch off that method, names the mod in the report and the log, and the game goes on. The rest of the mod keeps running. Before, Keel only named the first mod that uses the member, which could be a mod that guards the call and is innocent. When the stack does not show which patch it was, Keel names every mod that uses the member and changes nothing. Setting `Loading / RemoveBrokenPatches` (on by default); off = only names the mod. Offline checks cover the error and stack parsing (95 of 95 pass). **Fixed on the way:** Unity logs the error on ONE line (`… _objectToDestroy Due to: Could not find field in class`), and the parser took the last word, 'class', for the member, so 0.1.5's naming of such errors did not work either; it cuts the ' Due to:' part off now.

## 0.1.5 - 2026-11-09

Run in the game on the globe beta (build 261107) on 2026-11-09: the loading summary card on the main menu and the 18 mods starting one by one under Keel, then a mission. Not run: the report window's Close button and Esc, the 'Method not found' naming, 0.8.7.

- **Loading window.** While the game starts, a small window of its own (Windows, own thread, so it keeps going while a mod blocks the game's main thread) shows the start-up step, the mods as Keel starts them with the time each took, a bar, and the name of the mod being started and for how long. It opens when Keel does, before Anchor Chain's preloader and the mods, on the main menu's blank band (setting `Spot`), only reads log lines and never takes the keyboard focus. It belongs to the game's window, so it stays above the game but not above other programs. When every mod has started it shrinks and glides to the bottom left above the game's version text as a summary card (mods started and how long Keel took, time until the game was ready, skipped mods, problems or the slowest mod); a click on the card opens Keel's report, a right click hides it, it fades after `SummarySeconds` (60). Settings under `Loading window` (show, spot, scale, opacity, seconds after the last mod, summary seconds, longest time, click hides). Drawn offline from a real log and its thread smoke-tested; not yet run in the game. [docs/loading-window.md](docs/loading-window.md) has the timeline that led to it: a 12.7 s disk scan in Anchor Chain's preloader, the game's own load screen, and two mods that block the main thread for 15 s and 23 s.
- **The summary card is for the main menu only:** it fades out as soon as a mission starts or the game loads a scene of its own (a mission, the editor, a campaign), instead of staying on the map for up to a minute.
- **Main menu top page only:** the summary disappears at once when you open a page of the menu (Scenarios, Options, Campaign ...) and is back at once when you return to the top page (its time starts again); a mission or another scene still ends it. Keel reads the menu's current page from the game (`MenuSystemViewModel.CurrentWindow`).
- **Loading window:** a dash between the mod's name and the seconds it has been starting ('Starting 5/19: Mod  -  8 s').
- **Report window, mouse and Esc read from the device:** the globe build does not reliably hand clicks to the on-screen report, so Close (and Copy report) did nothing. Keel now reads the left button, the pointer and Esc itself every frame (Input System, else the old Input) and hit-tests the two buttons. The loading window's title is 'R.A.T.S. Keel Loading'.
- **Report window:** the Close button works. The long 'Also in <path>' text next to it took the whole row and pushed Close out of the window; the text has a fixed width now.
- **A mod that breaks a game screen is named.** When the game throws 'Method not found' / 'Field not found' and the stack holds no mod (a Harmony patch had rewritten a game method, which is how the Dynamic Campaign Mod broke the Campaign menu on the globe build: the beta's `FileManager.GetDirectories` gained a parameter), Keel looks the member up in the lists its preflight check made and names the mod that calls it: a warning in the report, a log line, and the mod counts as running with errors. The report file now lists everything a mod uses that this build lacks, not only two examples.
- **Loading summary:** a little lower (it covered the game's version text before, now sits above it with a gap), smoother glide (a 16 ms timer instead of 33 ms, 0.8 s), a quiet 'Made by Kanalratte' line under the text that opens the Steam profile on a click. **Report:** Esc closes it, and a second click on the summary closes it too.
- **Loading window hint reworded:** 'Waiting 8 s after <last message> - the next step is slow' read as if the mod named were the slow one. It says 'Still loading - 8 s since the last message: ...' now: it states what is known (time since the last message, and which one) and does not guess why.
- **Loading summary:** sits higher (it covered the game's version text), no 'Slowest: ...' line any more; the name Kanalratte stays out of the window and the Workshop text; it is only a quiet last line of the report file.
- **`STARTING i/n: name` in the log.** Keel logs it before each mod starts, so `Keel-log.txt` names the mod that was running when the game stood still.
- Version 0.1.5; one DLL for both game builds as before (`modtool compat` clean).
- **Docs:** README and Workshop description now say that the game must be restarted after Keel or any mod is switched on or off, and what the "switched off in the game's mod list" log line means.

## 0.1.4 - 2026-11-08

- **Euromod and other big Anchor Chain mods.** Run in the game on globe beta 261107 with Euromod's Expansion Pack: 25 mods started and a mission ran. The Sonar Audio Loader can search other mods' folders again (`AnchorChainLoader.FindFile`). 0.8.7 was checked offline only.
- **Keel reads `_info.ini` too.** The `[Compatibility]` section (Exact, Approximate, GreaterThan, LessThan, Exclude), judged by the game's own rules, is a backup for what the DLL check cannot see, such as a transpiler that no longer matches. A mod that says it does not fit gets a warning in the report; `GameVersionCheck = Strict` leaves it out. An unreadable statement is ignored. Checked offline, not yet run in the game.
- **`[ACConfig]` mods no longer need Anchor Chain** (checked offline; no mod in the game run used it).

### Anchor Chain compatibility in detail

Reports on Discord said big Anchor Chain mods (Euromod's Anchorchain Expansion Pack, sonar systems) did not work under Keel.
Compared with Anchor Chain's loader (released 1.1.0 DLL and the current source), these differences are fixed:
- Only the exact `AnchorChain.dll` and `AnchorChain.Preloader.dll` are left out of the scan, not every DLL whose name starts with
  "AnchorChain"; every DLL left out is listed with the reason in the report (window, file, log).
- The entry point is called through `IAnchorChainMod`, so explicit implementations work; a mod whose entry point cannot be found is
  FAILED, not RUNNING.
- Only public (exported) Anchor Chain plugin classes count, as in Anchor Chain; others are listed as SKIPPED with the reason.
- Every DLL is loaded and every Anchor Chain mod created before the first one starts, then they start in dependency order (still one
  per frame); a mod that cannot be loaded keeps the mods that need it out.
- `[ACConfig]` is implemented (it was refused while Anchor Chain was not running): default and player config files, merge of new keys,
  `[AnchorChain.ResetValues]`, `Required`. The game's `IniHandler` is bound by reflection (checked on 0.8.7, 26223125, 261107), with a
  logged fallback when a member is missing.
- Anchor Chain is looked for again right before Keel starts mods (and before each Anchor Chain mod), so the two cannot both start them;
  Keel's own load of Anchor Chain's DLL as a library does not count as "running".
- `[ACIncompatibility]`: Anchor Chain drops every mod that declares one even when the named mod is absent (upstream bug). Keel keeps
  its correct behaviour and now says so in the report.
- Mods that call `AnchorChainLoader.FindFile` (Euromod's Sonar Audio Loader, for audio in other mods' folders) could not load that class
  without Anchor Chain's `AnchorChain.Preloader` assembly (removed when switching to Keel) and then found nothing: Keel provides the one
  interface needed and fills the folder list.
- `tools/offline-check --selftest` (71 checks) and `--inicheck`.

## 0.1.3 - 2026-11-08

- The by-name check now reaches **internal classes**. A mod cannot write `typeof(X)` for a class the game keeps internal, so it looks the class up by name; those lookups had no reference Keel could see. Keel now reads the literal name in `AccessTools.TypeByName("Ns.X")`, `Type.GetType("Ns.X, Assembly")` and `Assembly.GetType("Ns.X")`, checks that the type exists in the game's assemblies, and follows the Type into later `AccessTools.Method/Field/PropertyGetter/...(thatType, "Name")` calls (through a local variable, a static field, or directly nested). Also `AccessTools.Method("Ns.X:Name")` and `[HarmonyPatch("Ns.X", "Name")]`. Only names in the game's own namespaces are judged; `System.*` and other mods' names are left alone.
- The index of the game's type names (about 28,000 types in 183 assemblies) is built only when a mod does such a lookup: 60-70 ms on the dev PC, logged as "Index of the game's type names ... ms".
- The warning is now worded "Looks up N type(s)/method(s) by name that this game build lacks" (it also covers plain reflection lookups, not only Harmony patches); `Strict` still keeps such a mod out.
- Still not checked: a Type held only on the evaluation stack (the compiler does that for back-to-back uses without a null check), names built at run time, `TargetMethod()`, and whether a transpiler matches its target's IL. Run offline against a test mod (11 planted misses found, valid and non-game names not flagged) and the installed Workshop mods; not yet run in the game.

## 0.1.2 - 2026-11-08

- The game-version check now also looks at **Harmony patch targets**. A patch names its target as a string, so a method that this game build renamed or removed passed the old check and only failed when the patch was applied. Keel now reads `[HarmonyPatch(typeof(X), "Name", ...)]` (class and method level merged, getters/setters/constructors, argument types) and `AccessTools.Method/DeclaredMethod/Field/DeclaredField/PropertyGetter/PropertySetter(typeof(X), "Name")` with literal names, and looks each target up in the game's assemblies. A missing target is a warning in the report ("Patches N method(s) this game build lacks"), and keeps the DLL out under `GameVersionCheck = Strict`. Not checked: targets built at run time, `TargetMethod()`, `"Type:Method"` strings, and whether a transpiler's code still matches the target's IL. Checked offline with a test mod (5 planted missing targets found, existing ones not flagged) and over the installed Workshop mods; not yet run in the game.

## 0.1.1 - 2026-11-08

- Anchor Chain mods no longer need the Anchor Chain Workshop item: Keel ships Anchor Chain's library (MIT, `lib\AnchorChain.keel.bin`) and uses it when no Anchor Chain folder is on. Mods that use Anchor Chain's ACConfig still need Anchor Chain. Run in the game on globe beta 261107 on 2026-11-08 with no AnchorChain.dll on the machine: 7 plugins started (Sensor Views, Radio, Topo, Shot Director). On 0.8.7 that path was not run: there Anchor Chain's own item is the tested way.

## 0.1.0 - 2026-11-07 (not released; run in the game on 0.8.7)

Fixed after the run on the 3D globe beta 261107 (2026-11-08):
- Ctrl+Shift+K did not reach the report window on the globe build: the key is now also read from the keyboard (Input System,
  else the old Input class), counted once per press.
- A mod logging the same line every frame (IdentifyExpanded on that beta) grew Keel-log.txt by ~1 MB a minute: repeats are
  counted ("the line above repeated N more times"), about 20 times less.
- The report window has a solid background (the menu showed through) - not yet seen in the game.

Fixed after the first run in the game (2026-11-07):
- The scanner could not read `[BepInDependency]` (Cecil needs BepInEx.dll for the enum argument) and dropped the whole DLL;
  it now resolves from Managed, BepInEx\core and the mod folders, and one unreadable type no longer hides the others.
- Errors were pinned on the first plugin of a DLL (shared namespace); now the plugin's own class wins, topmost frame first.
- The stub's version and Keel's path were missing from the first log line.
- The notice ran out during the start-up load screen; it now appears when the main menu is up.
- The report window was tiny on 4K: scaled by screen height (`Report.Scale`).
- Phase timings in the log; the summary counts failed and not started apart.

- Stub 1.0.0 for `BepInEx\plugins`: finds `SeaPowerKeel.dll` in the enabled mod folders (newest wins) and starts it.
- Loader: the game's mod list (or `usersettings.ini`), plugin discovery without loading (Mono.Cecil), game-version check
  against the running build (class-load problems keep a DLL out, other gaps are warnings; `Strict`/`Off`), duplicates,
  dependencies with version ranges, conflicts, process filter, start order; each plugin started on its own.
- BepInEx plugins from mod folders (registered in `Chainloader.PluginInfos`) and Anchor Chain mods (only while Anchor
  Chain is not running; a DLL with both entries runs its Anchor Chain entry only).
- `keel.ini` for mods with one DLL per game build.
- Report: Ctrl+Shift+K window, `BepInEx\Keel-report.txt`, notice after start-up, later errors counted per mod.
- `BepInEx\Keel-log.txt`: every log line with time of day and seconds since the game started, the mod an error belongs to,
  the last sessions kept (`Logging.TimestampedLog`, `Logging.KeepSessions`). Exceptions Unity logs get a line naming the
  mod they came from, with the stack trace, in LogOutput.log too.
- `tools/offline-check`: the same scan, check and plan outside the game.
