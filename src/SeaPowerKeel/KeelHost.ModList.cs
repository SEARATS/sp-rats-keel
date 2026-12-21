using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel;

// KeelHost's care for the game's mod list: what the player is told, and asked, when it is not whole.
internal sealed partial class KeelHost
{
    private string noListNote;      // "the game did not list its mod folders": replaced by the reason when Keel finds it

    // Once per game, when the main menu is up: only then does Steam answer for every item and can the game show a box.
    private IEnumerator LookAfterModList()
    {
        while (!GameState.MenuUp())
            yield return new WaitForSecondsRealtime(PollSeconds);
        if (ModListKeeper.LostList() is (int wereOn, int lost))
        {
            log.LogWarning($"Mod list: {lost} of {wereOn} mods that were on are off or gone, changed while Keel was not running.");
            GameMessage box = GameMessage.Open(ModListText.Lost(wereOn, lost), "Restore", "Keep this list");
            while (box != null && box.IsOpen)
                yield return null;
            // Closed with X, or no box: the copy stays as it is and Keel asks again at the next start.
            log.LogInfo($"Mod list question: {(box == null ? "the game could not show it" : box.Answer switch { 0 => "Restore", 1 => "Keep this list", _ => "closed" })}.");
            if (box?.Answer == 1)
                ModListKeeper.KeepThisList();
            else if (box?.Answer == 0 && RestoreModList())
                yield break;
        }
        yield return TellMissingMods();
    }

    private bool RestoreModList()
    {
        string why = ModListKeeper.Restore();
        if (why == null)
        {
            RestartGame();
            return true;
        }
        log.LogWarning($"Mod list: Keel could not put it back: {why}");
        notes.Add($"Keel could not put your mod list back: {why}");
        return false;
    }

    private IEnumerator TellMissingMods()
    {
        if (ModListKeeper.MissingNow() is not (List<ModFolder> missing, int on) || missing.Count == 0)
            yield break;
        bool steam = SteamItems.Connected;
        // Steam can call an item installed whose folder is gone or empty: to the player that is a download still to come.
        int notReady = missing.Count(m => !SteamItems.Ready(m.SteamId) || !Directory.Exists(m.Path));
        string note = ModListText.MissingNote(missing.Select(m => m.Label).ToList(), on, notReady, steam);
        notes.Remove(noListNote);
        notes.Add(note);
        log.LogWarning(note);
        WriteReport();
        if (!ModListText.WorthABox(missing.Count, on))
            yield break;
        GameMessage box = GameMessage.Open(ModListText.Missing(missing.Count, on, notReady, steam), "OK", "Restart");
        while (box != null && box.IsOpen)
            yield return null;
        if (box?.Answer == 1)
            RestartGame();
    }
}
