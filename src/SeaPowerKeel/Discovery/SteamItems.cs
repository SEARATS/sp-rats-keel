using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// What the running game's Steam connection says about Workshop items, asked by name (Keel references no game or Steam DLL). Every
/// question answers "no" when there is no connection, this build lacks the call or the lookup failed: no answer is never taken for one.
/// </summary>
internal static class SteamItems
{
    // Steam's EItemState.
    private const uint Subscribed = 1, Installed = 4, NeedsUpdate = 8, Downloading = 16, DownloadPending = 32, DisabledLocally = 64;

    // The game asks with the same length.
    private const uint LongestPath = 1024;

    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;

    public static bool Connected
    {
        get
        {
            try { return Manager?.GetProperty("Initialized", Static)?.GetValue(null) is true; }
            catch (Exception) { return false; }
        }
    }

    /// <summary>The player is certainly not subscribed to the item.</summary>
    public static bool Unsubscribed(ulong id) => Connected && NotSubscribed(id, State(id), Subscriptions);

    /// <summary>The player switched the item off in Steam itself: the game is right not to list it.</summary>
    public static bool SwitchedOffInSteam(ulong id) => Connected && State(id) is uint state && (state & DisabledLocally) != 0;

    /// <summary>On disk and up to date, the only items the game lists.</summary>
    public static bool Ready(ulong id) =>
        Connected && State(id) is uint state && (state & (Installed | NeedsUpdate | Downloading | DownloadPending)) == Installed;

    /// <summary>
    /// Only when Steam answered twice: the item's state (null = the lookup failed) is without a subscription, and the account's list
    /// (null = could not be read) does not have it either. A client that lists nothing at all may have lost its list, so then nothing
    /// counts as unsubscribed. The two can disagree, and a mod taken for unsubscribed leaves the player's mod list for good.
    /// </summary>
    internal static bool NotSubscribed(ulong id, uint? state, Func<ICollection<ulong>> subscriptions) =>
        state is uint known && (known & Subscribed) == 0 && subscriptions() is { Count: > 0 } all && !all.Contains(id);

    private static ICollection<ulong> Subscriptions()
    {
        try
        {
            MethodInfo count = Ugc?.GetMethod("GetNumSubscribedItems", Static), list = Ugc?.GetMethod("GetSubscribedItems", Static);
            if (list == null || Call(count) is not uint size)
                return null;
            Type item = list.GetParameters()[0].ParameterType.GetElementType();
            Array items = Array.CreateInstance(item, size);
            FieldInfo id = item.GetField("m_PublishedFileId");
            // Steam fills in how many it really had.
            return Call(list, items, size) is uint filled && filled == size ? items.Cast<object>().Select(i => (ulong)id.GetValue(i)).ToList() : null;
        }
        catch (Exception) { return null; }
    }

    private static uint? State(ulong id)
    {
        try
        {
            MethodInfo state = Ugc?.GetMethod("GetItemState", Static);
            return state == null ? null : Call(state, ItemId(state, id)) as uint?;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Where Steam has put the item, or null.</summary>
    public static string FolderOf(ulong id)
    {
        try
        {
            MethodInfo info = Ugc?.GetMethod("GetItemInstallInfo", Static);
            object[] args = info == null ? null : new[] { ItemId(info, id), null, null, LongestPath, null };
            return args != null && info.Invoke(null, args) is true && args[2] is string folder && Directory.Exists(folder) ? folder : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Starts getting an item. <paramref name="here"/>: the plugin of it that is too old, null when the item is missing.</summary>
    public static ItemGet Get(ulong id, string name, PluginEntry here)
    {
        // Only the item's own copy can get newer; one that came inside another mod does not count.
        Func<bool> changed = here?.Folder?.SteamId == id ? () => FileHash.Sha256(here.Dll) is { Length: > 0 } now && now != here.Sha256 : null;
        return ItemGet.Start(id, name, downloads, UnityEngine.Time.realtimeSinceStartup, changed);
    }

    private static readonly Downloads downloads = new();

    // Getting items through the game's Steam connection.
    private sealed class Downloads : ISteamDownloads
    {
        public bool Connected => SteamItems.Connected;

        public bool Online
        {
            get
            {
                try { return AccessTools.TypeByName("Steamworks.SteamUser")?.GetMethod("BLoggedOn", Static)?.Invoke(null, null) is true; }
                catch (Exception) { return false; }
            }
        }

        public bool Ready(ulong id) => SteamItems.Ready(id) && State(id) is uint state && (state & Subscribed) != 0 && FolderOf(id) != null;

        public void Get(ulong id)
        {
            MethodInfo subscribe = Ugc?.GetMethod("SubscribeItem", Static), download = Ugc?.GetMethod("DownloadItem", Static);
            if (subscribe == null || download == null)
                throw new MissingMethodException("this game build cannot get Workshop items");
            if (State(id) is not uint state || (state & Subscribed) == 0)
                Call(subscribe, ItemId(subscribe, id));
            Call(download, ItemId(download, id), true);
        }

        public int? Percent(ulong id)
        {
            try
            {
                MethodInfo info = Ugc?.GetMethod("GetItemDownloadInfo", Static);
                object[] args = info == null ? null : new[] { ItemId(info, id), null, null };
                return args != null && info.Invoke(null, args) is true && args[1] is ulong done && args[2] is ulong total && total > 0 ? (int)(done * 100 / total) : null;
            }
            catch (Exception) { return null; }
        }
    }

    private static object ItemId(MethodInfo call, ulong id) => Activator.CreateInstance(call.GetParameters()[0].ParameterType, id);

    // A newer Steamworks.NET has optional arguments at the end of some calls.
    private static object Call(MethodInfo method, params object[] args) =>
        method?.Invoke(null, args.Concat(method.GetParameters().Skip(args.Length).Select(p => p.DefaultValue)).ToArray());

    // Kept: a lookup by name walks every loaded DLL, and these are asked once per mod.
    private static Type manager, ugc;
    private static Type Manager => manager ??= AccessTools.TypeByName("SteamManager");
    private static Type Ugc => ugc ??= AccessTools.TypeByName("Steamworks.SteamUGC");
}
