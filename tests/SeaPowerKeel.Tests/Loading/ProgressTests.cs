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
        progress.Result("a", "A 1.0", PluginState.Running);
        progress.Result("b", "B 1.0", PluginState.RunningWithErrors);
        progress.Result("c", "C 1.0", PluginState.Failed);
        progress.Result("d", "D 1.0", PluginState.NotStarted);
        progress.Result("e", "E 1.0", PluginState.LeftToAnchorChain);

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((2, 1, 2, 1), (s.Running, s.WithErrors, s.NotStarted, s.Skipped));
    }

    [Fact]
    public void Mods_switched_off_before_they_started_are_skipped_and_no_problem()
    {
        progress.Found(2);
        progress.SwitchedOff("a", "A 1.0");
        progress.SwitchedOff("b", "B 1.0");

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
        progress.Result("a", "A 1.0", withErrors ? PluginState.RunningWithErrors : PluginState.Running);
        progress.SwitchedOff("a", "A 1.0");

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((0, 0, 1), (s.Running, s.WithErrors, s.Skipped));
    }

    [Fact]
    public void A_mod_switched_on_again_counts_once()
    {
        progress.SwitchedOff("a", "A 1.0");
        progress.Result("a", "A 1.0", PluginState.Running);

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((1, 0), (s.Running, s.Skipped));
    }

    [Fact]
    public void Two_copies_of_one_mod_are_two_rows()
    {
        progress.SwitchedOff("radio", "Radio 1.0");
        progress.SwitchedOff("rigging in radio", "Rigging 1.0");
        progress.SwitchedOff("views", "Views 1.0");
        progress.SwitchedOff("rigging in views", "Rigging 1.0");
        Assert.EndsWith("4 skipped", progress.Take(0).ReadyLine);

        progress.Result("rigging in radio", "Rigging 1.0", PluginState.Running);

        Assert.Equal((1, 3), (progress.Take(0).Running, progress.Take(0).Skipped));
    }

    [Fact]
    public void Switching_off_one_copy_keeps_the_other_ones_error()
    {
        progress.Result("bad", "A 1.0", PluginState.Failed);
        progress.Result("good", "A 1.0", PluginState.Running);
        progress.SwitchedOff("good", "A 1.0");

        Assert.Equal((0, 1, 1), (progress.Take(0).Running, progress.Take(0).NotStarted, progress.Take(0).Skipped));
    }

    [Fact]
    public void A_second_result_of_one_mod_takes_the_place_of_the_first()
    {
        progress.Result("a", "A 1.0", PluginState.Running);
        progress.SwitchedOff("a", "A 1.0");
        progress.Result("a", "A 1.0", PluginState.NotStarted);
        progress.Result("a", "A 1.0", PluginState.NotStarted);

        Assert.Equal((0, 0, 1), (progress.Take(0).Running, progress.Take(0).Skipped, progress.Take(0).NotStarted));
    }
}
