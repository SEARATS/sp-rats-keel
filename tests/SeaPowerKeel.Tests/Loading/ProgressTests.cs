using SeaPowerKeel.Loading;
using SeaPowerKeel.Reporting;
using Xunit;

namespace SeaPowerKeel.Tests.Loading;

public class ProgressTests
{
    private readonly Progress progress;
    private double now;

    public ProgressTests() => progress = new(() => now);

    [Fact]
    public void Late_part_failures_refresh_the_native_and_game_cards_without_changing_mod_counts()
    {
        progress.Result("a", "A", PluginState.Running);
        progress.Done("Done");
        Progress.Snapshot early = progress.RefreshSummary(null);
        Assert.False(early.HasProblems);
        Assert.StartsWith("No problems", early.SummaryLine(null));

        progress.SetPartsOff(1);
        Progress.Snapshot native = progress.RefreshSummary(early);
        Assert.True(native.HasProblems);
        Assert.Equal("1 Keel part off - click for the report", native.SummaryLine(null));
        Assert.Equal(early.ReadyLine, native.ReadyLine);
        Assert.Equal(native.SummaryLine(null), progress.Take(0).SummaryLine(null));
        Assert.False(early.HasProblems);
        Assert.Same(native, progress.RefreshSummary(native));

        progress.SetPartsOff(3);
        progress.SetPartsOff(3);
        var menu = progress.RefreshSummary(native);
        Assert.Equal("3 Keel parts off - click for the report", menu.SummaryLine(null));
        Assert.Equal((1, 0, 0, 0), (menu.Running, menu.WithErrors, menu.NotStarted, menu.Skipped));
        progress.SetPartsOff(0);
        Assert.False(progress.RefreshSummary(menu).HasProblems);
    }

    [Fact]
    public void Part_counts_coexist_with_mod_problems_and_yield_to_alerts()
    {
        progress.Result("a", "A", PluginState.Failed);
        progress.SetPartsOff(2);
        Assert.Equal("2 Keel parts off, 1 mod problem", progress.Take(0).SummaryLine(null));
        progress.SetOrderWarnings(1);
        var card = progress.Take(0);
        Assert.True(card.HasProblems);
        Assert.Equal("2 Keel parts off + other issues - see report", card.SummaryLine(null));
        Assert.Equal("Restart required - click for details", card.SummaryLine("Restart required"));
    }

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

    private void At(double seconds, string question)
    {
        now = seconds;
        progress.Waiting(question);
    }

    [Fact]
    public void While_a_question_is_open_the_window_waits_for_the_player()
    {
        At(20, "a message box");
        now = 400;

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal("Waiting for your answer: a message box", Overlay.Foot(s).text);
        Assert.Equal((20, 400), (s.Loading, s.Elapsed));
    }

    [Fact]
    public void Time_with_a_question_open_is_no_loading_time()
    {
        At(20, "first");
        At(200, "first");           // looked at again: still the same question
        At(320, null);
        At(330, "second");
        At(400, "third");
        At(530, null);
        now = 540;

        Assert.Equal((40, 540), (progress.Take(0).Loading, progress.Take(0).Elapsed));
    }

    [Fact]
    public void The_answer_is_the_last_message()
    {
        At(20, "a message box");
        At(320, null);
        now = 323;

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal(3, s.Idle);
        Assert.StartsWith("Still loading", Overlay.Foot(s).text);
    }

    [Fact]
    public void No_question_is_no_message()
    {
        At(100, null);

        Assert.Equal((100, 100), (progress.Take(0).Idle, progress.Take(0).Loading));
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
