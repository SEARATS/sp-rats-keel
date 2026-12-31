using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Parts;
using SeaPowerKeel.Reporting;
using SeaPowerKeel.UI;
using Xunit;

namespace SeaPowerKeel.Tests.Parts;

// Parts out of this test DLL: a copy of it with a manifest each, as a player's Keel folder would have them.
public class KeelPartsTests
{
    private static readonly List<string> started = new();

    private abstract class FakePart : IKeelPart
    {
        public abstract string Id { get; }
        public Version Version => new(1, 0, 0);
        public virtual void Start(IKeelHost host) => started.Add(Id);
    }

    private sealed class First : FakePart { public override string Id => "first"; }

    private sealed class Second : FakePart { public override string Id => "second"; }

    private sealed class Menu : FakePart { public override string Id => "menu"; }

    private sealed class Throws : FakePart
    {
        public override string Id => "throws";
        public override void Start(IKeelHost host) => throw new InvalidOperationException("no sound here.");
    }

    private sealed class Registers : FakePart
    {
        internal static IKeelHost Kept;
        internal static readonly List<string> Calls = new();
        public override string Id => "registers";

        public override void Start(IKeelHost host)
        {
            Kept = host;
            host.EveryFrame(() => Calls.Add("frame"));
            host.AddOptions(_ => Calls.Add("options"));
            host.AddReport(() => "Healthy report");
        }
    }

    private sealed class FailsAfterRegistering : FakePart
    {
        internal static IKeelHost Kept;
        public override string Id => "failed";

        public override void Start(IKeelHost host)
        {
            Kept = host;
            Register(host);
            throw new InvalidOperationException("after registration");
        }

        internal static void Register(IKeelHost host)
        {
            host.EveryFrame(() => Registers.Calls.Add("failed frame"));
            host.AddOptions(_ => Registers.Calls.Add("failed options"));
            host.AddReport(() => "Failed report");
            host.Mods.OfferSort(() => true, () => { });
        }
    }

