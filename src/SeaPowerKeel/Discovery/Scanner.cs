using System.Collections.Generic;
using System.IO;
using System.Linq;
using System;
using Mono.Cecil;
using SeaPowerKeel.Checks;
using SeaPowerKeel.CompatPacks;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.Startup;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// Finds the plugins in the mod folders by reading the DLLs' metadata (Mono.Cecil) without loading them: nothing of a
/// mod runs, and no DLL gets locked, before Keel has decided to start it.
/// </summary>
internal static class Scanner
{
    // Never plugins of their own: Keel itself and Anchor Chain's two loader DLLs (which Keel only uses as a library).
    // Only these exact names: a mod called AnchorChainSomething.dll is a mod.
    private static string ExcludedReason(string file)
    {
        string name = Path.GetFileName(file);
        if (name.StartsWith("SeaPowerKeel", StringComparison.OrdinalIgnoreCase))
            return "Keel itself.";
        if (name.Equals("AnchorChain.dll", StringComparison.OrdinalIgnoreCase))
            return "Anchor Chain's own library: Keel uses it as a library for Anchor Chain mods and never as a plugin.";
        if (name.Equals(KeelNames.AnchorChainPreloaderFile, StringComparison.OrdinalIgnoreCase))
            return "Anchor Chain's preloader (the BepInEx stub that starts Anchor Chain): not a mod.";
        return null;
    }

    /// <param name="searchDirs">Where Cecil looks for assemblies a DLL's attributes refer to (an enum argument such as
    /// BepInDependency's flags needs BepInEx.dll): the game's Managed folder and BepInEx\core. The mod folders are added.</param>
    /// <param name="skipped">Receives every DLL left out on purpose, with the reason (may be null).</param>
    public static List<PluginEntry> Scan(IList<ModFolder> folders, GameBuild build, Action<string> warn, List<SkippedDll> skipped, params string[] searchDirs) =>
        Scan(folders, build, warn, skipped, null, searchDirs);

    /// <param name="findings">Receives the compat packs the DLLs declare and the libraries (DLLs without a plugin), in scan order (may be null).</param>
    public static List<PluginEntry> Scan(IList<ModFolder> folders, GameBuild build, Action<string> warn, List<SkippedDll> skipped, ScanFindings findings, params string[] searchDirs)
    {
        var all = new List<PluginEntry>();
        int order = 0;
        using var resolver = new DefaultAssemblyResolver();
        foreach (string d in searchDirs.Concat(folders.Select(f => f.Path)).Where(Directory.Exists))
            resolver.AddSearchDirectory(d);
        foreach (ModFolder folder in folders)
        {
            Manifest manifest = Manifest.Read(folder.Path, warn);
            string[] info = folder.InfoLines;
            bool folderEarly = EarlyStart.InInfoIniLines(info, EarlyStart.InfoKey);
            bool folderBlocking = EarlyStart.InInfoIniLines(info, EarlyStart.BlockingInfoKey);
            List<RequiredItem> required = RequiredItems.OfFolder(folder.Path);
            List<string> dlls;
            try
            {
                dlls = ModFiles.Shared.Dlls(folder.Path)
                                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception ex)
            {
                warn($"Cannot read mod folder {folder.Label}: {ex.Message}");
                continue;
            }
            foreach (string dll in dlls)
            {
                string excluded = ExcludedReason(dll);
                string versionReason = excluded == null ? manifest?.Mismatch(dll, build) : null;
                string why = excluded ?? versionReason;
                if (why != null)
                {
                    skipped?.Add(new SkippedDll { Path = dll, Folder = folder, Reason = why, VersionFiltered = versionReason != null });
                    continue;
                }
                List<PluginEntry> found = ScanDll(dll, folder, warn, resolver, findings, order);
                // Some mods carry both entries in one DLL: the Anchor Chain one for the Workshop, the BepInEx one for players
                // who copy the DLL into BepInEx\plugins. From a mod folder only the Anchor Chain entry is meant to run
                // (the one Anchor Chain uses, the one the author tested); starting both would run the mod twice.
                // A DLL with both is by design (the BepInEx entry is the author's backup): the backup is left out quietly, no row
                // and no warning (rgreat 2026-11-12); its GUID still counts for dependencies, through the Anchor Chain entry.
                PluginEntry acEntry = found.FirstOrDefault(p => p.Kind == PluginKind.AnchorChain && p.Exported);
                if (acEntry != null)
                {
                    foreach (PluginEntry p in found.Where(p => p.Kind == PluginKind.BepInEx).ToList())
                    {
                        if (p.Guid != acEntry.Guid)
                            acEntry.AlsoKnownAs.Add(p.Guid);
                        found.Remove(p);
                    }
                }
                foreach (PluginEntry p in found)
                {
                    p.Order = order++;
                    p.StartEarly |= folderEarly || folderBlocking;
                    p.BlockingStart |= folderBlocking;
                    p.RequiredItems.AddRange(required);
                    all.Add(p);
                }
            }
        }
        return all;
    }

