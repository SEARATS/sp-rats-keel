using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Crash;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.CompatPacks;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.Running;
using SeaPowerKeel.Startup;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel;

/// <summary>
/// Keel: a mod loader for Sea Power. Started by the stub in BepInEx\plugins (see <see cref="Boot"/>), it reads the
/// game's mod list, finds the plugins in the enabled mod folders without loading them, checks each DLL against the
/// running game build, works out dependencies, conflicts and start order, and starts the plugins one by one, each on its
/// own so that one broken mod cannot stop the rest. It runs plain BepInEx plugins and Anchor Chain mods (the latter only
/// while Anchor Chain itself is not running). Ctrl+Shift+K shows what it did and why.
/// </summary>
public static class Keel
{
    public const string Guid = "dev.sewerlabs.seapowerkeel";
    public const string Name = "Keel";
    public static readonly string Version = typeof(Keel).Assembly.GetName().Version.ToString(3);

    internal static readonly List<PluginEntry> Plugins = new();
    internal static CrashGuard ActivityJournal;

    public static PluginActivity ForPlugin(PluginId owner) => new(owner);

    /// <summary>Optional mod diagnostics: records an operation before native code can crash. Dispose after it finishes.</summary>
    public static IDisposable TrackActivity(ActivityContext context) =>
        context == null || context.Owner.IsEmpty ? EmptyActivity.Instance
            : ActivityJournal?.BeginActivity(context) ?? EmptyActivity.Instance;

    internal sealed class EmptyActivity : IDisposable
    {
        internal static readonly EmptyActivity Instance = new();
        public void Dispose() { }
    }

    /// <summary>For tools: Keel's UI state as plain values, without Unity or Keel's internal UI types.</summary>
    public static KeelUiState GetUiState() => new(Version, KeelHost.Current?.StartupComplete ?? false,
        KeelHost.Current?.ReportOpen ?? false, Loading.LoadingWindow.WaitingFor);

    public static void SetReportOpen(bool open) => KeelHost.Current?.SetReportOpen(open);
    public static string GetReport() => KeelHost.Current?.ReadReport() ?? "";

    /// <summary>
    /// For a mod with a preparation DLL (<c>[Keel] Prepare=</c> in its _info.ini): finishes when its preparation is done, failed
    /// or was skipped. Already finished for a folder without one. Yield until it completes before using prepared data.
    /// </summary>
    public static Task WhenPrepared(string modFolder) => Preparation.For(modFolder);

    /// <summary>A mod that draws its own start-up progress calls this: Keel's loading window steps aside and comes back as the summary.</summary>
    public static void HandOffStartupWindow() => Loading.LoadingWindow.ExternalProgress = true;

    private static ManualLogSource log;
    /// <summary>Keel's one log source; every part of Keel writes through it.</summary>
    internal static ManualLogSource Log => log ??= BepInEx.Logging.Logger.CreateLogSource(Name);

    /// <summary>
    /// For a mod that runs but does nothing for now (another mod does the same job, a part it needs is missing): Keel shows it as
    /// STANDING DOWN with this reason in its report, its log and on the main menu card. One plain sentence that also says what the
    /// player can do. Call it on the game's main thread, during the start or any time later; <see cref="Resume"/> takes it back.
    /// </summary>
    public static void StandDown(string guid, string reason) =>
        SetStandDown(guid, string.IsNullOrWhiteSpace(reason) ? "The mod gave no reason." : reason.Trim());

    /// <summary>The mod works again after <see cref="StandDown"/>.</summary>
    public static void Resume(string guid) => SetStandDown(guid, null);

    private static void SetStandDown(string guid, string reason)
    {
        // A skipped second copy has the same id: only the one that runs or is being started can speak.
        PluginEntry p = Plugins.FirstOrDefault(e => e.Guid == guid && (e.State == PluginState.Pending || ReportFormat.IsRunning(e.State)));
        if (p == null)
            Log.LogWarning($"A mod says it {(reason != null ? "stands down" : "goes on")}, but Keel runs no plugin with the id '{guid}'.");
        else if (p.StandDownReason != reason)
        {
            p.SetStandDown(reason);
            KeelHost.Current?.StandDownChanged(p);
        }
    }

    /// <summary>For other mods: is this plugin id running under Keel? False while it stands down.</summary>
    public static bool IsRunning(string guid) =>
        Plugins.Any(p => p.Guid == guid && p.State is PluginState.Running or PluginState.RunningWithErrors);

