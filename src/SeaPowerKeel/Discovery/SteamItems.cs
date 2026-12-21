using System;
using System.Reflection;
using HarmonyLib;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// What the running game's Steam connection says about Workshop items, asked by name (Keel references no game or Steam DLL). Every
/// question answers "no" when there is no connection or this build lacks the call.
/// </summary>
internal static class SteamItems
{
    // Steam's EItemState.
    private const uint Subscribed = 1, Installed = 4, NeedsUpdate = 8, Downloading = 16, DownloadPending = 32, DisabledLocally = 64;

    private const BindingFlags Static = BindingFlags.Public | BindingFlags.Static;

    public static bool Connected
    {
        get
        {
            try { return Manager?.GetProperty("Initialized", Static)?.GetValue(null) is true; }
            catch (Exception) { return false; }
        }
    }

    /// <summary>
    /// Steam knows the player's subscriptions and this item is not among them. A client that lists none at all may have lost them, so
    /// then nothing counts as unsubscribed.
    /// </summary>
    public static bool Unsubscribed(ulong id) => Connected && AnySubscription() && (State(id) & Subscribed) == 0;

    /// <summary>The player switched the item off in Steam itself: the game is right not to list it.</summary>
    public static bool SwitchedOffInSteam(ulong id) => Connected && (State(id) & DisabledLocally) != 0;

    /// <summary>On disk and up to date, the only items the game lists.</summary>
    public static bool Ready(ulong id) => Connected && (State(id) & (Installed | NeedsUpdate | Downloading | DownloadPending)) == Installed;

    private static bool AnySubscription()
    {
        try
        {
            // A newer Steamworks.NET has an optional argument here.
            MethodInfo count = Ugc?.GetMethod("GetNumSubscribedItems", Static);
            object[] args = count == null ? null : Array.ConvertAll(count.GetParameters(), p => p.DefaultValue);
            return count?.Invoke(null, args) is uint n && n > 0;
        }
        catch (Exception) { return false; }
    }

    private static uint State(ulong id)
    {
        try
        {
            MethodInfo state = Ugc?.GetMethod("GetItemState", Static);
            object item = state == null ? null : Activator.CreateInstance(state.GetParameters()[0].ParameterType, id);
            return state?.Invoke(null, new[] { item }) is uint s ? s : 0;
        }
        catch (Exception) { return 0; }
    }

    // Kept: a lookup by name walks every loaded DLL, and these are asked once per mod.
    private static Type manager, ugc;
    private static Type Manager => manager ??= AccessTools.TypeByName("SteamManager");
    private static Type Ugc => ugc ??= AccessTools.TypeByName("Steamworks.SteamUGC");
}
