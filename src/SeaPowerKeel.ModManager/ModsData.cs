using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

/// <summary>How a line about a mod is coloured.</summary>
internal enum Tone { Good, Warning, Problem }

internal enum ModFilter { All, On, Off, Problems, Updated }

/// <summary>
/// The mods behind Keel's page: the game's list with what the folders and Steam say about each, loaded in the background and kept until
/// the game closes. <see cref="Stale"/> asks the page to draw again.
/// </summary>
internal sealed class ModsData
{
    private const int UpdatedDays = 7;

    private static readonly Dictionary<string, FolderFacts> facts = new();
    private static readonly Dictionary<ulong, WorkshopItem> steam = new();
    private static readonly HashSet<string> asked = new();
    private static readonly Lane disk = new(), net = new();

    private readonly IModsGame game;
    private readonly HashSet<ulong> alsoNamed = new();       // mods of the saved profiles that are not installed
    private string comparedFor;

    public List<ModEntry> Mods { get; private set; } = new();
    public List<Issue> Issues { get; private set; } = new();
    public List<SameFiles> Same { get; private set; } = new();
    /// <summary>Why nothing came from Steam, or null.</summary>
    public string SteamProblem { get; private set; }
    /// <summary>Something arrived since the page was drawn.</summary>
    public bool Stale;

    public ModsData(IModsGame game)
    {
        this.game = game;
        foreach (string profile in game.Profiles)
            alsoNamed.UnionWith(game.ProfileMods(profile).Where(m => m.On).Select(m => m.Id));
    }

    /// <summary>What loading this profile would change in the list as it is now.</summary>
    public ProfileChange Change(string profile) => ProfileChange.Of(game.ProfileMods(profile), Mods);

    /// <summary>A mod that is not installed: its Workshop title when Steam told it.</summary>
    public static string NameOf((string Dir, ulong Id) mod) => Known(mod.Id)?.Title is { Length: > 0 } title ? title : mod.Id != 0 ? $"Workshop item {mod.Id}" : mod.Dir;

    public void Refresh()
    {
        Mods = game.Read();
        foreach (ModEntry mod in Mods)
        {
            if (facts.TryGetValue(mod.Folder, out FolderFacts known))
                mod.Facts = known;
            else if (asked.Add(mod.Folder))
                disk.Run(() => FolderFacts.Read(mod.Folder), f => { facts[mod.Folder] = f; Stale = true; }, ex => Failed($"the folder of {mod.Name}", ex));
            mod.Steam = Known(mod.SteamId);
            foreach (Need need in mod.Needs.Where(n => n.Name.Length == 0))
                need.Name = Known(need.WorkshopId)?.Title ?? "";
        }
        // The same mod can be named twice, by its Workshop item and by its plugin.
        foreach (ModEntry mod in Mods)
        {
            var found = new HashSet<ModEntry>();
            mod.Needs.RemoveAll(n => ModOrder.Find(Mods, n, mod) is { } other && !found.Add(other));
        }
        Issues = ModOrder.Issues(Mods);
        AskSteam();
        CompareFiles();
    }

    public IEnumerable<ModEntry> Shown(ModFilter filter, string search) => Mods.Where(m => Fits(m, filter) && Matches(m, search));

