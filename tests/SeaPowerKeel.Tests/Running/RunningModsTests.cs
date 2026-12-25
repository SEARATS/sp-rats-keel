using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.Running;
using Xunit;
using static SeaPowerKeel.Tests.Fakes;

namespace SeaPowerKeel.Tests.Running;

// Plans made while mods run already: after the early start, and after a Mods menu reload.
public class RunningModsTests
{
    private readonly ModFolder agi = Folder("AGI", 0), radio = Folder("Radio", 1), views = Folder("Sensor Views", 2);
    private readonly PluginEntry other, radioRigging, radioMod, viewsRigging, viewsMod;
    private readonly List<PluginEntry> all;
    private readonly HashSet<ModFolder> on;
    private readonly HashSet<string> ran = [];

    public RunningModsTests()
    {
        other = In(agi, "agi");
        radioRigging = In(radio, "rigging");
        radioMod = In(radio, "radio").Needs("rigging");
        viewsRigging = In(views, "rigging");
        viewsMod = In(views, "views").Needs("rigging");
        all = [other, radioRigging, radioMod, viewsRigging, viewsMod];
        on = [agi, radio, views];
    }

    private static PluginEntry In(ModFolder folder, string guid, string version = "1.0")
    {
        PluginEntry p = Plugin(guid, folder.Order, version, folder: folder);
        p.Dll = $"/mods/{folder.Name}/{guid}.dll";
        return p;
    }

    private static PluginEntry Running(PluginEntry p, bool withErrors = false)
    {
        p.Stop(withErrors ? PluginState.RunningWithErrors : PluginState.Running, "");
        return p;
    }

    private void StartAll()
    {
        foreach (PluginEntry p in Planner.Plan(all, None(), None(), "Sea Power"))
            Running(p);
    }

    // As KeelHost does: its running mods out, the rest skipped, then the copies.
    private List<PluginEntry> SwitchOff(ModFolder folder, out List<(PluginEntry Mod, PluginEntry Needs)> lost)
    {
        on.Remove(folder);
        List<PluginEntry> ranHere = all.Where(p => p.Folder == folder && ReportFormat.IsRunning(p.State)).ToList();
        ran.UnionWith(ranHere.Select(p => p.Guid));
        foreach (PluginEntry p in all.Where(p => p.Folder == folder))
            p.Stop(PluginState.Skipped, "Switched off.");
        lost = Planner.LostDependencies(all, ranHere, None());
        return Settle();
    }

    private List<PluginEntry> SwitchOn(ModFolder folder, params PluginEntry[] found)
    {
        on.Add(folder);
        Planner.AddRescanned(all, found.ToList());
        return Settle();
    }

    private List<PluginEntry> Settle() => Planner.SettleCopies(all, p => on.Contains(p.Folder), p => ran.Contains(p.Guid));

    private int Count(PluginState state) => all.Count(p => p.State == state);

    [Theory]
    [InlineData("early", false)]
    [InlineData("early", true)]
    [InlineData("early.backup", false)]
    public void A_later_mod_finds_the_mod_it_needs_already_running(string needs, bool withErrors)
    {
        PluginEntry early = Running(Plugin("early"), withErrors), late = Plugin("late", 1).Needs(needs, min: "1.0");
        early.AlsoKnownAs.Add("early.backup");

        Assert.Equal(new[] { late }, Planner.Replan([early, late], None()));
    }

    [Theory]
    [InlineData(null, "1.0", true)]
    [InlineData("1.0", null, true)]
    [InlineData("2.0", null, false)]
    [InlineData(null, "0.9", false)]
    public void The_running_mods_version_counts_also_when_its_id_is_known_to_run(string min, string max, bool starts)
    {
        PluginEntry lib = Running(Plugin("lib")), user = Plugin("user", 1).Needs("lib", min, max);

        List<PluginEntry> order = Planner.Plan([lib, user], new HashSet<string> { "lib" }, None(), "Sea Power");

        Assert.Equal(starts, order.Contains(user));
        if (!starts)
            Assert.EndsWith("running is 1.0.", user.Reason);
    }

