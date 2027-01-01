# For mod authors

Your mod loads as built: Keel runs plain BepInEx plugins and Anchor Chain mods, and you do not have to use anything of Keel's.
List Keel as your Workshop item's required item (3835527459), and your players need no other loader.

| You want to | Page |
|---|---|
| make your first code mod, from an empty folder to the Workshop | [Your first mod](modding/first-mod.md) |
| do one certain thing: need another mod, set an order, build on GitHub, start early | [How do I ...](modding/how-to.md) |
| use sounds, events and more through Keel instead of patching the game | [Interfaces](modding/interfaces.md) |
| bring a mod you already have to Keel | [Move your mod to Keel](modding/move-to-keel.md) |
| find out why your mod does not start, or what a game update broke | [When something breaks](modding/when-it-breaks.md) |
| keep other authors' DLLs running on a new game build | [Compat packs](modding/compat-packs.md) |
| add something to Keel itself | [Writing a Keel part](keel-parts.md) |

Two small mods to copy, both built with every change to Keel:

| Example | Shows |
|---|---|
| [Play Clock](../examples/play-clock) | a BepInEx plugin with settings and two Harmony patches |
| [Missile Bell](../examples/missile-bell) | an Anchor Chain mod on [Keel Audio](audio.md), without a patch of its own |

Questions: [R.A.T.S. Discord](https://discord.gg/CzuHd4f8Yf), `#modding-forum`, whichever loader you use.

## Where the old sections went

This used to be one long page. Old links still land here:

- <a id="1-a-plain-bepinex-plugin-recommended"></a><a id="2-an-anchor-chain-mod"></a>BepInEx plugin or Anchor Chain mod: [Which kind of mod](modding/first-mod.md#which-kind-of-mod)
- <a id="an-optional-order"></a>An optional order: [Set an optional order](modding/how-to.md#set-an-optional-order)
- <a id="build-your-mod-in-ci"></a><a id="reproducible-builds"></a>Build your mod in CI: [Build on GitHub](modding/how-to.md#build-on-github)
- <a id="select-dlls-by-game-build"></a>Select DLLs by game build: [Ship one DLL per game version](modding/how-to.md#ship-one-dll-per-game-version)
- <a id="start-early-opt-in"></a>Start early: [Start while the game loads](modding/how-to.md#start-while-the-game-loads)
- <a id="prepare-startup-data"></a>Prepare startup data: [Read files during the splash](modding/how-to.md#read-files-during-the-splash)
- <a id="required-workshop-items"></a>Required Workshop items: [Need another mod](modding/how-to.md#need-another-mod)
- <a id="the-game-version-check"></a>The game-version check: [What Keel checks before it loads your DLL](modding/when-it-breaks.md#what-keel-checks-before-it-loads-your-dll)
- <a id="standing-down-your-mod-runs-but-does-nothing-for-now"></a>Standing down: [Say that your mod does nothing for now](modding/how-to.md#say-that-your-mod-does-nothing-for-now)
- <a id="errors"></a>Errors: [When something breaks](modding/when-it-breaks.md)
- <a id="compat-packs"></a>Compat packs: [Compat packs](modding/compat-packs.md)
- <a id="audio-keel-audio"></a>Audio: [Keel Audio](audio.md)
