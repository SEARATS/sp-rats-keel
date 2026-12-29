using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.Discovery;

/// <summary>What getting a Workshop item needs from Steam.</summary>
internal interface ISteamDownloads
{
    bool Connected { get; }
    /// <summary>Signed in to Steam's servers: without that a download waits for ever.</summary>
    bool Online { get; }
    /// <summary>Subscribes when needed and asks for the item's newest version. Throws when this build has no such call.</summary>
    void Get(ulong id);
    /// <summary>On disk and up to date.</summary>
    bool Ready(ulong id);
    /// <summary>0 to 100, or null while Steam does not say.</summary>
    int? Percent(ulong id);
}

/// <summary>
/// One Workshop item on its way: subscribed to, downloaded, there. Only ever started by a click of the player. Shared by the message box
/// and the Mods menu, so what one of them started the other shows too.
/// </summary>
internal sealed class ItemGet : IWorkshopDownload
{
    internal const float SecondsWithoutProgress = 120f, SecondsForUpdate = 8f;

    private static readonly Dictionary<ulong, ItemGet> all = new();

    private readonly ISteamDownloads steam;
    private readonly Func<bool> changed;        // null: the item was not here before, so being there is enough
    private float lastNews, started;
    private int? percent;

    public ulong Id { get; }
    public string Name { get; }
    public bool Done { get; private set; }
    /// <summary>Why it did not come, or null.</summary>
    public string Problem { get; private set; }
    public bool Running => !Done && Problem == null;
    /// <summary>The Mods menu has put it into its list.</summary>
    public bool Placed;
    void IWorkshopDownload.Placed() => Placed = true;

    public string Text => Problem ?? (Done ? "is here" : percent is int p ? $"{p} %" : "asking Steam ...");

    private ItemGet(ulong id, string name, ISteamDownloads steam, Func<bool> changed)
    {
        Id = id;
        Name = name;
        this.steam = steam;
        this.changed = changed;
    }

    /// <summary>The item's download in this game, or null.</summary>
    public static ItemGet Of(ulong id) => all.TryGetValue(id, out ItemGet get) ? get : null;

    /// <param name="changed">For an update: is the file on disk another one by now?</param>
    public static ItemGet Start(ulong id, string name, ISteamDownloads steam, float now, Func<bool> changed = null)
    {
        if (Of(id) is { Running: true } running)
            return running;
        var get = new ItemGet(id, name, steam, changed) { started = now, lastNews = now };
        all[id] = get;
        try
        {
            if (!steam.Connected)
                get.Problem = "the game has no connection to Steam. Start Steam, then the game";
            else if (changed == null && steam.Ready(id))
                get.Done = true;
            else if (!steam.Online)
                get.Problem = "Steam is offline";
            else
                steam.Get(id);
        }
        catch (Exception ex)
        {
            get.Problem = ex.Message;
        }
        // Already installed and offline results never enter the polling loop.
        News++;
        return get;
    }

    /// <summary>Looks how far Steam is. True when there is news.</summary>
    public bool Look(float now)
    {
        if (!Running)
            return false;
        try
        {
            return Poll(now);
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
            return true;
        }
    }

    private bool Poll(float now)
    {
        int? before = percent;
        percent = steam.Percent(Id) ?? percent;
        if (percent != before)
            lastNews = now;
        // Steam calls the old version ready until it has looked for a new one.
        bool ready = steam.Ready(Id);
        if (ready && (changed == null || changed()))
            Done = true;
        else if (ready && now - started > SecondsForUpdate)
            Problem = "Steam has no newer version. Close the game and restart Steam, it then looks again";
        else if (now - lastNews > SecondsWithoutProgress)
            Problem = steam.Online ? "Steam does not answer. Its download page says why" : "Steam is offline";
        return !Running || percent != before;
    }

    /// <summary>Goes up whenever one of them has news, so a page knows when to draw again.</summary>
    public static int News { get; private set; }

    /// <summary>The ones that are here and not in the Mods menu's list yet.</summary>
    public static List<ItemGet> Arrived() => all.Values.Where(g => g.Done && !g.Placed).ToList();

    public static void LookAtAll(float now)
    {
        foreach (ItemGet get in all.Values)
            if (get.Look(now))
                News++;
    }

    internal static void Forget() => all.Clear();
}
