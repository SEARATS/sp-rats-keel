using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System;
using Mono.Cecil;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Crash;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.CompatPacks;

/// <summary>
/// The compat packs of one pass of StartPlugins (start-up or a Mods menu reload), before anything of the pass is checked, planned or
/// loaded. A compat pack is another mod's code that looks at every DLL of the pass and may keep one out, or hand Keel an image of its own
/// in Keel's cache for a DLL it claimed. Keel runs a compat pack only while the player trusts that exact file (TrustedCompatPacks), and
/// checks every image itself before it uses it: same assembly and plugins as the original, no new references, made for this game
/// build. The contract has only BCL types and is called by reflection, so a compat pack needs no reference to Keel
/// (docs/for-mod-authors.md, "Compat packs"). Kept apart from Unity so it can be tested offline.
/// </summary>
internal sealed class CompatPackPass
{
    public const int ContractVersion = 1;
    public const string HeldKeyPrefix = CrashText.CompatPackKeyPrefix;

    public List<CompatPackDecl> Declared = new();
    public List<PluginEntry> Plugins = new();       // the pass's new entries only
    public List<LibraryDll> Libraries = new();
    public string ManagedPath, BepInExCore, GameVersion, NativeSha256, CacheRoot;
    public bool Reload;
    public Dictionary<string, string> Trusted = new(StringComparer.OrdinalIgnoreCase);     // compat pack id -> SHA-256 of its file
    public HashSet<string> Disabled = new(StringComparer.OrdinalIgnoreCase);
    public CrashGuard Crash;
    public bool HoldCrashers = true;
    public Func<string, Assembly> Load = Assembly.LoadFrom;
    public Func<string, string> IndexedPath = _ => null;     // Runner's library index: assembly name -> path
    public Action<string, string> SetIndex = (_, _) => { };  // null path: out of the index
    /// <summary>What became of a published file: the image to use for it, or null when it is kept out (Runner's library index).</summary>
    public Action<string, string> Replaced = (_, _) => { };
    /// <summary>An image Keel validated and its SHA-256: Runner loads that file only while it still has this hash.</summary>
    public Action<string, string> Pin = (_, _) => { };
    public Func<string, string> LoadedFrom = LocationLoaded;
    public List<SkippedDll> Skipped = new();
    public TimeSpan CallLimit = TimeSpan.FromSeconds(30);
    /// <summary>True while the game is held for a blocking start (no frames to give): a Prepare call is then waited for, not polled.</summary>
    public Func<bool> Blocking = () => false;
    /// <summary>True when a mod of an earlier pass already runs: then a worker call shares the game with mod code (crash blame).</summary>
    public Func<bool> ModsRunning = () => true;
    public Action<string> Log = _ => { };

    public readonly List<string> Notes = new();
    /// <summary>Compat packs that did not run only because the player has not trusted this file yet: the report offers to trust them.</summary>
    public readonly List<CompatPackDecl> Untrusted = new();
    /// <summary>A FailClosed compat pack did not run: no plugin of the pass starts.</summary>
    public bool Stopped;
    /// <summary>Which compat pack stopped the pass and why ("Label: reason"), for Keel's message box.</summary>
    public string StopReason;
    /// <summary>Every mod DLL a compat pack (or a claim's fallback) kept out, with the reason, for Keel's message box.</summary>
    public readonly List<(string mod, string why)> Held = new();

    /// <summary>How many DLLs of these plugins and libraries the compat pack claims (for the question before the pass).</summary>
    public static int ClaimedIn(CompatPackDecl decl, IEnumerable<PluginEntry> plugins, IEnumerable<LibraryDll> libraries)
    {
        var hashes = new HashSet<string>(plugins.Select(p => (p.Dll, p.Sha256)).Distinct().Select(x => x.Sha256)
            .Concat(libraries.Select(l => FileHash.Sha256(l.Path))));
        return decl.Claims.Count(c => hashes.Contains(c.SourceSha256));
    }

    private enum Decision { Unchanged, Use, KeepOut, Skip }

    private sealed class Dll
    {
        public string Path, Sha256, AssemblyName;
        public ModFolder Folder;
        public bool IsLibrary, NoCompatPack;
        public List<PluginEntry> Entries;
        public int Order;
    }

    private sealed class CompatPack
    {
        public CompatPackDecl Decl;
        public bool Trusted;
        public string NotRunning;
        public object Instance;
        public MethodInfo Begin, Prepare;
        public string Root;
        public readonly Stopwatch Watch = new();
        public int Prepared, HeldClaimed, HeldUnclaimed, Rejected;
        public readonly List<string> Violations = new();
        public string Label => Decl.Label;
    }

