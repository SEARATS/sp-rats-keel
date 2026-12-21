# Keel: install

All the steps for the three ways. The short table is in the [README](../README.md).

Keel installs in three ways. Each one ends the same: a starter file in `BepInEx\plugins` and Keel's takeover patcher in `BepInEx\patchers`.

## KeelSetup.exe

1. Run `KeelSetup.exe` from Keel's Workshop folder, or download it from the GitHub release.
   - Steam: right-click Sea Power, Manage, Browse local files, then `..\..\workshop\content\1286220\3835527459`
   - The setup carries no other program inside: it copies the files next to it, so run it from Keel's folder.
2. It finds the game, adds BepInEx if needed, installs the starter file and the takeover patcher, and sets another loader's preloader aside.
3. **Restore** undoes it.

- Keel ships no BepInEx. When the game has none, the setup downloads the official BepInEx 5.4.23.2 from its GitHub release and checks it against a pinned hash before it unpacks anything.
- No internet on that PC: put `BepInEx_win_x64_5.4.23.2.zip` from that page next to `KeelSetup.exe`.
- It is not signed yet, so Windows may say "unknown publisher".

### Command line

Run the same Workshop executable with an argument to skip the window. From PowerShell, pipe it to Out-Host to wait for this Windows GUI executable and see its output.

```powershell
.\KeelSetup.exe status | Out-Host
.\KeelSetup.exe install --dry-run | Out-Host
.\KeelSetup.exe install --game-dir 'D:\SteamLibrary\steamapps\common\Sea Power' | Out-Host
.\KeelSetup.exe restore | Out-Host
.\KeelSetup.exe install --yes | Out-Host
.\KeelSetup.exe restore --force | Out-Host
```

Each command searches the Steam libraries unless you pass `--game-dir`. Close the game before install or restore. Status only reads the installation.

Install and restore show the game folder and planned changes before downloading or writing anything. Enter `y` or `yes` to proceed. Any other answer, including Enter or closed input, cancels. For scripts, pass `--yes` or its alias `--force` to skip the question. Both still show the plan and enforce the usual safety checks.

Use `--dry-run` with install or restore to print the plan without prompting, downloading or writing files. Choose only one of `--dry-run`, `--yes` and `--force`.

Setup saves pre-existing starter and patcher DLLs beside the originals with a `.keel-backup` suffix. Reinstalling keeps the first backup. Keep these files and `keel-setup.txt` until you restore using this version of setup. Older versions cannot restore those backups.

Status checks for the BepInEx files and reads the assembly names of the starter and takeover patcher. An incomplete installation still returns 0 if the status check succeeds. Check `Installation complete` in the output. This check does not start the game or verify runtime compatibility.

Exit codes are 0 for success, 1 for a setup error, 2 for invalid arguments and 3 for cancellation. Use `--help` for the syntax.

## By hand (no setup program)

The same result as the setup, without running any `.exe`:

1. Subscribe to Keel on the Workshop, start the game, switch Keel on in Mods, close the game.
2. BepInEx (skip if the game folder already has a `BepInEx` folder):
   - download `BepInEx_win_x64_5.4.23.2.zip` from [BepInEx's GitHub release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2)
   - unzip it into the game folder, so `winhttp.dll`, `doorstop_config.ini` and `BepInEx\` sit next to `Sea Power.exe`
   - make the folder `BepInEx\plugins` if it is not there
3. Starter file: copy `SeaPowerKeel.Stub.dll` from `copy-to-BepInEx-plugins` in Keel's Workshop folder (or from the GitHub release) into `Sea Power\BepInEx\plugins`.
4. Start the game. Keel puts its takeover patcher in place itself. Anchor Chain or Alpine was installed: restart once.
5. Ctrl+Shift+K shows the report.

- Undo: delete `BepInEx\plugins\SeaPowerKeel.Stub.dll` and `BepInEx\patchers\SeaPowerKeel.Patcher.dll`.

## Linux (Steam Proton)

`KeelSetup.exe` is a Windows program: on Linux, install by hand. A player got Keel running this way (2026-11-10); we have not run it on Linux ourselves.

1. Subscribe to Keel on the Workshop, start the game, switch Keel on in Mods, close the game.
2. BepInEx (skip if the game folder already has a `BepInEx` folder):
   - download `BepInEx_win_x64_5.4.23.2.zip` from [BepInEx's GitHub release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2) - the Windows build, the game runs through Proton
   - unzip it into the game folder, so `winhttp.dll`, `doorstop_config.ini` and `BepInEx/` sit next to `Sea Power.exe`
   - make the folder `BepInEx/plugins` if it is not there
3. Starter file: copy `SeaPowerKeel.Stub.dll` from `copy-to-BepInEx-plugins` in Keel's Workshop folder (`steamapps/workshop/content/1286220/3835527459`) into `BepInEx/plugins`.
4. Launch option: Steam, right-click Sea Power, Properties, Launch Options: `WINEDLLOVERRIDES="winhttp=n,b" %command%`
   - without it Proton never loads BepInEx
5. Anchor Chain (only if you had it): switch it off in the game's Mods menu and unsubscribe from it on the Workshop.
   - Switched off in the Mods menu alone, Anchor Chain kept loading its mods for that player.
   - Keel's takeover should make this unneeded now; not checked on Linux.
6. Start the game. Anchor Chain or Alpine was installed: restart once.
7. Ctrl+Shift+K shows Keel's report.

- Updates come through the Workshop as on Windows; the hand-copied starter file never needs replacing.
- Undo: delete `BepInEx/plugins/SeaPowerKeel.Stub.dll` and `BepInEx/patchers/SeaPowerKeel.Patcher.dll`. Remove the launch option if no other BepInEx mod needs it.

## After installing

- The stub runs once, while the game starts, and reads the mod list then. Restart after every change to the mod list.
- Or let Keel follow: after the game's *Reload* in the Mods menu (Mods, Apply), Keel starts the code mods you switched on and takes switched-off ones out as far as the running game allows.
  - Their patches come off and a BepInEx plugin is stopped.
  - What a mod set up itself stays until a restart, as the game cannot unload code.
  - The same dialog has a *Restart* button (saves the list, closes the game and starts it again). The report window has *Restart the game* (click twice).
- If Keel was switched off at that moment, nothing loads, and switching it on in the running game does not start it: restart the game. The same goes for subscribing to, removing or reinstalling a mod, and for Steam re-downloading Keel's folder.
- If the game log says "Keel is switched off in the game's mod list", switch Keel on in Mods and restart.

## Switching from Anchor Chain or Alpine

- Nothing to delete. While Keel is on, its takeover keeps the other loader from starting (from the second start after installing Keel; see [Takeover](how-it-works.md#takeover)).
- You no longer need the Anchor Chain item: Keel ships Anchor Chain's library (MIT) and uses it when no Anchor Chain folder is switched on.
- Keel handles `[ACConfig]` files itself (checked offline; no mod in the game test used it).
- On Linux, see [Linux (Steam Proton)](#linux-steam-proton) for the Anchor Chain step.
