using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class MissingModsTests
{
    private static readonly RequiredItem Rigging = new() { WorkshopId = 77, PluginId = "x.rigging", Name = "Rigging" };

    private static List<MissingMod> Find(IList<ModFolder> enabled, params PluginEntry[] all) =>
        MissingMods.Find(enabled, all, Fakes.None(), f => f.Name.StartsWith("asks") ? new[] { Rigging } : Array.Empty<RequiredItem>());

    private static PluginEntry Waiting(ModFolder folder, string min = null)
    {
        PluginEntry p = Fakes.Plugin("m." + folder.Name, folder: folder).Needs("x.rigging", min);
        p.MissingItem = Rigging;
        p.Stop(PluginState.NotStarted, "Needs it");
        return p;
    }

    private static PluginEntry Library(ModFolder folder, string version, PluginState state = PluginState.Running)
    {
        PluginEntry p = Fakes.Plugin("x.rigging", version: version, folder: folder);
        p.State = state;
        return p;
    }

    [Fact]
    public void A_mod_kept_out_for_a_missing_item_names_it()
    {
        ModFolder mod = Fakes.Folder("asks");
        MissingMod m = Assert.Single(Find(new[] { mod }, Waiting(mod)));
        Assert.Same(Rigging, m.Item);
        Assert.True(m.Stops);
        Assert.False(m.TooOld);
        Assert.Equal(new[] { "m.asks" }, m.NeededBy);
    }

    [Fact]
    public void A_mod_that_only_brings_data_names_it_too()
    {
        MissingMod m = Assert.Single(Find(new[] { Fakes.Folder("asks") }));
        Assert.False(m.Stops);
        Assert.Equal(new[] { "asks" }, m.NeededBy);
    }

    [Fact]
    public void Several_mods_waiting_for_one_item_are_one_entry()
    {
        ModFolder a = Fakes.Folder("asks-a"), b = Fakes.Folder("asks-b", 1);
        MissingMod m = Assert.Single(Find(new[] { a, b }, Waiting(a), Waiting(b)));
        Assert.Equal(2, m.NeededBy.Count);
    }

    [Fact]
    public void A_version_that_is_too_old_says_both_versions()
    {
        ModFolder mod = Fakes.Folder("asks"), lib = Fakes.Folder("lib", 1);
        MissingMod m = Assert.Single(Find(new[] { mod, lib }, Waiting(mod, "1.1.0"), Library(lib, "1.0.1")));
        Assert.True(m.TooOld);
        Assert.Equal("1.0.1", m.Here);
        Assert.Equal("1.1.0 or newer", m.Wanted);
    }

    [Fact]
    public void A_new_enough_version_that_does_not_start_is_not_missing()
    {
        ModFolder mod = Fakes.Folder("asks"), lib = Fakes.Folder("lib", 1);
        Assert.Empty(Find(new[] { mod, lib }, Waiting(mod, "1.0"), Library(lib, "1.1", PluginState.Failed)));
    }

    [Fact]
    public void A_copy_inside_another_mod_is_enough()
    {
        ModFolder mod = Fakes.Folder("asks"), other = Fakes.Folder("other", 1);
        Assert.Empty(Find(new[] { mod, other }, Library(other, "1.1")));
    }

    [Fact]
    public void A_copy_in_a_folder_that_is_off_is_not()
    {
        ModFolder off = Fakes.Folder("lib", 1, enabled: false);
        Assert.Single(Find(new[] { Fakes.Folder("asks") }, Library(off, "1.1", PluginState.Skipped)));
    }

    [Fact]
    public void The_item_itself_or_a_plugin_started_without_Keel_is_enough()
    {
        ModFolder mod = Fakes.Folder("asks"), item = Fakes.Folder("77", 1);
        item.SteamId = 77;
        Assert.Empty(Find(new[] { mod, item }));
        Assert.Empty(MissingMods.Find(new[] { mod }, new PluginEntry[0], new HashSet<string> { "x.rigging" }, _ => new[] { Rigging }));
    }

    private static MissingMod Missing(string name, string here, params string[] neededBy)
    {
        var m = new MissingMod { Item = new RequiredItem { WorkshopId = 5, PluginId = "p", Name = name }, Here = here, Wanted = here == null ? null : "1.1.0 or newer", Stops = true };
        m.NeededBy.AddRange(neededBy);
        return m;
    }

    [Fact]
    public void The_question_names_the_mod_who_needs_it_and_the_versions()
    {
        string one = MissingModsText.Question(new[] { Missing("Rigging", null, "Radio") });
        Assert.StartsWith("Rigging is missing\n\nNeeded by:  Radio\n", one);
        Assert.Contains("Get it: Keel gets it from the Steam Workshop and switches it on.", one);

        string old = MissingModsText.Question(new[] { Missing("Rigging", "1.0.1", "Radio") });
        Assert.StartsWith("Rigging is too old for your mods", old);
        Assert.Contains("1.0.1 is here, 1.1.0 or newer is needed", old);
        Assert.Contains("Update it: ", old);
    }

    [Fact]
    public void A_long_list_is_cut_and_says_so()
    {
        string text = MissingModsText.Question(Enumerable.Range(1, 7).Select(i => Missing("Lib " + i, null, "A", "B", "C", "D")).ToList());
        Assert.StartsWith("7 mods that your mods need", text);
        Assert.Contains("Lib 5  -  needed by A, B, C and 1 more", text);
        Assert.DoesNotContain("Lib 6", text);
        Assert.Contains("and 2 more", text);
        Assert.Contains("Get all: ", text);
    }

    [Fact]
    public void Data_requirements_keep_the_card_amber_until_cleared()
    {
        var progress = new SeaPowerKeel.Loading.Progress(() => 1);
        var before = progress.RefreshSummary(null);
        Assert.False(before.HasProblems);
        progress.SetUnmetItems(2);
        var pending = progress.RefreshSummary(before);
        Assert.True(pending.HasProblems);
        Assert.Contains("2 unmet requirements", pending.SummaryLine(null));
        Assert.Equal(progress.Take(0).SummaryLine(null), pending.SummaryLine(null));
        Assert.StartsWith("Restart", pending.SummaryLine("Restart"));
        Assert.Same(pending, progress.RefreshSummary(pending));
        progress.SetUnmetItems(0);
        Assert.False(progress.RefreshSummary(pending).HasProblems);
    }

    [Fact]
    public void Same_title_items_have_distinct_notes_and_prompts()
    {
        var a = new MissingMod { Item = new RequiredItem { Name = "Library", WorkshopId = 11 } };
        var b = new MissingMod { Item = new RequiredItem { Name = "Library", WorkshopId = 12 } };
        Assert.NotEqual(MissingModsText.Note(a), MissingModsText.Note(b));
        string text = MissingModsText.Question(new[] { a, b });
        Assert.Contains("Library (11)", text);
        Assert.Contains("Library (12)", text);
    }

    [Fact]
    public void An_item_that_arrived_is_on_and_above_the_others()
    {
        var list = new List<(string Dir, bool On, ulong Id)> { ("a", true, 1), ("b", false, 2), ("local", false, 0) };
        Assert.Equal(new[] { ("9", true, 9UL), ("a", true, 1UL), ("b", true, 2UL), ("local", false, 0UL) }, ModListGuard.WithItemsOn(list, new ulong[] { 2, 9 }));
    }
}
