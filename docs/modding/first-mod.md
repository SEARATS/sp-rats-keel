# Your first mod

From an empty folder to a mod that runs in the game, and then to the Workshop. The mod is *Play Clock*: it shows how long you have
been playing a mission, in real time and without pauses. The finished version is in [examples/play-clock](../../examples/play-clock).

You need:

- Sea Power with [Keel installed](../install.md), started once
- the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and any code editor
- a little C#. Changing the game's own code is done with [Harmony](https://harmony.pardeike.net/articles/intro.html), and step 3 has a first patch

## Which kind of mod

| | BepInEx plugin | Anchor Chain mod |
|---|---|---|
| Looks like | `[BepInPlugin]` on a `BaseUnityPlugin` | `[ACPlugin]` on an `IAnchorChainMod` |
| Gives you | a log and a settings file, ready to use | `before` and `after` for the order, `[ACConfig]` |
| To build | a second package source | nothing more |

Both run the same under Keel. Take the BepInEx plugin when you have no reason for the other; this page does.

## 1. The project

Make a folder `PlayClock` with these files. Nothing is copied from the game: the packages bring what the mod is built against.

`PlayClock.csproj`

<!-- from examples/play-clock/PlayClock.csproj -->
```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>10.0</LangVersion>
    <!--Keel, and the game you build for: raise them when a new one is out-->
    <KeelVersion Condition="'$(KeelVersion)' == ''">0.10.0</KeelVersion>
    <GameVersion Condition="'$(GameVersion)' == ''">0.9.3</GameVersion>
  </PropertyGroup>

  <!--Same source, same DLL in every folder and at every commit-->
  <PropertyGroup>
    <PathMap>$(MSBuildProjectDirectory)=/_/</PathMap>
    <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
    <DebugType Condition="'$(Configuration)' == 'Release'">none</DebugType>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Keel.ModLoader" Version="$(KeelVersion)" />
    <PackageReference Include="SeaPower.GameLibs" Version="$(GameVersion)" />
    <!--Only for a BepInEx plugin. Both: BepInEx.Core alone brings an older BepInEx.dll-->
    <PackageReference Include="BepInEx.Core" Version="5.4.21" ExcludeAssets="runtime" />
    <PackageReference Include="BepInEx.BaseLib" Version="5.4.21" ExcludeAssets="runtime" />
  </ItemGroup>

  <!--dist\PlayClock is the finished mod folder. With -p:SeaPowerDir="...\Sea Power" it also goes into the game-->
  <Target Name="ModFolder" AfterTargets="Build">
    <ItemGroup>
      <ModFile Include="$(TargetPath);mod\**\*" />
    </ItemGroup>
    <Copy SourceFiles="@(ModFile)" DestinationFolder="dist\$(AssemblyName)\%(RecursiveDir)" />
    <Copy Condition="'$(SeaPowerDir)' != ''" SourceFiles="@(ModFile)"
          DestinationFolder="$(SeaPowerDir)\Sea Power_Data\StreamingAssets\$(AssemblyName)\%(RecursiveDir)" />
  </Target>

</Project>
```

`nuget.config`, because BepInEx has its own package source

<!-- from examples/play-clock/nuget.config -->
```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="BepInEx" value="https://nuget.bepinex.dev/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
    <packageSource key="BepInEx"><package pattern="BepInEx.*" /></packageSource>
  </packageSourceMapping>
</configuration>
```

## 2. The plugin

`Plugin.cs`. Replace `com.you` with something of yours and then never change the id again: settings, dependencies and crash reports go by it.

