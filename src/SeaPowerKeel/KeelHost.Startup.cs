using System.Collections.Generic;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using BepInEx;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.CompatPacks;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.Running;
using SeaPowerKeel.Startup;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel;

// KeelHost's start-up: find, check and start the mods, then the Mods menu's hot load.
internal sealed partial class KeelHost
{
    // How long Keel waits for the game, and how often it looks.
    private const float ModListSeconds = 60, LoadScreenSeconds = 180, PollSeconds = 0.25f;

    // While an early start is under way the coroutine does not give frames away: Unity would not run its next step until the
    // game's first frame, and by then the load screen is showing. Waits (WaitForSecondsRealtime) still wait.
    // Keel's start-up is one coroutine, stepped from two places: by Unity, a step per frame, and by LoadScreenGate, which runs it on
    // right before the game shows its first load screen until the blocking mods have started. Nested coroutines are run here, not by
    // Unity, so both places move the same state.
    private readonly Stack<IEnumerator> runStack = new();
    private bool advancing, blockingDone = true, blockingNow;

    private bool Advance(out object current)
    {
        current = null;
        advancing = true;
        try
        {
            while (runStack.Count > 0)
            {
                IEnumerator it = runStack.Peek();
                if (!it.MoveNext())
                {
                    runStack.Pop();
                    continue;
                }
                if (it.Current is IEnumerator nested)
                {
                    runStack.Push(nested);
                    continue;
                }
                current = it.Current;
                return true;
            }
            return false;
        }
        finally
        {
            advancing = false;
        }
    }

    private IEnumerator Pump()
    {
        runStack.Push(Run());
        while (Advance(out object current))
            yield return current;
    }

    // The game is about to show its first load screen (LoadScreenGate): what is left before the blocking mods have started is done
    // now, without waiting for the game's frames, and the game waits for it.
    private void RunBlockingNow()
    {
        if (blockingDone || advancing)
            return;
        log.LogInfo("The game starts its load screen: Keel starts the mods that asked for a blocking start now.");
        var watch = Stopwatch.StartNew();
        blockingNow = true;
        try
        {
            while (!blockingDone && Advance(out object _))
            {
            }
        }
        catch (Exception ex)
        {
            blockingDone = true;
            log.LogError($"The blocking start failed: {ex}");
        }
        finally
        {
            blockingNow = false;
        }
        log.LogInfo($"The game waited {watch.ElapsedMilliseconds} ms for the blocking start.");
    }

    private IEnumerator Run()
    {
        // Before the game's first frame: the mod list from disk and its plugins, so a mod that asks to start early, in its
        // _info.ini or in its DLL, is known before the game shows its first load screen (rgreat's PR #9 review: a DLL-only
        // BlockingStart was found only after the game's own list, ~8 s later, when the load screen was already up).
        // Not when the game is going to ask whether to disable all mods: until the player has answered, no mod's code runs.
        bool gameAsks = GameState.LastStartUnfinished();
        listed = EarlyModList(gameAsks, out EarlyScan scan);
        if (listed != null && scan.Plugins.Any(p => p.BlockingStart && p.State == PluginState.Pending))
            HoldFirstLoadScreen();
        // One frame first: every plugin in BepInEx\plugins (Anchor Chain's preloader too) has had its Awake by then.
        yield return null;

        // 1. The game's mod list, which the game has only after a while; failing that, the same list from disk.
        if (listed == null)
            yield return WaitForModList(startUp: true);
        List<ModFolder> folders = listed;
        // A required item that is installed but off is switched on before the plugins are looked for (Steam gives a new required
        // item to new subscribers only); one that is not installed is offered on the card.
        RequiredItems.SwitchOn(folders, log.LogInfo, log.LogWarning);
        List<ModFolder> enabled = folders.Where(f => f.Enabled).ToList();

        // 2. Find the plugins (metadata only, no mod code runs): before the wait, so mods that ask to start early are known.
        // The early scan is used when it saw the same folders (the usual case), so no DLL is read twice.
        var watch = Stopwatch.StartNew();
        var found = new ScanFindings();
        Keel.Plugins.AddRange(scan?.UseFor(enabled, Warn, skippedDlls, found)
                              ?? Scanner.Scan(enabled, gameBuild, Warn, skippedDlls, found, Paths.ManagedPath, Paths.BepInExAssemblyDirectory));
        log.LogInfo($"Found {Keel.Plugins.Count} plugin(s) in {Keel.Plugins.Select(p => p.Dll).Distinct().Count()} DLL(s) ({watch.ElapsedMilliseconds} ms).");
        Window?.Found(Keel.Plugins.Count);
        foreach (SkippedDll d in skippedDlls)
            log.LogInfo($"DLL left out: {d.Path} - {d.Reason}");

        // 3. After the start-up load screen: mods started during it can keep the unit data from loading.
        // A mod that asked to start early (EarlyStart) changes that: Keel then prepares everything now, starts the early mods,
        // and waits for the load screen right before the others.
        bool early = !gameAsks && Keel.Plugins.Any(p => p.StartEarly && p.State == PluginState.Pending);
        if (!early)
        {
            blockingDone = true;
            yield return WaitForLoadScreen(say: true);
            enabled = DropSwitchedOff(enabled);
            if (gameAsks)
                StartPreparations(enabled);
        }

        Say($"{enabled.Count} of {folders.Count} mod folders are on.", (w, l) => w.FoldersOn(l));
        LookBeforeStart(enabled, early);
        yield return null;

        liveRunner = NewRunner(enabled);
        liveFolders = enabled;
        RuleAnchorChain(enabled, liveRunner);

        // 4. Check, plan and start (see StartPlugins).
        var pass = new Pass { Enabled = enabled, All = folders, Running = new HashSet<string>(), Early = early, Fresh = Keel.Plugins.ToList(), Found = found };
        yield return StartPlugins(pass);
        foreach (string line in LoadScreenEnd.Replay(pass.LoadScreenHooks))
            log.LogInfo(line);
        foreach (PluginEntry p in Keel.Plugins.Where(p => p.State is PluginState.NotStarted))
            LogResult(p);
        FinishStartUp(pass);
    }

