using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Reporting;

namespace SeaPowerKeel.Loading;

internal sealed class ModLine
{
    public string Id;              // which plugin: two copies of one mod have the same name
    public string Name;
    public PluginState State;
    public double TookSeconds;     // time since the event before it: roughly how long this mod held the game up
}

/// <summary>
/// What the overlay shows. Keel tells its own steps and results by calling the methods here (KeelHost), so nothing of Keel's
/// wording is parsed back; Anchor Chain's preloader and the game itself are only heard through their log lines (<see cref="Feed"/>).
/// Calls come from any thread, the overlay reads from its own thread, so everything goes through one lock. No game or BepInEx
/// types in here: the preview tool in tools/loading-preview feeds it by hand.
/// </summary>
internal sealed class Progress
{
    private readonly object gate = new object();
    private readonly List<ModLine> mods = new List<ModLine>();
    private readonly Func<double> clock;          // seconds since the game process started

    private string phase = "Starting up";
    private int total;                            // plugins Keel found (0 = unknown)
    private int handled;                          // plugins with a result so far
    private double lastEvent;
    private string lastEventText = "";
    private bool done;
    private string keelVersion = "";
    private int orderWarnings, standingDown;
    private double keelMs, doneElapsed, slowestSeconds;
    private string slowestName = "";
    private int startIndex;                       // the step Keel is in (Starting)
    private string current;                       // the mod Keel is starting right now (null between two)
    private double currentSince;
    private double doneAt;
    private bool searching;                       // Keel goes through the mod folders
    private double searchShare;
    private int step;                             // where the start is among Steps
    private readonly double[] reached = new double[Steps.Length];
    private string waitingFor;                    // what the player has to answer (null: no question is open)
    private double askedAt, answering;            // when that question came up, and the time earlier ones were open

    /// <summary>The start in the order the player sees it; the card shows one line each.</summary>
    public static readonly string[] Steps = { "Keel starts", "Checking the mod folders", "The game loads its data", "Starting the mods" };
    public const int StartingMods = 3;

    public Progress(Func<double> clock)
    {
        this.clock = clock;
        lastEvent = clock();
    }

    public sealed class Snapshot
    {
        public string Phase;
        public int Total, Handled;
        public double Elapsed, Idle;
        public double Loading;                  // Elapsed without the time the player had a question to answer
        public string LastEvent, WaitingFor;
        public bool Done;
        /// <summary>Keel goes through the mod folders; <see cref="SearchShare"/> of the way (0 to 1) is done, LastEvent says where.</summary>
        public bool Searching;
        public double SearchShare;
        /// <summary>The step of <see cref="Steps"/> the start is in, and how long each has taken so far.</summary>
        public int Step;
        public readonly double[] StepSeconds = new double[Steps.Length];
        // what the summary shows once every mod has started
        public string KeelVersion, SlowestName;
        public int Running, WithErrors, Skipped, NotStarted, OrderWarnings, StandingDown;
        /// <summary>Something for the player to look at: the card's line is amber.</summary>
        public bool HasProblems => WithErrors + NotStarted + OrderWarnings + StandingDown > 0;

        // The summary card's lines, the same on the loading window's card and the game-drawn one.
        public string Title => "KEEL" + (string.IsNullOrEmpty(KeelVersion) ? "" : " " + KeelVersion);
        public string ReadyLine => $"{Running} running · Game ready in {Clock(DoneElapsed > 0 ? DoneElapsed : Elapsed)}" + (Skipped > 0 ? $" · {Skipped} skipped" : "");

