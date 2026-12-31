using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.UI;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class ModProfilesTests
{
    private static bool IsLoader(string path, (string Dir, bool On, ulong Id) mod) =>
        ModProfiles.IsLoader(path, mod, "StreamingAssets", "steamapps/workshop/content/1286220");

    [Fact]
    public void Keep_only_the_actual_loader_on()
    {
        const string path = "steamapps/workshop/content/1286220/3835527459/SeaPowerKeel.dll";
        Assert.False(IsLoader(path, ("content", false, 0)));
        Assert.True(IsLoader(path, ("", false, 3835527459)));
        Assert.True(IsLoader("StreamingAssets/Local/SeaPowerKeel.dll", ("Local", false, 0)));
        Assert.True(IsLoader("StreamingAssets/Local/SeaPowerKeel.dll", ("local", false, 0)));
    }

    [Theory]
    [InlineData("steamapps/workshop/content/1286220/3835527459/SeaPowerKeel.dll", true)]
    [InlineData("StreamingAssets/3835527459/SeaPowerKeel.dll", false)]
    [InlineData("steamapps/workshop/content/1286220/3835527459/plugins/SeaPowerKeel.dll", true)]
    [InlineData("StreamingAssets/3835527459/plugins/SeaPowerKeel.dll", false)]
    public void Keep_only_the_loader_when_two_folders_share_a_name(string path, bool workshop)
    {
        var profile = new[] { ("3835527459", false, 3835527459UL), ("3835527459", false, 0UL), ("plugins", false, 0UL) };
        var result = ModProfiles.Apply(profile, profile, mod => IsLoader(path, mod));

        Assert.Equal(workshop, result[0].On);
        Assert.Equal(!workshop, result[1].On);
        Assert.False(result[2].On);
    }

    private static readonly string[] Settings =
    {
        "[Options]", "Volume=1",
        "[LoadOrder]", "Mod1Directory=11,True,11", "Mod2Directory=22,True,22", "NumberOfModFiles=2",
        "[LoadOrderProfile_Vanilla+]", "Mod1Directory=11,True,11", "Mod2Directory=22,False,22", "NumberOfModFiles=2",
        "[LoadOrderProfile_Cold War 1985]", "Mod1Directory=22,True,22", "Mod2Directory=L,True,0", "Mod3Directory=99,True,99", "NumberOfModFiles=2",
        "[LoadOrderProfile_]", "NumberOfModFiles=0",
    };

    // "11 22- L" = Workshop item 11 on, item 22 off, the local folder L on.
    private static List<(string Dir, bool On, ulong Id)> Mods(string list) =>
        list.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m =>
        {
            string name = m.TrimEnd('-');
            return (name, !m.EndsWith('-'), ulong.TryParse(name, out ulong id) ? id : 0);
        }).ToList();

    private static string Text(IEnumerable<(string Dir, bool On, ulong Id)> mods) => string.Join(" ", mods.Select(m => m.Dir + (m.On ? "" : "-")));

    [Fact]
    public void Profiles_are_read_by_name_with_their_own_mods()
    {
        List<(string Name, List<(string Dir, bool On, ulong Id)> Mods)> profiles = ModProfiles.Read(Settings);

        Assert.Equal(new[] { "Cold War 1985", "Vanilla+" }, profiles.Select(p => p.Name));
        Assert.Equal("22 L", Text(profiles[0].Mods));       // the count in the file decides, as for the mod list
        Assert.Equal("11 22-", Text(profiles[1].Mods));
    }

    [Fact]
    public void The_mod_list_itself_is_no_profile() => Assert.Equal("11 22", Text(ModFolders.ParseLoadOrder(Settings)));

    [Fact]
    public void Names_that_differ_only_in_case_are_two_profiles()
    {
        string[] settings = { "[LoadOrderProfile_a]", "Mod1Directory=11,True,11", "NumberOfModFiles=1", "[LoadOrderProfile_A]", "Mod1Directory=22,True,22", "NumberOfModFiles=1" };

        Assert.Equal(new[] { "11", "22" }, ModProfiles.Read(settings).Select(p => Text(p.Mods)).OrderBy(x => x));
    }

    [Theory]
    [InlineData("33 11 22-", "11 22 33", "33 11 22-")]      // the profile's order and ticks
    [InlineData("11", "11 22 33-", "11 22- 33-")]           // mods it does not know go off, below it
    [InlineData("11 77", "11", "11 77")]                    // one Steam may still be downloading stays in
    [InlineData("11", "K 11", "11 K")]                      // Keel stays on when the profile does not know it
    [InlineData("K- 11", "K 11", "K 11")]                   // and when it is off there
    public void A_profile_loads_as_in_the_mods_menu(string profile, string now, string loaded) =>
        Assert.Equal(loaded, Text(ModProfiles.Apply(Mods(profile), Mods(now), m => m.Dir == "K")));

    [Theory]
    [InlineData("11 22", "11 33- 22", true)]                // where an off mod stands does not matter
    [InlineData("11 22", "22 11", false)]
    [InlineData("11 22", "11", false)]
    [InlineData("", "11-", true)]
    public void The_same_mods_need_no_second_load(string a, string b, bool same) => Assert.Equal(same, ModProfiles.SameMods(Mods(a), Mods(b)));

    [Fact]
    public void Loading_a_profile_leaves_the_saved_profiles_in_the_file()
    {
        string text = ModListGuard.WithList(string.Join("\n", Settings), Mods("22 11-"));

        Assert.Equal("22 11-", Text(ModFolders.ParseLoadOrder(text.Split('\n'))));
        Assert.Equal(ModProfiles.Read(Settings).Select(p => Text(p.Mods)), ModProfiles.Read(text.Split('\n')).Select(p => Text(p.Mods)));
    }

    [Fact]
    public void The_note_names_what_the_profile_switched_off()
    {
        Assert.Equal("Mod profile \"A\": 3 mods on.", ModListText.ProfileNote("A", 3, new List<string>()));
        Assert.Contains("switched off: Topo, Radio.", ModListText.ProfileNote("A", 3, new List<string> { "Topo", "Radio" }));
    }

    [Fact]
    public void Only_a_mod_that_is_not_installed_any_more_is_gone()
    {
        ModFolder Folder(string name, ulong id = 0) => new() { Name = name, Path = name, SteamId = id };
        ModFolder on = Folder("On"), off = Folder("11", 11), offLocal = Folder("KitEarly"), removed = Folder("22", 22);
        Dictionary<string, SeenMod> Seen(params ModFolder[] mods) =>
            mods.ToDictionary(WhatsNew.KeyOf, m => new SeenMod { Key = WhatsNew.KeyOf(m), Name = m.Name, Stamp = "" });
        Dictionary<string, SeenMod> last = Seen(on, off, offLocal, removed), now = Seen(on);

        HashSet<string> parked = WhatsNew.Parked(new[] { on, off, offLocal }, new[] { on });
        WhatsNew.KeepParked(last, now, parked);

        Assert.DoesNotContain(WhatsNew.KeyOf(on), parked);
        NewsItem gone = Assert.Single(WhatsNew.Compare(last, now, new List<ModFolder> { on }));
        Assert.Equal((NewsKind.Gone, "22"), (gone.Kind, gone.Name));
        Assert.Empty(WhatsNew.Compare(now, Seen(on, off, offLocal), new List<ModFolder> { on, off, offLocal }));
    }

    [Fact]
    public void A_mod_of_another_profile_is_not_gone_and_an_update_meanwhile_is_news()
    {
        SeenMod Seen(string version) => new() { Key = "11", Name = "Radio", Stamp = "", Versions = { ["radio"] = version } };
        var last = new Dictionary<string, SeenMod> { ["11"] = Seen("1.0") };
        var without = new Dictionary<string, SeenMod>();

        WhatsNew.KeepParked(last, without, new[] { "11" });

        Assert.Empty(WhatsNew.Compare(last, without, new List<ModFolder>()));
        Assert.Empty(WhatsNew.Compare(without, new Dictionary<string, SeenMod> { ["11"] = Seen("1.0") }, new List<ModFolder>()));
        Assert.Equal(NewsKind.Updated, Assert.Single(WhatsNew.Compare(without, new Dictionary<string, SeenMod> { ["11"] = Seen("1.1") }, new List<ModFolder>())).Kind);
    }
    [Fact]
    public void The_start_choice_reads_and_writes_both_settings()
    {
        (string at, string name) now = (ModProfiles.Default, "B");
        var start = new ProfileStart(new[] { "A", "B" }, () => now, (at, name) => now = (at, name));
        Assert.Equal(3, start.Selected);
        start.Choose(1);
        Assert.Equal((ModProfiles.Ask, "B"), now);
        start.Choose(2);
        Assert.Equal((ModProfiles.Default, "A"), now);
        now.name = "gone";
        Assert.Equal(-1, start.Selected);
    }

    [Fact]
    public void The_choice_at_the_start_follows_saved_and_renamed_profiles()
    {
        var names = new List<string> { "Old" };
        (string atStart, string profile) set = (ModProfiles.Default, "Old");
        var start = new ProfileStart(names, () => set, (atStart, profile) => set = (atStart, profile));
        Assert.Equal(2, start.Selected);

        names[0] = "New";
        start.Renamed("Old", "New");
        Assert.Equal((ModProfiles.Default, "New"), set);
        Assert.Equal(2, start.Selected);

        names.Add("Second");
        Assert.Equal("Always: Second", start.Choices[3]);
        start.Renamed("Second", "Third");
        Assert.Equal("New", set.profile);
    }
}