    // A mod that asked to start early (rgreat 2026-11-12: "could be a bit earlier", he replaces the load-screen pictures) does not
    // wait for the game's own list, which comes about 8 s after Keel: Keel reads the same list from usersettings.ini at once and
    // looks at its plugins, so early mods start before the first load-screen picture. Everything else still waits for the load
    // screen. Null: no mod asked, or none may (<paramref name="gameAsks"/>); the scan is kept in <paramref name="scan"/> for step 2 and is
    // null when there is no list.
    private List<ModFolder> EarlyModList(bool gameAsks, out EarlyScan scan)
    {
        scan = null;
        List<ModFolder> disk;
        try
        {
            disk = ModFolders.FromDisk();
            List<ModFolder> enabled = disk.Where(f => f.Enabled).ToList();
            if (!gameAsks)
                StartPreparations(enabled);
            scan = SearchFolders(enabled);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not read the mod list from usersettings.ini early: {ex.Message}");
            scan = null;
            return null;
        }
        PrepareChecks(scan.Plugins);
        if (!scan.Plugins.Any(p => p.StartEarly && p.State == PluginState.Pending))
            return null;
        if (gameAsks)
        {
            const string why = "The last start did not finish, so the game asks first whether to disable all mods: no mod starts early this time.";
            notes.Add(why);
            log.LogInfo(why);
            return null;
        }
        log.LogInfo("A mod asked to start early: Keel takes the mod list from usersettings.ini now instead of waiting for the game's.");
        return disk;
    }

    // The game stands still meanwhile, so the loading window shows how far it is.
    private EarlyScan SearchFolders(List<ModFolder> enabled)
    {
        var watch = Stopwatch.StartNew();
        ModFiles files = ModFiles.Shared = new ModFiles(Path.Combine(Paths.BepInExRootPath, ModFiles.FileName));
        files.Seen = (path, seen, share) =>
        {
            int i = enabled.FindIndex(f => f.Path == path);
            if (i >= 0)
                Window?.Search(enabled[i].Label, i + 1, enabled.Count, seen, share);
        };
        try
        {
            EarlyScan scan = EarlyScan.Of(enabled, gameBuild, Paths.ManagedPath, Paths.BepInExAssemblyDirectory);
            log.LogInfo($"Looked for mod code in {enabled.Count} mod folders ({watch.ElapsedMilliseconds} ms): " +
                        $"{files.Remembered} directories as at the last start, {files.Listed} listed.");
            return scan;
        }
        finally
        {
            files.Seen = null;
            Window?.SearchDone(enabled.Count);
        }
    }

    // The mods' preparation DLLs (see Preparation) start first, before the scan: they get the whole splash for their work.
    private void StartPreparations(List<ModFolder> enabled)
    {
        try
        {
            Preparation.Start(enabled, Paths.BepInExRootPath, Application.streamingAssetsPath, Application.version,
                holdCrashers.Value, Loading.LoadingWindow.ReportPreparation, log.LogInfo, log.LogWarning).ForEach(Warn);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Mods cannot prepare startup data this start: {ex.Message}");
        }
    }

    // A mod asked for a blocking start (BlockingStart): it starts right before the game's first load screen (see LoadScreenGate),
    // or earlier when Keel's own steps get there first.
    private void HoldFirstLoadScreen()
    {
        blockingDone = false;
        string why = LoadScreenGate.Install(RunBlockingNow, Warn);
        if (why == null)
            return;
        blockingDone = true;
        Warn($"A mod asked for a blocking start, but Keel cannot hook the load screen ({why}): it starts early, without holding the game.");
    }

    private List<ModFolder> listed;      // what WaitForModList found

    /// <summary>The game's mod list into <see cref="listed"/>; after <see cref="ModListSeconds"/> the same list from disk.</summary>
    private IEnumerator WaitForModList(bool startUp)
    {
        var watch = Stopwatch.StartNew();
        while ((listed = GameState.GameModList()) == null && watch.Elapsed.TotalSeconds < ModListSeconds)
            yield return new WaitForSecondsRealtime(PollSeconds);
        if (listed != null)
        {
            if (startUp)
                Say($"The game's mod list is there (waited {watch.Elapsed.TotalSeconds:0.0} s).", (w, l) => w.ModListThere(l));
            yield break;
        }
        listed = ModFolders.FromDisk();
        if (startUp)
            notes.Add(noListNote = $"The game did not list its mod folders within {ModListSeconds:0} s; Keel used usersettings.ini instead.");
    }

    /// <summary>
    /// Waits (up to <see cref="LoadScreenSeconds"/>) until the game's start-up load screen is done. While the game shows a box there, time
    /// does not count: Keel must not start the mods behind the question whether to disable them.
    /// </summary>
    private IEnumerator WaitForLoadScreen(bool say)
    {
        var wait = Stopwatch.StartNew();
        var loading = new Loading.LoadScreenWait(LoadScreenSeconds);
        while (!loading.Over(wait.Elapsed.TotalSeconds, GameState.StartupDone(), GameState.LoadScreenHasBox()))
            yield return new WaitForSecondsRealtime(PollSeconds);
        if (say)
            Say($"Start-up load screen done (waited {wait.Elapsed.TotalSeconds:0.0} s).", (w, l) => w.LoadScreenDone(l));
    }