    // Every word typed has to be somewhere in it.
    private static bool Matches(ModEntry mod, string search)
    {
        string all = $"{mod.Name}\n{mod.Description}\n{mod.SteamId}\n{mod.Steam?.Title}";
        return (search ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => all.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    public bool Fits(ModEntry mod, ModFilter filter) => filter switch
    {
        ModFilter.On => mod.On,
        ModFilter.Off => !mod.On,
        ModFilter.Problems => IsProblem(mod),
        ModFilter.Updated => WasUpdated(mod),
        _ => true,
    };

    /// <summary>Changed on the Workshop in the last days.</summary>
    public static bool WasUpdated(ModEntry mod) => mod.Steam != null && mod.Steam.Updated > DateTime.Now.AddDays(-UpdatedDays);

    public bool IsProblem(ModEntry mod) => State(mod).tone == Tone.Problem;

    /// <summary>What the list says about a mod, the most important thing first.</summary>
    public (Tone? tone, string text) State(ModEntry mod)
    {
        bool runs = mod.Code.Any(c => c.IsRunning);
        if (!mod.On)
            return (null, runs ? "Off after Accept" : "Off");
        Issue issue = FirstIssue(mod);
        if (issue != null && issue.Kind != IssueKind.Order)
            return issue.CanGet && ModManagerPart.Host.Workshop.Download(issue.Need.WorkshopId) is { } get ? OnItsWay(issue, get) : (Tone.Problem, issue.Text);
        if (mod.Code.FirstOrDefault(c => c.IsProblem) is { } code)
            return code.Status == PluginStatus.NotStarted && WaitsForNewMod(mod) ? (Tone.Warning, "Starts after Accept") : (Tone.Problem, code.Status switch
            {
                PluginStatus.RunningWithErrors => "Runs with errors",
                PluginStatus.Failed => "Failed to start",
                _ => "Not started",
            });
        if (issue != null)
            return (Tone.Warning, issue.Text);
        if (runs)
            return (Tone.Good, "Running");
        if (mod.Code.Count == 0 && mod.Facts?.Dlls.Count > 0)
            return (Tone.Warning, "Starts after Accept");
        return mod.OtherGameVersion ? (Tone.Warning, "On, made for another game version") : (Tone.Good, "On");
    }

    // It did not start because of a mod that is in the list and on by now, but not in the game yet.
    private bool WaitsForNewMod(ModEntry mod) => mod.Needs.Exists(n => ModOrder.Find(Mods, n, mod) is { On: true } other && other.Code.Count == 0 && other.Facts?.Dlls.Count > 0);

    /// <summary>What its row says and offers: a mod that is not there comes before one that is only off or in the wrong place.</summary>
    public Issue FirstIssue(ModEntry mod) => Issues.Where(i => i.Mod == mod).OrderByDescending(i => i.CanGet).ThenBy(i => i.Kind == IssueKind.Order).FirstOrDefault();

    private static (Tone?, string) OnItsWay(Issue issue, IWorkshopDownload get) =>
        get.Problem != null ? (Tone.Problem, $"{issue.Name}: {get.Problem}")
        : get.Running ? (Tone.Warning, $"Getting {issue.Name}: {get.Text}")
        : (Tone.Warning, $"{issue.Name} is here: Accept, then Restart");

    /// <summary>The change notes of a mod: its Workshop page's, else its CHANGELOG's.</summary>
    public static List<ChangeNote> Notes(ModEntry mod) => mod.Steam?.Notes is { Count: > 0 } notes ? notes : mod.Facts?.Notes ?? new List<ChangeNote>();

    /// <summary>Asks Steam for the change notes and the page's pictures, once per mod.</summary>
    public void LoadPage(ModEntry mod)
    {
        if (!game.SteamInfo || mod.Steam is not { } item || !asked.Add("page " + item.Id))
            return;
        net.Run(() => ModManagerPart.Host.Workshop.Updates(item.Id), updates =>
        {
            item.Notes = ChangeNote.FromSteam(updates);
            Stale = true;
        }, ex =>
        {
            // Else the page says "Loading from Steam" for good.
            item.Notes = new List<ChangeNote>();
            Stale = true;
            Failed($"the change notes of {mod.Name}", ex);
        });
        net.Run(() => WorkshopItem.ScreenshotsOn(ReadPage(item.Id)), pictures =>
        {
            item.Screenshots = pictures;
            Stale = true;
        }, ex => Failed($"the Workshop page of {mod.Name}", ex));
    }

    private static string ReadPage(ulong id)
    {
        IWorkshop workshop = ModManagerPart.Host.Workshop;
        return Encoding.UTF8.GetString(workshop.Read(workshop.PageUrl(id), null));
    }

    private static WorkshopItem Known(ulong id) => steam.TryGetValue(id, out WorkshopItem item) ? item : null;

    private void AskSteam()
    {
        if (!game.SteamInfo || SteamProblem != null)
            return;
        List<ulong> ids = Mods.Select(m => m.SteamId).Concat(Mods.SelectMany(m => m.Needs).Select(n => n.WorkshopId)).Concat(alsoNamed)
            .Where(id => id != 0 && asked.Add("item " + id)).ToList();
        if (ids.Count == 0)
            return;
        net.Run(() => WorkshopItem.Fetch(ids), items =>
        {
            foreach (WorkshopItem item in items)
                steam[item.Id] = item;
            Stale = true;
        }, ex =>
        {
            // Asked again when the menu is opened again (SteamProblem), not now: each answer draws the page.
            asked.ExceptWith(ids.Select(id => "item " + id));
            SteamProblem = "Steam did not answer: pictures and texts come from the mods' folders.";
            Stale = true;
            Failed("the mods' Workshop details", ex);
        });
    }

    // Only once every folder was read, and again when the list changes.
    private void CompareFiles()
    {
        if (Mods.Any(m => m.On && m.Facts == null))
            return;
        var key = new StringBuilder();
        foreach (ModEntry mod in Mods.Where(m => m.On))
            key.Append(mod.Folder).Append('\n');
        if (comparedFor == key.ToString())
        {
            // The entries are new objects after each reading of the game's list.
            foreach (SameFiles pair in Same)
            {
                pair.Upper = Mods.FirstOrDefault(m => m.Folder == pair.Upper.Folder) ?? pair.Upper;
                pair.Lower = Mods.FirstOrDefault(m => m.Folder == pair.Lower.Folder) ?? pair.Lower;
            }
            return;
        }
        comparedFor = key.ToString();
        List<ModEntry> mods = Mods;
        string asking = comparedFor;
        disk.Run(() => SameFiles.Among(mods), pairs =>
        {
            if (asking != comparedFor)
                return;
            Same = pairs;
            Stale = true;
        }, ex => Failed("the files mods share", ex));
    }

    private static void Failed(string what, Exception ex) => ModManagerPart.Host.Log.Info($"Mods menu: could not read {what}: {ex.GetType().Name}: {ex.Message}");
}
