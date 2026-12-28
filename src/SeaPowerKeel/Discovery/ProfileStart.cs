using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Contract;

namespace SeaPowerKeel.Discovery;

/// <summary>
/// "When the game starts" as one list to choose from: keep the mod list, ask, or one profile for every start. Two settings behind it;
/// Keel's Options tab and its Mods menu show the same list.
/// </summary>
internal sealed class ProfileStart : IStartChoice
{
    private readonly IEnumerable<string> profiles;       // the menu's own collection: a profile saved a moment ago is in it
    private readonly Func<(string atStart, string profile)> read;
    private readonly Action<string, string> write;

    public ProfileStart(IEnumerable<string> names, Func<(string atStart, string profile)> read, Action<string, string> write)
    {
        profiles = names;
        this.read = read;
        this.write = write;
    }

    private List<string> Names => profiles.ToList();

    public IList<string> Choices => new[] { "Keep my mod list", "Ask me which profile" }.Concat(profiles.Select(n => "Always: " + n)).ToList();

    /// <summary>The choice in use; -1 when it is a profile that is gone.</summary>
    public int Selected
    {
        get
        {
            (string atStart, string profile) = read();
            return atStart == ModProfiles.Ask ? 1 : atStart != ModProfiles.Default ? 0 : Names.IndexOf(profile) is >= 0 and int i ? i + 2 : -1;
        }
    }

    public void Choose(int choice) =>
        write(choice == 0 ? ModProfiles.Keep : choice == 1 ? ModProfiles.Ask : ModProfiles.Default, choice >= 2 ? Names[choice - 2] : read().profile);

    /// <summary>The profile every start uses keeps its place under its new name.</summary>
    public void Renamed(string old, string name)
    {
        (string atStart, string profile) = read();
        if (profile == old)
            write(atStart, name);
    }
}