    private sealed class Outcome
    {
        public Dll Dll;
        public CompatPack By;
        public CompatPackClaim Claim;
        public Decision Decision;
        public string Path, Audit, Reason;
        public List<string> LoadFirst = new(), Warn = new();
        public readonly Dictionary<string, Dll> FirstSources = new(StringComparer.OrdinalIgnoreCase);    // cache load-first file -> its published DLL (Validate)
        public string FallbackWhy;      // set: the claim's fallback applies, for this reason
        public CompatPackFallback Fallback;
    }

    private readonly List<CompatPack> compatPacks = new();
    private readonly Dictionary<string, List<(CompatPack by, CompatPackClaim claim)>> claims = new();
    private List<Dll> dlls;
    private DefaultAssemblyResolver resolver;
    private HashSet<string> baseReferences;

    /// <summary>Steps of the pass: the caller gives the game a frame for each (a compat pack's Prepare runs on a worker meanwhile).</summary>
    public IEnumerable<object> Run()
    {
        if (Declared.Count == 0)
            yield break;
        resolver = new DefaultAssemblyResolver();
        try
        {
            if (!Begin())
                yield break;
            var outcomes = new List<Outcome>();
            foreach (Dll d in dlls)
            {
                List<(CompatPack by, CompatPackClaim claim)> claimedBy = claims.TryGetValue(d.Sha256, out var l) ? l : new();
                IEnumerable<object> steps = claimedBy.Count > 0 ? AskClaimed(d, claimedBy, outcomes) : AskAll(d, outcomes);
                foreach (object step in steps)
                    yield return step;
                if (Stopped)
                    yield break;
            }
            foreach (Outcome o in outcomes)
                Validate(o);
            foreach (Outcome o in outcomes)
                Apply(o);
            Summaries();
        }
        finally
        {
            resolver.Dispose();
        }
    }

    // Loads and begins every compat pack and collects the claims of the trusted ones; false when a FailClosed one stopped the pass.
    private bool Begin()
    {
        dlls = Offered();
        foreach (string d in new[] { ManagedPath, BepInExCore, CacheRoot }.Concat(dlls.Select(x => x.Folder?.Path)).Distinct().Where(Directory.Exists))
            resolver.AddSearchDirectory(d);
        foreach (CompatPackDecl decl in Declared)
            compatPacks.Add(StartOne(decl));
        foreach (CompatPack p in compatPacks.Where(p => p.NotRunning == null))
            BeginPass(p);
        if (compatPacks.FirstOrDefault(p => p.Decl.FailClosed && p.NotRunning != null) is { } closed)
        {
            StopPass(closed);
            return false;
        }
        foreach (CompatPack p in compatPacks.Where(p => p.Trusted))
            foreach (CompatPackClaim c in p.Decl.Claims)
            {
                if (!claims.TryGetValue(c.SourceSha256, out var list))
                    claims[c.SourceSha256] = list = new();
                if (!list.Any(x => x.by == p))
                    list.Add((p, c));
            }
        return true;
    }

    // A claimed DLL: only its one claimer is asked, and only when Keel could use its image (one claim, this game build, a running
    // compat pack, an author who allows copies); otherwise the claim's fallback applies.
    private IEnumerable<object> AskClaimed(Dll d, List<(CompatPack by, CompatPackClaim claim)> claimedBy, List<Outcome> outcomes)
    {
        (CompatPack p, CompatPackClaim c) = claimedBy[0];
        var o = new Outcome { Dll = d, By = p, Claim = c, Fallback = c.Fallback };
        outcomes.Add(o);
        if (claimedBy.Count > 1)
        {
            o.Fallback = claimedBy.Any(x => x.claim.Fallback == CompatPackFallback.Hold) ? CompatPackFallback.Hold : CompatPackFallback.Original;
            o.FallbackWhy = $"{string.Join(" and ", claimedBy.Select(x => x.by.Label))} claim it, and Keel does not chain copies";
        }
        else if (!c.FitsNative(NativeSha256))
            o.FallbackWhy = $"its image is for another game build (Seapower-Scripts.dll {FileHash.Short(c.NativeSha256)}, this game has {FileHash.Short(NativeSha256 ?? "")})";
        else if (p.NotRunning != null)
            o.FallbackWhy = $"{p.Label} did not run ({p.NotRunning})";
        else if (d.NoCompatPack)
            o.FallbackWhy = NoCompatPackWhy;
        else
        {
            foreach (object step in Ask(p, d, o))
                yield return step;
            if (p.NotRunning != null && p.Decl.FailClosed)
                StopPass(p);
        }
    }