    // Read as data like the opt-ins of ScanDll: the author's opt-out of copies, a compat pack the DLL declares (nothing of it
    // runs before the player has trusted it, see CompatPackPass), or the DLL as a library when it has no plugin.
    private static void Record(AssemblyDefinition assembly, string dll, ModFolder folder, Action<string> warn, List<PluginEntry> result, ScanFindings findings, int order)
    {
        bool noCompatPack = CompatPackDecl.OptsOut(assembly);
        result.ForEach(e => e.NoCompatPack = noCompatPack);
        if (findings == null)
            return;
        if (CompatPackDecl.Read(assembly, dll, folder, warn) is { } compatPack)
            findings.CompatPacks.Add(compatPack);
        else if (result.Count == 0)
            findings.Libraries.Add(new LibraryDll { Path = dll, Folder = folder, AssemblyName = assembly.Name.Name, Order = order, NoCompatPack = noCompatPack });
    }

    internal static List<PluginEntry> ScanDll(string dll, ModFolder folder, Action<string> warn, IAssemblyResolver resolver, ScanFindings findings = null, int order = 0)
    {
        var result = new List<PluginEntry>();
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(dll));
            using ModuleDefinition module = ModuleDefinition.ReadModule(stream, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver });
            bool dllBlocking = EarlyStart.AssemblyBlocks(module.Assembly), dllEarly = dllBlocking || EarlyStart.AssemblyAsks(module.Assembly);
            foreach (TypeDefinition type in module.GetTypes())
            {
                if (!type.IsClass || type.IsAbstract || !type.HasCustomAttributes)
                    continue;
                PluginEntry entry = null;
                try
                {
                    CustomAttribute bep = Attr(type, "BepInEx.BepInPlugin");
                    CustomAttribute ac = Attr(type, "AnchorChain.ACPlugin");
                    if (bep != null && Inherits(type, "BepInEx.BaseUnityPlugin"))
                        entry = FromBepInEx(type, bep);
                    else if (ac != null && Implements(type, "AnchorChain.IAnchorChainMod"))
                    {
                        entry = FromAnchorChain(type, ac);
                        // Anchor Chain looks at the DLL's exported (public) types only; a plugin class that is not public never runs there.
                        if (!IsExported(type))
                        {
                            entry.Exported = false;
                            entry.Stop(PluginState.Skipped, "The plugin class is not public: Anchor Chain only looks at public classes and would not start it, so neither does Keel.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    // one unreadable type must not hide the DLL's other plugins
                    warn($"Cannot read the plugin attributes of {type.FullName} in {Path.GetFileName(dll)} ({folder.Label}): {ex.Message}");
                }
                if (entry == null)
                    continue;
                entry.Dll = dll;
                entry.AssemblyName = module.Assembly.Name.Name;
                entry.TypeName = type.FullName.Replace('/', '+');
                entry.Folder = folder;
                entry.StartEarly = dllEarly;
                entry.BlockingStart = dllBlocking;
                result.Add(entry);
            }
            Record(module.Assembly, dll, folder, warn, result, findings, order);
        }
        catch (BadImageFormatException)
        {
            // a native DLL next to the mod (audio, codecs ...): not ours to look at
        }
        catch (Exception ex)
        {
            warn($"Cannot read {Path.GetFileName(dll)} in {folder.Label}: {ex.Message}");
        }
        return result;
    }

    private static PluginEntry FromBepInEx(TypeDefinition type, CustomAttribute plugin)
    {
        var e = new PluginEntry
        {
            Kind = PluginKind.BepInEx,
            Guid = Str(plugin, 0),
            Name = Str(plugin, 1),
            Version = ParseVersion(Str(plugin, 2)) ?? new Version(1, 0),
        };
        foreach (CustomAttribute a in Attrs(type, "BepInEx.BepInDependency"))
        {
            var d = new Dependency { Guid = Str(a, 0) };
            if (a.ConstructorArguments.Count > 1)
            {
                object second = a.ConstructorArguments[1].Value;
                if (second is string min)
                    d.Min = ParseVersion(min);
                else if (second is int flags)
                    d.Hard = (flags & 1) != 0;   // DependencyFlags: 1 hard, 2 soft
            }
            e.Dependencies.Add(d);
        }
        foreach (CustomAttribute a in Attrs(type, "BepInEx.BepInIncompatibility"))
            e.Incompatible.Add(Str(a, 0));
        foreach (CustomAttribute a in Attrs(type, "BepInEx.BepInProcess"))
            e.Processes.Add(Str(a, 0));
        return e;
    }

    private static PluginEntry FromAnchorChain(TypeDefinition type, CustomAttribute plugin)
    {
        var e = new PluginEntry
        {
            Kind = PluginKind.AnchorChain,
            Guid = Str(plugin, 0),
            Name = Str(plugin, 1),
            Version = ParseVersion(Str(plugin, 2)) ?? new Version(1, 0),
        };
        // "before"/"after" only order the start; Keel does not refuse a mod because a plugin it wants to run around is absent.
        e.LoadBefore.AddRange(StrArray(plugin, 3));
        foreach (string after in StrArray(plugin, 4))
            e.Dependencies.Add(new Dependency { Guid = after, Hard = false });
        foreach (CustomAttribute a in Attrs(type, "AnchorChain.ACDependency"))
            e.Dependencies.Add(new Dependency { Guid = Str(a, 0), Min = ParseVersion(Str(a, 1)), Max = ParseVersion(Str(a, 2)) });
        foreach (CustomAttribute a in Attrs(type, "AnchorChain.ACIncompatibility"))
            e.Incompatible.Add(Str(a, 0));
        CustomAttribute config = Attr(type, "AnchorChain.ACConfig");
        e.UsesAcConfig = config != null;
        if (config != null && config.ConstructorArguments.Count > 0 && config.ConstructorArguments[0].Value is bool required)
            e.AcConfigRequired = required;
        return e;
    }

    /// <summary>What <c>Assembly.GetExportedTypes</c> returns: a public type, or a public type nested in exported types only.</summary>
    internal static bool IsExported(TypeDefinition t)
    {
        for (; t != null; t = t.DeclaringType)
        {
            if (t.DeclaringType == null)
                return t.IsPublic;
            if (!t.IsNestedPublic)
                return false;
        }
        return true;
    }

    private static CustomAttribute Attr(TypeDefinition t, string fullName) => Attrs(t, fullName).FirstOrDefault();

    private static IEnumerable<CustomAttribute> Attrs(TypeDefinition t, string fullName) =>
        t.CustomAttributes.Where(a => a.AttributeType.FullName == fullName);

    private static string Str(CustomAttribute a, int i) =>
        i < a.ConstructorArguments.Count ? a.ConstructorArguments[i].Value as string : null;

    private static IEnumerable<string> StrArray(CustomAttribute a, int i)
    {
        if (i < a.ConstructorArguments.Count && a.ConstructorArguments[i].Value is CustomAttributeArgument[] items)
            return items.Select(x => x.Value as string).Where(s => !string.IsNullOrEmpty(s));
        return Enumerable.Empty<string>();
    }

    // Walks base types inside the mod's own module; stops at the first one from another assembly.
    private static bool Inherits(TypeDefinition type, string baseName)
    {
        TypeReference b = type.BaseType;
        for (int depth = 0; b != null && depth < 16; depth++)
        {
            if (b.FullName == baseName)
                return true;
            if (b.Scope != type.Module && b.Scope != type.Module.Assembly?.Name)
                return false;
            TypeDefinition def = b.Resolve();
            if (def == null)
                return false;
            b = def.BaseType;
        }
        return false;
    }

    private static bool Implements(TypeDefinition type, string interfaceName)
    {
        for (TypeDefinition t = type; t != null;)
        {
            if (t.Interfaces.Any(i => i.InterfaceType.FullName == interfaceName))
                return true;
            TypeReference b = t.BaseType;
            if (b == null || b.Scope != type.Module && b.Scope != type.Module.Assembly?.Name)
                return false;
            t = b.Resolve();
        }
        return false;
    }

    public static Version ParseVersion(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return null;
        string clean = new string(s.Trim().TrimStart('v', 'V').TakeWhile(c => char.IsDigit(c) || c == '.').ToArray()).Trim('.');
        if (clean.Length == 0)
            return null;
        if (!clean.Contains('.'))
            clean += ".0";
        return Version.TryParse(clean, out Version v) ? v : null;
    }
}

