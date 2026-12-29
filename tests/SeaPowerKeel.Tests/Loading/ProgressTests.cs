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

    [Fact]
    public void The_search_says_where_it_is_and_never_runs_back()
    {
        progress.Search("Voices", 2, 4, 23250, 0.5);
        progress.Search("Voices", 2, 4, 23500, 0.4);

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal((true, 0.375), (s.Searching, s.SearchShare));
        Assert.Equal("Folder 2 of 4: Voices  -  23,500 files checked", Overlay.Foot(s).text);

        progress.SearchDone(4);
        Assert.False(progress.Take(0).Searching);
    }

    [Fact]
    public void A_long_last_message_is_shown_whole()
    {
        string line = "Keel 0.10.0 (stub 1.0.0) on the 3D globe map, from " + new string('x', 80);
        progress.KeelStarted("0.10.0", line);
        now = 104;

        Assert.EndsWith("104 s since the last message: " + line, Overlay.Foot(progress.Take(0)).text);
    }

    [Fact]
    public void The_steps_go_forward_with_the_time_each_took()
    {
        now = 14;
        progress.KeelStarted("0.10.0", "hello");
        now = 20;
        progress.SearchDone(12);
        now = 50;
        progress.LoadScreenDone("done");
        progress.Starting(1, 2, "A 1.0");
        now = 53;

        Progress.Snapshot s = progress.Take(0);

        Assert.Equal(Progress.StartingMods, s.Step);
        Assert.Equal(new double[] { 14, 6, 30, 3 }, s.StepSeconds);
    }

    [Fact]
    public void A_mod_that_starts_early_leaves_the_card_at_the_games_data()
    {
        progress.KeelStarted("0.10.0", "hello");
        progress.SearchDone(12);
        progress.Starting(1, 1, "Early 1.0");
        progress.Result("early", "Early 1.0", PluginState.Running);
        int early = progress.Take(0).Step;
        progress.LoadScreenDone("done");

        Assert.Equal((2, Progress.StartingMods), (early, progress.Take(0).Step));
    }

    [Fact]
    public void Before_Keel_runs_the_card_says_that_the_game_opens()
    {
        now = 60;

        Assert.Equal((0, "The game is opening and loads its own files."), (progress.Take(0).Step, Overlay.Foot(progress.Take(0)).text));
    }
}