    // A DLL nobody claimed: every running compat pack may keep it out (the first that does decides) or add report lines; none may replace it.
    private IEnumerable<object> AskAll(Dll d, List<Outcome> outcomes)
    {
        foreach (CompatPack p in compatPacks.Where(p => p.NotRunning == null))
        {
            var o = new Outcome { Dll = d, By = p };
            foreach (object step in Ask(p, d, o))
                yield return step;
            if (p.NotRunning != null && p.Decl.FailClosed)
            {
                StopPass(p);
                yield break;
            }
            if (o.Decision is Decision.KeepOut or Decision.Skip)
            {
                outcomes.Add(o);
                yield break;
            }
            if (o.Decision == Decision.Use || o.LoadFirst.Count > 0)
            {
                string violation = $"{p.Label} asked to replace {System.IO.Path.GetFileName(d.Path)} ({d.Folder?.Label}), which it did not claim: Keel loads it as published.";
                p.Violations.Add(violation);
                d.Entries?.ForEach(e => e.Warnings.Add(violation));
            }
            d.Entries?.ForEach(e => e.Warnings.AddRange(o.Warn));
        }
    }

    private const string NoCompatPackWhy = "its author does not allow copies of it (Keel.NoCompatPack)";

    // The pass's DLLs in mod-list order, then file name: plugin DLLs with an entry still to start, and the libraries; not the compat packs.
    private List<Dll> Offered()
    {
        var own = new HashSet<string>(Declared.Select(d => Full(d.Dll)), StringComparer.OrdinalIgnoreCase);
        IEnumerable<Dll> plugins = Plugins.GroupBy(p => p.Dll, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Any(p => p.State == PluginState.Pending))
            .Select(g => new Dll { Path = g.Key, Sha256 = g.First().Sha256, AssemblyName = g.First().AssemblyName, Folder = g.First().Folder, Entries = g.ToList(), Order = g.Min(p => p.Order), NoCompatPack = g.Any(p => p.NoCompatPack) });
        IEnumerable<Dll> libraries = Libraries.Select(l => new Dll { Path = l.Path, Sha256 = FileHash.Sha256(l.Path), AssemblyName = l.AssemblyName, Folder = l.Folder, IsLibrary = true, Order = l.Order, NoCompatPack = l.NoCompatPack });
        return libraries.Concat(plugins).Where(d => !own.Contains(Full(d.Path))).OrderBy(d => d.Order).ThenBy(d => d.IsLibrary ? 0 : 1).ToList();
    }

    // Trust, switch, crash hold and loading, in that order; nothing of the compat pack runs before its file is known to be the trusted one.
    private CompatPack StartOne(CompatPackDecl decl)
    {
        var p = new CompatPack { Decl = decl, Root = System.IO.Path.Combine(CacheRoot ?? "", decl.Id) };
        p.Watch.Start();
        try
        {
            p.NotRunning = WhyNot(p);
            if (p.NotRunning == null)
            {
                Type type = Load(decl.Dll).GetType(decl.TypeName, throwOnError: true);
                p.Begin = type.GetMethod("BeginPass", new[] { typeof(IReadOnlyDictionary<string, object>) });
                p.Prepare = type.GetMethod("Prepare", new[] { typeof(IReadOnlyDictionary<string, object>) });
                if (p.Begin == null || p.Prepare == null || !typeof(IReadOnlyDictionary<string, object>).IsAssignableFrom(p.Prepare.ReturnType))
                    p.NotRunning = $"{decl.TypeName} lacks BeginPass or Prepare with the documented signature";
                else
                {
                    p.Instance = Activator.CreateInstance(type);
                    Directory.CreateDirectory(p.Root);
                }
            }
        }
        catch (Exception ex)
        {
            Exception inner = Reflected.Unwrap(ex);
            p.NotRunning = $"it could not be loaded: {inner.GetType().Name}: {inner.Message}";
        }
        p.Watch.Stop();
        return p;
    }

    // Why Keel does not load this compat pack (null: it may): a twin id, switched off, not trusted for this file, changed, held, or shadowed.
    private string WhyNot(CompatPack p)
    {
        CompatPackDecl decl = p.Decl;
        bool listed = Trusted.TryGetValue(decl.Id, out string sha);
        p.Trusted = listed && string.Equals(sha, decl.Sha256, StringComparison.OrdinalIgnoreCase) && !Disabled.Contains(decl.Id);
        if (compatPacks.FirstOrDefault(o => o.Decl.Id == decl.Id) is { } twin)
        {
            p.Trusted = false;
            return $"{twin.Label} has a compat pack with the same id";
        }
        if (Disabled.Contains(decl.Id))
            return "it is in DisabledCompatPacks";
        if (!p.Trusted)
            return listed ? "its file changed since it was trusted" : "it is not trusted yet";
        if (FileHash.Sha256(decl.Dll) != decl.Sha256)
            return "its file changed since Keel scanned it";
        if (Crash?.HeldCompatPack(decl.Id, decl.Sha256, HoldCrashers) is { } held)
            return "held after a crash: " + held;
        if (LoadedFrom(decl.AssemblyName) is { } elsewhere && !SamePath(elsewhere, decl.Dll))
            return $"an assembly named {decl.AssemblyName} is already loaded from {elsewhere}";
        return null;
    }

