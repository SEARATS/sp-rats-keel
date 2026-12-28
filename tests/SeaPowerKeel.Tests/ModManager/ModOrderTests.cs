using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.ModManager;
using Xunit;

namespace SeaPowerKeel.Tests.ModManager;

public class ModOrderTests
{
    private static ModEntry Mod(ulong id, bool on, params ulong[] needs)
    {
        var mod = new ModEntry { SteamId = id, Name = "Mod " + id, Folder = id.ToString(), On = on };
        mod.Needs.AddRange(needs.Select(n => new Need { WorkshopId = n }));
        return mod;
    }

    private static ulong[] Ids(IEnumerable<ModEntry> mods) => mods.Select(m => m.SteamId).ToArray();

    [Fact]
    public void Says_what_is_missing_off_or_below()
    {
        var mods = new List<ModEntry> { Mod(1, true, 2, 3, 9), Mod(2, true), Mod(3, false) };
        Assert.Equal(new[] { IssueKind.Below, IssueKind.Off, IssueKind.Missing }, ModOrder.Issues(mods).Select(i => i.Kind));
        Assert.Equal("Needs Mod 3, which is off", ModOrder.Issues(mods)[1].Text);
        Assert.Equal("Needs Workshop item 9, which is not installed", ModOrder.Issues(mods)[2].Text);
    }

    [Fact]
    public void A_mod_that_is_off_has_no_issues() => Assert.Empty(ModOrder.Issues(new List<ModEntry> { Mod(1, false, 9) }));

    [Fact]
    public void Sort_moves_only_what_is_needed_and_keeps_the_rest()
    {
        var mods = new List<ModEntry> { Mod(5, true), Mod(1, true, 3), Mod(4, true), Mod(3, true, 2), Mod(2, true), Mod(6, false) };
        ModPlan plan = ModOrder.Sort(mods);
        Assert.Equal(new ulong[] { 5, 2, 3, 1, 4, 6 }, Ids(plan.Order));
        Assert.Equal(new ulong[] { 2, 3 }, plan.MoveUp.Select(m => m.mod.SteamId));
        Assert.Empty(plan.TurnOn);
        Assert.Empty(ModOrder.Issues(plan.Order));
    }

    [Fact]
    public void A_list_in_order_stays_as_it_is()
    {
        var mods = new List<ModEntry> { Mod(2, true), Mod(7, true), Mod(1, true, 2) };
        ModPlan plan = ModOrder.Sort(mods);
        Assert.True(plan.ChangesNothing);
        Assert.Equal(Ids(mods), Ids(plan.Order));
    }

    [Fact]
    public void Sort_leaves_a_switched_off_dependency_where_it_is()
    {
        var mods = new List<ModEntry> { Mod(1, true, 2), Mod(2, false) };
        Assert.True(ModOrder.Sort(mods).ChangesNothing);
    }

    [Fact]
    public void Fix_switches_on_the_whole_chain_and_names_the_missing()
    {
        var mods = new List<ModEntry> { Mod(1, true, 2), Mod(2, false, 3, 9), Mod(3, false) };
        ModPlan plan = ModOrder.Fix(mods);
        Assert.Equal(new ulong[] { 2, 3 }, plan.TurnOn.Select(t => t.mod.SteamId));
        Assert.Equal(new ulong[] { 3, 2, 1 }, Ids(plan.Order));
        Assert.Equal(9ul, Assert.Single(plan.Missing).Need.WorkshopId);
        Assert.False(mods[1].On);       // a plan changes nothing itself
    }

    // A mod with code: the plugin id is "p" and its number, "after" are the numbers it loads after.
    private static ModEntry Code(ulong id, params ulong[] after)
    {
        ModEntry mod = Mod(id, true);
        mod.Code.Add(new ModCode { Id = "p" + id });
        mod.LoadsAfter.UnionWith(after.Select(a => "p" + a));
        return mod;
    }

    [Fact]
    public void Sort_follows_an_optional_order()
    {
        var mods = new List<ModEntry> { Code(1, 2, 9), Mod(5, true), Code(2) };
        Issue issue = Assert.Single(ModOrder.Issues(mods));      // 9 is not there: optional, so no word about it
        Assert.Equal((IssueKind.Order, "Better below Mod 2: it loads after that mod", false), (issue.Kind, issue.Text, issue.CanGet));
        ModPlan plan = ModOrder.Sort(mods);
        Assert.Equal(new ulong[] { 2, 1, 5 }, Ids(plan.Order));
        Assert.Equal((2ul, 1ul, false), plan.MoveUp.Select(m => (m.mod.SteamId, m.other.SteamId, m.needed)).Single());
        Assert.Empty(ModOrder.Issues(plan.Order));
    }