<!-- from examples/play-clock/Plugin.cs -->
```csharp
using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using SeaPower;
using UnityEngine;

namespace PlayClock;

[BepInPlugin(Id, "Play Clock", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public const string Id = "com.you.playclock";

    private static Plugin instance;
    private ConfigEntry<bool> show;
    private ConfigEntry<int> size;
    private bool inMission;
    private float played;
    private GUIStyle style;

    private void Awake()
    {
        instance = this;
        show = Config.Bind("Clock", "Show", true, "Shows how long you have been playing this mission, in real time and without pauses.");
        size = Config.Bind("Clock", "Size", 20, "Size of the text.");
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
        Logger.LogInfo("Play Clock is ready");
    }

    internal static void MissionStarted()
    {
        instance.inMission = true;
        instance.played = 0f;
        instance.Logger.LogInfo("Mission started");
    }

    internal static void MissionEnded()
    {
        if (!instance.inMission)
            return;
        instance.inMission = false;
        instance.Logger.LogInfo($"Mission ended after {instance.Clock}");
    }

    private string Clock => TimeSpan.FromSeconds(played).ToString(@"h\:mm\:ss");

    // The game counts as paused while a mission loads and while its briefing is open. unscaledDeltaTime: time compression does not speed it up.
    private void Update()
    {
        if (inMission && !GameTime.IsPaused())
            played += Time.unscaledDeltaTime;
    }

    private void OnGUI()
    {
        if (!inMission || played == 0f || !show.Value)
            return;
        style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter };
        style.fontSize = size.Value;
        GUI.Label(new Rect(0, 60, Screen.width, size.Value * 2), $"Playing for {Clock}", style);
    }
}
```

- `Awake` runs once, when Keel starts the mod
- `Config.Bind` makes `BepInEx\config\com.you.playclock.cfg`, where the player changes the values
- `Update` runs every frame. `GameTime.IsPaused()` is the game's own code: you can call whatever is public there
- `OnGUI` is Unity's simplest way to put text on the screen, enough for a label

## 3. Hear when a mission starts

The plugin needs to know when a mission begins and ends. `Patches.cs` runs its own line after two methods of the game:

<!-- from examples/play-clock/Patches.cs -->
```csharp
using HarmonyLib;
using SeapowerUI.ViewModels;

namespace PlayClock;

[HarmonyPatch(typeof(MainGameViewModel), nameof(MainGameViewModel.OnStart))]
internal static class MissionStartPatch
{
    private static void Postfix() => Plugin.MissionStarted();
}

// OnDestroy is private, so nameof does not reach it and the name is a text.
[HarmonyPatch(typeof(MainGameViewModel), "OnDestroy")]
internal static class MissionEndPatch
{
    private static void Postfix() => Plugin.MissionEnded();
}
```

To find such a method, open `Sea Power_Data\Managed\Seapower-Scripts.dll` in [ILSpy](https://github.com/icsharpcode/ILSpy). Before you
patch something, look at [Interfaces](interfaces.md): Keel may already offer it.

## 4. The mod folder

The game wants a folder per mod with an `_info.ini`. Put this one into `mod\_info.ini`:

<!-- from examples/play-clock/mod/_info.ini -->
```ini
[Language_en]
Name=Play Clock
Description=Shows how long you have been playing this mission, in real time and without pauses. Needs the mod loader Keel.

[Compatibility]
GreaterThanEqualToVersion=0.9.3
LessThanVersion=0.10.0
```

- `[Compatibility]` is the range of game versions you tested. Outside it the game warns the player at the start, and it does not
  download your updates.

## 5. Build it and play

```
dotnet build -c Release -p:SeaPowerDir="C:\Program Files (x86)\Steam\steamapps\common\Sea Power"
```

This makes `dist\PlayClock`, the finished mod folder, and copies it into the game's `StreamingAssets`. Close the game before you build
again, because it keeps the DLL open.

1. Start the game, open *Mods*, tick *Play Clock*, *Accept*, then *Restart*
2. Press Ctrl+Shift+K: Keel's report has to say `RUNNING` next to *Play Clock*
3. Play a mission: the clock is at the top of the screen once you have pressed *Play* in the briefing

It does not say `RUNNING`, or nothing happens? [When something breaks](when-it-breaks.md).

## 6. Put it on the Workshop

1. Change the id, the name and the text in `_info.ini` to yours, and build again
2. In the game: *Mods*, then *Create Mod*. Choose the folder `dist\PlayClock` and a picture, write the title and the text
3. Under *Required Workshop IDs* enter `3835527459`. That is Keel, and without it your mod does nothing for your players
4. Leave it private, upload it, subscribe to it yourself and try it once without your local copy
5. Then make it public

For an update raise the version in `[BepInPlugin]`, build, and choose your item in the same window.

Next: [How do I ...](how-to.md) for dependencies, load order and building on GitHub, [Interfaces](interfaces.md) for what Keel does for you.