    // On the main thread: the compat pack loads what it needs (its own libraries, Cecil) here.
    private void BeginPass(CompatPack p)
    {
        p.Watch.Start();
        Crash?.Mark("prepare", Mark(p, frames: false));
        try
        {
            var pass = new Dictionary<string, object>
            {
                ["ContractVersion"] = ContractVersion,
                ["GameManagedPath"] = ManagedPath,
                ["GameVersion"] = GameVersion,
                ["NativeModuleSha256"] = NativeSha256,
                ["CacheRoot"] = p.Root,
                ["Dlls"] = dlls.Select(d => (IReadOnlyDictionary<string, object>)Facts(p, d)).ToList(),
                ["LoadedAssemblyNames"] = LoadedNames(),
                ["Reload"] = Reload,
            };
            p.Begin.Invoke(p.Instance, new object[] { pass });
        }
        catch (Exception ex)
        {
            Exception inner = Reflected.Unwrap(ex);
            p.NotRunning = $"BeginPass threw {inner.GetType().Name}: {inner.Message}";
        }
        finally
        {
            Crash?.Mark("done", "");
            p.Watch.Stop();
        }
    }

    // The crash journal's "prepare" detail: with frames, the game (and its running mods) went on while the compat pack worked.
    private static string Mark(CompatPack p, bool frames) =>
        CrashText.CompatPackMark(p.Decl.Id, p.Decl.Sha256, CrashGuard.RootOf(p.Decl.TypeName), frames, p.Decl.FailClosed);

    private Dictionary<string, object> Facts(CompatPack p, Dll d) => new()
    {
        ["OriginalPath"] = d.Path,
        ["Sha256OfOriginal"] = d.Sha256,
        ["FolderPath"] = d.Folder?.Path,
        ["FolderLabel"] = d.Folder?.Label,
        ["AssemblyName"] = d.AssemblyName,
        ["Claimed"] = p.Decl.Claims.Any(c => c.SourceSha256 == d.Sha256),
        ["IsLibrary"] = d.IsLibrary,
        ["Plugins"] = (d.Entries ?? new List<PluginEntry>()).Select(e => (IReadOnlyDictionary<string, object>)new Dictionary<string, object>
        {
            ["Guid"] = e.Guid, ["Name"] = e.Name, ["Version"] = e.Version?.ToString(), ["Kind"] = e.Kind.ToString(), ["TypeName"] = e.TypeName,
        }).ToList(),
    };

    // One Prepare call on a worker, the game drawing frames meanwhile (during a blocking start the game waits, so Keel waits on the
    // call). A compat pack that takes longer than CallLimit gets no more calls.
    private IEnumerable<object> Ask(CompatPack p, Dll d, Outcome o)
    {
        Dictionary<string, object> facts = Facts(p, d);
        // "frames": other mod code ran during the call. At start-up no mod runs yet, so only the game's own frames ran beside it, and
        // a game that dies then is put on the compat pack even without a stack (seen in the VM 2026-11-30: FailFast leaves none).
        Crash?.Mark("prepare", Mark(p, frames: !Blocking() && ModsRunning()));
        p.Watch.Start();
        var limit = Stopwatch.StartNew();
        Task<object> task = Task.Run(() => p.Prepare.Invoke(p.Instance, new object[] { facts }));
        while (!task.IsCompleted && limit.Elapsed < CallLimit)
        {
            if (Blocking())
                Wait(task, CallLimit - limit.Elapsed);
            else
                yield return null;
        }
        p.Watch.Stop();
        // A worker that did not answer cannot be stopped and may still run: its "prepare" mark stays open, so a crash it causes is
        // still read as inside the call, and none of this compat pack's answers of the pass are used (Validate).
        if (task.IsCompleted)
            Crash?.Mark("done", "");
        string failed = Answer(p, d, task, o);
        if (failed == null)
            yield break;
        if (o.Claim != null)
            o.FallbackWhy = failed;
        else if (p.Decl.FailClosed)
        {
            o.Decision = Decision.KeepOut;
            o.Reason = $"it could not check this DLL ({failed})";
        }
        else
            d.Entries?.ForEach(e => e.Warnings.Add($"{p.Label} could not check it, so it loads as published: {failed}"));
    }

    // Reads the call's answer into the outcome; null when it is a valid answer, else what went wrong.
    private string Answer(CompatPack p, Dll d, Task<object> task, Outcome o)
    {
        if (!task.IsCompleted)
            return p.NotRunning = $"Prepare did not answer within {CallLimit.TotalSeconds:0} s for {System.IO.Path.GetFileName(d.Path)}";
        if (task.IsFaulted)
        {
            Exception inner = Reflected.Unwrap(task.Exception?.InnerException ?? task.Exception);
            return $"{p.Label} failed on it: {inner.GetType().Name}: {inner.Message}";
        }
        if (task.Result != null && task.Result is not IReadOnlyDictionary<string, object>)
            return $"{p.Label} gave an answer that is not a dictionary";
        var answer = (IReadOnlyDictionary<string, object>)task.Result;
        string decision = Text(answer, "Decision") ?? nameof(Decision.Unchanged);
        if (Enum.GetNames(typeof(Decision)).FirstOrDefault(n => n.Equals(decision, StringComparison.OrdinalIgnoreCase)) is not { } name)
            return $"{p.Label} answered '{decision}', which is not Unchanged, Use, KeepOut or Skip";
        o.Decision = (Decision)Enum.Parse(typeof(Decision), name);
        o.Path = Text(answer, "Path");
        o.Audit = Text(answer, "Audit");
        o.Reason = Text(answer, "Reason");
        o.LoadFirst = Texts(answer, "LoadFirst");
        o.Warn = Texts(answer, "Warn").Select(w => $"{p.Label}: {w}").ToList();
        return null;
    }

