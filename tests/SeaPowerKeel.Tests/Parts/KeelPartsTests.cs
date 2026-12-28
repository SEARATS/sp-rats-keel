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
