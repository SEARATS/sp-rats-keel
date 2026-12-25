using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel;

// KeelHost's check steps: each mod DLL against the running game build.
internal sealed partial class KeelHost
{
    // An early start checks in up to three steps (blocking mods, early mods, the rest): one Preflight, and so one index of the
    // game's type names, serves them all instead of one built on the main thread per step. Kept until a step passes keep: false.
    private Preflight keptPreflight;
    private HistoryPreflight keptHistory;
    private readonly Dictionary<string, Preflight.Result> keptResults = new(StringComparer.OrdinalIgnoreCase);
    private PreparedPreflight preparedChecks;
    private readonly HashSet<PluginEntry> judged = new();     // checked once: a plan made again does not repeat the warnings
    private readonly List<(string Dll, string State)> splashChecks = new();     // per Check step: what each DLL's splash check gave

    private void PrepareChecks(IEnumerable<PluginEntry> plugins)
    {
        if (versionCheck.Value == "Off")
            return;
        var files = plugins.Where(p => p.State == PluginState.Pending)
            .OrderByDescending(p => p.BlockingStart).ThenByDescending(p => p.StartEarly)
            .GroupBy(p => p.Dll, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Dll: g.Key, Compatibility: g.First().Folder?.InfoLines ?? [])).ToArray();
        if (files.Length != 0)
            preparedChecks = new PreparedPreflight(Paths.ManagedPath, Paths.BepInExAssemblyDirectory, Application.version, files);
    }

    private IEnumerator Check(Func<PluginEntry, bool> only = null, bool keep = false)
    {
        string mode = versionCheck.Value;
        if (mode == "Off")
        {
            StopPreparingChecks();
            yield break;
        }
        Preflight preflight = keptPreflight;
        try
        {
            preflight ??= new Preflight(Paths.ManagedPath, Paths.BepInExAssemblyDirectory);
        }
        catch (Exception ex)
        {
            StopPreparingChecks();
            Warn($"Game version check unavailable: {ex.Message}");
            yield break;
        }
        keptPreflight = keep ? preflight : null;
        string appVersion = Application.version;
        var history = keptHistory ?? new HistoryPreflight(Paths.ManagedPath, Paths.BepInExAssemblyDirectory,
            Path.Combine(Path.GetDirectoryName(typeof(Keel).Assembly.Location) ?? "", "lib", MethodSnapshot.DirectoryName),
            Path.Combine(Paths.BepInExRootPath, "cache", MethodSnapshot.DirectoryName), appVersion, message => log.LogDebug(message));
        keptHistory = keep ? history : null;
        try
        {
            List<IGrouping<string, PluginEntry>> dlls = Keel.Plugins.Where(p => p.State == PluginState.Pending && !judged.Contains(p) && (only == null || only(p))).GroupBy(p => p.Dll).ToList();
            var checks = new Dictionary<string, (string Declared, string[] Warnings)>(StringComparer.OrdinalIgnoreCase);
            splashChecks.Clear();
            foreach (IGrouping<string, PluginEntry> dll in dlls)
                yield return CheckDll(preflight, history, dll, appVersion, checks);
            LogSplashChecks();
            foreach (IGrouping<string, PluginEntry> dll in dlls)
            {
                if (!keptResults.TryGetValue(dll.Key, out Preflight.Result r) || !checks.TryGetValue(dll.Key, out var check))
                    continue;
                string matching = Preflight.MatchingMapBuild(dll.Key, r, keptResults);
                foreach (PluginEntry p in dll)
                {
                    Preflight.Judge(p, r, matching, mode == "Strict", check.Declared);
                    p.Warnings.AddRange(check.Warnings);
                    judged.Add(p);
                }
            }
        }
        finally
        {
            if (!keep)
            {
                if (preflight.IndexMs > 0)
                    log.LogInfo($"Index of the game's type names for by-name lookups: {preflight.IndexMs} ms.");
                preflight.Dispose();
                keptResults.Clear();
                StopPreparingChecks();
            }
        }
    }

    // Whether the checks made during the splash were used is otherwise invisible (test 2026-11-30 could not tell).
    private void LogSplashChecks()
    {
        if (splashChecks.Count == 0)
            return;
        int used = splashChecks.Count(c => c.State == "used");
        var others = splashChecks.Where(c => c.State != "used").GroupBy(c => c.State)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(c => c.Dll))}").ToList();
        log.LogInfo($"Game version check: {used} of {splashChecks.Count} DLL(s) used the check made during the splash" +
                    (others.Count == 0 ? "." : $"; checked again ({string.Join("; ", others)})."));
    }

    private void StopPreparingChecks()
    {
        preparedChecks?.Discard();
        preparedChecks = null;
    }

    // One DLL of a Check step. The method history scan reads the whole game assembly the first time, so it runs on a worker and
    // the coroutine waits frame by frame: the game keeps drawing, and a blocking start that pumps the coroutine just waits for it.
    private IEnumerator CheckDll(Preflight preflight, HistoryPreflight history, IGrouping<string, PluginEntry> dll, string appVersion,
        Dictionary<string, (string Declared, string[] Warnings)> checks)
    {
        string declared = null;
        string[] baselines = [];
        // A prepared DLL is checked as the image Keel loads; the results stay keyed by the published file, so the map-build pairing
        // (Preflight.MatchingMapBuild) still compares the published file names.
        string image = dll.First().LoadPath;
        try
        {
            string[] compatibility = InfoVersion.ReadFolder(dll.First().Folder?.Path);
            declared = InfoVersion.Mismatch(compatibility, appVersion);
            if (declared != null)
                baselines = history.Baselines(compatibility);
        }
        catch (Exception ex)
        {
            log.LogDebug($"Could not find method history for {dll.Key}: {ex.Message}");
        }
        string state = null;
        Preflight.Result ready = SplashCheck(dll.First(), dll.Key, baselines.Length == 0, out state);
        if (state != null)
            splashChecks.Add((Path.GetFileName(dll.Key), state));
        if (ready != null)
        {
            keptResults[dll.Key] = ready;
            checks[dll.Key] = (declared, []);
            yield break;
        }
        Task<HistoryPreflight.Review> task = baselines.Length == 0 ? null : Task.Run(() => history.Check(preflight, image, baselines));
        while (task != null && !task.IsCompleted)
            yield return null;
        try
        {
            HistoryPreflight.Review review = task?.GetAwaiter().GetResult();
            keptResults[dll.Key] = review?.Result ?? preflight.Check(image);
            checks[dll.Key] = (declared, review?.Warnings ?? []);
        }
        catch (Exception ex)
        {
            Warn($"Could not check {dll.Key}: {ex.Message}");
        }
        yield return null;
    }

    private static Loading.Progress Window => Loading.LoadingWindow.Progress;

    // A step the loading window shows: logged, and handed to the window as the same line.
    private void Say(string line, Action<Loading.Progress, string> tell)
    {
        log.LogInfo(line);
        if (Window != null)
            tell(Window, line);
    }

    // A mod's result: the log line, and the same result to the loading window as data.
    private void LogResult(PluginEntry p)
    {
        log.Log(p.State switch
        {
            PluginState.Running => LogLevel.Info,
            PluginState.NotStarted or PluginState.StandingDown => LogLevel.Warning,
            _ => LogLevel.Error,
        }, Report.ResultLine(p));
        Window?.Result(CardId(p), $"{p.Display} {p.Version}", p.State);
        Window?.SetStandingDown(Report.CountStandingDown(Keel.Plugins));
    }

    // A mod said it stands down or goes on again. During the start-up the usual result line and report follow anyway.
    internal void StandDownChanged(PluginEntry p)
    {
        if (p.State == PluginState.Pending)
            return;
        if (p.StandDownReason != null)
            log.LogWarning($"STANDS DOWN: {p.Display} {p.Version} - {p.StandDownReason}");
        else
            log.LogInfo($"GOES ON: {p.Display} {p.Version}");
        Window?.SetStandingDown(Report.CountStandingDown(Keel.Plugins));
        if (done)
            WriteReport();
    }

    private static string CardId(PluginEntry p) => $"{p.Guid}\n{Path.GetFullPath(p.Dll)}";

    private void Warn(string message)
    {
        notes.Add(message);
        log.LogWarning(message);
    }

    private string setupLine;   // e.g. "Euromod setup: Euromod + AC Pack + Extended Guidance ON (experimental)." or null
    private ModSetups.Euromod euromod;      // what DetectSetups found, for the Extended Guidance button
    private bool? egNext;                   // Extended Guidance as switched in the report window, for the next start; null = not touched

    private volatile string reloadProgress;     // set while a Mods menu reload starts mods

    private string Header() =>
        $"{Keel.Name} {Keel.Version} (stub {StubVersion}) – Sea Power {Application.version}, {GameState.BuildName} – {DateTime.Now:yyyy-MM-dd HH:mm}" +
        (setupLine != null ? Environment.NewLine + setupLine : "") +
        (reloadProgress != null ? Environment.NewLine + reloadProgress : "");
}
