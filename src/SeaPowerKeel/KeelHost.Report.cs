using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;
using SeaPowerKeel.Checks;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.UI;

namespace SeaPowerKeel;

// KeelHost's report: its text, the hotkey, clicks and the buttons behind them.
internal sealed partial class KeelHost
{
    private void DetectSetups(List<ModFolder> enabled)
    {
        try
        {
            string submods = ModSetups.SubmodsIni(Application.persistentDataPath);
            euromod = ModSetups.Detect(enabled, File.Exists(submods) ? File.ReadAllText(submods) : null,
                WhatsNew.SteamTimes(ModFolders.WorkshopRoot), Application.version);
            setupLine = euromod.Line();
            if (setupLine != null)
                log.LogInfo(setupLine);
            string warning = euromod.Warning();
            if (warning != null)
            {
                log.LogWarning(warning);
                notes.Add(warning);
            }
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not tell the Euromod setup: {ex.Message}");
        }
    }

    /// <summary>
    /// The report window's Extended Guidance button: writes the AC Pack's own switch (Mods\ACPack\submods.ini, the file its menu
    /// writes) for the next start. The running game keeps what it started with; Restart the game makes it count.
    /// </summary>
    private void EgButton()
    {
        if (!FreshClick() || euromod is not { AcPack: true })
            return;
        bool on = !(egNext ?? euromod.Eg);
        try
        {
            string path = ModSetups.SubmodsIni(Application.persistentDataPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, ModSetups.SetSubmod(File.Exists(path) ? File.ReadAllText(path) : null, ModSetups.EgId, on));
            egNext = on;
            log.LogInfo($"Extended Guidance switched {(on ? "ON" : "off")} for the next start ({path}).");
        }
        catch (Exception ex)
        {
            notes.Add($"Could not switch Extended Guidance: {ex.Message}");
        }
    }

    private string EgLabel() => egNext is bool next && next != euromod.Eg
        ? $"EG {(next ? "on" : "off")} after restart"
        : euromod.Eg ? "Turn EG off" : "Turn EG on";

    private void WriteReport()
    {
        try
        {
            File.WriteAllText(reportPath, ReportText());
        }
        catch (Exception ex)
        {
            log.LogWarning($"Cannot write {reportPath}: {ex.Message}");
        }
    }

    private string ReportText()
    {
        // Helpers fail on the worker during the splash; their notes join the main thread's here, where the report is made.
        while (Preparation.Failures.TryDequeue(out string failed))
            notes.Add(failed);
        string text = Report.Text(Keel.Plugins, Header(), notes, skippedDlls) + Parts.KeelParts.ReportText();
        if (news is { Count: > 0 })
            text += Environment.NewLine + "WHAT'S NEW SINCE THE LAST START" + Environment.NewLine + WhatsNew.Text(news).Replace("\n", Environment.NewLine);
        return text;
    }

    private void ToggleWindow()
    {
        // The key can arrive both through IMGUI and through the polled keyboard in the same frame: count it once.
        if (Time.frameCount == lastToggleFrame || picking)
            return;
        lastToggleFrame = Time.frameCount;
        showWindow = !showWindow;
        noticeUntil = 0;
        if (showWindow && done)
            WriteReport();
    }

    private int lastToggleFrame = -1;
    private bool keyWasDown;
    private bool devicesProbed;
    private DeviceInput hotkeyDevice, pointerDevice;     // each dropped on its first error
    private float guiScale = 1f;

    private bool HotkeyHeld() =>
        hotkeyDevice.Held(key)
        && (!keyCtrl || hotkeyDevice.Held(DeviceInput.Modifier.Ctrl))
        && (!keyShift || hotkeyDevice.Held(DeviceInput.Modifier.Shift))
        && (!keyAlt || hotkeyDevice.Held(DeviceInput.Modifier.Alt));

    private void PollHotkey()
    {
        if (hotkeyDevice == null)
            return;
        bool down;
        try
        {
            down = HotkeyHeld();
        }
        catch (Exception)
        {
            down = false;
            hotkeyDevice = null;
        }
        if (down && !keyWasDown)
            ToggleWindow();
        keyWasDown = down;
    }