    [Fact]
    public void A_mod_only_another_loader_runs_counts_without_a_version()
    {
        PluginEntry user = Plugin("user").Needs("lib", min: "2.0");

        Assert.Equal(new[] { user }, Planner.Plan([user], new HashSet<string> { "lib" }, None(), "Sea Power"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mod_that_clashes_with_a_running_one_stays_out_whichever_says_so(bool laterSaysSo)
    {
        PluginEntry early = Running(Plugin("early")), late = Plugin("late", 1);
        (laterSaysSo ? late : early).Incompatible.Add(laterSaysSo ? "early" : "late");

        Assert.Empty(Planner.Replan([early, late], None()));
        Assert.Contains("early", late.Reason);
    }

    [Fact]
    public void Switching_off_a_running_library_names_the_copy_and_the_mod_that_need_a_restart()
    {
        StartAll();
        Assert.Same(radioRigging, viewsRigging.DuplicateOf);

        List<PluginEntry> changed = SwitchOff(radio, out var lost);

        Assert.Equal(new[] { viewsRigging }, changed);
        Assert.Contains("restart", viewsRigging.Reason);
        Assert.Equal((viewsMod, radioRigging), Assert.Single(lost));
        Assert.Equal((2, 2, 1), (Count(PluginState.Running), Count(PluginState.Skipped), Count(PluginState.NotStarted)));
    }

    [Fact]
    public void A_later_reload_says_nothing_again()
    {
        StartAll();
        SwitchOff(radio, out _);

        List<PluginEntry> changed = SwitchOff(agi, out var lost);

        Assert.Empty(changed);
        Assert.Empty(lost);
    }

    [Fact]
    public void A_mod_without_a_required_mod_loses_nothing()
    {
        PluginEntry soft = Running(Plugin("soft").Needs("rigging", hard: false));
        radioRigging.Stop(PluginState.Skipped, "Switched off.");

        Assert.Empty(Planner.LostDependencies([radioRigging, soft], [radioRigging], None()));
    }

    [Fact]
    public void Switching_one_folder_on_again_keeps_the_entries_of_the_other()
    {
        StartAll();
        SwitchOff(radio, out _);
        SwitchOff(views, out _);
        PluginEntry rigging = In(radio, "rigging"), mod = In(radio, "radio").Needs("rigging");

        SwitchOn(radio, rigging, mod);

        Assert.Equal(new[] { other, viewsRigging, viewsMod, rigging, mod }, all);
        Assert.Equal((PluginState.NotStarted, PluginState.NotStarted), (rigging.State, mod.State));
        Assert.Contains("restart", rigging.Reason);
        Assert.Equal((PluginState.Skipped, PluginState.Skipped), (viewsRigging.State, viewsMod.State));
    }

    [Fact]
    public void Of_two_copies_that_need_a_restart_one_says_so()
    {
        StartAll();
        SwitchOff(radio, out _);
        PluginEntry rigging = In(radio, "rigging");

        List<PluginEntry> changed = SwitchOn(radio, rigging);

        Assert.Equal(new[] { rigging, viewsRigging }, changed);
        Assert.Equal((PluginState.NotStarted, PluginState.Skipped, rigging), (rigging.State, viewsRigging.State, viewsRigging.DuplicateOf));
    }

    [Fact]
    public void A_copy_held_back_at_the_start_steps_behind_the_one_switched_on_again()
    {
        Planner.Plan(all, None(), None(), "Sea Power");
        Running(radioRigging);
        on.Remove(radio);
        ran.Add("rigging");
        radioRigging.Stop(PluginState.Skipped, "Switched off.");
        radioMod.Stop(PluginState.Skipped, "Switched off.");
        Planner.Reconsider(all, p => on.Contains(p.Folder), p => p == radioRigging);
        Assert.Equal(PluginState.NotStarted, viewsRigging.State);
        PluginEntry rigging = In(radio, "rigging");

        SwitchOn(radio, rigging);

        Assert.Equal((PluginState.NotStarted, PluginState.Skipped), (rigging.State, viewsRigging.State));
    }

    [Fact]
    public void A_copy_in_another_folder_needs_the_restart_too()
    {
        StartAll();
        SwitchOff(agi, out _);
        ModFolder local = Folder("AGI local", 5);
        PluginEntry copy = In(local, "agi", "2.0");

        SwitchOn(local, copy);

        Assert.True(copy.NeedsRestart);
        Assert.Equal(PluginState.NotStarted, copy.State);
    }

    [Fact]
    public void A_copy_of_a_running_mod_is_skipped_until_that_one_goes_off()
    {
        StartAll();
        ModFolder local = Folder("AGI local", 5);
        PluginEntry copy = In(local, "agi");
        SwitchOn(local, copy);
        Assert.Equal((PluginState.Skipped, other), (copy.State, copy.DuplicateOf));

        SwitchOff(agi, out _);

        Assert.Equal(PluginState.NotStarted, copy.State);
    }

    [Fact]
    public void When_no_copy_ran_the_plan_picks_among_the_ones_that_are_on()
    {
        PluginEntry newer = In(radio, "lib", "3.0"), skipped = In(views, "lib", "2.0"), fresh = In(agi, "lib", "1.0");
        newer.Stop(PluginState.Failed, "");
        skipped.Stop(PluginState.Skipped, "Another copy runs.");
        skipped.DuplicateOf = newer;
        var plugins = new List<PluginEntry> { newer, skipped, fresh };

        Assert.Empty(Planner.SettleCopies(plugins, p => p.Folder != radio, _ => false));

        Assert.Equal(new[] { skipped }, Planner.Plan(plugins, None(), None(), "Sea Power"));
    }
}
