using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;

namespace SeaPowerKeel.ModsMenu;

/// <summary>
/// "When the game starts" as one list to choose from: keep the mod list, ask, or one profile for every start. Two settings behind it;
/// Keel's Options tab and its Mods menu show the same list.
/// </summary>
internal sealed class ProfileStart
{
    private readonly List<string> names;
    private readonly Func<(string atStart, string profile)> read;
    private readonly Action<string, string> write;

    public ProfileStart(IEnumerable<string> names, Func<(string atStart, string profile)> read, Action<string, string> write)
    {
        this.names = names.ToList();
        this.read = read;
        this.write = write;
    }

    public List<string> Choices => new[] { "Keep my mod list", "Ask me which profile" }.Concat(names.Select(n => "Always: " + n)).ToList();

    /// <summary>The choice in use; -1 when it is a profile that is gone.</summary>
    public int Selected
    {
        get
        {
            (string atStart, string profile) = read();
            return atStart == ModProfiles.Ask ? 1 : atStart != ModProfiles.Default ? 0 : names.Contains(profile) ? names.IndexOf(profile) + 2 : -1;
        }
    }

    public void Choose(int choice) =>
        write(choice == 0 ? ModProfiles.Keep : choice == 1 ? ModProfiles.Ask : ModProfiles.Default, choice >= 2 ? names[choice - 2] : read().profile);
}