        public string SummaryLine(string alert)
        {
            if (alert != null) return alert + " - click for details";
            int errors = WithErrors + NotStarted;
            var several = new List<string>();
            if (errors > 0) several.Add($"{errors} mod problems");
            if (StandingDown > 0) several.Add($"{StandingDown} standing down");
            if (OrderWarnings > 0) several.Add($"{OrderWarnings} load order warnings");
            if (several.Count > 1) return string.Join(", ", several);
            if (errors > 0) return $"{errors} {(errors == 1 ? "mod has" : "mods have")} problems - click for the report";
            if (StandingDown > 0) return $"{StandingDown} {(StandingDown == 1 ? "mod is" : "mods are")} standing down - click for the report";
            if (OrderWarnings > 0) return $"Load order warnings ({OrderWarnings}) - click for the report";
            return "No problems  -  click for the report";
        }
        public double KeelSeconds, DoneElapsed, SlowestSeconds;
        public string Current;                  // the mod being started now
        public double CurrentFor;                 // for how long
        public int CurrentIndex;
        public double SinceDone;
        public readonly List<ModLine> Recent = new List<ModLine>();
    }

    public Snapshot Take(int lines)
    {
        lock (gate)
        {
            double now = clock();
            int running = mods.Count(m => ReportFormat.IsRunning(m.State));
            int skipped = mods.Count(m => m.State is PluginState.Skipped or PluginState.LeftToAnchorChain);
            var s = new Snapshot
            {
                Phase = phase, Total = total, Handled = handled, Elapsed = now, Idle = now - lastEvent,
                Loading = now - answering - (waitingFor != null ? now - askedAt : 0), WaitingFor = waitingFor,
                LastEvent = lastEventText, Searching = searching, SearchShare = searchShare, Done = done, KeelVersion = keelVersion, SlowestName = slowestName,
                Running = running - standingDown, WithErrors = mods.Count(m => m.State == PluginState.RunningWithErrors), Skipped = skipped,
                NotStarted = mods.Count - running - skipped, OrderWarnings = orderWarnings, StandingDown = standingDown,
                KeelSeconds = keelMs / 1000.0, DoneElapsed = doneElapsed, SlowestSeconds = slowestSeconds, Current = current,
                CurrentFor = current != null ? now - currentSince : 0, CurrentIndex = startIndex, SinceDone = done ? now - doneAt : 0,
            };
            for (int i = Math.Max(0, mods.Count - lines); i < mods.Count; i++)
                s.Recent.Add(mods[i]);
            s.Step = step;
            for (int i = 0; i <= step; i++)
                s.StepSeconds[i] = (i < step ? reached[i + 1] : done ? doneAt : now) - reached[i];
            return s;
        }
    }

    public void SetOrderWarnings(int count) { lock (gate) orderWarnings = count; }

    /// <summary>How many of the started mods stand down now; they count as started, not as running.</summary>
    public void SetStandingDown(int count) { lock (gate) standingDown = count; }

    /// <summary>"1:05" for 65 seconds.</summary>
    public static string Clock(double seconds) => ((int)seconds / 60) + ":" + ((int)seconds % 60).ToString("00");

    // Keel's own steps, told by Keel: each takes the line Keel logs with it, which the window shows as the last event.

    public void KeelStarted(string version, string line) => Step("Mod loader (Keel) started", line, () =>
    {
        keelVersion = version;
        Reach(1);
    });

    public void ModListThere(string line) => Step("Waiting for the game's load screen", line);

    /// <summary>The game has its data. Mods that start early (StartEarly) run before this and stay in the step of the game's data.</summary>
    public void LoadScreenDone(string line) => Step("Looking for mods", line, () => Reach(StartingMods));

    public void FoldersOn(string line) => Step("Looking for mods", line);

    /// <summary>Keel looks for mod code in folder <paramref name="index"/> of <paramref name="count"/>; <paramref name="share"/> of it is done.</summary>
    public void Search(string mod, int index, int count, int files, double share) => Step("Looking for mod code in the mod folders",
        FormattableString.Invariant($"Folder {index} of {count}: {mod}  -  {files:N0} files checked"), () =>
    {
        searching = true;
        // Folders found on the way make a share smaller for a moment: the bar never runs back.
        searchShare = Math.Max(searchShare, (index - 1 + share) / count);
    });

    public void SearchDone(int count) => Step("Waiting for the game", count + " mod folders checked", () =>
    {
        searching = false;
        Reach(2);
    });

    public void Found(int plugins) => Step("Starting mods", "found " + plugins + " mods", () =>
    {
        if (startIndex == 0) total = plugins;
    });