    private static void Wait(Task task, TimeSpan left)
    {
        try
        {
            task.Wait((int)Math.Max(1, Math.Min(left.TotalMilliseconds, int.MaxValue)));
        }
        catch (AggregateException)
        {
            // faulted: read by the caller
        }
    }

    // Every image Keel would load in place of a published file, before any of them is used: a failure applies the claim's fallback.
    private void Validate(Outcome o)
    {
        if (o.FallbackWhy != null || o.Claim == null)
            return;
        // A compat pack that stopped answering later in the pass may still be writing into its cache folder: none of its images is used.
        if (o.By.NotRunning != null)
        {
            o.FallbackWhy = $"{o.By.Label} did not finish the pass ({o.By.NotRunning})";
            return;
        }
        if (o.Decision == Decision.Use && Image(o.By, o.Dll, o.Claim, o.Path) is { } why)
        {
            o.FallbackWhy = "Copy rejected: " + why;
            o.By.Rejected++;
            return;
        }
        if (o.LoadFirst.Count > 0 && o.Dll.IsLibrary)
        {
            o.Warn.Add($"{o.By.Label}: load-first files are for plugin DLLs; a library is found by name");
            o.LoadFirst.Clear();
        }
        foreach (string first in o.LoadFirst)
        {
            if (LoadFirstProblem(o, first) is not { } problem)
                continue;
            o.FallbackWhy = $"Copy rejected: load-first file {System.IO.Path.GetFileName(first)}: {problem}";
            o.By.Rejected++;
            return;
        }
    }

    // Null when the image may replace the DLL, else why not.
    private string Image(CompatPack p, Dll source, CompatPackClaim claim, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "Use without a Path";
        string full = Full(path);
        if (!Under(full, p.Root))
            return $"{full} is not in Keel's cache folder for {p.Label} ({p.Root})";
        if (!File.Exists(full))
            return $"{full} does not exist";
        if (FileHash.Sha256(source.Path) != source.Sha256)
            return "the published file changed while the pack made its copy";
        if (!claim.FitsNative(NativeSha256))
            return "its claim is for another game build";
        if (source.NoCompatPack)
            return NoCompatPackWhy;
        try
        {
            ImageFacts was = ImageFacts.Of(source.Path), now = ImageFacts.Of(full);
            if (was.Name != now.Name || was.Version != now.Version)
                return $"it is {now.Name} {now.Version}, the published file is {was.Name} {was.Version}";
            if (now.Declares)
                return "it declares a compat pack or claims of its own";
            var warnings = new List<string>();
            List<string> before = Shapes(Scanner.ScanDll(source.Path, source.Folder, warnings.Add, resolver));
            List<string> after = Shapes(Scanner.ScanDll(full, source.Folder, warnings.Add, resolver));
            if (!before.SequenceEqual(after))
                return "its plugins differ from the published file's (" + (after.Except(before).FirstOrDefault() ?? before.Except(after).First()).Split('|')[0] + ")";
            string added = now.References.FirstOrDefault(r => !was.References.Contains(r) && !Allowed(p).Contains(r));
            if (added != null)
                return $"it references {added}, which neither the published file, the game, BepInEx nor {p.Label}'s folder has";
        }
        catch (Exception ex)
        {
            return $"Keel cannot read it: {ex.Message}";
        }
        return null;
    }

    // A load-first file: a validated image of a DLL this compat pack claimed, or a file of its own folder that it does not adapt. The
    // published DLL a cache image was made from is kept for Apply.
    private string LoadFirstProblem(Outcome o, string path)
    {
        CompatPack p = o.By;
        string full = Full(path);
        if (!File.Exists(full))
            return "it does not exist";
        if (Under(full, p.Root))
        {
            string name;
            try
            {
                name = ImageFacts.Of(full).Name;
            }
            catch (Exception ex)
            {
                return $"Keel cannot read it: {ex.Message}";
            }
            List<Dll> sources = SourcesOf(name, o);
            if (sources.Count != 1)
                return sources.Count == 0 ? $"{p.Label} claimed no DLL of this pass named {name}" : $"{sources.Count} different claimed DLLs are named {name}";
            o.FirstSources[full] = sources[0];
            return Image(p, sources[0], claims[sources[0].Sha256][0].claim, full);
        }
        if (p.Decl.Folder != null && Under(full, Full(p.Decl.Folder.Path)))
            return p.Decl.Claims.Any(c => c.SourceSha256 == FileHash.Sha256(full)) ? $"{p.Label} claims it, so only its copy may load" : null;
        return $"it is neither in Keel's cache folder for {p.Label} nor in {p.Label}'s own folder";
    }

