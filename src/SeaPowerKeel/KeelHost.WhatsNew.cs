using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.UI;

namespace SeaPowerKeel;

// KeelHost's What's new card (the data side is in WhatsNew.cs).
internal sealed partial class KeelHost
{
    // ---- What's new (see WhatsNew.cs) ----

    private Dictionary<string, SeenMod> seenLast, seenNow;
    private volatile List<NewsItem> newsFound;      // new, updated and gone mods with their notes, from the worker thread
    private volatile bool newsLooked;
    private bool newsSaved;
    private List<NewsItem> news;                     // what the card and the report show
    private bool newsClosed, newsArmed;
    private float newsUntil;
    private long newsSceneTicks;
    private Rect newsRect, newsCloseRect;
    private GUIStyle newsClose;
    private GUIStyle newsTitle, newsName, newsLine, newsPoint, newsHeading, newsVersion, newsMore, newsSign, newsDot, newsFolded, newsFoot;
    private readonly Dictionary<NewsKind, GUIStyle> newsPills = new();

    /// <summary>Right after the scan, on a worker thread: what changed since the last start, and the authors' notes for it.</summary>
    private void StartWhatsNew(List<ModFolder> enabled)
    {
        string path = Path.Combine(Paths.BepInExRootPath, WhatsNew.FileName);
        // A mod the player switched off in this very start still counts as there: it is not gone now, nor new once it is on again, and
        // an update that broke the last start is still named.
        List<ModFolder> known = enabled.Concat(justSwitchedOff).ToList();
        HashSet<string> parked = ParkedMods(known);
        List<PluginEntry> plugins = Keel.Plugins.ToList();
        string workshopRoot = ModFolders.WorkshopRoot;
        bool fetch = workshopNotes.Value;
        string ownPath = OwnPath;
        System.Threading.ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                seenLast = WhatsNew.Read(path);
                seenNow = WhatsNew.Look(known, plugins, workshopRoot, ownPath, Keel.Guid, Keel.Version);
                WhatsNew.KeepParked(seenLast, seenNow, parked);
                List<NewsItem> found = WhatsNew.Compare(seenLast, seenNow, known);
                WhatsNew.AddNotes(found, fetch ? id => WhatsNew.FetchWorkshopPage(id, 6000) : null);
                newsFound = found;
                foreach (NewsItem n in found.Where(n => n.Kind is NewsKind.Updated or NewsKind.New))
                    log.LogInfo($"What's new: {n.Name}: {n.Lines.Count} line(s) from {(n.Source.Length > 0 ? n.Source : "nowhere")}" +
                                (n.SteamId != 0 ? $" (Workshop {n.SteamId}, Steam time {n.PrevUpdated} -> {n.Updated})" : ""));
                List<string> errors = WhatsNew.FetchErrors.ToList();
                if (errors.Count == 1)
                    log.LogWarning($"What's new could not read a Workshop changelog page: {errors[0]}");
                else if (errors.Count > 1)
                    log.LogWarning($"What's new could not read {errors.Count} Workshop changelog pages (CHANGELOG used instead), first: {errors[errors.Count - 1]}");
            }
            catch (Exception ex)
            {
                newsFound = new List<NewsItem>();
                log.LogWarning($"What's new: {ex.Message}");
            }
            newsLooked = true;
        });
    }

    /// <summary>Once the mods are started and the notes are in: the card's list, the report, and this start remembered for the next.</summary>
    private void FinishWhatsNew()
    {
        if (newsSaved || !done || !newsLooked)
            return;
        newsSaved = true;
        if (seenNow == null)
            return;
        news = WhatsNew.Problems(seenLast, Keel.Plugins).Concat(newsFound ?? new List<NewsItem>()).ToList();
        try
        {
            WhatsNew.MarkOk(seenNow, Keel.Plugins);
            WhatsNew.Write(Path.Combine(Paths.BepInExRootPath, WhatsNew.FileName), seenNow);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Cannot remember this start's mods for What's new: {ex.Message}");
        }
        if (news.Count == 0)
            return;
        log.LogInfo($"What's new since the last start ({news.Count}):{Environment.NewLine}{WhatsNew.Text(news).TrimEnd()}");
        WriteReport();
    }

    private bool NewsVisible
    {
        get
        {
            if (news is not { Count: > 0 } || newsClosed || !GameState.StartupDone() || !GameState.MenuUp())
                return false;
            if (!newsArmed)
            {
                newsArmed = true;
                newsSceneTicks = Loading.LoadingWindow.SceneLoadedTicks;
                newsUntil = whatsNewSeconds.Value > 0 ? Time.realtimeSinceStartup + whatsNewSeconds.Value : float.MaxValue;
            }
            // It belongs to the main menu: gone for good once a mission or another scene loads, or its time is up.
            if (Loading.LoadingWindow.MissionRunning || Loading.LoadingWindow.SceneLoadedTicks != newsSceneTicks || Time.realtimeSinceStartup > newsUntil)
            {
                newsClosed = true;
                return false;
            }
            return !Loading.LoadingWindow.OnMenuSubPage;
        }
    }

    private void EnsureNewsStyles()
    {
        if (newsTitle != null)
            return;
        EnsureStyles();
        newsTitle = Text(13, KeelPalette.Muted);
        newsName = Text(14, KeelPalette.Text, below: 1);
        newsLine = Text(12, KeelPalette.Muted, below: 1);
        newsPoint = Text(13, KeelPalette.Text, below: 4);
        newsFolded = Text(12, KeelPalette.Muted);
        newsFolded.alignment = TextAnchor.MiddleLeft;
        newsDot = Text(12, KeelPalette.Muted);
        newsDot.alignment = TextAnchor.MiddleCenter;
        newsHeading = Text(12, KeelPalette.Text, FontStyle.Bold, below: 3);
        newsHeading.margin.top = 6;
        newsVersion = Text(12, KeelPalette.Blue, FontStyle.Bold, below: 2);
        newsVersion.margin.top = 10;
        newsMore = new GUIStyle(buttonStyle) { fontSize = 11, margin = new RectOffset(8, 0, 0, 0) };
        newsSign = new GUIStyle(buttonStyle) { fontSize = 12, margin = new RectOffset(0, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0) };
        newsFoot = Text(11, KeelPalette.Muted);
        newsFoot.margin = new RectOffset(0, 0, 6, 0);
        newsClose = new GUIStyle(buttonStyle) { padding = new RectOffset() };
        foreach ((NewsKind kind, uint color) in new[]
        {
            (NewsKind.Problem, KeelPalette.Red), (NewsKind.Updated, KeelPalette.Blue),
            (NewsKind.New, KeelPalette.Green), (NewsKind.Gone, KeelPalette.Muted),
        })
            newsPills[kind] = StatusText(color);
    }

    // His layout 2026-11-12: the card is a glance (one line per mod), the report window shows each mod's first points and a click on
    // a mod opens all its notes there. His pick 2026-12-25: a point is its short title, "+" opens its details, notes for mod authors stay folded.
    private const int NewsMods = 2, ReportNewsPoints = 3;
    private const int NewsTagWidth = 74, NewsIndent = 14, NewsSignWidth = 16, PointGap = 3;
    private const float SecondArrival = 0.15f;
    private readonly HashSet<object> newsOpen = new();                        // mods, points and author sections opened in the report
    private object newsToggled;                                               // the last one opened or closed
    private int newsToggledFrame = -10;                                       // and the frame it happened in
    private Rect newsScrollRect;                                              // the scroll view, in the window

    // A click at a GUI position: the X closes the card, anywhere else on it opens the report window at its What's new list
    // (every changed mod, old -> new version, all of the author's lines). The card stays until its X is clicked. A click reaches
    // Keel through IMGUI and through the device check alike: it counts once.
    private bool NewsClick(Vector2 gui, int button = 0)
    {
        if (!NewsVisible || !newsRect.Contains(gui) || button != 0)
            return false;
        if (!FreshClick())
            return true;
        if (newsCloseRect.Contains(gui))      // the × closes it
        {
            newsClosed = true;
            return true;
        }
        scroll = Vector2.zero;          // What's new is the first section of the list
        SetReportOpen(true);
        return true;
    }

    /// <summary>One mod in the report window's What's new list: its first points, all of them once opened.</summary>
    private void NewsRow(NewsItem n)
    {
        EnsureNewsStyles();
        bool open = newsOpen.Contains(n);
        List<NotePoint> first = n.PlayerPoints.Take(ReportNewsPoints).ToList();
        int hidden = n.PlayerPoints.Count() - first.Count;
        bool more = n.Source.Length > 0 && (hidden > 0 || n.Sections.Any(s => s.ForAuthors || s.Version.Length > 0));
        GUILayout.BeginVertical(rowStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label(n.Tag, newsPills[n.Kind], GUILayout.Width(NewsTagWidth), GUILayout.Height(18));
        GUILayout.Label(n.VersionText.Length > 0 ? $"{n.Name}  <color=#{KeelPalette.Muted:X6}>{n.VersionText}</color>" : n.Name, newsName);
        if (more)
            GUILayout.Label(open ? "Show less" : hidden > 0 ? $"Show all  (+{hidden})" : "Show all", newsMore, GUILayout.Width(110), GUILayout.Height(20));
        GUILayout.EndHorizontal();
        if (more)
            OpensOnClick(n);
        // Keel's own words (a problem's reason, "Same version number ..."): never cut, nothing to open.
        if (n.Source.Length == 0)
            foreach (NoteLine line in n.Lines)
                Indented("", line.Text, newsLine);
        else if (more && open)
            n.Sections.ForEach(SectionRows);
        else
            first.ForEach(PointRow);
        GUILayout.EndVertical();
        GUILayout.Space(6);
    }

    private void SectionRows(NoteSection section)
    {
        if (section.Version.Length > 0)
            Indented("", section.Version, newsVersion);
        if (section.ForAuthors)
        {
            bool open = newsOpen.Contains(section);
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Space(NewsTagWidth);
            GUILayout.Label($"{section.Heading}  ({section.Points.Count})", newsFolded, GUILayout.Height(20));
            GUILayout.Label(open ? "Hide" : "Show", newsMore, GUILayout.Width(110), GUILayout.Height(20));
            GUILayout.EndHorizontal();
            OpensOnClick(section);
            if (!open)
                return;
        }
        else if (section.Heading.Length > 0)
        {
            Indented("", section.Heading, newsHeading);
        }
        section.Points.ForEach(PointRow);
    }

    private void PointRow(NotePoint point)
    {
        bool open = newsOpen.Contains(point);
        GUILayout.BeginHorizontal();
        GUILayout.Space(NewsTagWidth);
        if (point.HasMore)
            GUILayout.Label(open ? "-" : "+", newsSign, GUILayout.Width(NewsSignWidth), GUILayout.Height(NewsSignWidth));
        else
            GUILayout.Label("•", newsDot, GUILayout.Width(NewsSignWidth), GUILayout.Height(NewsSignWidth));
        GUILayout.Space(6);
        GUILayout.Label(open ? point.OpenTitle : point.Title, newsPoint);
        GUILayout.EndHorizontal();
        if (point.HasMore)
            OpensOnClick(point);
        GUILayout.Space(PointGap);
        if (!open)
            return;
        if (point.Rest.Length > 0)
            Indented("", point.Rest, newsLine, NewsSignWidth + 6);
        foreach (NoteLine line in point.Details)
            Indented("-", line.Text, newsLine, NewsSignWidth + 6 + (line.Level - 1) * NewsIndent);
        GUILayout.Space(4);
    }

    private static void Indented(string mark, string text, GUIStyle style, int indent = 0)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(NewsTagWidth + indent);
        if (mark.Length > 0)
            GUILayout.Label(mark, style, GUILayout.Width(NewsIndent));
        GUILayout.Label(text, style);
        GUILayout.EndHorizontal();
    }

    // The row just drawn opens and closes what it stands for, on its button and anywhere else on it.
    private void OpensOnClick(object what)
    {
        Rect row = GUILayoutUtility.GetLastRect();
        TrackRowButton(row, () => ToggleNews(what));
        // The mouse is in the list's own coordinates: a row scrolled out of sight can lie under the window's bottom buttons.
        Vector2 mouse = Event.current.mousePosition;
        bool inView = mouse.y >= scroll.y && mouse.y <= scroll.y + newsScrollRect.height;
        if (Event.current.type == EventType.MouseDown && inView && row.Contains(mouse))
        {
            ToggleNews(what);
            Event.current.Use();
        }
    }

    // One click arrives twice (FreshClick), but two rows opened quickly one after the other are two clicks. The second arrival can
    // hit another row, because the list has moved; on a slow PC the next frame comes later than SecondArrival.
    private void ToggleNews(object what)
    {
        bool sameClick = Time.frameCount - newsToggledFrame <= 1 || Time.realtimeSinceStartup - lastButton < SecondArrival;
        if (what == newsToggled ? !FreshClick() : sameClick)
            return;
        newsToggled = what;
        newsToggledFrame = Time.frameCount;
        lastButton = Time.realtimeSinceStartup;
        if (!newsOpen.Remove(what))
            newsOpen.Add(what);
    }

    private bool HeldOffered => crash is { HeldActive: true };

    private volatile List<string> packProblems;
    private float lastButton = -10f;
    private bool restarting;

    // A click arrives through IMGUI and through the device check alike: it counts once. A button that starts a program
    // (KeelWatcher's windows) waits longer, so an impatient second click does not open a second window.
    private const float ClickSeconds = 0.7f, ProgramClickSeconds = 3f;

    private bool FreshClick() => Cooled(ref lastButton, ClickSeconds);

    private static bool Cooled(ref float at, float seconds)
    {
        if (Time.realtimeSinceStartup - at < seconds)
            return false;
        at = Time.realtimeSinceStartup;
        return true;
    }
}
