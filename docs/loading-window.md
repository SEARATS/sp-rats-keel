# The loading window (0.1.5)

With a few dozen mods the game sits on a blank or frozen screen for a minute or two while it starts. Keel opens a small window of its own
that shows what is going on, and closes it when every mod has started. Written 2026-11-08; **drawn offline from a real `Keel-log.txt` and the
window thread smoke-tested, not yet run in the game.**

## Where the start-up time goes

From the start at 21:14:03 (3D-globe build 261107, 16 mod folders on, Keel 0.1.4, Anchor Chain's preloader still in `BepInEx\plugins`).
Times are seconds since the game process started.

| From | To | What | Notes |
| --- | --- | --- | --- |
| 0 | 3.7 | Unity and BepInEx start | nothing of ours can run yet |
| 3.7 | 16.4 | **Anchor Chain's preloader** | 12.7 s, ending in "Could not find AnchorChain chainloader" (no Anchor Chain item installed). Its `FindLoader` runs `Directory.GetFiles(folder, "AnchorChain.dll", SearchOption.AllDirectories)` over every StreamingAssets mod folder and every Workshop item folder: a recursive disk scan. A likely cause, not proven; deleting the preloader (README, "Switching from Anchor Chain") should show it |
| 16.4 | 22.4 | Sentry, Vuplex web view | the engine coming up |
| 22.4 | 38.8 | the game's own start-up load screen | Keel waits for it on purpose (mods started during it can break the unit data on the globe build) |
| 38.8 | 88.6 | Keel starts 19 plugins "one per frame" | 49.8 s: **VopSound 15.4 s** in one call, then **Dynamic Campaign Mod ~23 s** of its own Harmony patching after Keel logged it as running; the rest 0.03 to 1.8 s |

So the "freeze" is three things: a disk scan before the game has a window, the game's own load screen, and two mods whose start-up code blocks
the main thread. Only the last cannot be covered by anything drawn inside the game: **while a mod's code runs on the main thread nothing in
Unity redraws**, IMGUI included (Keel's own report window and notice are IMGUI for that reason: they come after).

## How it works

- **A window of its own.** `Loading/Overlay.cs`: a tool-window, never-activated Win32 popup (user32/gdi32 through P/Invoke) on a thread
  of its own, drawn 30 times a second into a memory bitmap. It keeps counting while the main thread is stuck in a mod. It never takes the
  keyboard focus. Windows only.
- **Above the game, not above everything.** It is not topmost. As soon as the game's window exists (class `UnityWndClass` of this process,
  looked for every 0.2 s) that window becomes its *owner*: an owned window stays above its owner, goes when the game is minimized and sits
  behind a program you put in front. The game's window rectangle also sizes and places it (scale by its height: 1.5 on 4K, so the 460 x 276
  window fits the marker's band, never below the system's DPI scale).
- **On the marker.** Default `Spot = Marker`: centred at 58.8 % of the game's width and 77 % of its height, the blank band under the main
  menu's news box (the spot the author marked in a screenshot); or a corner.
- **A summary instead of vanishing.** After Keel's "Done:" plus `SecondsAfterLastMod` the full window shrinks and glides to the bottom left, above
  the game's version text (0.9 s, ease out; the full window is squeezed along with StretchBlt, then the card's own content takes over). The card
  says "Keel 0.1.5 started 19 mods in 40 s", "Game ready after 1:00" (+ skipped), and either the number of mods with problems or the slowest mod;
  a click on it opens Keel's report (Keel's host reads a flag on the main thread and opens the IMGUI window), its × collapses it to a small Keel report button, which closes with its own ×; it stays until then
  (no fading on its own since 0.5.4).
- **Opens before Keel.** Keel's patcher opens the same window first (`SeaPowerKeel.Patcher/EarlyWindow.cs`), in the middle of the screen,
  before BepInEx has prepared the game's assemblies. It compiles the window's own source, which uses no Unity type (one would load
  UnityEngine too early and stop BepInEx). Keel's window asks it for its place through `KeelNames.EarlyWindowSlot`, opens there and closes
  it; without Keel it fades after 120 s. The window class carries the DLL's name: both windows live in one process.
