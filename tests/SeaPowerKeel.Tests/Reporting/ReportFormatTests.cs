using System.Linq;
using SeaPowerKeel.Reporting;
using Xunit;

namespace SeaPowerKeel.Tests.Reporting;

public class ReportFormatTests
{
    // PluginState is internal, so a public test method takes its name.
    private static PluginState Parse(string name) => System.Enum.Parse<PluginState>(name);

    [Theory]
    [InlineData("Running", "RUNNING")]
    [InlineData("RunningWithErrors", "ERRORS")]
    [InlineData("Failed", "FAILED")]
    [InlineData("NotStarted", "NOT STARTED")]
    [InlineData("Skipped", "SKIPPED")]
    [InlineData("LeftToAnchorChain", "OTHER LOADER")]
    [InlineData("StandingDown", "STANDING DOWN")]
    [InlineData("Pending", "WAITING")]
    public void Each_state_has_its_own_tag(string stateName, string tag)
    {
        PluginState state = Parse(stateName);

        Assert.Equal(tag, ReportFormat.Tag(state));
    }

    [Fact]
    public void A_start_that_threw_and_a_running_mod_with_later_errors_have_different_tags()
    {
        Assert.NotEqual(ReportFormat.Tag(PluginState.Failed), ReportFormat.Tag(PluginState.RunningWithErrors));
    }

    [Fact]
    public void Every_tag_reads_back_as_its_state()
    {
        foreach (PluginState state in System.Enum.GetValues(typeof(PluginState)))
        {
            bool parsed = ReportFormat.TryParseTag(ReportFormat.Tag(state), out PluginState back);

            Assert.True(parsed);
            Assert.Equal(state, back);
        }
    }

    [Fact]
    public void An_unknown_tag_does_not_parse()
    {
        Assert.False(ReportFormat.TryParseTag("BROKEN", out PluginState state));
        Assert.Equal(PluginState.Pending, state);
    }

    [Theory]
    [InlineData("Failed", true)]
    [InlineData("NotStarted", true)]
    [InlineData("RunningWithErrors", true)]
    [InlineData("Running", false)]
    [InlineData("Skipped", false)]
    [InlineData("LeftToAnchorChain", false)]
    [InlineData("StandingDown", false)]
    [InlineData("Pending", false)]
    public void Only_failed_not_started_and_errors_are_problems(string stateName, bool problem)
    {
        PluginState state = Parse(stateName);

        Assert.Equal(problem, ReportFormat.IsProblem(state));
    }

    [Theory]
    [InlineData("Running", true)]
    [InlineData("RunningWithErrors", true)]
    [InlineData("StandingDown", true)]
    [InlineData("Failed", false)]
    [InlineData("NotStarted", false)]
    public void A_mod_with_later_errors_still_counts_as_running_but_a_failed_one_does_not(string stateName, bool running)
    {
        PluginState state = Parse(stateName);

        Assert.Equal(running, ReportFormat.IsRunning(state));
    }

    [Fact]
    public void The_mod_line_is_tag_name_version_and_guid()
    {
        Assert.Equal("[FAILED] Beta 1.2 (b)", ReportFormat.ModLine(PluginState.Failed, "Beta", "1.2", "b"));
    }

    [Fact]
    public void The_problem_pattern_finds_problem_lines_and_reads_name_and_version()
    {
        string report = "[RUNNING] Fine 1.0 (f)\n[FAILED] Beta 1.2 (b)\n[ERRORS] Gamma 2.0 (g)\n[NOT STARTED] Delta 3 (d)\n[SKIPPED] Eps 1 (e)";

        var names = ReportFormat.ProblemLine.Matches(report).Select(m => m.Groups[2].Value).ToArray();

        Assert.Equal(new[] { "Beta 1.2", "Gamma 2.0", "Delta 3" }, names);
    }

    [Fact]
    public void Summary_always_starts_with_the_running_count_and_leaves_zero_groups_out()
    {
        var parts = ReportFormat.Summary(17, 0, 0, 0, 0, 0, 0);

        Assert.Equal(new[] { ("17 running", Tone.Good) }, parts.ToArray());
    }

    [Fact]
    public void Summary_words_and_tones_follow_each_group()
    {
        var parts = ReportFormat.Summary(5, 1, 2, 3, 4, 6, 7);

        Assert.Equal(new[]
        {
            ("5 running", Tone.Good),
            ("1 with errors", Tone.Warning),
            ("7 standing down", Tone.Warning),
            ("2 failed", Tone.Problem),
            ("3 not started", Tone.Problem),
            ("4 left to another loader", Tone.OtherLoader),
            ("6 with load order warnings", Tone.Warning),
        }, parts.ToArray());
    }

    [Theory]
    [InlineData("17 running, 1 failed", true)]
    [InlineData("0 running", true)]
    [InlineData("running 17", false)]
    [InlineData("17 runnings", false)]
    [InlineData("Keel 0.9", false)]
    public void The_counts_line_is_told_by_its_shape(string line, bool expected)
    {
        Assert.Equal(expected, ReportFormat.IsCountsLine(line));
    }

    [Fact]
    public void A_counts_line_the_summary_wrote_is_always_recognised()
    {
        string line = string.Join(ReportFormat.SummarySeparator, ReportFormat.Summary(3, 1, 1, 1, 1, 1, 1).Select(p => p.text));

        Assert.True(ReportFormat.IsCountsLine(line));
    }
}