    // The claimed DLLs of this pass a cache image of that name was made from. Several copies (the same companion in two mod folders):
    // the one beside the DLL that asks, else the first offered when all copies are the same file.
    private List<Dll> SourcesOf(string name, Outcome o)
    {
        var sources = dlls.Where(d => d.AssemblyName == name && claims.TryGetValue(d.Sha256, out var c) && c.Count == 1 && c[0].by == o.By).ToList();
        if (sources.Count > 1 && sources.Where(d => SameFolder(d, o.Dll)).ToList() is { Count: 1 } beside)
            sources = beside;
        if (sources.Count > 1 && sources.All(d => d.Sha256 == sources[0].Sha256))
            sources = sources.Take(1).ToList();
        return sources;
    }

    private void Apply(Outcome o)
    {
        o.FallbackWhy ??= AlreadyLoaded(o);
        if (o.FallbackWhy != null)
        {
            ApplyFallback(o);
            return;
        }
        o.Dll.Entries?.ForEach(e => e.Warnings.AddRange(o.Warn));
        if (o.Decision is Decision.KeepOut or Decision.Skip)
        {
            ApplyHold(o);
            return;
        }
        if (o.Decision == Decision.Use)
            ApplyUse(o);
        foreach (string first in o.LoadFirst.Select(Full))
            ApplyLoadFirst(o, first);
    }

    // An image whose assembly name is already loaded from another file would never be used: the game keeps the loaded one.
    private string AlreadyLoaded(Outcome o)
    {
        if (o.Decision == Decision.Use && LoadedFrom(o.Dll.AssemblyName) is { } elsewhere && !SamePath(elsewhere, o.Path))
            return $"an assembly named {o.Dll.AssemblyName} is already loaded from {elsewhere}, so the game would keep using that copy";
        if (o.LoadFirst.Select(f => (f, at: LoadedFrom(ImageName(f)))).FirstOrDefault(x => x.at != null && !SamePath(x.at, x.f)) is { f: not null } loaded)
            return $"load-first file {System.IO.Path.GetFileName(loaded.f)}: that assembly is already loaded from {loaded.at}";
        return null;
    }

    private void ApplyFallback(Outcome o)
    {
        if (o.Fallback == CompatPackFallback.Hold)
        {
            string reason = o.FallbackWhy.StartsWith("Copy rejected", StringComparison.Ordinal) ? o.FallbackWhy : $"Held by {o.By.Label}: {o.FallbackWhy}.";
            Hold(o.Dll, reason, PluginState.NotStarted);
            o.By.HeldClaimed++;
            return;
        }
        string warning = $"{o.FallbackWhy}: loaded as published.";
        o.Dll.Entries?.ForEach(e => e.Warnings.Add(warning));
        Log($"{System.IO.Path.GetFileName(o.Dll.Path)} ({o.Dll.Folder?.Label}): {warning}");
    }

    private void ApplyHold(Outcome o)
    {
        bool keep = o.Decision == Decision.KeepOut;
        Hold(o.Dll, $"{(keep ? "Held" : "Skipped")} by {o.By.Label}: {o.Reason ?? "no reason given"}", keep ? PluginState.NotStarted : PluginState.Skipped);
        if (keep && o.Claim != null)
            o.By.HeldClaimed++;
        else if (keep)
            o.By.HeldUnclaimed++;
    }

    private void ApplyUse(Outcome o)
    {
        Dll d = o.Dll;
        string image = Full(o.Path), sha = FileHash.Sha256(image), name = System.IO.Path.GetFileNameWithoutExtension(d.Path);
        Pin(image, sha);
        string indexed = IndexedPath(name);
        if (indexed == null || SamePath(indexed, d.Path))
            SetIndex(name, image);
        AddSource(image, d.Path);
        Replaced(d.Path, image);
        foreach (PluginEntry e in d.Entries ?? new List<PluginEntry>())
        {
            e.PreparedDll = image;
            e.PreparedBy = o.By.Label;
            e.PreparedSha256 = sha;
            e.PreparedAudit = o.Audit;
            Crash?.Mark("prepared", $"{e.Guid}\t{sha}\t{o.By.Label}");
        }
        o.By.Prepared++;
        string audit = o.Audit != null ? ": " + o.Audit : "";
        Log($"{System.IO.Path.GetFileName(d.Path)} ({d.Folder?.Label}) changed by {o.By.Label}{audit}; image SHA-256 {sha}, from {image}");
    }