- **Three places.** The middle until the game's window exists, then a glide to `Spot`, then the summary's corner once the mods are started
  (`Overlay.Place`, `TickMoving`).
- **Four steps.** `Progress.Steps`: Keel starts, the mod folders, the game's data, the mods. They only go forward; finished ones keep their
  time, the current one is open with its bar and text, and its height follows the text.
- **Keel's own window** starts in `KeelHost.Awake`, which runs when the stub does. BepInEx starts plugins in GUID order
  (`dev.sewerlabs.seapowerkeel.stub` < `io.github.seapower_modders.anchorchain_preloader`, as the log shows), so it is there before the
  12.7 s preloader.
- **Told by Keel, listening to the rest.** Keel hands its steps and each mod's result to `Loading/Progress.cs` as calls (`KeelHost.Say`,
  `LogResult`), next to the log line it writes: nothing of Keel's wording is parsed back. The states' tags live once, in `ReportFormat.cs`
  (until 0.6.1 the window parsed Keel's log text and waited for `RUNNING WITH ERRORS`, which Keel no longer wrote). Anchor Chain's preloader
  and the game itself are heard through a BepInEx log listener (`Loading/LoadingWindow.cs`). Nothing in the game or in any other mod is
  touched, so a mod that logs oddly cannot break it.
- **Names the slow mod while it is slow.** Keel now logs `STARTING i/n: name version (folder)` before each start (`Sequencer.Starting`);
  `i/n` counts the mods still waiting when the start phase began. The window shows "Starting 17/19: VopSound 1.96.29  8 s" and the bar
  fills exactly. The line is in `Keel-log.txt` too, so a log shows which mod was running when the game stood still. (A mod that goes on
  working after its start returns, like Dynamic Campaign Mod's patching, delays the *next* step: the window then names the next mod.)
- **Shows the search for mod code.** While Keel goes through the mod folders before the game's first frame (`KeelHost.SearchFolders`), the bar
  fills and the last line names the folder and the files checked. `Discovery/ModFiles.cs` remembers each directory in
  `BepInEx\Keel-folders.txt`, so only changed ones are listed again. `loading-preview -- search <out folder> <mod folder> ...` draws it.
- **Ends by itself.** When the game draws the card (hand-over), or on its × there; the full window also ends after the longest time (300 s of loading from the process start).
- **Waits with the player.** While a message box is open on the game's load screen (the question whether to disable all mods, the version
  question, an error box) or Keel asks about a compat pack, the last line says "Waiting for your answer", and that time does not count
  towards the longest time. Keel looks for such a box four times a second (`KeelHost.LookForQuestion`). The progress box of a Workshop
  update is no question. An error box counts from the moment Keel sees it, although the game loads on behind it: at the end
  it waits for the click too.

What it gets: from Keel, its start, the mod list, the load screen's end, the folders that are on, the plugins found, each `Starting`, each
mod's result (`ReportFormat.Tag`: RUNNING, ERRORS, FAILED, NOT STARTED, SKIPPED, OTHER LOADER) and `Done`; from the logs, Anchor Chain's
preloader's "started" line and the game's `FileManager.OnStart`, `FileManager.CheckFileValidity`, `(C) Triassic Games` and `3D WebView` lines
for the early steps.

## Testing without the game

`tools/loading-preview` (net8, no game): `dotnet run --project tools/loading-preview -c Release -- <Keel-log.txt> <out folder> [scale]`
replays a `Keel-log.txt` through the window's model (it reads Keel's lines back into the same calls Keel makes in the game; logs older than
0.1.5 have no `STARTING` lines and are no longer filled in) and draws the window into BMP files at chosen seconds;
`... -- live` opens the real window thread far off every monitor, feeds a few lines and checks it closes itself after "Done".

## Not done

- Run in the game. Only the game can show: the window over the game's borderless window at 4K, that it really opens before the preloader,
  and the early phase (0 to 16 s).
- The preloader's 12.7 s are outside Keel (`tools/anchorchain-fix`); worth a look on its own.
- Exclusive full screen hides the window; the game's "fullscreen window" mode shows it.
- A mod that works on after its start returns (Dynamic Campaign Mod) is not named for that work.
