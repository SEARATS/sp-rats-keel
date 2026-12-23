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
    private GUIStyle newsTitle, newsName, newsLine, newsFoot;
    private readonly Dictionary<NewsKind, GUIStyle> newsPills = new();

    /// <summary>Right after the scan, on a worker thread: what changed since the last start, and the authors' notes for it.</summary>
    private void StartWhatsNew(List<ModFolder> enabled)
    {
        string path = Path.Combine(Paths.BepInExRootPath, WhatsNew.FileName);
        // A mod the player switched off in this very start still counts as there: it is not gone now, nor new once it is on again, and
        // an update that broke the last start is still named.
        List<ModFolder> known = enabled.Concat(justSwitchedOff).ToList();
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

    // His layout 2026-11-12: the card is a glance (one line per mod), the report window shows two lines per mod and a click on a
    // mod opens all its notes there.
    private const int NewsMods = 2, ReportNewsLines = 2;
    private readonly HashSet<NewsItem> newsOpen = new();                      // mods opened in the report window
    private readonly Dictionary<NewsItem, Rect> newsRowRects = new();         // their rows, in the scroll view's content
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

    /// <summary>One mod in the report window's What's new list: two lines of its notes, all of them once clicked open.</summary>
    private void NewsRow(NewsItem n)
    {
        const int cut = 160;
        bool open = newsOpen.Contains(n);
        int maxLines = open ? int.MaxValue : ReportNewsLines;
        // Clickable when anything is hidden: more lines than shown, or a shown line cut short.
        bool more = n.Lines.Count > ReportNewsLines || n.Lines.Take(ReportNewsLines).Any(l => l.Length > cut);
        EnsureNewsStyles();
        GUILayout.BeginHorizontal(rowStyle);
        GUILayout.Label(n.Tag, newsPills[n.Kind], GUILayout.Width(74), GUILayout.Height(18));
        GUILayout.BeginVertical();
        GUILayout.Label(n.VersionText.Length > 0 ? $"{n.Name}  <color=#{KeelPalette.Muted:X6}>{n.VersionText}</color>" : n.Name, newsName);
        foreach (string line in n.Lines.Take(maxLines))
            GUILayout.Label(maxLines < int.MaxValue && line.Length > cut ? line.Substring(0, cut - 3) + "…" : line, newsLine);
        if (n.Lines.Count > maxLines)
            Hint($"… {n.Lines.Count - maxLines} more line(s): click to read all");
        if (open && more)
            Hint("click to close");
        else if (more && n.Lines.Count <= ReportNewsLines)
            Hint("click to read all");
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        if (more)
            NewsRowClick(n);
        GUILayout.Space(6);
    }

    private void Hint(string text) => GUILayout.Label($"<color=#{KeelPalette.Faint:X6}>{text}</color>", newsLine);

    private void NewsRowClick(NewsItem n)
    {
        Rect r = GUILayoutUtility.GetLastRect();
        if (Event.current.type == EventType.Repaint)
            newsRowRects[n] = r;
        else if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
        {
            ToggleNews(n);
            Event.current.Use();
        }
    }

    private void ToggleNews(NewsItem n)
    {
        if (!FreshClick())
            return;
        if (!newsOpen.Remove(n))
            newsOpen.Add(n);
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