    // The report's and the cards' clicks and Esc, read from the device and hit-tested here (see DeviceInput).
    private void PollReportInput()
    {
        if (pointerDevice == null || (!picking && !showWindow && !NewsVisible && !CardVisible))
            return;
        try
        {
            (bool click, Vector2 pos, bool esc) = pointerDevice.Pointer();
            var gui = new Vector2(pos.x / guiScale, (Screen.height - pos.y) / guiScale);       // the pointer's y runs from the bottom
            if (picking)
            {
                if (esc)
                    Pick(null, false);
                else if (click)
                    ReportClick(gui);
                return;
            }
            if (!showWindow)
            {
                // The cards at the bottom left: What's new (its × closes it, a click elsewhere opens the full list) and the Keel card.
                if (click && !NewsClick(gui))
                    CardClick(gui, 0);
                return;
            }
            if (esc)
                showWindow = false;
            else if (click)
                ReportClick(gui);
        }
        catch (Exception)
        {
            pointerDevice = null;
        }
    }

    private void ReportClick(Vector2 gui)
    {
        foreach ((Rect spot, Action act) in buttonSpots)
        {
            if (spot.Contains(gui))
            {
                act();
                return;
            }
        }
    }

    // ---- in-game report (IMGUI: drawn on top of the game's own UI, needs nothing from the game) ----

    private bool windowWasShown;

