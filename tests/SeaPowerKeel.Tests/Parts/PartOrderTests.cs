using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Parts;
using Xunit;

namespace SeaPowerKeel.Tests.Parts;

public class PartOrderTests
{
    private static PartManifest Part(string id, params string[] requires)
    {
        var part = new PartManifest { Id = id, Dll = id + ".dll", Version = new Version(1, 0, 0), Contract = new Version(1, 0, 0) };
        foreach (string need in requires)
        {
            string[] sides = need.Split('@');
            part.Requires.Add(new PartNeed { Id = sides[0], Min = sides.Length > 1 ? Version.Parse(sides[1]) : null });
        }
        return part;
    }

    private static List<PartManifest> Order(params PartManifest[] parts) => PartOrder.Of(parts, new Version(1, 1, 0));

    private static string ProblemOf(List<PartManifest> parts, string id) => parts.First(p => p.Id == id).Problem;

    [Fact]
    public void A_part_comes_after_the_ones_it_requires()
    {
        List<PartManifest> parts = Order(Part("a", "c"), Part("b"), Part("c", "d"), Part("d"));

        Assert.Equal(new[] { "d", "c", "a", "b" }, parts.Select(p => p.Id));
        Assert.All(parts, p => Assert.Null(p.Problem));
    }

    [Fact]
    public void A_missing_part_holds_every_part_above_it_and_no_other()
    {
        List<PartManifest> parts = Order(Part("a", "b"), Part("b", "gone"), Part("c"));

        Assert.Equal("it needs gone, which is not in Keel's folder", ProblemOf(parts, "b"));
        Assert.Equal("it needs b, which cannot start", ProblemOf(parts, "a"));
        Assert.Null(ProblemOf(parts, "c"));
    }

    [Fact]
    public void A_circle_holds_its_parts_and_the_ones_that_need_them()
    {
        List<PartManifest> parts = Order(Part("a", "b"), Part("b", "c"), Part("c", "b"), Part("d"), Part("e", "e"));

        Assert.Equal("these parts require each other: b, c", ProblemOf(parts, "b"));
        Assert.Equal("these parts require each other: b, c", ProblemOf(parts, "c"));
        Assert.Equal("it needs b, which cannot start", ProblemOf(parts, "a"));
        Assert.Equal("these parts require each other: e", ProblemOf(parts, "e"));
        Assert.Null(ProblemOf(parts, "d"));
        Assert.Equal(5, parts.Count);
    }

    [Theory]
    [InlineData("1.0", null)]
    [InlineData("1.0.0", null)]
    [InlineData("1.1", "it needs b 1.1 or newer, this one is 1.0.0")]
    public void The_required_version_counts(string min, string problem) => Assert.Equal(problem, ProblemOf(Order(Part("a", "b@" + min), Part("b")), "a"));

    [Fact]
    public void A_part_made_for_a_newer_contract_is_held()
    {
        PartManifest same = Part("same"), newer = Part("newer");
        same.Contract = new Version(1, 1, 0);
        newer.Contract = new Version(1, 1, 1);

        List<PartManifest> parts = Order(same, newer);

        Assert.Null(ProblemOf(parts, "same"));
        Assert.Equal("it needs a newer Keel (part contract 1.1.1, this one has 1.1.0)", ProblemOf(parts, "newer"));
    }

    [Fact]
    public void A_part_cannot_require_one_that_starts_later()
    {
        PartManifest late = Part("late");
        late.Start = PartMoment.MainMenu;

        Assert.Equal("it needs late, which starts later", ProblemOf(Order(Part("early", "late"), late), "early"));
        PartManifest user = Part("user", "early");
        user.Start = PartMoment.MainMenu;
        Assert.Null(ProblemOf(Order(user, Part("early")), "user"));
    }

    [Fact]
    public void Of_two_parts_with_one_id_the_first_counts()
    {
        PartManifest second = Part("A");
        second.Dll = "copy.dll";

        List<PartManifest> parts = Order(Part("a"), second);

        Assert.Equal(new[] { null, "a.dll has the same id" }, parts.Select(p => p.Problem));
    }

    [Fact]
    public void A_broken_manifest_holds_only_what_needs_it()
    {
        var broken = new PartManifest { Id = "broken", Dll = "broken.dll", Problem = "its manifest names no Version" };

        List<PartManifest> parts = Order(broken, Part("a", "broken@1.0"), Part("b"));

        Assert.Equal("it needs broken, which cannot start", ProblemOf(parts, "a"));
        Assert.Null(ProblemOf(parts, "b"));
    }
}