    [Fact]
    public void An_optional_order_is_no_need()
    {
        var mods = new List<ModEntry> { Code(1, 2), Code(2) };
        mods[1].On = false;
        Assert.Empty(ModOrder.Issues(mods));
        Assert.True(ModOrder.Fix(mods).ChangesNothing);
        Assert.Empty(ModOrder.NeededBy(mods, mods[1]));
    }

    [Fact]
    public void A_need_wins_over_an_optional_order_the_other_way_round()
    {
        var mods = new List<ModEntry> { Code(2, 1), Code(1) };
        mods[1].Needs.Add(new Need { WorkshopId = 2 });
        Assert.Empty(ModOrder.Issues(mods));
        Assert.True(ModOrder.Sort(mods).ChangesNothing);
        Assert.Equal(new ulong[] { 2, 1 }, Ids(ModOrder.Sort(new List<ModEntry> { mods[1], mods[0] }).Order));
    }

    [Fact]
    public void An_optional_order_in_a_circle_is_left_alone()
    {
        var mods = new List<ModEntry> { Code(1, 2), Code(2, 3), Code(3, 1) };
        Assert.Empty(ModOrder.Issues(mods));
        Assert.True(ModOrder.Sort(mods).ChangesNothing);
    }

    [Fact]
    public void What_is_needed_and_declared_is_named_once()
    {
        var mods = new List<ModEntry> { Code(1, 2), Code(2) };
        mods[0].Needs.Add(new Need { WorkshopId = 2 });
        Assert.Equal(IssueKind.Below, Assert.Single(ModOrder.Issues(mods)).Kind);
    }

    [Fact]
    public void Mods_that_need_each_other_end_the_walk()
    {
        var mods = new List<ModEntry> { Mod(1, true, 2), Mod(2, true, 1) };
        Assert.Equal(2, ModOrder.Sort(mods).Order.Count);
        Assert.Equal(new ulong[] { 2 }, Ids(ModOrder.NeededBy(mods, mods[0])));
    }

    [Fact]
    public void Needed_by_goes_through_other_mods()
    {
        var mods = new List<ModEntry> { Mod(1, true), Mod(2, true, 1), Mod(3, true, 2), Mod(4, false, 1) };
        Assert.Equal(new ulong[] { 2, 3 }, Ids(ModOrder.NeededBy(mods, mods[0])));
    }

    [Fact]
    public void A_local_copy_counts_by_plugin_or_name_and_the_copy_that_is_on_wins()
    {
        ModEntry off = Mod(2, false), local = Mod(0, true);
        local.Name = "Library";
        local.Code.Add(new ModCode { Id = "lib" });
        var mods = new List<ModEntry> { off, local, Mod(1, true) };
        mods[2].Needs.Add(new Need { WorkshopId = 2, PluginId = "lib" });
        Assert.Empty(ModOrder.Issues(mods));
        mods[2].Needs[0] = new Need { WorkshopId = 2, Name = "Library" };
        Assert.Empty(ModOrder.Issues(mods));
    }

    private static List<ModEntry> WithOldLibrary(string here)
    {
        var mods = new List<ModEntry> { Mod(2, true), Mod(1, true, 2) };
        mods[0].Code.Add(new ModCode { Id = "lib", Version = here });
        Need need = mods[1].Needs[0];
        (need.PluginId, need.Min, need.Range) = ("lib", new System.Version("1.1.0"), "1.1.0 or newer");
        return mods;
    }

    [Fact]
    public void Says_when_what_is_needed_is_too_old()
    {
        Issue issue = Assert.Single(ModOrder.Issues(WithOldLibrary("1.0.1")));
        Assert.Equal((IssueKind.TooOld, true), (issue.Kind, issue.CanGet));
        Assert.Equal("Mod 2 1.0.1 is too old, needs 1.1.0 or newer", issue.Text);
        Assert.Empty(ModOrder.Issues(WithOldLibrary("1.1.0")));
    }

    [Fact]
    public void Of_two_copies_the_new_enough_one_counts()
    {
        List<ModEntry> mods = WithOldLibrary("1.0.1");
        var local = new ModEntry { Name = "Mod 2", On = true, Folder = "local" };
        local.Code.Add(new ModCode { Id = "lib", Version = "1.2" });
        mods.Insert(1, local);
        Assert.Empty(ModOrder.Issues(mods));
    }

    [Fact]
    public void Fix_gets_what_is_missing_or_too_old_from_the_Workshop()
    {
        List<ModEntry> mods = WithOldLibrary("1.0.1");
        mods.Add(Mod(3, true, 9));
        ModPlan plan = ModOrder.Fix(mods);
        Assert.Equal(new[] { IssueKind.TooOld, IssueKind.Missing }, plan.Missing.Select(i => i.Kind));
        Assert.False(plan.ChangesNothing);
        Assert.True(ModOrder.Sort(mods).ChangesNothing);
    }
}