    [Theory]
    [InlineData("before-mods")]
    [InlineData("main-menu")]
    public void A_failed_part_cannot_leave_callbacks_or_add_them_later(string phase)
    {
        using var folder = new TempFolder();
        Put(folder, "A", "failed", nameof(FailsAfterRegistering), "Start=" + phase);
        Put(folder, "B", "second", nameof(Second), "Requires=failed", "Start=" + phase);
        Put(folder, "C", "registers", nameof(Registers), "Start=" + phase);
        Registers.Calls.Clear();
        started.Clear();
        var warnings = new List<string>();

        KeelParts.Find(folder.Path);
        KeelParts.Start(PartMoment.BeforeMods, null, warnings.Add);
        KeelParts.Start(PartMoment.MainMenu, null, warnings.Add);
        FailsAfterRegistering.Register(FailsAfterRegistering.Kept);
        Registers.Kept.AddReport(() => "Added later");
        KeelParts.Update();
        KeelParts.Update();
        KeelParts.OptionRows(null, null);
        string report = KeelParts.ReportText();

        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, line => line.Contains("needs failed, which did not start"));
        Assert.Empty(started);
        Assert.Equal(new[] { "frame", "frame", "options" }, Registers.Calls);
        Assert.Contains("Healthy report", report);
        Assert.Contains("Added later", report);
        Assert.DoesNotContain("Failed report", report);
        Assert.Null(KeelParts.Sort);
    }

    [Fact]
    public void A_null_report_section_does_not_hide_the_next_one()
    {
        using var folder = new TempFolder();
        KeelParts.Find(folder.Path);
        KeelParts.AddReport(() => null);
        KeelParts.AddReport(() => "Later section");
        string report = KeelParts.ReportText();

        Assert.Contains("section returned null", report);
        Assert.Contains("Later section", report);
    }

    [Fact]
    public void Building_the_report_and_options_cannot_multiply_callbacks()
    {
        using var folder = new TempFolder();
        KeelParts.Find(folder.Path);
        int rows = 0;
        KeelParts.AddReport(() =>
        {
            KeelParts.AddReport(() => "Unwanted duplicate");
            return "Adding";
        });
        KeelParts.AddReport(() => "Later section");
        KeelParts.AddOptions(null, _ => KeelParts.AddOptions(null, _ => rows += 100));
        KeelParts.AddOptions(null, _ => rows++);

        for (int i = 0; i < 3; i++)
        {
            string report = KeelParts.ReportText();
            Assert.Contains("Cannot add report sections", report);
            Assert.Contains("Later section", report);
            Assert.DoesNotContain("Unwanted duplicate", report);
            KeelParts.OptionRows(null, null);
        }
        Assert.Equal(3, rows);
        KeelParts.AddReport(() => "Registered afterwards");
        KeelParts.AddOptions(null, _ => rows++);
        Assert.Contains("Registered afterwards", KeelParts.ReportText());
        KeelParts.OptionRows(null, null);
        Assert.Equal(5, rows);
    }

    [Fact]
    public void Menu_phase_requests_a_report_even_if_its_only_part_failed()
    {
        using var folder = new TempFolder();
        KeelParts.Find(folder.Path);
        Assert.False(KeelParts.Start(PartMoment.MainMenu, null, _ => { }));
        Put(folder, "A", "throws", nameof(Throws), "Start=main-menu");
        KeelParts.Find(folder.Path);
        Assert.Contains("starts at the main menu", KeelParts.ReportText());
        Assert.True(KeelParts.Start(PartMoment.MainMenu, null, _ => { }));
        Assert.Contains("no sound here", KeelParts.ReportText());
    }

    [Theory]
    [InlineData("before-mods", 1)]
    [InlineData("main-menu", 0)]
    public void The_card_counts_failures_and_blocked_parts_but_not_pending_or_healthy_parts(string phase, int early)
    {
        using var folder = new TempFolder();
        Put(folder, "A", "throws", nameof(Throws), "Start=" + phase);
        Put(folder, "B", "second", nameof(Second), "Start=main-menu", "Requires=throws");
        Put(folder, "C", "menu", nameof(Menu), "Start=main-menu");
        var warnings = new List<string>();
        KeelParts.Find(folder.Path);
        Assert.Equal(0, KeelParts.PartsOff);
        KeelParts.Start(PartMoment.BeforeMods, null, warnings.Add);
        Assert.Equal(early, KeelParts.PartsOff);
        KeelParts.Start(PartMoment.MainMenu, null, warnings.Add);
        Assert.Equal(2, KeelParts.PartsOff);
        Assert.Equal(warnings.Count, KeelParts.PartsOff);
        Assert.Contains("menu 1.0.0: on", KeelParts.ReportText());

        using var next = new TempFolder();
        Put(next, "A", "first", nameof(First));
        KeelParts.Find(next.Path);
        KeelParts.Start(PartMoment.BeforeMods, null, warnings.Add);
        Assert.Equal(0, KeelParts.PartsOff);
    }

    private sealed class NoPart { }

    private static void Put(TempFolder folder, string file, string id, string type, params string[] more)
    {
        File.WriteAllLines(Path.Combine(folder.Path, file + ".part.ini"),
            new[] { "Id=" + id, $"Type={typeof(KeelPartsTests).FullName}+{type}", "Version=1.0.0", "Contract=1.0.0" }.Concat(more));
        File.Copy(typeof(KeelPartsTests).Assembly.Location, Path.Combine(folder.Path, file + ".dll"));
    }

    [Fact]
    public void Starts_what_lies_in_the_folder_in_order_and_goes_on_after_a_failure()
    {
        using var folder = new TempFolder();
        Put(folder, "A", "second", nameof(Second), "Requires=first");
        Put(folder, "B", "first", nameof(First));
        Put(folder, "C", "throws", nameof(Throws));
        Put(folder, "D", "waits", nameof(Second), "Requires=throws");
        Put(folder, "E", "wrong-id", nameof(First));
        Put(folder, "F", "no-part", nameof(NoPart));
        Put(folder, "G", "no-type", "Gone");
        Put(folder, "H", "menu", nameof(Menu), "Start=main-menu", "Requires=first");
        var warnings = new List<string>();
        started.Clear();

        KeelParts.Find(folder.Path);
        KeelParts.Start(PartMoment.BeforeMods, null, warnings.Add);

        Assert.Equal(new[] { "first", "second" }, started);
        Assert.Equal(5, warnings.Count);
        Assert.Contains("Keel's part throws is off: InvalidOperationException: no sound here.", warnings);
        Assert.Contains("Keel's part waits is off: it needs throws, which did not start.", warnings);
        Assert.Contains(warnings, w => w.Contains("the manifest says wrong-id 1.0.0, the DLL first 1.0.0"));
        Assert.Contains("    menu 1.0.0: starts at the main menu", KeelParts.ReportText());

        KeelParts.Start(PartMoment.MainMenu, null, warnings.Add);

        Assert.Equal(new[] { "first", "second", "menu" }, started);
        Assert.Equal(5, warnings.Count);
        Assert.Contains("    menu 1.0.0: on", KeelParts.ReportText());
        Assert.Contains("    waits 1.0.0: it needs throws, which did not start", KeelParts.ReportText());
    }

    [Fact]
    public void Every_section_of_the_report_stands_on_its_own_and_a_failing_one_costs_no_other()
    {
        using var folder = new TempFolder();
        KeelParts.Find(folder.Path);
        KeelParts.AddReport(() => "One\n    on");
        KeelParts.AddReport(() => throw new InvalidOperationException("no facts"));
        KeelParts.AddReport(() => "Two\r\n    off\r\n");

        Assert.EndsWith("\nOne\n    on\n\nA part's report section failed: no facts\n\nTwo\n    off\n", KeelParts.ReportText().Replace("\r\n", "\n"));
    }

    // Keel's own lists are cast to the contract's, so names and order have to stay the same.
    [Fact]
    public void The_contracts_lists_are_keels()
    {
        Assert.Equal(Enum.GetNames(typeof(PluginState)), Enum.GetNames(typeof(PluginStatus)));
        Assert.Equal(Enum.GetNames(typeof(NoteKind)), Enum.GetNames(typeof(NoteLineKind)));
    }

    [Fact]
    public void The_contracts_version_is_the_release_not_the_fixed_assembly_version()
    {
        Assert.True(KeelParts.ContractVersion >= new Version(1, 0, 0));
        Assert.Equal(new Version(1, 0, 0, 0), typeof(IKeelPart).Assembly.GetName().Version);
    }
}
