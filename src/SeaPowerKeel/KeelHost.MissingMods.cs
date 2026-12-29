using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Startup;
using SeaPowerKeel.UI;
using UnityEngine;

namespace SeaPowerKeel;

// KeelHost's care for required mods that are not there: a box at the main menu names them and gets them with one click.
internal sealed partial class KeelHost
{
    private ConfigEntry<string> dontAskFor;
    private List<MissingMod> missingMods = [];
    private readonly HashSet<ulong> askedFor = [];      // once per game: a reload of the mods is no reason to ask again
    private bool gettingMods;

    private void BindMissingModSettings(ConfigFile config) =>
        dontAskFor = config.Bind(Takeover.ConfigSection, "DontAskForItems", "",
            "Workshop ids (comma separated) of mods your mods need and Keel does not ask about at the main menu: you answered \"Don't ask again\". " +
            "The Keel card, the report and the Mods menu still name them.");

    private void LookForMissingMods()
    {
        foreach (MissingMod previous in missingMods.Where(m => !m.Stops))
            notes.Remove(MissingModsText.Note(previous));
        missingMods = MissingMods.Find(liveFolders, Keel.Plugins, Chainloader.PluginInfos.Keys,
            // A local copy of Keel has no Workshop id.
            f => RequiredItems.InInfoIni(string.Join("\n", f.InfoLines)).Where(i => i.PluginId != Keel.Guid && i.WorkshopId != KeelNames.KeelWorkshopId && !KeelNames.OtherLoaders.Contains(i.WorkshopId)));
        // A code dependency already appears as a mod problem. Data requirements otherwise have no count.
        Window?.SetUnmetItems(missingMods.Count(m => !m.Stops));
        foreach (MissingMod m in missingMods)
        {
            log.LogWarning($"Required mod {(m.TooOld ? $"too old ({m.Here}, needed {m.Wanted})" : "missing")}: {m.Item.Name} (Workshop {m.Item.WorkshopId}), needed by {string.Join(", ", m.NeededBy)}.");
            // A mod with code says it in its own row of the report.
            string note = MissingModsText.Note(m);
            if (!m.Stops && !notes.Contains(note))
                notes.Add(note);
        }
    }

    // Every box after the start-up, one after the other.
    private IEnumerator TellAfterStartUp()
    {
        if (keepModList.Value)
            yield return LookAfterModList();
        yield return AskForMissingMods();
    }

    private bool AtTopMenu() => !restarting && GameState.MenuUp() && !GameState.OnMenuSubPage() && !GameState.InCampaignOrMission() && !GameState.InMission();

    private IEnumerator WaitForTopMenu()
    {
        while (!AtTopMenu() || GameMessage.AnotherIsOpen())
            yield return new WaitForSecondsRealtime(PollSeconds);
    }

    private IEnumerator AskForMissingMods()
    {
        List<string> silent = Ids(dontAskFor.Value).ToList();
        List<MissingMod> ask = missingMods.Where(m => !silent.Contains(m.Item.WorkshopId.ToString()) && askedFor.Add(m.Item.WorkshopId)).ToList();
        if (ask.Count == 0)
            yield break;
        yield return WaitForTopMenu();
        GameMessage box = GameMessage.Open(MissingModsText.Question(ask), MissingModsText.GetLabel(ask), "Not now", "Don't ask again");
        while (box != null && box.IsOpen)
            yield return null;
        log.LogInfo($"Missing mods question: {(box == null ? "the game could not show it" : box.Answer switch { 0 => "get", 1 => "not now", 2 => "don't ask again", _ => "closed" })}.");
        if (box?.Answer == 2)
            dontAskFor.Value = string.Join(",", silent.Concat(ask.Select(m => m.Item.WorkshopId.ToString())));
        else if (box?.Answer == 0)
            yield return GetMods(ask);
    }

    /// <summary>"Get it" on the card and in the report: gets the item at the main menu, elsewhere only opens its Workshop page.</summary>
    private void GetItem(RequiredItem item)
    {
        MissingMod missing = missingMods.FirstOrDefault(m => m.Item.WorkshopId == item.WorkshopId);
        if (missing == null || gettingMods || !AtTopMenu() || GameMessage.AnotherIsOpen())
        {
            OpenItem(item);
            return;
        }
        SetReportOpen(false);
        StartCoroutine(GetMods([missing]));
    }

    private IEnumerator GetMods(List<MissingMod> wanted)
    {
        gettingMods = true;
        List<ItemGet> gets = wanted.Select(m => SteamItems.Get(m.Item.WorkshopId, m.Item.Name, m.HereEntry)).ToList();
        log.LogInfo($"Getting from the Steam Workshop: {string.Join(", ", gets.Select(g => $"{g.Name} ({g.Id})"))}.");
        GameMessage box = gets.Any(g => g.Running) ? GameMessage.Open(MissingModsText.Progress(gets), "Hide") : null;
        while (gets.Any(g => g.Running))
        {
            if (box != null && box.IsOpen)
                box.SetText(MissingModsText.Progress(gets));
            yield return new WaitForSecondsRealtime(PollSeconds);
        }
        if (box != null && box.IsOpen)
            box.Close();
        foreach (ItemGet g in gets)
            log.LogInfo($"{g.Name} ({g.Id}): {g.Text}.");
        // Hidden, the download can end in a mission or in the Mods menu, which works on its own copy of the list.
        yield return WaitForTopMenu();
        yield return TellFailed(wanted, gets.Where(g => g.Problem != null).ToList());
        yield return SwitchOnAndRestart(wanted.Where(m => ItemGet.Of(m.Item.WorkshopId)?.Done == true).ToList());
        gettingMods = false;
    }

    private IEnumerator TellFailed(List<MissingMod> wanted, List<ItemGet> failed)
    {
        if (failed.Count == 0)
            yield break;
        GameMessage box = GameMessage.Open(MissingModsText.Failed(failed), "OK", "Workshop page");
        while (box != null && box.IsOpen)
            yield return null;
        if (box?.Answer == 1)
            OpenItem(wanted.First(m => m.Item.WorkshopId == failed[0].Id).Item);
    }

    private IEnumerator SwitchOnAndRestart(List<MissingMod> got)
    {
        if (got.Count == 0)
            yield break;
        string why = ModListKeeper.SwitchOn(got.Select(m => m.Item.WorkshopId).ToList());
        if (why != null)
        {
            log.LogWarning($"Could not switch on {string.Join(", ", got.Select(m => m.Item.Name))}: {why}");
            notes.Add($"{string.Join(", ", got.Select(m => m.Item.Name))}: downloaded, but Keel could not switch it on. Please tick it in the Mods menu.");
            yield break;
        }
        log.LogInfo($"Switched on in the mod list: {string.Join(", ", got.Select(m => m.Item.Name))}. Used from the next start.");
        GameMessage box = GameMessage.Open(MissingModsText.Done(got), "Restart", "Later");
        while (box != null && box.IsOpen)
            yield return null;
        if (box?.Answer == 0)
            RestartGame(keepList: true);
    }
}
