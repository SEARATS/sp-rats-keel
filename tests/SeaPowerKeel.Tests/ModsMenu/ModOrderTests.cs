using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.ModsMenu;
using Xunit;

namespace SeaPowerKeel.Tests.ModsMenu;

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
}
