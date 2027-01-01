# Keel.ModLoader

Build a Sea Power mod for [Keel](https://github.com/SEARATS/sp-rats-keel), the mod loader, on any PC and in GitHub CI.

```
dotnet add package Keel.ModLoader
dotnet add package SeaPower.GameLibs
```

- **In the package**: Anchor Chain's library (`[ACPlugin]`, `IAnchorChainMod`), Keel's public API with Keel Audio, and HarmonyX in the version players run
- **Compile-only**: nothing is copied into your mod's build; players get the real files from Keel and BepInEx
- **The game's DLLs** are not in here: they come from Triassic Games' `SeaPower.GameLibs`, pick the version of the game you build for
- **Target** `netstandard2.1`
- **Players need Keel**: list it as your Workshop item's required item (3835527459)

[Your first mod](https://github.com/SEARATS/sp-rats-keel/blob/main/docs/modding/first-mod.md), step by step, and [how to build it on GitHub](https://github.com/SEARATS/sp-rats-keel/blob/main/docs/modding/how-to.md#build-on-github).

License: R.A.T.S. Source License, mods may reference this package. Anchor Chain's library is MIT (`THIRD-PARTY.txt`).
