using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.UI;

namespace SeaPowerKeel;

// KeelHost's report window: styles and drawing.
internal sealed partial class KeelHost
{
    // ---- the look of the report ----

    private bool windowCentered;
    private GUIStyle windowStyle, headStyle, metaStyle, statsStyle, lineStyle, alertStyle, noteStyle, groupStyle, rowStyle, nameStyle, sourceStyle, bodyStyle, warnStyle, buttonStyle;
    private readonly Dictionary<PluginState, GUIStyle> statusStyles = new();
    private Texture2D shade, track, thumb, headerBack;

    private static UnityEngine.Color Rgb(uint value, float alpha = 1f) =>
        new((value >> 16) / 255f, (value >> 8 & 255) / 255f, (value & 255) / 255f, alpha);

    private static Texture2D Solid(uint color, float alpha = 1f)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, Rgb(color, alpha));
        t.Apply();
        return t;
    }

    private static void Paint(GUIStyle style, Texture2D background, UnityEngine.Color text)
    {
        foreach (GUIStyleState state in new[] { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused })
        {
            state.background = background;
            state.textColor = text;
        }
    }

    private static GUIStyle Text(int size, uint color, FontStyle font = FontStyle.Normal, int below = 0)
    {
        var style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = font, wordWrap = true, richText = true, margin = new RectOffset(0, 0, 0, below), padding = new RectOffset(0, 0, 0, 0) };
        Paint(style, null, Rgb(color));
        return style;
    }

    private static GUIStyle StatusText(uint color)
    {
        var style = Text(11, color);
        style.wordWrap = false;
        style.alignment = TextAnchor.MiddleLeft;
        return style;
    }

    private void EnsureStyles()
    {
        if (windowStyle != null)
            return;
        shade = Solid(0, 0.35f);
        track = Solid(KeelPalette.Header);
        thumb = Solid(KeelPalette.Hover);
        headerBack = track;
        windowStyle = new GUIStyle(GUI.skin.window) { padding = new RectOffset(14, 14, 42, 12), border = new RectOffset(0, 0, 0, 0), contentOffset = Vector2.zero };
        Paint(windowStyle, Solid(KeelPalette.Panel), UnityEngine.Color.white);
        headStyle = Text(14, KeelPalette.Muted);
        headStyle.alignment = TextAnchor.MiddleLeft;
        metaStyle = Text(12, KeelPalette.Muted);
        metaStyle.alignment = TextAnchor.MiddleRight;
        metaStyle.wordWrap = false;
        statsStyle = Text(14, KeelPalette.Text, below: 8);
        lineStyle = new GUIStyle { margin = new RectOffset(0, 0, 0, 8) };
        lineStyle.normal.background = Solid(KeelPalette.Divider);
        alertStyle = Text(13, KeelPalette.Amber, below: 8);
        alertStyle.padding = new RectOffset(12, 12, 9, 9);
        alertStyle.normal.background = Solid(KeelPalette.Header);
        noteStyle = Text(12, KeelPalette.Muted, below: 6);
        groupStyle = Text(12, KeelPalette.Muted, below: 3);
        groupStyle.padding = new RectOffset(8, 8, 4, 4);
        groupStyle.normal.background = headerBack;
        rowStyle = new GUIStyle { padding = new RectOffset(8, 8, 6, 6), margin = new RectOffset(0, 0, 0, 2) };
        rowStyle.normal.background = Solid(KeelPalette.Row);
        cardStyle = new GUIStyle { padding = new RectOffset(12, 10, 10, 10), margin = new RectOffset(0, 0, 0, 0) };
        cardStyle.normal.background = Solid(KeelPalette.Card);
        nameStyle = Text(14, KeelPalette.Text, below: 1);
        sourceStyle = Text(11, KeelPalette.Muted);
        sourceStyle.richText = false;
        fileStyle = new GUIStyle(sourceStyle) { alignment = TextAnchor.UpperRight };
        compactRowStyle = new GUIStyle(rowStyle) { padding = new RectOffset(RowInset, RowInset, 2, 2), margin = new RectOffset(0, 0, 0, 1) };
        bodyStyle = Text(12, KeelPalette.Red);
        bodyStyle.margin = new RectOffset(0, 0, 5, 0);
        warnStyle = Text(12, KeelPalette.Amber);
        warnStyle.margin = new RectOffset(0, 0, 5, 0);
        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleCenter, border = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 8, 0, 0), padding = new RectOffset(8, 8, 0, 0) };
        Paint(buttonStyle, Solid(KeelPalette.Control), Rgb(KeelPalette.Text));
        buttonStyle.hover.background = buttonStyle.onHover.background = Solid(KeelPalette.Hover);
        buttonStyle.active.background = buttonStyle.onActive.background = Solid(KeelPalette.Pressed);
        foreach ((PluginState state, uint color) in new[]
        {
            (PluginState.Running, KeelPalette.Green), (PluginState.RunningWithErrors, KeelPalette.Amber),
            (PluginState.Failed, KeelPalette.Red), (PluginState.NotStarted, KeelPalette.Red),
            (PluginState.Skipped, KeelPalette.Muted), (PluginState.LeftToAnchorChain, KeelPalette.Blue),
            (PluginState.StandingDown, KeelPalette.Amber), (PluginState.Pending, KeelPalette.Muted),
        })
            statusStyles[state] = StatusText(color);
    }

    private static string Coloured(List<(string text, Tone tone)> parts) => string.Join("   ·   ", parts.Select(part =>
    {
        uint color = part.tone switch
        {
            Tone.Problem => KeelPalette.Red,
            Tone.Warning => KeelPalette.Amber,
            Tone.OtherLoader => KeelPalette.Blue,
            _ => KeelPalette.Green,
        };
        return $"<color=#{color:X6}>{part.text}</color>";
    }));

    private readonly Dictionary<string, bool> expandedPacks = new(StringComparer.OrdinalIgnoreCase);
    private GUIStyle compactRowStyle, fileStyle, cardStyle;
    private const int RowInset = 8;
    private float VersionWidth => Mathf.Min(64, window.width * 0.09f);
    private float StatusWidth => Mathf.Min(112, window.width * 0.13f);
    private float NameWidth => window.width * 0.30f;
    private float SourceWidth => Mathf.Min(132, window.width * 0.19f);

    private void DrawPack(IGrouping<string, PluginEntry> pack)
    {
        PluginEntry plugin = pack.First();
        ModFolder folder = plugin.Folder;
        string title = !string.IsNullOrWhiteSpace(folder?.Title) ? folder.Title : folder?.Name ?? plugin.Display;
        int problems = pack.Count(Report.IsProblem);
        int dlls = pack.Select(p => p.Dll).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        string source = folder?.SteamId > 0 ? $"Workshop {folder.SteamId}" : "Local";
        if (dlls == 1)
        {
            bool singlePlugin = pack.Count() == 1;
            foreach (PluginEntry entry in pack)
                Row(entry, singlePlugin ? title : entry.Display, entry == plugin ? source : "", entry == plugin,
                    singlePlugin ? entry.Display : title);
            return;
        }
        bool open = expandedPacks.TryGetValue(pack.Key, out bool selected) ? selected : problems + Report.CountStandingDown(pack) > 0;
        string total = $"{dlls} {(dlls == 1 ? "DLL" : "DLLs")}" + (problems > 0 ? $"  ·  {problems} {(problems == 1 ? "issue" : "issues")}" : "");
        float nameOffset = RowInset + VersionWidth + StatusWidth;
        float titleHeight = nameStyle.CalcHeight(new GUIContent(title), NameWidth);
        float sourceHeight = sourceStyle.CalcHeight(new GUIContent(source), SourceWidth);
        Rect header = GUILayoutUtility.GetRect(0, Mathf.Max(30, 10 + Mathf.Max(titleHeight, sourceHeight)), GUILayout.ExpandWidth(true));
        Action select = () => expandedPacks[pack.Key] = !open;
        bool clicked = GUI.Button(header, GUIContent.none, buttonStyle);
        TrackRowButton(header, select);
        GUI.Label(new Rect(header.x + RowInset, header.y + 6, VersionWidth, 20), open ? "▾" : "▸", sourceStyle);
        GUIStyle countStyle = problems > 0 ? warnStyle : sourceStyle;
        float sourceX = header.x + nameOffset + NameWidth;
        float countWidth = Mathf.Min(countStyle.CalcSize(new GUIContent(total)).x + 2,
            Mathf.Max(1, header.xMax - RowInset - sourceX - SourceWidth));
        GUI.Label(new Rect(header.x + nameOffset, header.y + 4, NameWidth, header.height - 4), title, nameStyle);
        GUI.Label(new Rect(sourceX, header.y + 6, SourceWidth, header.height - 6), source, sourceStyle);
        GUI.Label(new Rect(header.xMax - RowInset - countWidth, header.y + 6, countWidth, header.height - 6), total, countStyle);
        if (clicked)
            select();
        if (!open)
            return;

        GUILayout.BeginHorizontal();
        GUILayout.Space(RowInset);
        GUILayout.Label("VERSION", sourceStyle, GUILayout.Width(VersionWidth));
        GUILayout.Label("STATUS", sourceStyle, GUILayout.Width(StatusWidth));
        GUILayout.Label("PLUGIN", sourceStyle, GUILayout.Width(NameWidth));
        GUILayout.Label("DLL", fileStyle, GUILayout.ExpandWidth(true));
        GUILayout.Space(RowInset);
        GUILayout.EndHorizontal();
        foreach (PluginEntry p in pack)
            Row(p, p.Display);
    }

    /// <summary>Opens a required item's Workshop page in the Steam client.</summary>
    private void OpenItem(RequiredItem item)
    {
        try
        {
            Application.OpenURL(item.PageUrl);
            log.LogInfo($"Get it: opened the Workshop page of {item.Name} ({item.WorkshopId}).");
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not open the Workshop page of {item.Name}: {ex.Message}");
        }
    }

    private void Row(PluginEntry p, string label, string source = null, bool showDll = true, string tooltip = null)
    {
        GUILayout.BeginHorizontal(source == null ? rowStyle : compactRowStyle);
        GUILayout.Label(p.Version.ToString(), sourceStyle, GUILayout.Width(VersionWidth));
        GUILayout.Label(ReportFormat.Tag(p.State), statusStyles[p.State], GUILayout.Width(StatusWidth), GUILayout.Height(18));
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
        GUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent(label, tooltip), nameStyle, GUILayout.Width(NameWidth));
        if (source != null)
            GUILayout.Label(source, sourceStyle, GUILayout.Width(SourceWidth));
        if (showDll)
            GUILayout.Label(Path.GetFileName(p.Dll), fileStyle, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        // The whole checksum on its own line (a cut one in the DLL column made no sense, his word 2026-12-01): it is the number the
        // release's file list shows, so a player can see the file is the published one.
        if (showDll && p.Sha256.Length > 0)
            GUILayout.Label($"SHA-256 {p.Sha256}  ·  as in the release's file list", sourceStyle);
        if (!string.IsNullOrEmpty(p.Reason))
            GUILayout.Label(p.Reason, p.State == PluginState.StandingDown ? warnStyle : bodyStyle);
        if (p.PreparedBy != null)
            GUILayout.Label($"Changed by {p.PreparedBy}{(p.PreparedAudit != null ? ": " + p.PreparedAudit : "")}; image SHA-256 {FileHash.Short(p.PreparedSha256)}", bodyStyle);
        foreach (string w in p.Warnings)
            GUILayout.Label(w, warnStyle);
        if (p.LoadOrderWarning != null)
        {
            GUILayout.Label(p.LoadOrderWarning, warnStyle);
            if (CanSortMods)
                RowButton("Sort ...", 90, SortMods);
        }
        if (p.MissingItem != null && Report.IsProblem(p))
            RowButton("Get it", 90, () => GetItem(p.MissingItem));
        if (p.LaterErrors > 0)
            GUILayout.Label($"{p.LaterErrors} error(s) since it started; first: {p.FirstLaterError}", warnStyle);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }

    // Only on the main menu, where the game has its Mods menu, and a part that sorts: the game's own Sort does not know what the mods' code declares.
    private bool CanSortMods
    {
        get
        {
            if (Loading.LoadingWindow.MissionRunning || Loading.LoadingWindow.OnMenuSubPage || Parts.KeelParts.Sort is not { } sort)
                return false;
            try
            {
                return sort.ready();
            }
            catch (Exception ex)
            {
                Parts.KeelParts.Sort = null;
                log.LogWarning($"A part's Sort check failed: {ex.Message}");
                return false;
            }
        }
    }

    private void SortMods()
    {
        try
        {
            SetReportOpen(false);
            Parts.KeelParts.Sort?.open();
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not open the Mods menu: {Checks.Reflected.Unwrap(ex).Message}");
        }
    }

    // The report's buttons as last drawn (GUI units), each with what it does: a click read from the device hits the same buttons.
    private readonly List<(Rect spot, Action act)> buttonSpots = new();

    private void Button(string text, float width, Action act)
    {
        bool clicked = GUILayout.Button(text, buttonStyle, GUILayout.Width(width), GUILayout.Height(27));
        if (Event.current.type == EventType.Repaint)
        {
            Rect r = GUILayoutUtility.GetLastRect();
            buttonSpots.Add((new Rect(window.x + r.x, window.y + r.y, r.width, r.height), act));
        }
        if (clicked)
            act();
    }

    /// <summary>
    /// A button inside the report list. The list is a scroll view, so its layout rect is in the scroll view's content: the spot the
    /// device click reads adds the scroll view's place in the window and takes the scroll off (the click on "Get it" did nothing before,
    /// 2026-11-21: the spot sat at the content position). A button scrolled out of the view gets no spot.
    /// </summary>
    private void RowButton(string text, float width, Action act)
    {
        bool clicked = GUILayout.Button(text, buttonStyle, GUILayout.Width(width), GUILayout.Height(27));
        TrackRowButton(GUILayoutUtility.GetLastRect(), act);
        if (clicked)
            act();
    }

    private void TrackRowButton(Rect r, Action act)
    {
        if (Event.current.type == EventType.Repaint)
        {
            var inWindow = new Rect(window.x + newsScrollRect.x + r.x - scroll.x, window.y + newsScrollRect.y + r.y - scroll.y, r.width, r.height);
            var view = new Rect(window.x + newsScrollRect.x, window.y + newsScrollRect.y, newsScrollRect.width, newsScrollRect.height);
            float left = Mathf.Max(inWindow.xMin, view.xMin), right = Mathf.Min(inWindow.xMax, view.xMax);
            float top = Mathf.Max(inWindow.yMin, view.yMin), bottom = Mathf.Min(inWindow.yMax, view.yMax);
            if (right > left && bottom > top)
                buttonSpots.Add((Rect.MinMaxRect(left, top, right, bottom), act));
        }
    }

    private const float HeaderHeight = 28;

    private void DrawWindow(int id)
    {
        if (Event.current.type == EventType.Repaint)
            buttonSpots.Clear();
        var close = new Rect(window.width - 25, 2, 23, 24);
        DrawCaption(close, "KEEL  ·  MOD REPORT", CloseWindow);
        GUILayout.Label(done ? Coloured(Report.SummaryParts(Keel.Plugins)) : "Still starting mods …", statsStyle);
        GUILayout.Box(GUIContent.none, lineStyle, GUILayout.Height(1), GUILayout.ExpandWidth(true));
        foreach (string n in notes.Where(n => !Footnote(n) && !OnCard(n)))
            GUILayout.Label(n, crashNotice != null && crashNotice.Contains(n) ? alertStyle : noteStyle);
        if (setupLine != null)
            GUILayout.Label(setupLine + (egNext is bool next && next != euromod.Eg
                ? $" Next start: Extended Guidance {(next ? "ON" : "off")} (Restart the game to switch now)." : ""), noteStyle);

        // The skin is shared with other mods: its scroll bar is restyled only while this window draws.
        GUIStyle bar = GUI.skin.verticalScrollbar, knob = GUI.skin.verticalScrollbarThumb;
        Texture2D barWas = bar.normal.background, knobWas = knob.normal.background;
        float barWidth = bar.fixedWidth, knobWidth = knob.fixedWidth;
        bar.normal.background = track;
        knob.normal.background = thumb;
        bar.fixedWidth = knob.fixedWidth = 8;
        scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, bar, GUIStyle.none);
        DrawReportList();
        GUILayout.EndScrollView();
        if (Event.current.type == EventType.Repaint)
            newsScrollRect = GUILayoutUtility.GetLastRect();
        bar.normal.background = barWas;
        knob.normal.background = knobWas;
        bar.fixedWidth = barWidth;
        knob.fixedWidth = knobWidth;

        GUILayout.Space(6);
        GUILayout.Box(GUIContent.none, lineStyle, GUILayout.Height(1), GUILayout.ExpandWidth(true));
        DrawButtonRow();
        GUI.DragWindow(new Rect(0, 0, close.x, HeaderHeight));
    }

    private void DrawCaption(Rect close, string title, Action shut)
    {
        if (Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(new Rect(0, 0, window.width, HeaderHeight), headerBack);
            buttonSpots.Add((new Rect(window.x + close.x, window.y + close.y, close.width, close.height), shut));
        }
        GUI.Label(new Rect(9, 0, window.width - 45, HeaderHeight), title, headStyle);
        GUI.Label(new Rect(0, 0, window.width - 34, HeaderHeight), $"{Keel.Version}  ·  {GameState.BuildName}", metaStyle);
        if (GUI.Button(close, "×", buttonStyle))
            shut();
    }

    private void CloseWindow() => showWindow = false;

    // What's new, the plugins by group, the DLLs left out, inside the scroll view.
    private void DrawReportList()
    {
        // First, above What's new: the player's decision is needed here (seen in the VM 2026-11-30: at the bottom nobody finds it).
        if (waitingCompatPacks.Count > 0)
            DrawWaitingCompatPacks();
        if (news is { Count: > 0 })
        {
            GUILayout.Label($"WHAT'S NEW SINCE THE LAST START  ({news.Count})", groupStyle);
            foreach (NewsItem n in news)
                NewsRow(n);
            GUILayout.Space(8);
        }
        foreach (var pack in Report.Sorted(Keel.Plugins).GroupBy(p => p.Folder?.Path ?? p.Dll ?? p.Guid, StringComparer.OrdinalIgnoreCase))
        {
            DrawPack(pack);
            GUILayout.Space(3);
        }
        if (Keel.Plugins.Count == 0)
            GUILayout.Label(done ? "No mod with a plugin is switched on." : "", noteStyle);
        if (skippedDlls.Count > 0)
        {
            GUILayout.Space(8);
            GUILayout.Label($"DLLS LEFT OUT ON PURPOSE  ({skippedDlls.Count})", groupStyle);
            foreach (SkippedDll d in skippedDlls)
                GUILayout.Label($"<color=#{KeelPalette.Light:X6}>{Path.GetFileName(d.Path)}</color>  ({d.Folder?.Label}): {d.Reason}", noteStyle);
        }
        GUILayout.Space(8);
        foreach (string n in notes.Where(Footnote))
            GUILayout.Label(n, sourceStyle);
        GUILayout.Label($"The same report is in {reportPath}", sourceStyle);
    }

    // Background facts drawn at the bottom of the list, not above it (his pick "A", 2026-12-01).
    private static bool Footnote(string note) => note.StartsWith("Keel starts the Anchor Chain mods itself", StringComparison.Ordinal);

    // A compat pack's note whose facts its card at the top of the list shows (it stays in Keel-report.txt).
    private bool OnCard(string note) => waitingCompatPacks.Any(w => note.StartsWith($"Compat pack {w.decl.Label} (", StringComparison.Ordinal));

    // The row of buttons; on a narrow window the second half goes on a line of its own.
    private const float ButtonRowWidth = 710, ButtonRowWidthWithEg = 890;

    private void DrawButtonRow()
    {
        GUILayout.BeginHorizontal();
        Button("Copy report", 120, () => GUIUtility.systemCopyBuffer = Report.Text(Keel.Plugins, Header(), notes, skippedDlls));
        Button("Save logs", 110, SaveLogs);
        Button("Send report", 120, SendReport);
        if (window.width < (euromod is { AcPack: true } ? ButtonRowWidthWithEg : ButtonRowWidth))
        {
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
        }
        if (HeldOffered)
            Button(heldClicked ? "Restart the game" : "Let held mods run", 160, HeldButton);
        else
            Button(restartArmed ? "Click again to restart" : "Restart the game", 180, RestartButton);
        if (euromod is { AcPack: true })
            Button(EgLabel(), 170, EgButton);
        GUILayout.FlexibleSpace();
        Button("Close", 100, CloseWindow);
        GUILayout.EndHorizontal();
    }
}
