using System;
using System.Reflection;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.ModManager;

/// <summary>The mod manager as a part of Keel. Keel starts it once the game's UI is up: its page touches Noesis.</summary>
internal sealed class ModManagerPart : IKeelPart
{
    private const string Section = "Mods menu";

    /// <summary>What Keel lends.</summary>
    internal static IKeelHost Host { get; set; }

    internal static IKeelSetting<bool> UsePage { get; private set; }
    internal static IKeelSetting<bool> SteamInfo { get; private set; }

    public string Id => "keel-mod-manager";
    public Version Version { get; } = Version.Parse(typeof(ModManagerPart).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);

    public void Start(IKeelHost host)
    {
        Host = host;
        UsePage = host.Settings.Switch(Section, "KeelPage", true,
            "Show Keel's page in the game's Mods menu: search, filters, what each mod needs, change notes and Workshop pages. Off: the game's own page.");
        SteamInfo = host.Settings.Switch(Section, "SteamInfo", true,
            "Keel's Mods menu page reads titles, texts, pictures and change notes of your Workshop mods from Steam's public pages while it is open " +
            "(it sends only the items' ids). Off: only what the mods' folders say.");
        ModsMenuPage.Install();
        host.AddOptions(Section, Options);
        host.EveryFrame(ModsMenuPage.Tick);
        host.Mods.OfferSort(() => UsePage.Value, ModsMenuPage.OpenSort);
    }

    private static void Options(IOptionsRows rows)
    {
        rows.Check("Use Keel's Mods menu", UsePage.Value, on => UsePage.Value = on,
            "Search, filters, what each mod needs, change notes and Workshop pages. Off: the game's own page. Applies when you open the Mods menu.");
        rows.Check("Load pictures and texts from Steam there", SteamInfo.Value, on => SteamInfo.Value = on,
            "Only while the Mods menu is open, from Steam's public Workshop pages. Off: only what the mods' folders say.");
    }
}