    /// <summary>Right before a mod starts: its place among the mods to start and their number (the bar fills exactly).</summary>
    public void Starting(int index, int count, string name) => Step("Starting mods", "starting " + name, () =>
    {
        startIndex = index;
        total = count;
        handled = index - 1;
        current = name;
        currentSince = clock();
    });

    /// <summary><paramref name="id"/> tells apart plugins of the same name and version, <paramref name="name"/> is what the card shows.</summary>
    public void Result(string id, string name, PluginState state) => Step("Starting mods", name, () =>
    {
        double now = clock();
        double took = current != null ? now - currentSince : now - lastEvent;
        // After a reload a mod can have a second result in the same game: the new one counts.
        mods.RemoveAll(m => m.Id == id);
        mods.Add(new ModLine { Id = id, Name = name, State = state, TookSeconds = took });
        handled = startIndex > 0 ? startIndex : handled + 1;
        current = null;
        if (took > slowestSeconds)
        {
            slowestSeconds = took;
            slowestName = name;
        }
    });

    /// <summary>A mod the player switched off in this game: not started, or no longer counted as running.</summary>
    public void SwitchedOff(string id, string name) => Step(null, name + " is switched off", () =>
    {
        ModLine line = mods.FindLast(m => m.Id == id);
        if (line == null)
        {
            mods.Add(line = new ModLine { Id = id, Name = name });
            handled++;
        }
        line.State = PluginState.Skipped;
    });

    public void StartedIn(double ms) { lock (gate) keelMs = ms; }

    public void Done(string line) => Step("All mods started", line, () =>
    {
        Reach(StartingMods);
        done = true;
        current = null;
        doneAt = clock();
        doneElapsed = doneAt;
    });

    /// <summary>
    /// What the player has to answer before the game goes on, null when no question is open. The answer counts as a message: right after it
    /// the game has not been silent for as long as the question was open.
    /// </summary>
    public void Waiting(string question)
    {
        lock (gate)
        {
            double now = clock();
            if (waitingFor != null)
                answering += now - askedAt;
            if (waitingFor != null && question == null)
                Step(null, "your answer");
            waitingFor = question;
            askedAt = now;
        }
    }

    // Only ever forward.
    private void Reach(int next)
    {
        while (step < next)
            reached[++step] = clock();
    }

    // newPhase null: the phase stays.
    private void Step(string newPhase, string eventText, Action change = null)
    {
        lock (gate)
        {
            change?.Invoke();
            phase = newPhase ?? phase;
            lastEvent = clock();
            lastEventText = eventText;
        }
    }

    /// <summary>
    /// A log line of another program part: <paramref name="source"/> is the log source's name ("Unity Log", "AnchorChain Preloader" ...).
    /// The loading window hands every log line but Keel's own here.
    /// </summary>
    public void Feed(string source, string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        int nl = text.IndexOf('\n');
        string line = (nl > 0 ? text.Substring(0, nl) : text).Trim();
        if (IsAnchorChain(source ?? ""))
            Step(line.Contains("started") ? "Anchor Chain: searching the mod folders"
                 : line.StartsWith("Could not find", StringComparison.Ordinal) ? "Starting up" : null, line);
        else if (GameStep(line) is (string newPhase, string what))
            Step(newPhase, what);
    }

    private static bool IsAnchorChain(string source) =>
        source.IndexOf("AnchorChain", StringComparison.OrdinalIgnoreCase) >= 0 || source.IndexOf("Anchor Chain", StringComparison.OrdinalIgnoreCase) >= 0;

    // The game's own start-up, from its log.
    private static (string phase, string what)? GameStep(string line)
    {
        if (line.Contains("(C) Triassic Games")) return ("Game starting", "game engine is up");
        if (line.Contains("FileManager.CheckFileValidity")) return ("Checking game files", "checking game files");
        if (line.Contains("FileManager.OnStart")) return ("Reading the mod list", "reading the mod list");
        if (line.Contains("3D WebView")) return ("Starting the game's web view", "web view");
        return null;
    }
}
