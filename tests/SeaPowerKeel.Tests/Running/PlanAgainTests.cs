using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.Running;
using Xunit;
using static SeaPowerKeel.Tests.Fakes;

namespace SeaPowerKeel.Tests.Running;

// The player switches mods off in the game's question while Keel's early mods run already: the plan was made with those mods.
public class PlanAgainTests
{
    private readonly ModFolder radio = Folder("Radio", 1), views = Folder("Sensor Views", 2);
    private readonly PluginEntry early = Plugin("early", 0), radioRigging, radioMod, viewsRigging, viewsMod;
    private readonly List<PluginEntry> all;

    public PlanAgainTests()
    {
        radioRigging = Plugin("rigging", 1, folder: radio);
        radioMod = Plugin("radio", 2, folder: radio).Needs("rigging");
        viewsRigging = Plugin("rigging", 3, folder: views);
        viewsMod = Plugin("views", 4, folder: views).Needs("rigging", min: "1.0");
        all = [early, radioRigging, radioMod, viewsRigging, viewsMod];
    }

    private static List<PluginEntry> Plan(List<PluginEntry> plugins) => Planner.Plan(plugins, None(), None(), "Sea Power");

    private List<PluginEntry> AfterSwitchingOff(ModFolder[] off, params PluginEntry[] loaded)
    {
        foreach (PluginEntry p in all.Where(p => off.Contains(p.Folder)))
            p.Stop(PluginState.Skipped, "Its folder was switched off before Keel started it.");
        Planner.Reconsider(all, p => !off.Contains(p.Folder), loaded.Contains);
        return Plan(all);
    }

    [Fact]
    public void A_mod_kept_out_starts_when_what_it_needs_arrives()
    {
        PluginEntry waiting = Plugin("waiting", 6).Needs("library"), library = Plugin("library", 7);
        List<PluginEntry> plugins = [waiting];
        Plan(plugins);
        Assert.Equal(PluginState.NotStarted, waiting.State);

        plugins.Add(library);
        Planner.Reconsider(plugins, p => p != library, _ => false);

        Assert.Equal(new[] { library, waiting }, Plan(plugins));
    }

    [Fact]
    public void The_other_copy_of_a_library_takes_over()
    {
        Plan(all);
        early.Stop(PluginState.Running, "");

        List<PluginEntry> order = AfterSwitchingOff([radio]);

        Assert.Equal(new[] { viewsRigging, viewsMod }, order);
    }

    [Fact]
    public void Of_several_copies_left_the_newest_takes_over()
    {
        PluginEntry newer = Plugin("rigging", 5, "1.5");
        radioRigging.Version = new Version(2, 0);
        all.Add(newer);
        Plan(all);

        List<PluginEntry> order = AfterSwitchingOff([radio]);

        Assert.Contains(newer, order);
        Assert.Equal((PluginState.Skipped, newer), (viewsRigging.State, viewsRigging.DuplicateOf));
    }

    [Fact]
    public void A_copy_stays_out_when_the_other_one_is_already_in_the_game()
    {
        Plan(all);

        List<PluginEntry> order = AfterSwitchingOff([radio], radioRigging);

        Assert.Empty(order.Except([early]));
        Assert.Equal(PluginState.NotStarted, viewsRigging.State);
        Assert.Contains("restart", viewsRigging.Reason);
        Assert.Contains("restart", viewsMod.Reason);
    }

    [Fact]
    public void Without_any_copy_left_the_mod_says_what_it_needs()
    {
        PluginEntry user = Plugin("user", 6).Needs("rigging");
        all.Add(user);
        Plan(all);

        AfterSwitchingOff([radio, views]);

        Assert.Equal(PluginState.NotStarted, user.State);
        Assert.StartsWith("Needs rigging", user.Reason);
        Assert.DoesNotContain("Another copy runs", viewsRigging.Reason);
    }

    [Fact]
    public void A_mod_kept_out_by_a_conflict_with_a_switched_off_one_starts()
    {
        viewsMod.Incompatible.Add("radio");
        Plan(all);
        Assert.Equal(PluginState.NotStarted, viewsMod.State);

        Assert.Contains(viewsMod, AfterSwitchingOff([radio]));
    }

    [Theory]
    [InlineData("held after a crash")]
    [InlineData("config file")]
    public void A_mod_kept_out_for_its_own_sake_stays_out(string reason)
    {
        viewsMod.Stop(PluginState.NotStarted, reason);
        Plan(all);

        AfterSwitchingOff([radio]);

        Assert.Equal((PluginState.NotStarted, reason), (viewsMod.State, viewsMod.Reason));
    }

    [Fact]
    public void A_copy_whose_other_copy_is_still_on_stays_skipped()
    {
        Plan(all);
        ModFolder[] nothingOfThese = [Folder("Third")];

        AfterSwitchingOff(nothingOfThese);

        Assert.Equal((PluginState.Skipped, PluginState.Pending), (viewsRigging.State, radioRigging.State));
    }
}
