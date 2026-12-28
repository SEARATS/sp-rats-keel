# Keel: settings

`BepInEx\config\dev.sewerlabs.seapowerkeel.cfg` (made on the first start). The ones players change most are also on Keel's tab in the game's Options menu (*Keel*); most apply at the next start.

| Setting | Default | What |
|---|---|---|
| `Loading.AnchorChainMods` | `true` | Start Anchor Chain mods (Keel runs them itself) |
| `Loading.TakeOver` | `true` | While Keel is on, other mod loaders do not start ([Takeover](how-it-works.md#takeover)); `false`: an installed other loader starts its mods and Keel leaves those to it |
| `Loading.GameVersionCheck` | `Standard` | `Standard`: leave out DLLs that would stop missions from loading, warn about the rest; `Strict`: leave out any DLL with a missing part (also a missing Harmony patch target or by-name lookup); `Off` |
| `Loading.VersionQuestion` | `Auto` | The game's start-up question about mods made for another game version. `Auto`: Keel answers Ignore when every listed mod is a code mod (Keel checks those DLLs next); with a data mod on the list the game asks. `Skip`: always Ignore, the mods are listed in Keel's report. `Ask`: the game always asks |
| `Loading.RemoveBrokenPatches` | `true` | For missing methods, fields or types, remove the mod's patches from the innermost failing method when the preflight findings and stack identify one owner and target; `false`: only name the mod. Other patches stay installed. |
| `Loading.HoldOutCrashers` | `true` | Keep out a mod that took the game down, until it is updated; `false`: Keel only names it |
| `Loading.KeepModList` | `true` | Workshop mods Steam has not finished downloading keep their place and tick in the game's mod list, and Keel offers to put the list back when most of it is gone ([Your mod list](features.md#your-mod-list)); `false`: Keel leaves the list to the game |
| `Loading.DontAskForItems` | empty | Workshop ids of needed mods Keel does not ask about at the main menu, from *Don't ask again* ([Mods your mods need](features.md#mods-your-mods-need)); empty it to be asked again |
| `Mods menu.KeelPage` | `true` | [Keel's page](features.md#the-mods-menu) in the game's Mods menu; `false`: the game's own. Applies when the menu is opened |
| `Mods menu.SteamInfo` | `true` | That page reads titles, texts, pictures and change notes of your mods from Steam's public Workshop pages while it is open; `false`: only what the mods' folders say |
| `Mod profiles.AtStart` | `Keep` | The [profiles saved in the Mods menu](features.md#mod-profiles). `Keep`: the game starts with your mod list as you left it; `Ask`: Keel asks at every start which profile to use; `Default`: every start uses the profile named below |
| `Mod profiles.DefaultProfile` | empty | The profile for `Default`, by its name |
| `Loading.DisabledPlugins` | empty | Plugin ids Keel does not start although their folder is on |
| `Loading.TrustedCompatPacks` | empty | `CompatPackId=SHA-256` pairs of the [compat packs](for-mod-authors.md#compat-packs) Keel runs; one runs only while its file has that hash. Filled by **Trust** in the report |
| `Loading.DisabledCompatPacks` | empty | Compat pack ids Keel does not run; a FailClosed one then holds the mods until it runs |
| `Logging.TimestampedLog` | `true` | Write `BepInEx\Keel-log.txt` with times and the mod each exception came from |
| `Logging.KeepSessions` | `3` | Earlier sessions' logs to keep |
| `Report.Hotkey` | `Ctrl+Shift+K` | Report window |
| `Report.NoticeOnProblems` | `true` | Notice after start-up when a mod did not start or threw |
| `WhatsNew.Show` | `true` | The What's new card after a start where mods changed |
| `WhatsNew.WorkshopNotes` | `true` | Read updated Workshop mods' change notes from their public Steam changelog page (only for mods that changed); off: `CHANGELOG.md` or just the version |
| `WhatsNew.Seconds` | `0` | How long the card stays; 0 = until clicked or a mission starts |
| `Loading window.Show` | `true` | The loading window ([docs/loading-window.md](loading-window.md)) |
| `Loading window.Spot` | `TopRight` | `Marker` (the blank band under the main menu's news box), `TopLeft`, `TopRight`, `BottomLeft`, `BottomRight` of the game's window |
| `Loading window.Scale` | `0` | Size; 0 = by the game window's height (1.5 on a 4K screen) |
| `Loading window.Opacity` | `0.92` | 0.4 to 1 |
| `Loading window.SecondsAfterLastMod` | `2` | The full window stays this long after every mod has started, then glides to the corner |
| `Loading window.LongestSeconds` | `300` | The full window is done after this many seconds of loading, counted from the start of the game process; time a question to you is open does not count |
