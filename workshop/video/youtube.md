# YouTube uploads (channel @SewerRatte)

Thumbnails: [SEARATS/sp-media](https://github.com/SEARATS/sp-media/tree/main/sp-rats-keel/workshop/video)

## 1. keel-install-clean.mp4

- Private since 2026-11-28 (replaced by 4 and 5) · was https://youtu.be/m66tiCyWSNw · thumbnail `thumb-install.jpg`

**Title:** R.A.T.S. Keel - Install the Sea Power mod loader on a clean game

**Description:**
- R.A.T.S. Keel: the mod loader for Sea Power. Replaces Anchor Chain and Alpine's Mod Loader.
- Subscribe, run KeelSetup.exe, switch Keel on, restart once.
- Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3835527459
- Source and docs: https://github.com/SEARATS/sp-rats-keel
- Bugs, ideas, questions: https://hub.sewerlabs.dev/s/keel

## 2. keel-when-a-mod-breaks.mp4

- Live: https://youtu.be/JrRR7d8NbhU · thumbnail `thumb-breaks.jpg`

**Title:** R.A.T.S. Keel - What happens when a Sea Power mod breaks

**Description:**
- A mod that fails: the Keel card turns amber, the report says which mod and why.
- A mod that crashes the game: Keel's crash window names it and keeps it off; Send report in one click.
- Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3835527459
- Bugs, ideas, questions: https://hub.sewerlabs.dev/s/keel

## 3. keel-switch-from-anchor-chain-alpine.mp4

- Live: https://youtu.be/vc_UddZHn0g · thumbnail `thumb-switch.jpg`

**Title:** R.A.T.S. Keel - Switch from Anchor Chain or Alpine's Mod Loader

**Description:**
- Nothing to uninstall: KeelSetup sets the other loader aside, Keel runs every mod.
- Restore in KeelSetup puts everything back.
- Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3835527459
- Bugs, ideas, questions: https://hub.sewerlabs.dev/s/keel

## 4. keel-install-setup.mp4

- Live: https://youtu.be/2_3t80ni4OE · thumbnail `thumb-install-setup.jpg` (2026-11-28, public)

**Title:** Keel – Install the Sea Power mod loader with KeelSetup

**Description:**
- Keel: the Sea Power mod loader, the further development of Anchor Chain. It can replace Alpine's Mod Loader, but not every Alpine mod may work.
- Subscribe to Keel on the Steam Workshop.
- Open Keel's Workshop folder, run KeelSetup.exe, click Install. It adds BepInEx if it is missing.
- Start Sea Power, tick Keel and your mods in the Mod Manager, Accept.
- Restart once: Keel's loading window counts every mod, problems show on the Keel card.
- Ctrl+Shift+K opens the full report: every mod, and why one did not start.
- Workshop, Source and docs, Bugs/ideas/questions links

## 5. keel-install-linux.mp4

- Live: https://youtu.be/m3LcgFdr7NY · thumbnail `thumb-install-linux.jpg` (2026-11-28, public)

**Title:** Keel – Install the Sea Power mod loader on Linux (Steam + Proton)

**Description:**
- Keel on Linux: Sea Power through Steam and Proton, installed by hand.
- Subscribe to Keel, start the game once, tick Keel in the Mod Manager, close the game.
- Download the Windows BepInEx zip (BepInEx_win_x64_5.4.23.2, not the Linux one) and unzip it into the game folder.
- Copy SeaPowerKeel.Stub.dll from Keel's Workshop folder (copy-to-BepInEx-plugins) into BepInEx/plugins.
- Steam → Sea Power → Properties → Launch Options: WINEDLLOVERRIDES="winhttp=n,b" %command% (no ">" in YouTube descriptions: use arrows)
- Start the game from Steam; Ctrl+Shift+K opens Keel's report.
- Workshop, Source and docs, Bugs/ideas/questions links

## 6. keel-install-byhand.mp4

- Live: https://youtu.be/zgh4juVfNAw · thumbnail `thumb-install-byhand.jpg` (2026-11-28, public)

**Title:** Keel – Install the Sea Power mod loader by hand (no setup program)

**Description:**
- Keel without KeelSetup.exe: BepInEx plus one file to copy.
- Subscribe to Keel on the Steam Workshop, start Sea Power, tick Keel in the Mod Manager, Accept, close the game.
- Download BepInEx_win_x64_5.4.23.2.zip from BepInEx's GitHub release.
- Unzip it into the game folder, next to Sea Power.exe. Make the folder BepInEx\plugins.
- Copy SeaPowerKeel.Stub.dll from Keel's Workshop folder (copy-to-BepInEx-plugins) into BepInEx\plugins.
- Start the game: Keel sets up the rest; when the loading window slides into the corner, Keel has loaded.
- Ctrl+Shift+K opens the report. To undo: delete Keel's two files.
- Workshop, README steps, Bugs/ideas/questions links

## All of them
- Not made for kids; no paid promotion; category Gaming; game: Sea Power
- Playlist: R.A.T.S. Keel (public)
- Thumbnails: 1280x720, `video/tools/make_thumbs.py` in the meta folder
- Narration (1-3): Chatterbox voice (not to be claimed as a recording); 4-6 carry captions, no voice
