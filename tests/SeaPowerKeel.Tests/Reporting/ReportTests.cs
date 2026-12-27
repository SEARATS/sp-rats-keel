using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Reporting;
using Xunit;
using static SeaPowerKeel.Tests.Fakes;

namespace SeaPowerKeel.Tests.Reporting;

public class ReportTests
{
    private static PluginEntry In(PluginState state, string guid, int order = 0)
    {
        PluginEntry p = Plugin(guid, order);
        p.State = state;
        return p;
    }

    [Fact]
    public void The_summary_keeps_a_start_that_threw_apart_from_a_running_mod_with_later_errors()
    {
        var all = new List<PluginEntry>
        {
            In(PluginState.Running, "a"),
            In(PluginState.RunningWithErrors, "b"),
            In(PluginState.Failed, "c"),
        };

        Assert.Equal("2 running, 1 with errors, 1 failed", Report.Summary(all));
    }

    [Fact]
    public void A_failed_mod_does_not_count_as_running()
    {
        var all = new List<PluginEntry> { In(PluginState.Failed, "a"), In(PluginState.NotStarted, "b") };

        Assert.Equal("0 running, 1 failed, 1 not started", Report.Summary(all));
    }

    [Fact]
    public void Skipped_and_pending_mods_are_not_in_the_summary()
    {
        var all = new List<PluginEntry> { In(PluginState.Skipped, "a"), In(PluginState.Pending, "b") };

        Assert.Equal("0 running", Report.Summary(all));
    }

    [Fact]
    public void Mods_left_to_another_loader_have_their_own_part_with_its_own_tone()
    {
        var all = new List<PluginEntry> { In(PluginState.LeftToAnchorChain, "a") };

        Assert.Equal(new[] { ("0 running", Tone.Good), ("1 left to another loader", Tone.OtherLoader) }, Report.SummaryParts(all).ToArray());
    }

    [Fact]
    public void Order_warnings_are_counted_per_mod_that_has_one()
    {
        PluginEntry warned = In(PluginState.Running, "a");
        warned.LoadOrderWarning = "starts before its helper";
        var all = new List<PluginEntry> { warned, In(PluginState.Running, "b") };

        Assert.Equal(1, Report.CountOrderWarnings(all));
        Assert.Equal("2 running, 1 with load order warnings", Report.Summary(all));
    }

    [Fact]
    public void Only_failed_not_started_and_errors_are_problems()
    {
        Assert.True(Report.IsProblem(In(PluginState.RunningWithErrors, "a")));
        Assert.False(Report.IsProblem(In(PluginState.Running, "a")));
    }

    [Fact]
    public void Problems_come_first_then_running_then_the_rest_each_in_mod_list_order()
    {
        var all = new List<PluginEntry>
        {
            In(PluginState.Skipped, "skipped", 0),
            In(PluginState.Running, "run2", 3),
            In(PluginState.RunningWithErrors, "errors", 4),
            In(PluginState.Running, "run1", 2),
            In(PluginState.NotStarted, "notstarted", 5),
            In(PluginState.Failed, "failed", 6),
            In(PluginState.LeftToAnchorChain, "other", 1),
        };

        var order = Report.Sorted(all).Select(p => p.Guid).ToArray();

        Assert.Equal(new[] { "failed", "notstarted", "errors", "run1", "run2", "other", "skipped" }, order);
    }

    [Fact]
    public void The_result_line_has_tag_name_version_folder_and_the_reason()
    {
        PluginEntry p = In(PluginState.Failed, "b");
        p.Name = "Beta";
        p.Version = new System.Version("1.2");
        p.Folder = Folder("BetaFolder");
        p.Reason = "threw while starting";

        Assert.Equal("FAILED: Beta 1.2 (BetaFolder) - threw while starting", Report.ResultLine(p));
    }

    [Fact]
    public void A_result_line_without_a_reason_has_no_dash()
    {
        PluginEntry p = In(PluginState.Running, "b");
        p.Name = "Beta";
        p.Folder = Folder("BetaFolder");

        Assert.Equal("RUNNING: Beta 1.0 (BetaFolder)", Report.ResultLine(p));
    }

    [Fact]
    public void Short_names_the_first_items_and_counts_the_rest()
    {
        Assert.Equal("a; b (and 2 more)", Report.Short(new[] { "a", "b", "c", "d" }));
        Assert.Equal("a; b", Report.Short(new[] { "a", "b" }));
    }

    [Fact]
    public void The_text_has_header_counts_notes_and_one_line_per_mod_with_the_reason_below()
    {
        PluginEntry failed = In(PluginState.Failed, "b");
        failed.Name = "Beta";
        failed.Reason = "it threw";
        var all = new List<PluginEntry> { In(PluginState.Running, "a"), failed };

        string text = Report.Text(all, "Header", new[] { "a note" });

        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        Assert.Equal("Header", lines[0]);
        Assert.Equal("1 running, 1 failed", lines[1]);
        Assert.Equal("Note: a note", lines[2]);
        Assert.StartsWith("[FAILED] Beta 1.0 (b)", lines[4]);
        Assert.Equal("    it threw", lines[5]);
        Assert.Contains("[RUNNING] a 1.0 (a)", text);
        Assert.EndsWith("Keel - Kanalratte\n", text.Replace("\r\n", "\n"));
    }

    [Fact]
    public void The_start_time_is_shown_for_running_mods_only()
    {
        PluginEntry running = In(PluginState.Running, "a");
        running.StartMs = 42;

        string text = Report.Text(new List<PluginEntry> { running, In(PluginState.Failed, "b") }, "H", new string[0]);

        Assert.Contains("started in 42 ms", text);
        Assert.Single(Lines(text, "started in"));
    }

    [Fact]
    public void Later_errors_are_listed_under_a_mod_that_runs()
    {
        PluginEntry p = In(PluginState.RunningWithErrors, "a");
        p.LaterErrors = 3;
        p.FirstLaterError = "boom";

        string text = Report.Text(new List<PluginEntry> { p }, "H", new string[0]);

        Assert.Contains("[ERRORS] a 1.0 (a)", text);
        Assert.Contains("3 error(s) since it started, first: boom", text);
    }

    [Fact]
    public void Skipped_dlls_are_listed_with_their_reason()
    {
        var skipped = new List<SkippedDll> { new() { Path = System.IO.Path.Combine("mods", "x", "Other.dll"), Folder = Folder("x"), Reason = "duplicate copy" } };

        string text = Report.Text(new List<PluginEntry>(), "H", new string[0], skipped);

        Assert.Contains("DLLs left out on purpose (1):", text);
        Assert.Contains("[SKIPPED DLL] Other.dll", text);
        Assert.Contains("duplicate copy", text);
    }

    [Fact]
    public void Missing_parts_are_listed_in_full_only_beyond_two_and_cut_at_sixty()
    {
        PluginEntry few = In(PluginState.Failed, "few");
        few.MissingUses.AddRange(new[] { "A::x", "B::y" });
        PluginEntry many = In(PluginState.Failed, "many");
        many.MissingUses.AddRange(Enumerable.Range(0, 65).Select(i => $"T{i}::m"));

        string text = Report.Text(new List<PluginEntry> { few, many }, "H", new string[0]);

        Assert.Single(Lines(text, "all missing in this build"));
        Assert.Contains("(and 5 more)", text);
    }

    private static string[] Lines(string text, string contains) =>
        text.Replace("\r\n", "\n").Split('\n').Where(l => l.Contains(contains)).ToArray();
}
