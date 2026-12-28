using System.Linq;
using SeaPowerKeel.UI;
using Xunit;

namespace SeaPowerKeel.Tests.UI;

public class NotePointTests
{
    private const string Long = "and then a good many more words follow, so many that the whole point does not fit on one line";

    private const string LongRest = "nd then a good many more words follow, so many that the whole point does not fit on one line";

    private static NotePoint Point(string line) => new(NoteReader.Read(new[] { line }).Single());

    private static NewsItem Mod(params string[] notes)
    {
        var mod = new NewsItem();
        mod.Lines.AddRange(NoteReader.Read(notes));
        return mod;
    }

    [Fact]
    public void A_short_point_is_all_title()
    {
        NotePoint p = Point("- **Glass mode**: in the menu");
        Assert.Equal("Glass mode: in the menu", p.Title);
        Assert.False(p.HasMore);
    }

    [Theory]
    [InlineData("- **Your mod list stays whole**: " + Long, "Your mod list stays whole")]
    [InlineData("- The first sentence is the title. A" + LongRest, "The first sentence is the title")]
    public void A_long_point_opens_to_the_words_behind_its_title(string line, string title)
    {
        NotePoint p = Point(line);
        Assert.Equal(title, p.Title);
        Assert.Equal(title, p.OpenTitle);
        Assert.Equal("A" + Long.Substring(1), p.Rest);
        Assert.True(p.HasMore);
    }

    [Fact]
    public void A_long_sentence_without_a_title_is_cut_and_whole_once_opened()
    {
        NotePoint p = Point("- New: a window " + Long);
        Assert.StartsWith("New: a window", p.Title);
        Assert.EndsWith("…", p.Title);
        Assert.Equal("New: a window " + Long, p.OpenTitle);
        Assert.Equal("", p.Rest);
    }

    [Fact]
    public void Details_belong_to_the_point_above_them()
    {
        NewsItem mod = Mod("- One", "  - why: a", "    - more", "- Two");
        Assert.Equal(new[] { "One", "Two" }, mod.PlayerPoints.Select(p => p.Title));
        Assert.Equal(new[] { "why: a", "more" }, mod.PlayerPoints.First().Details.Select(l => l.Text));
        Assert.False(mod.PlayerPoints.Last().HasMore);
    }

    [Theory]
    [InlineData("### For mod authors")]
    [InlineData("### Under the hood")]
    [InlineData("## Internal")]
    [InlineData("[b]Technical changes[/b]")]
    public void Notes_for_mod_authors_are_no_player_points(string heading)
    {
        NewsItem mod = Mod("### For players", "- One", heading, "- Two");
        Assert.Equal(new[] { "One" }, mod.PlayerPoints.Select(p => p.Title));
        Assert.True(mod.Sections[1].ForAuthors);
    }

    [Fact]
    public void Internal_points_among_the_others_are_folded_with_their_details()
    {
        NewsItem mod = Mod("- One", "- Changed (internal): the code is split", "  - detail", "- Two");
        Assert.Equal(new[] { "One", "Two" }, mod.PlayerPoints.Select(p => p.Title));
        NoteSection inside = mod.Sections.Last();
        Assert.True(inside.ForAuthors);
        Assert.Equal(new[] { "The code is split" }, inside.Points.Select(p => p.Title));
        Assert.Single(inside.Points[0].Details);
    }

    [Fact]
    public void The_dots_of_a_name_end_no_title()
    {
        Assert.StartsWith("Now needs R.A.T.S. Rigging", Point("- Now needs R.A.T.S. Rigging and then some. " + Long).Title);
    }

    [Fact]
    public void Notes_with_nothing_for_players_are_shown_as_they_are()
    {
        Assert.Equal(new[] { "One" }, Mod("### Under the hood", "- One").PlayerPoints.Select(p => p.Title));
    }

    [Fact]
    public void Each_version_is_named_on_its_first_section_only()
    {
        var mod = new NewsItem();
        mod.Lines.AddRange(WhatsNew.ChangelogLines(new[] { "## 1.2", "### New", "- a", "### Fixes", "- b", "## 1.1", "- c", "## 1.0", "- d" }, "1.0"));
        Assert.Equal(new[] { ("1.2", "New"), ("", "Fixes"), ("1.1", "") }, mod.Sections.Select(s => (s.Version, s.Heading)));
    }

    [Fact]
    public void The_card_gets_the_first_words_that_say_something()
    {
        Assert.Equal("One", Mod("### New", "- One").FirstWords);
    }
}