    private void OnGUI()
    {
        Event e = Event.current;
        // Keel closes its window on the mouse press (the polled click), so the button under the mouse never gets its release and
        // keeps GUIUtility.hotControl. Alternative Game Interface hands mouse releases to the game's interface only while
        // hotControl is 0: the whole menu stopped taking clicks after the report was closed (board post #3, 2026-11-12).
        // So once the window is gone, Keel lets go of the mouse.
        if (windowWasShown && !showWindow)
        {
            GUIUtility.hotControl = 0;
            GUIUtility.keyboardControl = 0;
        }
        windowWasShown = showWindow;
        if (e.type == EventType.KeyDown && e.keyCode == key && e.control == keyCtrl && e.shift == keyShift && e.alt == keyAlt)
        {
            ToggleWindow();
            e.Use();
        }
        if (showWindow && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            showWindow = false;
            e.Use();
        }
        // IMGUI draws in screen pixels: scale it so the report reads the same on 1080p and 4K (Report.Scale, 0 = by screen height).
        float scale = uiScale.Value > 0 ? uiScale.Value : Mathf.Max(1f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        guiScale = scale;
        float screenW = Screen.width / scale, screenH = Screen.height / scale;

        if (picking)
        {
            DrawProfileQuestion(screenW, screenH);
            return;
        }
        if (!showWindow)
        {
            if (Time.realtimeSinceStartup < noticeUntil)
                DrawNotice(screenH);
            windowCentered = false;
            DrawMenuCards(screenW, screenH);
            return;
        }
        window.width = Mathf.Min(900, screenW - 40);
        window.height = Mathf.Min(660, screenH - 40);
        if (!windowCentered)
        {
            windowCentered = true;
            window.x = (screenW - window.width) / 2f;
            window.y = (screenH - window.height) / 2f;
        }
        window.x = Mathf.Clamp(window.x, 0, screenW - window.width);
        window.y = Mathf.Clamp(window.y, 0, screenH - window.height);
        EnsureStyles();
        GUI.DrawTexture(new Rect(0, 0, screenW, screenH), shade);
        window = GUI.Window(0x4B45454C, window, DrawWindow, GUIContent.none, windowStyle);
    }

    // For players who switched the loading window off: a game-style message above the cards at the bottom left of the main menu
    // (the Keel card, What's new), which are there for the same half minute. Taller with a crash note or the takeover note.
    private const float NoticeHeight = 70, NoticeHeightTakeover = 120, NoticeHeightCrash = 170;

    private void DrawNotice(float screenH)
    {
        int bad = Keel.Plugins.Count(Report.IsProblem);
        float height = crashNotice != null ? NoticeHeightCrash : restartForTakeover ? NoticeHeightTakeover : NoticeHeight;
        float above = StackTop;
        var r = new Rect(20, (float.IsNaN(above) ? screenH - 135 : above - 8) - height, 470, height);
        EnsureStyles();
        if (Event.current.type == EventType.Repaint)
        {
            DrawBody(r);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 23), headerBack);
        }
        GUI.Label(new Rect(r.x + 8, r.y + 1, r.width - 16, 23), CompatDialog.Branded(null).ToUpperInvariant(), headStyle);
        GUI.Label(new Rect(r.x + 10, r.y + 31, r.width - 20, r.height - 36),
                  (crashNotice != null ? $"<b>{crashNotice}</b>\n" : "") +
                  (restartForTakeover ? "<b>Keel set up its takeover: restart the game once, then Keel runs every mod.</b>\n" : "") +
                  $"{bad} mod(s) did not start or threw errors. {Report.Summary(Keel.Plugins)}.\n<b>{hotkey.Value}</b> opens the report.", noteStyle);
    }

    private void TakePackProblems()
    {
        List<string> found = packProblems;
        if (found == null)
            return;
        packProblems = null;
        foreach (string problem in found.Take(20))
            Warn("Broken file: " + problem);
        if (found.Count > 20)
            Warn($"... and {found.Count - 20} more broken file(s).");
        if (found.Count > 0 && done)
            WriteReport();
    }

    /// <param name="keepList">The restart is for the mod list as it is now: that start neither asks for a mod profile nor loads the default one.</param>
    private void RestartGame(bool keepList = false)
    {
        if (restarting)
            return;
        restarting = true;
        try
        {
            if (keepList)
                File.WriteAllText(KeepListFile, "");
            string exe = Path.Combine(Path.GetDirectoryName(OwnPath) ?? "", "KeelWatcher.exe");
            string game = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            Process.Start(new ProcessStartInfo(exe, $"--relaunch {Process.GetCurrentProcess().Id} \"{game}\"") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not restart the game by itself: {ex.Message}");
            notes.Add("Keel could not restart the game: please exit and start it yourself.");
            restarting = false;
            return;
        }
        Application.Quit();
    }

    private void HeldButton()
    {
        if (!HeldOffered || !FreshClick())
            return;
        if (heldClicked)
        {
            RestartGame(keepList: true);
            return;
        }
        heldClicked = true;
        crash.ClearHeld();
        notes.Add("The held mods run again from the next start: exit and start the game.");
    }

    private bool restartArmed;

    // Two clicks: a mission in progress is lost with the restart.
    private void RestartButton()
    {
        if (!FreshClick())
            return;
        if (!restartArmed)
        {
            restartArmed = true;
            return;
        }
        RestartGame();
    }

    private float logsAt = -10f;

    // The zip is made outside the game, by the same program as the crash window.
    private void SaveLogs()
    {
        if (!Cooled(ref logsAt, ProgramClickSeconds))
            return;
        WriteReport();
        keelLog?.Flush();
        try
        {
            string exe = Path.Combine(Path.GetDirectoryName(OwnPath) ?? "", "KeelWatcher.exe");
            Process.Start(new ProcessStartInfo(exe, $"--logs \"{Paths.BepInExRootPath}\"") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
            notes.Add("Your logs are being saved as a zip on your Desktop: attach that file to your bug report.");
        }
        catch (Exception ex)
        {
            notes.Add($"Could not save the logs: {ex.Message}");
        }
    }

    private float sendAt = -10f;

    // Send report: KeelWatcher packs the logs without the Windows user name, shows them and sends only on the player's click.
    private void SendReport()
    {
        if (!Cooled(ref sendAt, ProgramClickSeconds))
            return;
        WriteReport();
        keelLog?.Flush();
        try
        {
            string exe = Path.Combine(Path.GetDirectoryName(OwnPath) ?? "", "KeelWatcher.exe");
            Process.Start(new ProcessStartInfo(exe, $"--send \"{Paths.BepInExRootPath}\" \"{Application.version}\"") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
            notes.Add("A Keel window opens over the game: it shows what gets sent, and sends only when you click Send.");
        }
        catch (Exception ex)
        {
            notes.Add($"Could not open the send window: {ex.Message}");
        }
    }

    // The name a mod folder shows in the game's mod list.
    private static string FolderLabel(string folder)
    {
        foreach (string root in new[] { ModFolders.WorkshopRoot, Application.streamingAssetsPath })
        {
            try
            {
                string name = ModFolder.ReadTitle(Path.Combine(root, folder));
                if (!string.IsNullOrEmpty(name))
                    return $"{name} ({folder})";
            }
            catch (Exception)
            {
                // the folder name will do
            }
        }
        return folder;
    }
}
