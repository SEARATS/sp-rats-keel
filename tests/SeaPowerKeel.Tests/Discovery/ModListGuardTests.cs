using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class ModListGuardTests
{
    // "11 22- L" = Workshop item 11 on, item 22 off, the local folder L on.
    private static List<(string Dir, bool On, ulong Id)> Mods(string list) =>
        list.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m =>
        {
            string name = m.TrimEnd('-');
            return (name, !m.EndsWith('-'), ulong.TryParse(name, out ulong id) ? id : 0);
        }).ToList();

    private static string Text(IEnumerable<(string Dir, bool On, ulong Id)> mods) => string.Join(" ", mods.Select(m => m.Dir + (m.On ? "" : "-")));

    private static string Merge(string saved, string written, params string[] gone) =>
        Text(ModListGuard.Merge(Mods(saved), Mods(written), m => gone.Contains(m.Dir)));

    [Theory]
    [InlineData("11 22 33 44", "11 44", "11 22 33 44")]             // two in the middle
    [InlineData("11 22 33", "33", "11 22 33")]                       // the top ones
    [InlineData("11 22 33", "11", "11 22 33")]                       // the bottom ones
    [InlineData("11 22- 33", "33", "11 22- 33")]                     // an off mod stays off
    [InlineData("11 22 33", "", "11 22 33")]                         // Steam had nothing: all of them
    public void Mods_the_game_did_not_know_come_back_to_their_place(string saved, string written, string whole) =>
        Assert.Equal(whole, Merge(saved, written));

    [Fact]
    public void The_players_new_order_and_ticks_win()
    {
        // 33 moved to the top and 11 switched off; 22, not listed, follows the mod it stood below.
        Assert.Equal("33 11- 22", Merge("11 22 33", "33 11-"));
    }

    [Fact]
    public void New_mods_stay_where_the_game_put_them() => Assert.Equal("11 22 33 99-", Merge("11 22 33", "11 33 99-"));

    [Fact]
    public void A_mod_that_is_really_gone_stays_out() => Assert.Equal("11 33", Merge("11 22 33", "11 33", "22"));

    [Fact]
    public void A_whole_list_is_not_changed() => Assert.Equal("22 11- L", Merge("11 22 L", "22 11- L"));

    [Fact]
    public void A_local_folder_is_not_the_workshop_item_of_the_same_name()
    {
        var saved = new List<(string, bool, ulong)> { ("11", true, 11), ("11", true, 0) };
        var written = new List<(string, bool, ulong)> { ("11", true, 0) };

        Assert.Equal(2, ModListGuard.Merge(saved, written, _ => false).Count);
    }

    [Fact]
    public void Unticking_every_listed_mod_also_switches_off_the_ones_that_were_not_listed() =>
        Assert.Equal("11- 22- 33-", Merge("11 22 33", "11- 33-"));

    [Fact]
    public void Unticking_the_only_listed_mod_leaves_the_others_on() =>
        Assert.Equal("11- 22 33 44", Merge("11 22 33 44", "11-"));

    [Theory]
    [InlineData("11 22 33 44", "11-", "11- 22- 33- 44-")]            // one of four was there
    [InlineData("11 22 33", "", "11- 22- 33-")]                      // none was
    [InlineData("11 22- 33", "33-", "11- 22- 33-")]
    public void Disable_all_mods_switches_off_every_mod_however_few_were_listed(string saved, string written, string whole) =>
        Assert.Equal(whole, Text(ModListGuard.Merge(Mods(saved), Mods(written), _ => false, disableAll: true)));

    // "Keel had these on" against the list the game saved since, and the ones that must not start.
    [Theory]
    [InlineData("11 22 L", "11- 22- L-", "11 22 L")]                 // Disable All Mods
    [InlineData("11 22 L", "11- 22 L", "11")]                        // the version question switches off one
    [InlineData("11 22 L", "L- 22 11", "L")]                         // another order is no switching off
    [InlineData("11 22 L", "11 22 L", "")]
    [InlineData("11 22 L", "22-", "22")]                             // one the list does not name stays on
    [InlineData("11 22 L", "", "")]                                  // a list that could not be read changes nothing
    [InlineData("11", "11 11-", "")]                                 // named twice: the first line counts, as in the game
    public void What_is_switched_off_while_the_game_loads_is_known(string on, string saved, string off)
    {
        List<ModFolder> folders = Mods(on).Select(m => new ModFolder { Name = m.Dir, SteamId = m.Id, Enabled = true }).ToList();

        Assert.Equal(off, string.Join(" ", ModListGuard.SwitchedOff(folders, Mods(saved)).Select(f => f.Name)));
    }

    // Steam's item states: 0 = none, 1 = subscribed, 4 = installed. The account's list is null when it could not be read.
    [Theory]
    [InlineData(0u, "22 33", true)]                                  // both answers say so
    [InlineData(4u, "22 33", true)]                                  // unsubscribed, still on disk
    [InlineData(null, "22 33", false)]                               // the state lookup failed
    [InlineData(0u, null, false)]                                    // the list could not be read
    [InlineData(0u, "", false)]                                      // Steam lists nothing at all
    [InlineData(0u, "11 22", false)]                                 // the answers disagree
    [InlineData(1u, "22 33", false)]
    [InlineData(null, null, false)]
    public void Only_a_clear_answer_from_steam_makes_an_item_unsubscribed(uint? state, string subscriptions, bool unsubscribed) =>
        Assert.Equal(unsubscribed, SteamItems.NotSubscribed(11, state,
            () => subscriptions?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ulong.Parse).ToList()));

    [Theory]
    [InlineData("11 22 33 44 55", "11", true)]                       // four of five gone
    [InlineData("11 22 33 44 55", "11 22- 33- 44-", true)]           // still listed, but off
    [InlineData("11 22 33 44 55", "", true)]
    [InlineData("11 22 33 44 55 66 77 88", "44 55 66 77 88", false)] // three of eight: a change like any other
    [InlineData("11 22", "", false)]                                 // two mods are no list to worry about
    [InlineData("11 22- 33- 44-", "11", false)]                      // only switched-off ones are gone
    [InlineData("11 22 33", "33 22 11", false)]                      // another order is no loss
    public void A_lost_list_is_most_of_the_mods_that_were_on(string copy, string now, bool lost) =>
        Assert.Equal(lost, ModListGuard.LooksLost(Mods(copy), Mods(now)));

    [Fact]
    public void Restoring_keeps_what_was_switched_on_or_added_since()
    {
        List<(string Dir, bool On, ulong Id)> restored = ModListGuard.Restored(Mods("11 22- 33 L"), Mods("99 22 33-"));

        Assert.Equal("11 22 33 L 99", Text(restored));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void The_list_is_written_into_its_section_only(string newline)
    {
        string settings = string.Join(newline, "[Audio]", "Volume=3", "[LoadOrder]", "Mod1Directory=11,True,11", "NumberOfModFiles=1", "",
                                      "[LoadOrderProfile_Red]", "Mod1Directory=77,True,77", "NumberOfModFiles=1", "");

        string result = ModListGuard.WithList(settings, Mods("11 22-"));

        Assert.Equal(string.Join(newline, "[Audio]", "Volume=3", "[LoadOrder]", "Mod1Directory=11,True,11", "Mod2Directory=22,False,22", "NumberOfModFiles=2", "",
                                 "[LoadOrderProfile_Red]", "Mod1Directory=77,True,77", "NumberOfModFiles=1", ""), result);
    }

    [Fact]
    public void A_shorter_list_leaves_no_old_lines_behind()
    {
        string settings = ModListGuard.WithList("", Mods("11 22 33"));

        Assert.DoesNotContain("Mod2Directory", ModListGuard.WithList(settings, Mods("11")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[Audio]\nVolume=3\n\n")]
    [InlineData("; a comment")]
    public void Settings_without_a_list_get_one_the_game_can_read(string settings)
    {
        string result = ModListGuard.WithList(settings, Mods("11 22- L"));

        Assert.Equal("11 22- L", Text(ModFolders.ParseLoadOrder(result.Split('\n'))));
        Assert.StartsWith(settings.TrimEnd(), result);
    }

    [Theory]
    [InlineData(18, 21, true)]
    [InlineData(1, 1, true)]
    [InlineData(2, 2, true)]
    [InlineData(2, 4, false)]
    [InlineData(3, 21, false)]
    [InlineData(0, 0, false)]
    public void Only_a_mostly_missing_list_gets_a_box(int missing, int on, bool box) => Assert.Equal(box, ModListText.WorthABox(missing, on));

    [Fact]
    public void The_note_names_five_mods_and_counts_the_rest()
    {
        string note = ModListText.MissingNote(new[] { "A", "B", "C", "D", "E", "F", "G" }, 21, 7, steam: true);

        Assert.StartsWith("7 of 21 Workshop mods that are on are missing in this start: A, B, C, D, E and 2 more. Steam has not finished", note);
    }

    [Fact]
    public void The_switched_off_note_tells_what_did_not_start_from_what_was_running_already()
    {
        Assert.Equal("Switched off while the game was loading, so Keel did not start: A, B.",
                     ModListText.SwitchedOffNote(new[] { "A", "B" }, Array.Empty<string>()));
        Assert.Equal("Switched off while the game was loading, but at work before that: C. Fully gone only after a restart.",
                     ModListText.SwitchedOffNote(Array.Empty<string>(), new[] { "C" }));
        Assert.Contains("did not start: A. Switched off while the game was loading, but at work before that: C.",
                        ModListText.SwitchedOffNote(new[] { "A" }, new[] { "C" }));
        Assert.Equal("", ModListText.SwitchedOffNote(Array.Empty<string>(), Array.Empty<string>()));
    }

    [Theory]
    [InlineData(false, 3, "no connection to Steam", "Start Steam")]
    [InlineData(true, 3, "not finished downloading 3", "Let Steam finish")]
    [InlineData(true, 0, "only after the game made its list", "Restart the game")]
    public void The_box_says_why_and_what_to_do(bool steam, int notReady, string why, string what)
    {
        string text = ModListText.Missing(3, 3, notReady, steam);

        Assert.Contains(why, text);
        Assert.Contains(what, text);
    }
}
