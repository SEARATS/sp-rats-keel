using System.Collections.Generic;
using SeaPowerKeel.Loading;
using SeaPowerKeel.Reporting;
using Xunit;
using static SeaPowerKeel.Tests.Fakes;

namespace SeaPowerKeel.Tests.Reporting;

public class StandDownTests
{
    private const string Why = "Another mod does this.";

    [Fact]
    public void A_mod_that_stands_down_during_its_start_never_shows_as_running()
    {
        PluginEntry p = Plugin("a");
        p.SetStandDown(Why);
        Assert.Equal(PluginState.Pending, p.State);

        p.Started();

        Assert.Equal(PluginState.StandingDown, p.State);
        Assert.Equal(Why, p.Reason);
    }

    [Fact]
    public void It_can_stand_down_later_and_go_on_again()
    {
        PluginEntry p = Plugin("a");
        p.Started();

        p.SetStandDown(Why);
        Assert.Equal(PluginState.StandingDown, p.State);

        p.SetStandDown(null);
        Assert.Equal(PluginState.Running, p.State);
        Assert.Equal("", p.Reason);
    }

    [Fact]
    public void Standing_down_does_not_hide_errors_or_a_failed_start()
    {
        foreach (PluginState state in new[] { PluginState.RunningWithErrors, PluginState.Failed })
        {
            PluginEntry p = Plugin("a");
            p.Stop(state, "threw");

            p.SetStandDown(Why);
            p.SetStandDown(null);

            Assert.Equal(state, p.State);
            Assert.Equal("threw", p.Reason);
        }
    }

    [Fact]
    public void The_report_counts_it_apart_and_gives_the_reason()
    {
        PluginEntry quiet = Plugin("quiet"), fine = Plugin("fine");
        quiet.SetStandDown(Why);
        quiet.Started();
        fine.Started();
        var all = new List<PluginEntry> { fine, quiet };

        Assert.Equal("1 running, 1 standing down", Report.Summary(all));
        string text = Report.Text(all, "Keel", new string[0]);
        Assert.Contains("[STANDING DOWN] ", text);
        Assert.Contains("    " + Why, text);
    }

    [Fact]
    public void The_menu_card_turns_amber_and_does_not_count_it_as_running()
    {
        var progress = new Progress(() => 0);
        progress.Result("fine", "Fine 1.0", PluginState.Running);
        progress.Result("quiet", "Quiet 1.0", PluginState.StandingDown);
        progress.SetStandingDown(1);

        Progress.Snapshot card = progress.Take(0);

        Assert.True(card.HasProblems);
        Assert.Equal(1, card.Running);
        Assert.Equal(0, card.NotStarted);
        Assert.Equal("1 mod is standing down - click for the report", card.SummaryLine(null));

        progress.SetOrderWarnings(2);
        Assert.Equal("1 standing down, 2 load order warnings", progress.Take(0).SummaryLine(null));
    }
}
