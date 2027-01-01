# Writing a Keel part

- A **part** is a DLL in Keel's own folder that adds something to the loader, like [Keel Audio](audio.md) or the mod manager.
- Keel names none of its parts: it finds their manifests, starts them in order and says in its report what became of each.
- For something of a mod, write [a mod](modding/first-mod.md): players switch it on and off, and it gets its own Workshop item.

## What a part knows

- Only the contract, `SeaPowerKeel.Contract.dll` ([SEARATS/keel-contract](https://github.com/SEARATS/keel-contract)): interfaces, no code.
- Keel's own classes are out of reach on purpose: a part has no reference to `SeaPowerKeel.dll`.
- `IKeelHost` lends it: the log, a section in the report, rows on the Options tab, settings in Keel's config file, a call every frame, the
  crash report's "what was going on", the game's state, the mods and their code, profiles, the Workshop.
- Missing something there? It is added to the contract first: an interface Keel implements can grow, nothing in it is changed or taken away.

## Layout

```
my-part/
  external/keel-contract/     the contract, a submodule on a release tag
  src/MyPart.csproj
  src/MyPart.cs
```

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>latest</LangVersion>
    <AssemblyName>SeaPowerKeel.MyPart</AssemblyName>
    <Version>1.0.0</Version>
    <KeelPartId>my-part</KeelPartId>
    <KeelPartType>SeaPowerKeel.MyPart.MyPart</KeelPartType>
    <KeelContractDir Condition="'$(KeelContractDir)' == ''">$(MSBuildThisFileDirectory)../external/keel-contract</KeelContractDir>
  </PropertyGroup>
  <Import Project="$(KeelContractDir)/build/KeelPart.targets" />
</Project>
```

```csharp
using System;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.MyPart;

internal sealed class MyPart : IKeelPart
{
    public string Id => "my-part";
    public Version Version { get; } = new(1, 0, 0);

    public void Start(IKeelHost host)
    {
        IKeelSetting<bool> on = host.Settings.Switch("My part", "On", true, "What it does.");
        host.AddReport(() => "My part\n    " + (on.Value ? "on" : "off"));
        host.AddOptions(rows =>
        {
            rows.Header("My part");
            rows.Check("Use it", on.Value, value => on.Value = value, "What it does.");
        });
        host.Log.Info($"My part sees {host.Mods.SwitchedOnFolders().Count} mods.");
    }
}
```

- The DLL's name starts with `SeaPowerKeel.`: Keel does not take such a DLL in its folder for a mod.
- `KeelContractDir` as above: inside Keel the part is built against Keel's copy of the contract.

## The manifest

The build writes it next to the DLL (`SeaPowerKeel.MyPart.part.ini`) from the project's properties:

| Line | Property | Means |
|---|---|---|
| `Id` | `KeelPartId` | its id, the same as `IKeelPart.Id` |
| `Type` | `KeelPartType` | the class that implements `IKeelPart` |
| `Version` | `Version` | its version, the same as `IKeelPart.Version` |
| `Contract` | `KeelPartContract` | the oldest contract it works with; left out: the one it is built against |
| `Start` | `KeelPartStart` | `before-mods` (left out: this one) or `main-menu` |
| `Requires` | `KeelPartRequires` | parts it uses, e.g. `keel-audio >= 1.2, other-part` |

- `before-mods`: mods can use the part from their first line. Touch no UI class (Noesis) there, the game does not survive it.
- `main-menu`: once the game's UI is up.

## Callbacks

- Keel keeps the callbacks registered in `Start` only when it succeeds. A failed part must clean up its own objects and patches.
- Register report sections and Options callbacks in `Start` or later, outside the corresponding report or Options pass.
  Adding another section while writing the report, or another Options callback while building the page, fails that callback.
- Return a string from every report section. An exception or a null result produces a diagnostic in that section.

## When a part does not start

Keel and the other parts go on; the report's *Keel's parts* says why. A part is held when

- it needs a newer contract than Keel has
- a part it requires is missing, too old, starts later, or did not start itself
- parts require each other in a circle, or two have the same id
- its manifest cannot be read, or says another id or version than the DLL
- it throws in `Start`

## Tests

- Its logic in the part's own unit tests, with a stand-in for `IKeelHost`.
- In the game: put the DLL and its `.part.ini` into Keel's folder; nothing in Keel has to change. How: [how-to-test.md](how-to-test.md).

## Into the Workshop item

- Release the part with a tag (`v1.0.0`), then add its repository to Keel: `git submodule add <url> external/my-part`, on that tag.
- `tools/package.ps1` builds Keel and every part under `src/` and `external/` into one Workshop item; every pull request does the same.
- Dependabot opens a pull request when a part has a newer tag.
