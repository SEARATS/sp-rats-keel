using System.Collections.Generic;
using System.Linq;

namespace SeaPowerKeel.Discovery;

/// <summary>What Keel says about a mod list that is not whole. Facts, no prose; the box's top bar already says Keel.</summary>
internal static class ModListText
{
    private const int NamesInNote = 5;

    /// <summary>Restore (0), Keep this list (1).</summary>
    public static string Lost(int wereOn, int lost) => string.Join("\n",
        "Most of your mods are off or gone from the mod list",
        "",
        $"On at the last start with Keel:  {wereOn} mods",
        $"Now off or gone:  {lost}",
        "Changed while Keel was not running",
        "",
        "Restore: puts the list back, order and ticks, then restarts the game.",
        "Keep this list: it stays as it is now.");

    /// <summary>Most of the mods that are on are missing: worth a box. Fewer are a line in the report.</summary>
    public static bool WorthABox(int missing, int on) =>
        missing > 0 && (missing == on || (missing >= ModListGuard.FewestLost && missing * 2 >= on));

    /// <summary>OK (0), Restart (1).</summary>
    public static string Missing(int missing, int on, int notReady, bool steam) => string.Join("\n",
        "Workshop mods missing in this start",
        "",
        $"Missing:  {missing} of {on} mods that are switched on",
        $"Reason:  {Reason(notReady, steam)}",
        "Your mod list:  kept, order and ticks",
        "",
        $"{Do(notReady, steam)} No need to sort or subscribe again.");

    public static string MissingNote(IList<string> names, int on, int notReady, bool steam)
    {
        string more = names.Count > NamesInNote ? $" and {names.Count - NamesInNote} more" : "";
        return $"{names.Count} of {on} Workshop mods that are on are missing in this start: {string.Join(", ", names.Take(NamesInNote))}{more}. " +
               $"{Capital(Reason(notReady, steam))}. They keep their place and tick in your mod list. {Do(notReady, steam)}";
    }

    private static string Reason(int notReady, bool steam) =>
        !steam ? "the game has no connection to Steam"
        : notReady > 0 ? $"Steam has not finished downloading {notReady} of them"
        : "Steam had them ready only after the game made its list";

    private static string Do(int notReady, bool steam) =>
        !steam ? "Start Steam, then restart the game."
        : notReady > 0 ? "Let Steam finish its downloads, then restart the game."
        : "Restart the game to load them.";

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);
}