    /// <summary>For other mods: the published file a compat pack's image was made from, when this assembly was loaded from one (CompatPackPass); else null.</summary>
    public static string SourceOf(System.Reflection.Assembly a)
    {
        try
        {
            return a == null || a.IsDynamic ? null : CompatPackPass.SourceOf(a.Location);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Called by the stub (any version) with its own version and the path of this DLL.</summary>
    public static void Boot(string stubVersion, string path)
    {
        const string marker = Guid + ".booted";
        if (AppDomain.CurrentDomain.GetData(marker) != null)
            return;
        AppDomain.CurrentDomain.SetData(marker, path);
        // Awake runs inside AddComponent, so what it needs is handed over first.
        KeelHost.PendingStubVersion = stubVersion;
        KeelHost.PendingPath = path;
        var go = new GameObject(Name);
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<KeelHost>();
    }
}

internal sealed partial class KeelHost : MonoBehaviour
{
    internal static KeelHost Current;
    internal bool StartupComplete => done;
    internal bool ReportOpen => showWindow;

    // Sets the state outright: ToggleWindow drops a second call in the same frame (its hotkey guard), so a tool's open/close would be lost.
    internal void SetReportOpen(bool open)
    {
        if (showWindow == open)
            return;
        showWindow = open;
        noticeUntil = 0;
        if (open && done)
            WriteReport();
    }

    // A tool may ask every frame: build the text, never write the file for it.
    internal string ReadReport()
    {
        try { return ReportText(); }
        catch (Exception ex) { return $"Keel could not build the report: {ex.Message}"; }
    }
    internal static string PendingStubVersion, PendingPath;
    public string StubVersion = PendingStubVersion;
    public string OwnPath = PendingPath;
    private bool noticeArmed;
    private bool wantNotice;

    private ManualLogSource log;
    private ConfigEntry<bool> loadAcMods;
    private ConfigEntry<bool> takeOver;
    private Takeover.Record takeoverRecord;     // what the patcher did this start (null: it did not run)
    private string takeoverInstall;            // "installed", "updated", "current" or why not
    private bool restartForTakeover;            // the patcher arrived this start while another loader runs: one restart finishes it
    private ConfigEntry<string> versionCheck;
    private ConfigEntry<string> versionQuestion;
    private ConfigFile config;                  // for Keel's Options tab
    private ConfigEntry<string> disabled;
    private ConfigEntry<string> trustedCompatPacks, disabledCompatPacks;
    private ConfigEntry<string> hotkey;
    private ConfigEntry<bool> notice;
    private ConfigEntry<bool> whatsNewOn, workshopNotes;
    private ConfigEntry<float> whatsNewSeconds;
    private ConfigEntry<float> uiScale;
    private ConfigEntry<bool> timedLog;
    private ConfigEntry<int> keepSessions;
    private ConfigEntry<bool> keelsModsPage, modsSteamInfo;
    private KeelLog keelLog;
    private CrashGuard crash;
    private ConfigEntry<bool> holdCrashers;
    private ConfigEntry<bool> keepModList;
    private string crashNotice;
    private bool heldClicked;
    private float nextFlush;
    private readonly List<string> notes = new();
    private bool done;
    private readonly List<SkippedDll> skippedDlls = new();
    private GameBuild gameBuild;
    private float noticeUntil;
    private bool showWindow;
    private Rect window;                         // sized and centred by OnGUI when it opens
    private Vector2 scroll;
    private string reportPath;
    private KeyCode key = KeyCode.K;
    private bool keyCtrl = true, keyShift = true, keyAlt;

    private void Awake()
    {
        Current = this;
        gameBuild = new GameBuild(Application.version, Paths.ManagedPath);
        log = Keel.Log;
        config = new ConfigFile(Path.Combine(Paths.ConfigPath, Takeover.ConfigFile), true);
        BindSettings(config);
        InstallTakeover();
        // As early as possible: a crash in the game's own start-up load is caught too, and the files it opens are on the list.
        InstallCrashCatchers();
        // Before any mod starts: mods reference Keel Audio and use it from their first line.
        string audio = Parts.Start(KeelNames.AudioFile, "SeaPowerKeel.Audio.Game.AudioBoot", "Start");
        if (audio != null)
            notes.Add(audio);
        string compat = CompatDialog.Install(versionQuestion.Value);
        if (compat != null)
            log.LogInfo($"Game version dialog stays the game's own: {compat}");
        string loadEnd = LoadScreenEnd.Install();
        if (loadEnd != null)
            log.LogInfo($"Keel cannot tell mods that wait for the load screen's end: {loadEnd}");
        // Here, in Awake: the game has not read its mod list yet.
        PrepareProfile();
        SwitchPackOff();
        KeepModList();
        StartTimedLog();
        ParseHotkey(hotkey.Value);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        reportPath = Path.Combine(Paths.BepInExRootPath, KeelNames.ReportFile);
        Loading.LoadingWindow.Start(config, log);      // first, so it opens before the slow steps that follow (see docs/loading-window.md)
        // The stub already logged these; here they only reach the report.
        if (AppDomain.CurrentDomain.GetData(KeelNames.PreloaderNotesSlot) is string[] preloaders)
            notes.AddRange(preloaders);
        // Which game build and Steam branch a player is on, for reports (PR 34). The hash is GameBuild's, read once for both.
        string branch = GameState.SteamBranchLabel(Paths.GameRootPath);
        string assemblyHash = gameBuild.Sha256;
        log.LogInfo($"Detected Sea Power game version: {Application.version} - {branch}");
        log.LogInfo($"{MethodSnapshot.AssemblyFile} SHA-256: {(string.IsNullOrEmpty(assemblyHash) ? "unavailable" : assemblyHash)}");
        string hello = $"{Keel.Name} {Keel.Version} (stub {StubVersion}) on the {GameState.BuildName}, from {OwnPath}";
        log.LogInfo(hello);
        Window?.KeelStarted(Keel.Version, hello);
        StartCoroutine(Pump());
    }

    private void BindSettings(ConfigFile config)
    {
        loadAcMods = config.Bind(Takeover.ConfigSection, "AnchorChainMods", true,
            "Start Anchor Chain mods. Keel runs them itself; Anchor Chain is not needed.");
        takeOver = config.Bind(Takeover.ConfigSection, Takeover.ConfigKey, true,
            @"While Keel is switched on, other mod loaders (Anchor Chain's preloader, Alpine's Mod Loader) do not start, so Keel runs every mod and " +
            @"nothing starts twice. Keel keeps its patcher in BepInEx\patchers for this; the other loaders' files are not changed. Off: another " +
            "loader that is installed starts its mods, and Keel leaves those mods to it.");
        versionCheck = config.Bind(Takeover.ConfigSection, "GameVersionCheck", "Standard", new ConfigDescription(
            "Standard: a DLL that would stop missions from loading on this game build (a type of it is built on something this build " +
            "lacks) is not loaded; other missing parts are a warning. Strict: any missing part keeps the DLL from loading. Off: no check.",
            new AcceptableValueList<string>("Standard", "Strict", "Off")));
        versionQuestion = config.Bind(Takeover.ConfigSection, "VersionQuestion", CompatDialog.Auto, new ConfigDescription(
            "The game's question at start-up about mods whose _info.ini names another game version. Auto: Keel answers Ignore when every " +
            "listed mod is a code mod (Keel checks its DLLs against this game build and leaves out what does not fit); with a data mod on the " +
            "list the game asks. Skip: Keel always answers Ignore and lists the mods in its report. Ask: the game always asks.",
            new AcceptableValueList<string>(CompatDialog.Auto, CompatDialog.Skip, CompatDialog.Ask)));
        Runner.GuardPatches = config.Bind(Takeover.ConfigSection, "RemoveBrokenPatches", true,
            "When a mod's Harmony patch throws a missing-method, missing-field or missing-type exception for something this game build lacks, Keel removes that mod's patch " +
            "from the failing method when ownership is unambiguous, names the mod in the report and lets the game continue. Off: Keel only names the mod.").Value;
        holdCrashers = config.Bind(Takeover.ConfigSection, "HoldOutCrashers", true,
            "When the game dies while Keel is loading or starting a mod, or a crash report shows a mod's code on its stack, Keel names that mod at the next start and keeps it out until the mod " +
            @"is updated (the list is BepInEx\Keel-held.txt). Off: Keel only names the mod.");
        keepModList = config.Bind(Takeover.ConfigSection, "KeepModList", true,
            "Keep Workshop mods in the game's mod list, with their place and tick, while Steam has not finished downloading them (the game drops them " +
            "when it saves the list), and offer to put the list back when most of it is gone. Off: Keel leaves the list to the game.");
        BindMissingModSettings(config);
        BindProfileSettings(config);
        keelsModsPage = config.Bind("Mods menu", "KeelPage", true,
            "Show Keel's page in the game's Mods menu: search, filters, what each mod needs, change notes and Workshop pages. Off: the game's own page.");
        modsSteamInfo = config.Bind("Mods menu", "SteamInfo", true,
            "Keel's Mods menu page reads titles, texts, pictures and change notes of your Workshop mods from Steam's public pages while it is open " +
            "(it sends only the items' ids). Off: only what the mods' folders say.");
        disabled = config.Bind(Takeover.ConfigSection, "DisabledPlugins", "",
            "Plugin ids (comma separated) Keel does not start, even though their mod folder is on.");
        trustedCompatPacks = config.Bind(Takeover.ConfigSection, "TrustedCompatPacks", "",
            "Compat packs Keel runs before it checks and starts the mods, as CompatPackId=SHA-256 pairs (comma separated). A compat pack is a mod's " +
            "code that may keep DLLs of other mods out or give Keel adapted copies of DLLs it claims (see the report). Keel runs one only while " +
            "its file has the SHA-256 listed here, so each update of it needs a new entry. Empty: Keel runs none.");
        disabledCompatPacks = config.Bind(Takeover.ConfigSection, "DisabledCompatPacks", "",
            "Compat pack ids (comma separated) Keel does not run, even when they are trusted. A compat pack that says the mods must not start " +
            "without it (FailClosed) then keeps every mod of its pass from starting: switch its folder off in the Mods menu instead.");
        hotkey = config.Bind("Report", "Hotkey", "Ctrl+Shift+K", "Shows and hides the report window.");
        notice = config.Bind("Report", "NoticeOnProblems", true,
            "After start-up, show a short notice in the corner when a mod did not start or threw errors.");
        uiScale = config.Bind("Report", "Scale", 0f, "Size of the report window and notice; 0 = by screen height (2 on a 4K screen).");
        whatsNewOn = config.Bind("WhatsNew", "Show", true,
            "After a start where mods changed since the last one (new, updated, gone, or newly in trouble), show a What's new card at the " +
            @"top right of the main menu with what each author wrote about the update. Keel remembers the mods in BepInEx\Keel-seen.txt.");
        workshopNotes = config.Bind("WhatsNew", "WorkshopNotes", true,
            "For updated Workshop mods, read the author's change notes from the item's Steam Workshop changelog page " +
            "(steamcommunity.com, only for mods that changed; Keel sends nothing else). Off: the mod's CHANGELOG.md or just the version.");
        whatsNewSeconds = config.Bind("WhatsNew", "Seconds", 0f,
            "How long the card stays; 0 = until clicked or a mission starts.");
        timedLog = config.Bind("Logging", "TimestampedLog", true,
            @"Write BepInEx\Keel-log.txt: every log line of the game, BepInEx and all mods with time of day and seconds since the game " +
            "started, and the mod an exception came from (with its stack trace).");
        keepSessions = config.Bind("Logging", "KeepSessions", 3,
            "How many earlier sessions' logs to keep (Keel-log.1.txt is the last one).");
    }

    private void InstallCrashCatchers()
    {
        try
        {
            crash = new CrashGuard(Paths.BepInExRootPath, Path.Combine(Path.GetDirectoryName(Application.consoleLogPath) ?? "", "Player-prev.log"));
            Keel.ActivityJournal = crash;
        }
        catch (Exception ex)
        {
            log.LogWarning($"No crash journal this session: {ex.Message}");
            return;
        }
        string catcher = CrashCatcher.Install(Path.Combine(Paths.BepInExRootPath, KeelNames.StackFile));
        if (catcher != null)
            log.LogWarning($"Crashes will not be caught this session: {catcher}");
        string trail = FileTrail.Install();
        if (trail != null)
            log.LogWarning($"Keel will not see which file the game was loading in a crash: {trail}");
        StartWatcher();
    }

    // A pack that took the game down last session is switched off in the game's mod list before the game reads it.
    private void SwitchPackOff()
    {
        try
        {
            string packOff = ModList.ApplyPackOff(Paths.BepInExRootPath, ModFolders.UserSettings);
            if (packOff == null)
                return;
            string off = $"{FolderLabel(packOff)} was switched off after the last crash. Switch it on again in the Mod Manager to try it after an update.";
            crashNotice = crashNotice == null ? off : crashNotice + "\n" + off;
            notes.Add(off);
            log.LogWarning(off);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not switch the pack off: {ex.Message}");
        }
    }

    private void KeepModList()
    {
        string why = keepModList.Value ? ModListKeeper.Install() : null;
        if (why != null)
            log.LogWarning($"Keel does not look after the mod list this session: {why}");
        else if (profileSwitched && keepModList.Value)
            ModListKeeper.KeepThisList();       // else the smaller profile looks like a list that lost its mods
    }

    private void StartTimedLog()
    {
        if (!timedLog.Value)
            return;
        try
        {
            keelLog = new KeelLog(Math.Max(0, Math.Min(20, keepSessions.Value)));
            BepInEx.Logging.Logger.Listeners.Add(keelLog);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Cannot write the timestamped log: {ex.Message}");
        }
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        bool single = mode == UnityEngine.SceneManagement.LoadSceneMode.Single;
        if (single)
            Loading.LoadingWindow.SceneLoadedTicks = DateTime.UtcNow.Ticks;
        crash?.Mark("scene", scene.name);
        // The game's Reload in the Mods menu loads the first scene again: then Keel follows the new mod list.
        if (single && ModMenuRestart.ReloadRequested && done && !hotLoading)
        {
            ModMenuRestart.ReloadRequested = false;
            StartCoroutine(HotLoad());
        }
    }

    private float nextMissionCheck, nextQuestionLook;

    private void Update()
    {
        if (!devicesProbed)
        {
            devicesProbed = true;
            hotkeyDevice = pointerDevice = DeviceInput.Probe();
        }
        PollReportInput();
        PollHotkey();
        ModsMenuLink.Tick?.Invoke();
        if (Time.unscaledTime > nextMissionCheck)
        {
            nextMissionCheck = Time.unscaledTime + 0.5f;
            Loading.LoadingWindow.MissionRunning = GameState.InMission();
            // the summary belongs to the main menu's top page only; in a mission there is no menu to ask about
            // A campaign screen counts as a page away from the menu's top page too: the cards stay off there.
            Loading.LoadingWindow.OnMenuSubPage = !Loading.LoadingWindow.MissionRunning && (GameState.InCampaignOrMission() || GameState.OnMenuSubPage());
        }
        if (Time.unscaledTime > nextQuestionLook)
        {
            nextQuestionLook = Time.unscaledTime + PollSeconds;
            LookForQuestion();
            ItemGet.LookAtAll(Time.realtimeSinceStartup);
        }
        if (Loading.LoadingWindow.ReportRequested)      // a click on the loading window's summary
        {
            Loading.LoadingWindow.ReportRequested = false;
            SetReportOpen(true);
        }
        if (Time.unscaledTime > nextFlush)
        {
            nextFlush = Time.unscaledTime + 1f;
            EverySecond();
        }
    }

    private void EverySecond()
    {
        CrashCatcher.KeepInstalled();
        TakePackProblems();
        keelLog?.Flush();
        HookModMenu();
        FinishWhatsNew();
        if (wantNotice && !noticeArmed && GameState.StartupDone())
        {
            noticeArmed = true;
            noticeUntil = Time.realtimeSinceStartup + NoticeSeconds;
        }
    }

    private const float NoticeSeconds = 30;

    private bool modMenuHooked;

    // Not in Awake: patching the Mods menu runs its static constructor, which registers UI properties with Noesis, and before the
    // game's UI is up that kills the game in native code (seen 2026-11-11). Once the main menu exists the UI is ready.
    private void HookModMenu()
    {
        if (modMenuHooked || !done || !GameState.StartupDone() || !GameState.MenuUp())
            return;
        modMenuHooked = true;
        ModMenuRestart.Restart = () => RestartGame(keepList: true);
        string why = ModMenuRestart.Install();
        if (why != null)
            log.LogWarning($"No Restart button in the Mods menu: {why}");
        else
            log.LogInfo("Mods menu: Restart button and Reload follow-up ready.");
        ModsMenuLink.UsePage = keelsModsPage;
        ModsMenuLink.SteamInfo = modsSteamInfo;
        ModsMenuLink.StartChoice = StartChoice;
        // Only now, unlike Keel Audio: its classes touch Noesis.
        string modsPage = Parts.Start(KeelNames.ModManagerFile, "SeaPowerKeel.ModManager.ModsMenuPage", "Start");
        if (modsPage != null)
            Warn($"The Mods menu stays the game's own: {modsPage}");
        string options = KeelOptions.Install(config, StartChoice);
        if (options != null)
            log.LogWarning($"No Keel tab in the Options menu, the settings are only in the config file: {options}");
    }

    private void OnApplicationQuit()
    {
        crash?.Mark("quit", "");
        if (done)
            WriteReport();
        keelLog?.Flush();
    }

    private void ParseHotkey(string text)
    {
        keyCtrl = keyShift = keyAlt = false;
        foreach (string part in text.Split('+').Select(s => s.Trim()))
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || part.Equals("Control", StringComparison.OrdinalIgnoreCase)) keyCtrl = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) keyShift = true;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) keyAlt = true;
            else if (Enum.TryParse(part, true, out KeyCode k)) key = k;
        }
    }
}
