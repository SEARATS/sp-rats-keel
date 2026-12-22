using SeaPowerKeel.Loading;
using SeaPowerKeel.Reporting;
using Xunit;

namespace SeaPowerKeel.Tests.Loading;

public class ProgressTests
{
    private readonly Progress progress = new(() => 0);

    [Fact]
    public void The_card_counts_every_mod_by_its_state()
    {
        progress.Result("A 1.0", PluginState.Running);
        progress.Result("B 1.0", PluginState.RunningWithErrors);
        progress.Result("C 1.0", PluginState.Failed);
        progress.Result("D 1.0", PluginState.NotStarted);
        progress.Result("E 1.0", PluginState.LeftToAnchorChain);

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((2, 1, 2, 1), (s.Running, s.WithErrors, s.NotStarted, s.Skipped));
    }

    [Fact]
    public void Mods_switched_off_before_they_started_are_skipped_and_no_problem()
    {
        progress.Found(2);
        progress.SwitchedOff("A 1.0");
        progress.SwitchedOff("B 1.0");

        Progress.Snapshot s = progress.Take(0);

        Assert.StartsWith("0 running", s.ReadyLine);
        Assert.EndsWith("2 skipped", s.ReadyLine);
        Assert.False(s.HasProblems);
        Assert.Equal(2, s.Handled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mod_switched_off_after_its_start_no_longer_counts_as_running(bool withErrors)
    {
        progress.Result("A 1.0", withErrors ? PluginState.RunningWithErrors : PluginState.Running);
        progress.SwitchedOff("A 1.0");

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((0, 0, 1), (s.Running, s.WithErrors, s.Skipped));
    }

    [Fact]
    public void A_mod_switched_on_again_counts_once()
    {
        progress.SwitchedOff("A 1.0");
        progress.Result("A 1.0", PluginState.Running);

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((1, 0), (s.Running, s.Skipped));
    }
}