    private GameMessage packQuestion;      // Keel's question about a compat pack, while it is open

    // Tells the loading window whether a question is open. Looked up and not told by each box: the game has several, and closes them in
    // several ways (a button, the X, a new load). Only while the game loads: later it can be without a load screen, and the search for
    // one costs a frame. A box left behind on a load screen that is done is not on screen any more.
    private void LookForQuestion() => Loading.LoadingWindow.Waiting(
        packQuestion != null ? "Keel asks about a compat pack"
        : (!done || hotLoading) && GameState.LoadScreenAsks() && !GameState.StartupDone() ? "a message box in the game window"
        : null);

    // Before any mod is touched: the mod setups, What's new, what the last session left (so a mod that took the game down cannot
    // do it again), and after a crash the broken pictures and sounds.
    private void LookBeforeStart(List<ModFolder> enabled, bool early)
    {
        if (!early)
            LookBeforeStartLate(enabled);
        crash?.Apply(Keel.Plugins, holdCrashers.Value, n =>
        {
            crashNotice = crashNotice == null ? n : crashNotice + "\n" + n;
            notes.Add(n);
            log.LogError(n);
        });
        if (crash?.QuietNote != null)
            log.LogInfo(crash.QuietNote);
        if (crash != null)
        {
            if (crash.Short != null)
            {
                Loading.LoadingWindow.Alert = crash.Short;
                LookForBrokenFiles(enabled);
            }
            crash.WriteModsFile(Keel.Plugins);
        }
    }

    // Nothing here changes which mods start or in which order, so with early mods it waits until they run (their start is the one
    // thing that must not wait: they replace the load screen).
    private void LookBeforeStartLate(List<ModFolder> enabled)
    {
        DetectSetups(enabled);
        if (whatsNewOn.Value)
            StartWhatsNew(enabled);
    }