    private void ApplyLoadFirst(Outcome o, string first)
    {
        // The hash of the file as validated now, for the report (written later) and for Runner's check when it loads the file.
        string firstSha = FileHash.Sha256(first);
        Pin(first, firstSha);
        foreach (PluginEntry e in o.Dll.Entries ?? new List<PluginEntry>())
        {
            if (!e.LoadFirst.Contains(first, StringComparer.OrdinalIgnoreCase))
                e.LoadFirst.Add(first);
            e.LoadFirstSha256[first] = firstSha;
        }
        if (!o.FirstSources.TryGetValue(first, out Dll source))
            return;
        AddSource(first, source.Path);
        // Another folder with the same file: the image stands for that one too, also when this folder is switched off.
        foreach (Dll same in dlls.Where(x => x.Sha256 == source.Sha256 && !x.NoCompatPack))
            Replaced(same.Path, first);
        // As for Use: a mod that asks for the companion by name gets the image, never a published copy of it (the companion's own
        // entry may be kept out, and the index may point at another copy of the same file).
        string companion = System.IO.Path.GetFileNameWithoutExtension(source.Path), at = IndexedPath(companion);
        if (at == null || dlls.Any(x => x.Sha256 == source.Sha256 && SamePath(at, x.Path)))
            SetIndex(companion, first);
    }