/// <summary>
/// The scan Keel makes from the disk's mod list before the game's first frame, to see whether a mod asks to start early.
/// When the game's own list later turns on the same folders in the same order, the scan is used as it is (each DLL is read once);
/// its warnings and left-out DLLs are passed on only then, so nothing is reported twice.
/// </summary>
internal sealed class EarlyScan
{
    public List<PluginEntry> Plugins;
    private List<ModFolder> folders;
    private readonly List<string> warnings = new();
    private readonly List<SkippedDll> skipped = new();

    private readonly ScanFindings found = new();

    public static EarlyScan Of(List<ModFolder> enabled, GameBuild build, params string[] searchDirs)
    {
        var scan = new EarlyScan { folders = enabled };
        scan.Plugins = Scanner.Scan(enabled, build, scan.warnings.Add, scan.skipped, scan.found, searchDirs);
        return scan;
    }

    /// <summary>The plugins for <paramref name="enabled"/>, bound to its folders; null when the scan saw other folders.</summary>
    public List<PluginEntry> UseFor(List<ModFolder> enabled, Action<string> warn, List<SkippedDll> skippedOut, ScanFindings foundOut = null)
    {
        if (enabled.Count != folders.Count || enabled.Where((f, i) => !SamePath(f.Path, folders[i].Path)).Any())
            return null;
        // The game's list has its own folder objects: the plugins point at those from now on.
        foreach (PluginEntry p in Plugins)
            p.Folder = Rebind(p.Folder, enabled);
        foreach (SkippedDll d in skipped)
            d.Folder = Rebind(d.Folder, enabled);
        foreach (CompatPackDecl d in found.CompatPacks)
            d.Folder = Rebind(d.Folder, enabled);
        foreach (LibraryDll d in found.Libraries)
            d.Folder = Rebind(d.Folder, enabled);
        warnings.ForEach(warn);
        skippedOut.AddRange(skipped);
        foundOut?.CompatPacks.AddRange(found.CompatPacks);
        foundOut?.Libraries.AddRange(found.Libraries);
        return Plugins;
    }

    private ModFolder Rebind(ModFolder f, List<ModFolder> enabled)
    {
        int i = f == null ? -1 : folders.IndexOf(f);
        return i < 0 ? f : enabled[i];
    }

    private static bool SamePath(string a, string b) =>
        string.Equals((a ?? "").TrimEnd('\\', '/'), (b ?? "").TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}
