# Mods we start with

The partners' needs set the order of the [roadmap](ROADMAP.md)'s Wave 2 and 3.

## I start with my own: Keel Audio and R.A.T.S. Radio Net

My R.A.T.S. mods already run on Keel. The first real change is sound:

- Keel gets **Keel Audio**: the game's whole sound behind one interface ([Keel Audio](../audio.md), [roadmap](ROADMAP.md) Wave 3).
  - every sound of the game by name, the same verbs on each (observe, replace, mute, shape, layer, take over)
  - buses with their own sliders, the game's state, clips, playing, one speech net, game events
- R.A.T.S. Radio becomes **R.A.T.S. Radio Net**: the radio logic (who speaks, callsigns, moods, packs), playing through Keel Audio.
- The voices become packs, each its own item: first **R.A.T.S. Radio English**, more languages later.
- Every sound mod can build on it: VOPSound, alarms, music, other authors' mods.

## Official partner mods

The first official partner mods, and hopefully a lot more to come:

- **VOPSound**: go from the author, invited to the Discord
- **Pilothouse**: go from the author, invited to the Discord
- **Euromod**: interested, full answer still open
- **Modern Naval Operations** (SEST Integration Pack): offered to test Keel against its ~200-item collection, invited to the Discord
  - needs: dependency and load-order checks for its collection (Wave 2), changing map shapes such as Arctic sea ice on the
    map layers (Wave 3)
  - brings the compat pack slot (PR #35): its pack keeps mods without the Keel API running on new builds, with the player's Trust
- **AGM-114's Crimean Tom mods** are available for loader and settings testing.
  - Enable the [Crimean Tom bundle](https://steamcommunity.com/sharedfiles/filedetails/?id=3838295187) or its two standalone items,
    [Amphibs](https://steamcommunity.com/sharedfiles/filedetails/?id=3817593811) and [Deck Tweaks](https://steamcommunity.com/sharedfiles/filedetails/?id=3799146422).
  - Other published items include [Boat Ops](https://steamcommunity.com/sharedfiles/filedetails/?id=3817610390),
    [UNREP](https://steamcommunity.com/sharedfiles/filedetails/?id=3817593145), [Quickload](https://steamcommunity.com/sharedfiles/filedetails/?id=3799145813)
    and the shared [Controls & Settings](https://steamcommunity.com/sharedfiles/filedetails/?id=3839698527) library.
- **One more mod team**: in talks, name follows

- Their needs set the order of Wave 2 and 3; nothing in their mods changes without them.

## Wanted: the dynamic campaign modders

- At least one dynamic campaign on board: Bungalow's DCM, Tofu's Pacific 2027, NineSix's Pacific 2026
- Bungalow's DCM sticks to the base game with no dependency but Keel; Tofu's and NineSix's campaigns need other mods
- Tofu builds performance baselines for units, sensors and weapons from public data, which override mods' own numbers:
  worth looking at as a shared baseline
