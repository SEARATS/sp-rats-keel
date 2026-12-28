using System;
using System.IO;
using System.Linq;
using SeaPowerKeel.Parts;
using Xunit;

namespace SeaPowerKeel.Tests.Parts;

public class PartManifestTests
{
    private static PartManifest Parse(params string[] lines) => PartManifest.Parse(lines, "/keel/Some.dll");

    private static string[] Good(params string[] more) => new[] { "[Part]", "Id=some", "Type=Some.Part", "Version=1.2.3", "Contract=1.0.0" }.Concat(more).ToArray();

    [Fact]
    public void Reads_every_line()
    {
        PartManifest part = Parse(Good("Start=main-menu", "Requires=keel-audio >= 1.2, keel-events", "; Id=other"));

        Assert.Null(part.Problem);
        Assert.Equal(("some", "Some.Part", PartMoment.MainMenu), (part.Id, part.Type, part.Start));
        Assert.Equal((new Version(1, 2, 3), new Version(1, 0, 0)), (part.Version, part.Contract));
        Assert.Equal(new[] { ("keel-audio", new Version(1, 2)), ("keel-events", null) }, part.Requires.Select(r => (r.Id, r.Min)));
    }

    [Fact]
    public void Starts_before_the_mods_unless_it_says_otherwise() => Assert.Equal(PartMoment.BeforeMods, Parse(Good()).Start);

    [Theory]
    [InlineData("Id=some", "names no Id")]
    [InlineData("Type=Some.Part", "names no Type")]
    [InlineData("Version=1.2.3", "names no Version")]
    [InlineData("Contract=1.0.0", "names no Contract")]
    public void Says_which_line_is_missing(string line, string problem) => Assert.Contains(problem, Parse(Good().Where(l => l != line).ToArray()).Problem);

    [Theory]
    [InlineData("Start=whenever", "unknown Start")]
    [InlineData("Requires=keel-audio >= new", "cannot be read")]
    [InlineData("Requires=>= 1.0", "cannot be read")]
    public void Says_what_it_cannot_read(string line, string problem) => Assert.Contains(problem, Parse(Good(line)).Problem);

    [Fact]
    public void Finds_the_manifests_of_a_folder_and_names_a_missing_dll()
    {
        using var folder = new TempFolder();
        File.WriteAllLines(Path.Combine(folder.Path, "B.part.ini"), Good());
        File.WriteAllLines(Path.Combine(folder.Path, "A.part.ini"), Good());
        File.WriteAllText(Path.Combine(folder.Path, "A.dll"), "");
        File.WriteAllText(Path.Combine(folder.Path, "C.dll"), "");

        var parts = PartManifest.In(folder.Path);

        Assert.Equal(new[] { "A.dll", "B.dll" }, parts.Select(p => Path.GetFileName(p.Dll)));
        Assert.Equal(new[] { null, "B.dll is not in Keel's folder" }, parts.Select(p => p.Problem));
    }
}