    // Broken pictures and sounds, on a thread of its own. Only after a crash, where one can be the cause: it opens every one of them.
    private void LookForBrokenFiles(List<ModFolder> enabled)
    {
        string packCache = Path.Combine(Paths.BepInExRootPath, "Keel-packcheck.txt");
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                packProblems = PackCheck.Scan(enabled, packCache);
            }
            catch (Exception ex)
            {
                log.LogWarning($"Pack check failed, broken files are not listed this start: {ex.Message}");
                packProblems = new List<string>();
            }
        });
    }

    private Runner NewRunner(List<ModFolder> enabled)
    {
        var runner = new Runner(log, gameObject, enabled, skippedDlls);
        if (keelLog != null)
            keelLog.OwnerOf = runner.OwnerOf;
        // Unity hands exceptions to BepInEx without saying which mod threw; Keel adds a line that does, with the stack trace,
        // to LogOutput.log and Keel-log.txt alike.
        runner.ModError = (p, message, stack) =>
            log.LogError($"The error above came from {p.Display} {p.Version} ({p.Guid}, {p.Folder.Label}): {message}{Environment.NewLine}{stack}");
        return runner;
    }

    /// <summary>One run of <see cref="StartPlugins"/>: what it works on, and what it found.</summary>
    private sealed class Pass
    {
        public List<ModFolder> Enabled, All;
        public HashSet<string> Running;         // ids already running in this game (a reload): never started twice
        public bool Early;                      // start-up with mods that asked to start early
        public bool Reload;
        public List<ModFolder> AnsweredOff = new();     // folders the player switched off after the early mods had started
        public int Started;
        public long Ms;
        public HashSet<string> LoadScreenHooks = new();
        public List<PluginEntry> Fresh = new();         // the plugins this pass found: the only ones its compat packs see
        public ScanFindings Found = new();
    }

    /// <summary>
    /// The steps every new set of plugins goes through, at start-up and after a Mods menu reload alike: check each DLL against this
    /// game build, plan, set up what Anchor Chain's own loader would have, then load and start in order (see Sequencer).
    /// </summary>
    private IEnumerator StartPlugins(Pass pass)
    {
        yield return RunCompatPacks(pass);
        var watch = Stopwatch.StartNew();
        // Early mods: only the blocking ones are checked now (the others are checked in the first frames, the rest during the load
        // screen).
        void note(PluginEntry p, string why)
        {
            p.Warnings.Add(why);
            log.LogInfo($"{p.Display}: {why}");
        }
        HashSet<PluginEntry> blockSet = pass.Early ? EarlyStart.Set(Keel.Plugins, note, blocking: true) : null;
        HashSet<PluginEntry> earlySet = pass.Early ? EarlyStart.Set(Keel.Plugins, note) : null;
        if (pass.Early && blockSet.Count == 0)
            blockingDone = true;
        if (!pass.Early || blockSet.Count > 0)
            yield return Check(blockSet == null ? null : p => blockSet.Contains(p), keep: pass.Early);
        if (!pass.Reload)
            log.LogInfo($"Game-version check done ({watch.ElapsedMilliseconds} ms, frames included).");
        watch.Restart();

        var elsewhere = new HashSet<string>(Chainloader.PluginInfos.Keys);
        elsewhere.UnionWith(pass.Running);
        elsewhere.UnionWith(Keel.Plugins.Where(p => p.State == PluginState.LeftToAnchorChain).Select(p => p.Guid));
        List<PluginEntry> order = Planner.Plan(Keel.Plugins, elsewhere, DisabledIds(), Process.GetCurrentProcess().ProcessName);

        // Anchor Chain may have started in the meantime (the version check took frames): then it starts its mods, not Keel.
        if (LeaveToAnchorChain(liveRunner, elsewhere, "before Keel loaded the mods"))
            order = Planner.Replan(Keel.Plugins, elsewhere);

        // What Anchor Chain's own loader would have set up for its mods: the folders behind AnchorChainLoader.FindFile, then the
        // [ACConfig] mods' config files (Anchor Chain's first pass).
        PrimeAnchorChainLoader(liveRunner, pass.Enabled, pass.All, order);
        PrepareAcConfigs(pass.Enabled, pass.All, order);
        if (order.Any(p => p.State != PluginState.Pending))
            order = Planner.Replan(Keel.Plugins, elsewhere);

        Sequencer sequence = NewSequence(pass, elsewhere);
        if (pass.Early)
        {
            yield return StartEarlyMods(sequence, order, blockSet, earlySet, pass);
            if (pass.AnsweredOff.Count > 0)
                yield return PlanAgain(pass, elsewhere);
            order = sequence.Replan();
        }
        // Taken after the early mods: their load-screen hooks see the real end and are not called again.
        pass.LoadScreenHooks = LoadScreenEnd.Owners();
        foreach (PluginEntry _ in sequence.Run(order))
            yield return null;
        pass.Started += sequence.StartedCount;
        pass.Ms = watch.ElapsedMilliseconds;
    }

    // The plan was made before the player's answer: what it kept out because of a mod that is off now (another copy of the same library,
    // a conflict) goes through the steps it missed, and everything still waiting is planned as if those mods had been off all along.
    private IEnumerator PlanAgain(Pass pass, HashSet<string> elsewhere)
    {
        List<PluginEntry> again = Planner.Reconsider(Keel.Plugins, p => pass.Enabled.Any(f => SameFolder(f, p.Folder)), liveRunner.HasLoaded);
        // A compat pack already chose the files it loads before these plugins, and it runs once per start.
        foreach (PluginEntry p in Keel.Plugins.Where(p => p.State == PluginState.Pending))
            if (liveRunner.LostCompanion(p, pass.AnsweredOff) is { } lost)
                p.Stop(PluginState.NotStarted, $"Needs {Path.GetFileName(lost)} from a mod folder you switched off: {p.Display} gets a new check at the next start of the game.");
        again.RemoveAll(p => p.State != PluginState.Pending);
        if (again.Count == 0)
            yield break;
        log.LogInfo($"Planned again without the mods you switched off: {string.Join(", ", again.Select(p => $"{p.Display} {p.Version} ({p.Folder.Label})"))}.");
        yield return Check(again.Contains);
        List<PluginEntry> order = Planner.Plan(Keel.Plugins, elsewhere, DisabledIds(), Process.GetCurrentProcess().ProcessName);
        PrepareAcConfigs(pass.Enabled, pass.All, order.Where(again.Contains).ToList());
    }

    private readonly List<CompatPackDecl> compatPacks = new();

    // Compat packs (see CompatPackPass) run before anything of the pass is checked, planned or loaded, at start-up and after a Mods menu
    // reload alike: the compat packs of every folder that is on look at the plugins and libraries this pass found.
    private IEnumerator RunCompatPacks(Pass pass)
    {
        compatPacks.RemoveAll(old => pass.Found.CompatPacks.Any(d => ModFolders.SamePath(d.Dll, old.Dll)));
        compatPacks.AddRange(pass.Found.CompatPacks);
        List<CompatPackDecl> declared = compatPacks.Where(d => pass.Enabled.Any(f => SameFolder(f, d.Folder))).ToList();
        if (declared.Count == 0)
            yield break;
        // The scan can be from before the player's answer: a compat pack never sees what is in a folder that is off now.
        List<PluginEntry> plugins = pass.Fresh.Where(p => pass.Enabled.Any(f => SameFolder(f, p.Folder))).ToList();
        List<LibraryDll> libraries = pass.Found.Libraries.Where(l => pass.Enabled.Any(f => SameFolder(f, l.Folder))).ToList();
        var watch = Stopwatch.StartNew();
        var without = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        yield return AskAboutCompatPacks(declared, plugins, libraries, without);
        declared.RemoveAll(d => without.Contains(d.Id));
        var run = new CompatPackPass
        {
            Declared = declared, Plugins = plugins, Libraries = libraries, Reload = pass.Reload,
            ManagedPath = Paths.ManagedPath, BepInExCore = Paths.BepInExAssemblyDirectory, GameVersion = Application.version,
            NativeSha256 = FileHash.Sha256(Path.Combine(Paths.ManagedPath, MethodSnapshot.AssemblyFile)),
            CacheRoot = Path.Combine(Paths.BepInExRootPath, "cache", "Keel-compat"),
            Trusted = TrustedCompatPacks(), Disabled = new(Ids(disabledCompatPacks.Value), StringComparer.OrdinalIgnoreCase),
            Crash = crash, HoldCrashers = holdCrashers.Value, Skipped = skippedDlls, Log = log.LogInfo,
            Load = liveRunner.LoadCompatPack, IndexedPath = liveRunner.IndexedPath, SetIndex = liveRunner.SetIndex,
            Replaced = liveRunner.Replace,
            Blocking = () => blockingNow, Pin = liveRunner.Pin,
            ModsRunning = () => Keel.Plugins.Any(p => ReportFormat.IsRunning(p.State)),
        };
        foreach (object _ in run.Run())
            yield return null;
        waitingCompatPacks.RemoveAll(w => run.Untrusted.Any(d => d.Id == w.decl.Id));
        waitingCompatPacks.AddRange(run.Untrusted.Select(d => (d, false)));
        foreach (string n in run.Notes)
        {
            notes.Add(n);
            log.Log(run.Stopped ? LogLevel.Warning : LogLevel.Info, n);
        }
        // Holds are read at start-up only (CrashGuard.Apply): one that names a copy is decided now that the images are known.
        if (!pass.Reload)
            crash?.HoldPrepared(pass.Fresh, holdCrashers.Value);
        log.LogInfo($"Compat packs done ({watch.ElapsedMilliseconds} ms, frames included).");
        StartCoroutine(TellAboutCompatPacks(run, plugins));
    }

    // Before the pass: a compat pack this file of which the player has not said yes to is asked about in a game message box (never a
    // silent hold, his rule 2026-11-30). Trust writes the trust, Play without leaves it out of this pass, Later and X run nothing of
    // it. While the game waits for a blocking start it cannot draw the box: the pass then holds as usual and the box after it says so.
    private IEnumerator AskAboutCompatPacks(List<CompatPackDecl> declared, List<PluginEntry> plugins, List<LibraryDll> libraries, HashSet<string> without)
    {
        Dictionary<string, string> trusted = TrustedCompatPacks();
        var disabled = new HashSet<string>(Ids(disabledCompatPacks.Value), StringComparer.OrdinalIgnoreCase);
        // Play without, chosen in the last game's report: this start only, without asking again.
        if (File.Exists(PlayWithoutFile))
        {
            try
            {
                without.UnionWith(File.ReadAllLines(PlayWithoutFile).Select(x => x.Trim()).Where(x => x.Length > 0));
                File.Delete(PlayWithoutFile);
            }
            catch (Exception ex)
            {
                log.LogWarning($"Could not read {PlayWithoutFile}: {ex.Message}");
            }
            log.LogInfo($"Compat pack question: Play without, chosen in the report ({string.Join(", ", without)}).");
        }
        declared = declared.Where(d => !without.Contains(d.Id)).ToList();
        List<CompatPackDecl> asking = declared.Where(d => !disabled.Contains(d.Id)
            && !(trusted.TryGetValue(d.Id, out string sha) && sha.Equals(d.Sha256, StringComparison.OrdinalIgnoreCase))).ToList();
        if (asking.Count == 0 || blockingNow)
            yield break;
        int held = plugins.Where(p => p.State == PluginState.Pending).Select(p => p.Folder?.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        List<CompatPackText.Ask> asks = asking.Select(d => new CompatPackText.Ask
        {
            Label = d.Label, Sha256 = d.Sha256, TrustedSha256 = trusted.TryGetValue(d.Id, out string old) ? old : null,
            Claimed = CompatPackPass.ClaimedIn(d, plugins, libraries), Held = Math.Max(0, held - 1), FailClosed = d.FailClosed,
        }).ToList();
        GameMessage box = packQuestion = GameMessage.Open(CompatPackText.Question(asks), "Trust", "Play without", "Later");
        while (box != null && box.IsOpen)
            yield return null;
        packQuestion = null;
        log.LogInfo($"Compat pack question: {(box == null ? "the game could not show it" : box.Answer switch { 0 => "Trust", 1 => "Play without", _ => "Later" })} ({string.Join(", ", asking.Select(d => d.Id))}).");
        if (box?.Answer == 0)
            asking.ForEach(TrustCompatPack);
        else if (box?.Answer == 1)
            without.UnionWith(asking.Select(d => d.Id));
    }

    // After the pass: one game message box with what compat packs changed and held. A stopped pass shows it every time; changed and held
    // mods only when that differs from the last start (Keel-compat-seen.txt), so a pack that always keeps the same mods out does
    // not ask at every start.
    private IEnumerator TellAboutCompatPacks(CompatPackPass run, List<PluginEntry> plugins)
    {
        List<PluginEntry> modified = plugins.Where(p => p.PreparedDll != null).GroupBy(p => p.Dll).Select(g => g.First()).ToList();
        if (!run.Stopped && modified.Count == 0 && run.Held.Count == 0)
            yield break;
        string seenFile = Path.Combine(Paths.BepInExRootPath, "Keel-compat-seen.txt");
        string now = string.Join("\n", modified.Select(p => $"{p.Sha256} {p.PreparedSha256}").Concat(run.Held.Select(h => $"{h.mod} {h.why}")).OrderBy(x => x));
        string seen = File.Exists(seenFile) ? File.ReadAllText(seenFile) : null;
        if (!run.Stopped && seen == now)
            yield break;
        while (!done)
            yield return null;
        string by = string.Join(", ", modified.Select(p => p.PreparedBy).Concat(run.Declared.Select(d => d.Label)).Distinct());
        int stoppedHeld = run.Stopped ? plugins.Where(p => p.State == PluginState.NotStarted).Select(p => p.Folder?.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() : 0;
        GameMessage box = GameMessage.Open(CompatPackText.After(by, modified.Count, run.Held, run.StopReason, stoppedHeld), "OK", "Report");
        while (box != null && box.IsOpen)
            yield return null;
        if (box?.Answer == 1)
            showWindow = true;
        if (box != null && !run.Stopped)
        {
            try
            {
                File.WriteAllText(seenFile, now);
            }
            catch (Exception ex)
            {
                log.LogDebug($"Could not write {seenFile}: {ex.Message}");
            }
        }
    }

    // Compat packs that did not run only because the player has not trusted that file yet; the report offers Trust for each.
    private readonly List<(CompatPackDecl decl, bool trusted)> waitingCompatPacks = new();

    // The player's yes for this exact file: its id=SHA-256 goes into TrustedCompatPacks (replacing an older entry of the same id). It
    // runs from the next pass on (next start or a Mods menu reload); a pack's installer must not write this for the player.
    private void TrustCompatPack(CompatPackDecl decl)
    {
        IEnumerable<string> others = Ids(trustedCompatPacks.Value).Where(x => !x.Split('=')[0].Trim().Equals(decl.Id, StringComparison.OrdinalIgnoreCase));
        trustedCompatPacks.Value = string.Join(",", others.Append($"{decl.Id}={decl.Sha256}"));
        int i = waitingCompatPacks.FindIndex(w => w.decl == decl);
        if (i >= 0)
            waitingCompatPacks[i] = (decl, true);
        log.LogInfo($"The player trusted the compat pack {decl.Label} ({decl.Id}, SHA-256 {decl.Sha256}); it runs from the next start or Mods menu reload.");
    }

    private void DrawWaitingCompatPacks()
    {
        // One card per pack, every fact said once (his pick "A", 2026-12-01): the report's note about it is not drawn again above.
        foreach ((CompatPackDecl decl, bool trusted) in waitingCompatPacks.ToList())
        {
            GUILayout.BeginHorizontal(cardStyle);
            GUILayout.BeginVertical();
            GUILayout.Label($"<color=#{KeelPalette.Amber:X6}>{(trusted ? "Trusted:" : "Waiting for your OK:")}</color>  {decl.Label}  " +
                            $"<color=#{KeelPalette.Muted:X6}>(compat pack)</color>", nameStyle);
            int held = HeldBy(decl);
            GUILayout.Label($"changes up to {decl.Claims.Count} mod DLL(s)" + (held > 0 ? $"  ·  {held} mod(s) held until it runs" : "") +
                            (trusted ? "  ·  runs from the next start or Mods menu reload" : ""), noteStyle);
            // The whole checksum, never a cut one (his word 2026-12-01): Trust is for exactly this file.
            GUILayout.Label($"SHA-256 {decl.Sha256}", sourceStyle);
            GUILayout.EndVertical();
            if (!trusted)
            {
                GUILayout.BeginVertical(GUILayout.Width(128));
                RowButton("Trust", 120, () => TrustCompatPack(decl));
                GUILayout.Space(6);
                RowButton("Play without", 120, () => PlayWithout(decl));
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
        }
    }

    // Mod folders held this start because the pack did not run (their reason names it, CompatPackPass.HeldReason).
    private int HeldBy(CompatPackDecl decl) => Keel.Plugins
        .Where(p => p.State == PluginState.NotStarted && (p.Reason ?? "").StartsWith($"Held until {decl.Label} runs", StringComparison.Ordinal))
        .Select(p => p.Folder?.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    private static string PlayWithoutFile => Path.Combine(Paths.BepInExRootPath, "Keel-play-without.txt");

    // Play without from the report: this start's mods are held already, so the game starts again once without the pack (the file is
    // read and deleted at the next start, AskAboutCompatPacks).
    private void PlayWithout(CompatPackDecl decl)
    {
        try
        {
            File.AppendAllText(PlayWithoutFile, decl.Id + Environment.NewLine);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Play without {decl.Label}: {ex.Message}");
            return;
        }
        log.LogInfo($"Play without {decl.Label} ({decl.Id}): the game starts again once without it.");
        RestartGame();
    }

    // The check made during the splash, when it can stand for this DLL: never for a prepared one, which is checked as its image
    // (the splash check was made on the published file).
    private Preflight.Result SplashCheck(PluginEntry first, string dll, bool noBaselines, out string state)
    {
        state = null;
        return first.PreparedDll != null ? null : preparedChecks?.Take(dll, noBaselines, out state);
    }

    private static IEnumerable<string> Ids(string list) => list.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0);

    private Dictionary<string, string> TrustedCompatPacks()
    {
        var trusted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in Ids(trustedCompatPacks.Value))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0)
                trusted[pair.Substring(0, eq).Trim()] = pair.Substring(eq + 1).Trim();
        }
        return trusted;
    }

    // Load every DLL and create every Anchor Chain mod before any of them starts (as Anchor Chain does: a mod that looks for another
    // mod's assembly when it starts finds it); then start in dependency order. One step per frame, which changes nothing about the
    // order (see Sequencer). Anchor Chain is looked for again right before the first start.
    private Sequencer NewSequence(Pass pass, HashSet<string> elsewhere) => new()
    {
        Prepare = p =>
        {
            crash?.Mark("load", p.Guid);
            liveRunner.Prepare(p);
        },
        Start = p =>
        {
            crash?.Mark("start", p.Guid);
            liveRunner.Start(p);
        },
        // Logged before the start: a mod that holds the game up for seconds is named while it does (the loading window shows it).
        Starting = (p, index, total) => AnnounceStart(p, index, total, pass.Reload),
        Replan = () => Planner.Replan(Keel.Plugins, elsewhere),
        HandOver = when => LeaveToAnchorChain(liveRunner, elsewhere, when),
        Prepared = p =>
        {
            if (p.State == PluginState.Failed)
                LogResult(p);
        },
        Started = p =>
        {
            LogResult(p);
            // A reload writes the report after every mod: a report sent (or a crash) in the middle of it shows how far it got
            // (a player's report 2026-11-12 showed 3 mods while the log had started 27 of 30).
            if (pass.Reload)
                WriteReport();
        },
    };

    private void AnnounceStart(PluginEntry p, int index, int total, bool reload)
    {
        if (reload)
        {
            log.LogInfo($"STARTING (after reload) {index}/{total}: {p.Display} {p.Version} ({p.Folder.Label})");
            reloadProgress = $"Mods menu reload in progress: starting {index} of {total} ({p.Display}).";
            return;
        }
        log.LogInfo($"STARTING {index}/{total}: {p.Display} {p.Version} ({p.Folder.Label})");
        Window?.Starting(index, total, $"{p.Display} {p.Version}");
    }

    // The mods that asked to start early, now: the blocking ones first (see RunBlockingNow); the others in the first
    // frames, one per frame next to the game; then the rest of the look-around; then the load screen's end; then the sequence goes
    // on with the other mods.
    private IEnumerator StartEarlyMods(Sequencer sequence, List<PluginEntry> order, HashSet<PluginEntry> blockSet, HashSet<PluginEntry> earlySet, Pass pass)
    {
        string names = string.Join(", ", earlySet.Select(p => p.Display).Distinct());
        log.LogInfo($"Starting {earlySet.Count} plugin(s) that asked to start before the load screen ends: {names}.");
        if (earlySet.Count > 0)
            notes.Add($"Started before the load screen ended (the mod asked for it): {names}.");
        Func<List<PluginEntry>> replanAll = sequence.Replan;
        if (blockSet.Count > 0)
        {
            log.LogInfo($"Blocking start (before the game's first load screen, the game waits): {string.Join(", ", blockSet.Select(p => p.Display).Distinct())}.");
            sequence.Replan = () => replanAll().Where(blockSet.Contains).ToList();
            foreach (PluginEntry _ in sequence.Run(order.Where(blockSet.Contains).ToList()))
                yield return null;
        }
        blockingDone = true;
        yield return null;
        var parallel = new HashSet<PluginEntry>(earlySet.Except(blockSet));
        if (parallel.Count > 0)
        {
            yield return Check(p => parallel.Contains(p), keep: true);
            sequence.Replan = () => replanAll().Where(parallel.Contains).ToList();
            foreach (PluginEntry _ in sequence.Run(replanAll().Where(parallel.Contains).ToList()))
                yield return null;
        }
        // Now what the early start left for later: the setup look, What's new, the version check of the others.
        LookBeforeStartLate(pass.Enabled);
        yield return Check(p => !earlySet.Contains(p));
        yield return WaitForLoadScreen(say: true);
        liveFolders = DropSwitchedOff(pass.Enabled);
        pass.AnsweredOff = pass.Enabled.Except(liveFolders).ToList();
        pass.Enabled = liveFolders;
        // Every early mod still waiting is one the new plan let in again (PlanAgain).
        sequence.Replan = replanAll;
    }

    private void FinishStartUp(Pass pass)
    {
        crash?.Mark("done", "");
        done = true;
        if (CompatDialog.SkipNote != null)
            notes.Add(CompatDialog.SkipNote);
        UpdateLoadOrderWarnings();
        log.LogInfo($"Started {pass.Started} plugin(s) in {pass.Ms} ms, one per frame.");
        Window?.StartedIn(pass.Ms);
        string summary = $"Done: {Report.Summary(Keel.Plugins)}. Report: {reportPath} or {hotkey.Value} in the game.";
        log.LogInfo(summary);
        Window?.Done(summary);
        WriteReport();
        // Shown once the main menu is up (the start-up load screen can last minutes), see Update.
        // The summary card says it, and a click on it opens the report; the notice is for players who switched that window off.
        if (restartForTakeover)
            Loading.LoadingWindow.Alert ??= "Keel set up its takeover: restart once, then Keel runs every mod";
        wantNotice = notice.Value && !Loading.LoadingWindow.Shown && (crashNotice != null || restartForTakeover || Keel.Plugins.Any(Report.IsProblem));
        // Errors that come later show up in the window; the file is rewritten when the window opens and at quit.
        if (keepModList.Value)
            StartCoroutine(LookAfterModList());
    }

    private HashSet<string> DisabledIds() => new(disabled.Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));

    private Runner liveRunner;
    private List<ModFolder> liveFolders;
    private bool hotLoading;
    private readonly HashSet<string> turnedOffIds = new();                                      // plugins that ran in this game and were
    private readonly HashSet<string> turnedOffDlls = new(StringComparer.OrdinalIgnoreCase);     // switched off, and their files

    private static bool SameFolder(ModFolder a, ModFolder b) => a != null && b != null && ModFolders.SamePath(a.Path, b.Path);

    /// <summary>
    /// After the game's Reload (Mods menu): code mods in folders switched on since start-up go through the same steps as at
    /// start-up (<see cref="StartPlugins"/>), mods in folders switched off are taken out as far as the running game allows
    /// (<see cref="Runner.TurnOff"/>). A mod that only works when started with the game is better served by Restart; the dialog says so.
    /// </summary>
    private IEnumerator HotLoad()
    {
        hotLoading = true;
        yield return null;
        yield return null;
        // The list after the load screen: the game asks its questions there again, and an answer can switch mods off.
        yield return WaitForLoadScreen(say: false);
        yield return WaitForModList(startUp: false);
        List<ModFolder> folders = listed;
        List<ModFolder> now = folders.Where(f => f.Enabled).ToList();
        List<ModFolder> added = now.Where(f => !liveFolders.Any(o => SameFolder(o, f))).ToList();
        List<ModFolder> removed = liveFolders.Where(o => !now.Any(f => SameFolder(o, f))).ToList();
        log.LogInfo($"Reload from the Mods menu: {added.Count} mod folder(s) switched on, {removed.Count} switched off.");

        List<PluginEntry> turnedOff = TurnOff(removed);
        List<PluginEntry> lost = WarnLostDependencies(turnedOff);
        if (added.Count == 0)
            liveRunner.ChangeFolders(removed, [], now, skippedDlls);
        liveFolders = now;
        UpdateLoadOrderWarnings();

        var pass = new Pass { Enabled = now, All = folders, Reload = true };
        var fresh = new List<PluginEntry>();
        if (added.Count > 0)
        {
            pass.Running = new HashSet<string>(Keel.Plugins.Where(p => ReportFormat.IsRunning(p.State)).Select(p => p.Guid));
            fresh = ScanAdded(added, removed, now, pass.Found);
            pass.Fresh = fresh;
        }
        HashSet<string> disabledIds = DisabledIds();
        List<PluginEntry> settled = Planner.SettleCopies(Keel.Plugins, p => now.Any(f => SameFolder(f, p.Folder)) && !disabledIds.Contains(p.Guid),
            p => turnedOffIds.Contains(p.Guid) || turnedOffDlls.Contains(Path.GetFullPath(p.Dll)));
        if (added.Count > 0)
        {
            RuleAnchorChain(now, liveRunner);
            yield return StartPlugins(pass);
            reloadProgress = null;
            crash?.Mark("done", "");
            crash?.WriteModsFile(Keel.Plugins);
        }

        // The other results were told as they came (NewSequence).
        foreach (PluginEntry p in settled.Concat(fresh.Where(p => p.State == PluginState.NotStarted)).Distinct())
            LogResult(p);
        UpdateLoadOrderWarnings();
        string missed = string.Join(", ", fresh.Concat(settled).Where(Report.IsProblem).Select(p => p.Display).Distinct());
        string note = $"Mods menu reload: started {pass.Started} code mod(s), switched {turnedOff.Count} off." +
                      (missed.Length > 0 ? $" Did not start: {missed} (see below)." : "") +
                      (lost.Count > 0 ? $" Lost a mod they need: {string.Join(", ", lost.Select(p => p.Display).Distinct())} (restart the game)." : "") +
                      (turnedOff.Count > 0 ? " A switched-off mod is fully gone only after a restart." : "");
        notes.Add(note);
        log.LogInfo(note);
        WriteReport();
        hotLoading = false;
    }

    // Folders switched off in this game: their mods out as far as possible. Returns the ones that were running.
    private List<PluginEntry> TurnOff(List<ModFolder> removed)
    {
        var turnedOff = new List<PluginEntry>();
        foreach (PluginEntry p in Keel.Plugins.Where(p => removed.Any(f => SameFolder(f, p.Folder))).ToList())
        {
            if (ReportFormat.IsRunning(p.State))
            {
                int patches = liveRunner.TurnOff(p);
                turnedOff.Add(p);
                turnedOffIds.Add(p.Guid);
                turnedOffDlls.Add(Path.GetFullPath(p.Dll));
                p.Stop(PluginState.Skipped, $"Switched off in the running game: Keel took {patches} patch(es) off{(p.Kind == PluginKind.BepInEx ? " and stopped the plugin" : "")}. What the mod set up itself stays until the game restarts.");
                log.LogInfo($"TURNED OFF: {p.Display} {p.Version} ({p.Folder.Label}) - {patches} patch(es) removed");
            }
            else if (p.State is PluginState.Pending or PluginState.NotStarted || p.DuplicateOf != null)
            {
                p.Stop(PluginState.Skipped, "Its folder was switched off before Keel started it.");
                log.LogInfo(Report.ResultLine(p));
            }
            else
            {
                continue;
            }
            Window?.SwitchedOff(p.Id, $"{p.Display} {p.Version}");
        }
        Window?.SetStandingDown(Report.CountStandingDown(Keel.Plugins));
        return turnedOff;
    }

    // A running mod whose required mod is off now keeps running, but it may not work: said once, in the report and the log. The card shows it
    // as a problem of the copy that waits for a restart; with no other copy there is no such row, so the card's alert says it.
    private List<PluginEntry> WarnLostDependencies(List<PluginEntry> turnedOff)
    {
        List<(PluginEntry Mod, PluginEntry Needs)> lost = Planner.LostDependencies(Keel.Plugins, turnedOff, new HashSet<string>(Chainloader.PluginInfos.Keys));
        foreach ((PluginEntry mod, PluginEntry needs) in lost)
        {
            string why = $"Needs {needs.Display}, which was switched off in the running game: it may not work until you restart.";
            mod.Warnings.Add(why);
            log.LogWarning($"{mod.Display} {mod.Version} ({mod.Folder.Label}): {why}");
            if (!Keel.Plugins.Any(p => p.Guid == needs.Guid && p.DuplicateOf == needs))
                Loading.LoadingWindow.Alert ??= $"{mod.Display} needs a mod you switched off: restart the game";
        }
        return lost.Select(l => l.Mod).ToList();
    }

    // Folders switched on in the Mods menu: their plugins, in place of what an earlier look at the same folders found.
    private List<PluginEntry> ScanAdded(List<ModFolder> added, List<ModFolder> removed, List<ModFolder> now, ScanFindings found)
    {
        var scanSkipped = new List<SkippedDll>();
        List<PluginEntry> fresh = Scanner.Scan(added, gameBuild, Warn, scanSkipped, found, Paths.ManagedPath, Paths.BepInExAssemblyDirectory);
        skippedDlls.RemoveAll(old => added.Any(folder => SameFolder(folder, old.Folder)));
        skippedDlls.AddRange(scanSkipped);
        liveRunner.ChangeFolders(removed, added, now, skippedDlls);
        Planner.AddRescanned(Keel.Plugins, fresh);
        return fresh;
    }

    private void UpdateLoadOrderWarnings()
    {
        Planner.UpdateLoadOrderWarnings(Keel.Plugins, liveFolders);
        Loading.LoadingWindow.Progress?.SetOrderWarnings(Report.CountOrderWarnings(Keel.Plugins));
    }
}
