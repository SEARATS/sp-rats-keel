# Testing Keel - for people and for AI agents (Claude, Codex ...)

How a change to Keel is tested. The test machine, the ground rules, driving the game and the record are the same for every Sea
Power mod and live in the **R.A.T.S. Test Rig**: [docs/agent-testing.md](https://github.com/SEARATS/sp-testrig/blob/main/docs/agent-testing.md).
Follow that file; this one adds Keel's own part. Build commands and the layout: [building.md](building.md).

## 1. Set up (once)

| Step | How |
|---|---|
| Tools | .NET SDK 8 (`global.json` pins 8.0.4xx), git, PowerShell 5.1+, Python 3 for `tools/release-check.py` |
| Clone | `git clone https://github.com/SEARATS/sp-rats-keel`, then `git submodule update --init` (the contract Keel is built against, method history) |
| Game files | Sea Power on the current main (public) branch: its `Sea Power_Data\Managed` folder; BepInEx 5.4.23.2 via `tools/bepinex.ps1` (hash checked) |
| Test machine | [R.A.T.S. Test Rig](https://github.com/SEARATS/sp-testrig): Windows VM or `linux/rig.sh` |

## 2. Offline checks (no game, every time, all green before a game start)

For the setup CLI, run `./tools/test-setup-cli.ps1 -SetupExe <packaged-KeelSetup.exe>` on Windows with the game closed. This uses the packaged starter and patcher in a temporary game folder. It checks prompts, dry runs, status, repeat installs and byte-for-byte restore of manual installations.

```
dotnet build src/SeaPowerKeel/SeaPowerKeel.csproj -c Release
dotnet test tests/SeaPowerKeel.Tests -c Release            # tools/run-tests.ps1: the same without game files
powershell -File tools/style-check.ps1                       # -Fix applies the changes
dotnet run -c Release --project tools/offline-check -- --selftest "<Managed>" "<Sea Power>\BepInEx\core"
dotnet run -c Release --project tools/offline-check -- --inicheck "<Managed>"
dotnet run -c Release --project tools/offline-check -- --audiocheck "<Managed>"
dotnet run -c Release --project tools/offline-check -- "<Managed>" "<Sea Power>\BepInEx\core" "<folder with mod copies>"
```

| Check | Catches |
|---|---|
| Build | compile errors against the game's current `Managed` DLLs |
| Unit tests | pure logic: start order, versions, mod list, crash text, report states; run on every PR (`.github/workflows/tests.yml`) |
| Style check | whitespace, line breaks and unused usings against `.editorconfig`; run on every PR |
| `--selftest` | Keel's own logic on stand-in mods (scanner, entry point, start order, `[ACConfig]`, Anchor Chain hand-over) and the parts that need the game's DLLs, about 340 checks |
| `--inicheck` | whether the game's `IniHandler` still has what `[ACConfig]` needs |
| `--audiocheck` | whether the game still has every part [Keel Audio](audio.md) hooks or reads; a FAIL names the sound points and events lost |
| A mod folder | how Keel treats real mods (missing members, start order); copy Workshop items into a temp folder first |

## 3. Keel in the test machine

- `tools/package.ps1` stages `dist\SeaPowerKeel\`; copy its files over Keel's Workshop folder in the VM
  (`steamapps\workshop\content\1286220\3835527459`), game closed. Keep a copy of what you replace and put it back after.
- A fresh install: KeelSetup.exe from that folder, or by hand (BepInEx zip into the game folder + `SeaPowerKeel.Stub.dll` into
  `BepInEx\plugins`); Linux: `rig.sh install`.
- Startup-failure and rollback behaviour: `tools/recovery-fixtures` (its README; disposable, never in normal play).

## 4. Keel's states to reach and read

| Want | How |
|---|---|
| The What's new card | set a mod one version back in `BepInEx\Keel-seen.txt` (`plugin <tab> folder <tab> guid <tab> version`) before the start; Keel rewrites it at every start |
| The version question's look | `Loading.VersionQuestion = Ask` in `BepInEx\config\dev.sewerlabs.seapowerkeel.cfg` (Auto answers it itself) |
| The report | Ctrl+Shift+K in the game, or `BepInEx\Keel-report.txt` (line 1 = game build) |
| Times of every line | `BepInEx\Keel-log.txt` (older sessions in `Keel-log.1.txt` ...) |
| Takeover from a first start | remove `BepInEx\patchers\SeaPowerKeel.Patcher.dll` and `BepInEx\cache\chainloader_typeloader.dat` |

- Pass-when texts use Keel's words: a start that throws is FAILED (red), errors are amber.

## Releases

- Merges never bump the version; they add bullets under `## Unreleased` in the CHANGELOG. A release is a deliberate snapshot,
  tested from its tag: [community/releases.md](community/releases.md).