    // A DLL kept out: its plugins do not start, and it leaves the library index, plugin DLL or library alike, so a mod that asks for it
    // by name never gets the held file (an index entry that already points at a validated image stays). A library also gets a row.
    private void Hold(Dll d, string reason, PluginState state)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(d.Path);
        string mod = d.Folder?.Title is { Length: > 0 } title ? title : d.Folder?.Label ?? name;
        Held.Add(($"{mod} ({System.IO.Path.GetFileName(d.Path)})", ShortReason(reason, p: null)));
        if (SamePath(IndexedPath(name), d.Path))
            SetIndex(name, null);
        Replaced(d.Path, null);
        if (!d.IsLibrary)
        {
            foreach (PluginEntry e in d.Entries.Where(e => e.State == PluginState.Pending))
                e.Stop(state, reason);
            return;
        }
        Skipped.Add(new SkippedDll { Path = d.Path, Folder = d.Folder, Reason = reason });
    }

    // A held DLL's reason for Keel's message box, which names the compat pack above it: without "Held by <pack>: " and with "copy
    // rejected" for Keel's own check.
    private string ShortReason(string reason, CompatPack p)
    {
        foreach (CompatPackDecl d in Declared)
            foreach (string prefix in new[] { $"Held by {d.Label}: ", $"Skipped by {d.Label}: " })
                if (reason.StartsWith(prefix, StringComparison.Ordinal))
                    return reason.Substring(prefix.Length).TrimEnd('.');
        return reason.StartsWith("Copy rejected: ", StringComparison.Ordinal) ? "copy rejected: " + reason.Substring(15) : reason;
    }

    private static bool SameFolder(Dll a, Dll b) => a.Folder != null && b.Folder != null && SamePath(a.Folder.Path, b.Folder.Path);

    private void StopPass(CompatPack p)
    {
        Stopped = true;
        StopReason = Why(p.NotRunning);
        string reason = HeldReason(p.Label, p.NotRunning);
        foreach (PluginEntry e in Plugins.Where(e => e.State == PluginState.Pending))
            e.Stop(PluginState.NotStarted, reason);
        Summaries();
    }

    /// <summary>
    /// A mod held because a FailClosed pack did not run, in facts: which pack, why it did not run, how to start the mod. Shared with
    /// the self-test. Example: "Held until R.A.T.S. Kit Pack runs: not trusted yet. Trust it at the top of this report, or switch
    /// the pack off in the Mods menu."
    /// </summary>
    internal static string HeldReason(string pack, string notRunning)
    {
        string why = Why(notRunning);
        bool trust = why.Contains("trusted");
        return $"Held until {pack} runs: {why}. " + (trust
            ? "Trust it at the top of this report, or switch the pack off in the Mods menu."
            : "Switch the pack off in the Mods menu to start this mod without it.");
    }

    /// <summary>Why a compat pack did not run, as a short fact: "not trusted yet", "held after a crash", "file changed since it was trusted".</summary>
    internal static string Why(string notRunning) =>
        notRunning.StartsWith("held after a crash", StringComparison.Ordinal) ? "held after a crash"
        : notRunning.StartsWith("its ", StringComparison.Ordinal) ? notRunning.Substring(4)
        : notRunning.StartsWith("it is ", StringComparison.Ordinal) ? notRunning.Substring(6)
        : notRunning;

    private void Summaries()
    {
        foreach (CompatPack p in compatPacks)
        {
            string who = $"Compat pack {p.Label} ({p.Decl.Id}, SHA-256 {p.Decl.Sha256})";
            if (p.NotRunning != null)
            {
                string note = $"{who} did not run: {Why(p.NotRunning)}.";
                if (p.Decl.FailClosed && Stopped)
                    note += " The mods stay held until it runs (the pack requires it).";
                else if (p.Trusted)
                    note += " The DLLs it claims got their fallback.";
                if (!p.Trusted && !Disabled.Contains(p.Decl.Id) && compatPacks.Count(o => o.Decl.Id == p.Decl.Id) == 1)
                {
                    note += " Trust it below, or switch the pack off in the Mods menu.";
                    Untrusted.Add(p.Decl);
                }
                else if (p.Decl.FailClosed && Stopped)
                    note += " Switch the pack off in the Mods menu to start the mods without it.";
                Notes.Add(note);
                continue;
            }
            int notHere = p.Decl.Claims.Count(c => !dlls.Any(d => d.Sha256 == c.SourceSha256));
            Notes.Add($"{who}: trusted, {p.Watch.ElapsedMilliseconds} ms; {p.Decl.Claims.Count} claimed, {p.Prepared} changed, {p.HeldClaimed} held (claimed), " +
                      $"{p.HeldUnclaimed} held (unclaimed), {p.Rejected} rejected, {notHere} not present.");
            Notes.AddRange(p.Violations);
        }
    }

    // What a validation compares of a plugin: what the scanner reads and the planner goes by.
    private static List<string> Shapes(IEnumerable<PluginEntry> plugins) => plugins.Select(e => string.Join("|",
            e.Guid, e.Kind, e.TypeName, e.Version, string.Join(",", e.Dependencies.Select(x => $"{x.Guid}{x.Range}{(x.Hard ? "" : "?")}")),
            string.Join(",", e.LoadBefore), string.Join(",", e.Incompatible), string.Join(",", e.Processes), e.StartEarly, e.BlockingStart, e.Exported, e.UsesAcConfig))
        .OrderBy(s => s, StringComparer.Ordinal).ToList();

    // References any image may have besides its original's: the game's, BepInEx's and its compat pack folder's assemblies.
    private HashSet<string> Allowed(CompatPack p)
    {
        baseReferences ??= new HashSet<string>(new[] { ManagedPath, BepInExCore }.Where(Directory.Exists)
            .SelectMany(d => Directory.GetFiles(d, "*.dll")).Select(System.IO.Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
        var allowed = new HashSet<string>(baseReferences, StringComparer.OrdinalIgnoreCase);
        if (p.Decl.Folder != null && Directory.Exists(p.Decl.Folder.Path))
            allowed.UnionWith(Directory.GetFiles(p.Decl.Folder.Path, "*.dll", SearchOption.AllDirectories).Select(System.IO.Path.GetFileNameWithoutExtension));
        return allowed;
    }

    private sealed class ImageFacts
    {
        public string Name;
        public Version Version;
        public HashSet<string> References;
        public bool Declares;

        public static ImageFacts Of(string path)
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            using ModuleDefinition module = ModuleDefinition.ReadModule(stream, new ReaderParameters { ReadSymbols = false });
            return new ImageFacts
            {
                Name = module.Assembly.Name.Name,
                Version = module.Assembly.Name.Version,
                References = new HashSet<string>(module.AssemblyReferences.Select(r => r.Name), StringComparer.OrdinalIgnoreCase),
                Declares = CompatPackDecl.Metadata(module.Assembly).Any(m => m.key is CompatPackDecl.TypeKey or CompatPackDecl.ClaimKey),
            };
        }
    }

    private static string ImageName(string path)
    {
        try
        {
            return ImageFacts.Of(Full(path)).Name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Text(IReadOnlyDictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out object v) ? v as string : null;

    private static List<string> Texts(IReadOnlyDictionary<string, object> d, string key) =>
        d != null && d.TryGetValue(key, out object v) && v is IEnumerable<string> items ? items.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() : new List<string>();

    private static string Full(string path) => System.IO.Path.GetFullPath(path);

    private static bool Under(string full, string root) =>
        !string.IsNullOrEmpty(root) && full.StartsWith(Full(root).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string a, string b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase);

    private static string[] LoadedNames() => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).Distinct().ToArray();

    // Where the assembly with that simple name was loaded from, "" for one made in memory, or null when none is loaded.
    private static string LocationLoaded(string name)
    {
        Assembly a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == name);
        if (a == null)
            return null;
        try
        {
            return a.IsDynamic ? "" : a.Location;
        }
        catch (Exception)
        {
            return "";
        }
    }

    private static readonly Dictionary<string, string> sources = new(StringComparer.OrdinalIgnoreCase);

    private static void AddSource(string image, string original)
    {
        lock (sources)
            sources[Full(image)] = original;
    }

    /// <summary>The published file a copy was made from (Keel.SourceOf), or null for any other path.</summary>
    internal static string SourceOf(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        lock (sources)
            return sources.TryGetValue(Full(path), out string original) ? original : null;
    }
}
