using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.UI;

/// <summary>
/// What Keel and its mod manager (SeaPowerKeel.ModManager.dll) hand each other. The settings and the choice for the game's start are
/// Keel's, because they work without the page; the two calls are set by the part and stay null without it.
/// </summary>
internal static class ModsMenuLink
{
    internal static ConfigEntry<bool> UsePage, SteamInfo;
    internal static Func<IEnumerable<string>, ProfileStart> StartChoice;

    /// <summary>Every frame.</summary>
    internal static Action Tick;

    /// <summary>Opens the Mods menu with the Sort card on it.</summary>
    internal static Action OpenSort;
}
