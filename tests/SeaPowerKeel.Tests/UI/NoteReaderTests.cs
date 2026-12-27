using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.UI;
using Xunit;

namespace SeaPowerKeel.Tests.UI;

public class NoteReaderTests
{
    private static List<string> Shape(params string[] lines) => NoteReader.Read(lines).Select(l => $"{l.Kind} {l.Level} {l.Text}").ToList();

    [Fact]
    public void Headings_bullets_and_what_stands_under_them_keep_their_place()
    {
        Assert.Equal(new[] { "Heading 0 For players", "Bullet 0 One", "Bullet 1 why: a", "Bullet 2 more", "Bullet 0 Two" },
            Shape("### For players", "", "- One", "  - why: a", "    - more", "- Two"));
    }

    [Fact]
    public void A_bullet_that_goes_on_in_the_next_line_is_one_bullet()
    {
        Assert.Equal(new[] { "Bullet 0 a long point that goes on", "Bullet 0 next" }, Shape("- a long point", "  that goes on", "- next"));
    }

    [Theory]
    [InlineData("### Fixes")]
    [InlineData("### Fixes ###")]
    [InlineData("== Fixes ==")]
    [InlineData("[h2]Fixes[/h2]")]
    [InlineData("[b]Fixes[/b]")]
    [InlineData("**Fixes:**")]
    [InlineData("Fixes:")]
    public void Every_way_authors_write_a_heading_is_one(string line)
    {
        Assert.Equal(new[] { "Heading 0 Fixes", "Bullet 0 x" }, Shape(line, "- x"));
    }

    [Fact]
    public void Text_behind_a_heading_in_the_same_line_stands_under_it()
    {
        Assert.Equal(new[] { "Heading 0 Fixes", "Plain 0 fixed x" }, Shape("### Fixes ### fixed x"));
    }

    [Fact]
    public void A_heading_with_nothing_under_it_is_left_out()
    {
        Assert.Equal(new[] { "Heading 0 B", "Bullet 0 x" }, Shape("### A", "### B", "- x", "### C"));
    }

    [Fact]
    public void Steam_bullets_need_no_space()
    {
        Assert.Equal(new[] { "Bullet 0 Fixed the crash", "Bullet 0 New: b" }, Shape("[list]", "[*]Fixed the crash", "[*][b]New[/b]: b", "[/list]"));
    }

    [Theory]
    [InlineData("[b]Hotfix for the crash on load.[/b]", "Hotfix for the crash on load.")]
    [InlineData("**Restart the game after this update.**", "Restart the game after this update.")]
    public void A_bold_line_alone_is_text(string line, string text)
    {
        Assert.Equal(new[] { "Plain 0 " + text }, Shape(line));
        Assert.Equal(new[] { "Heading 0 Fixes", "Bullet 0 x", "Heading 0 Note", "Plain 0 " + text }, Shape("### Fixes", "- x", "### Note", line));
    }

    [Theory]
    [InlineData("### Fixes for C# mods", "Fixes for C# mods")]
    [InlineData("### Fixes for C#", "Fixes for C#")]
    [InlineData("## Keel == Anchor Chain now", "Keel == Anchor Chain now")]
    [InlineData("==Fixes==", "Fixes")]
    public void Marks_inside_a_heading_belong_to_it(string line, string heading)
    {
        Assert.Equal(new[] { "Heading 0 " + heading, "Bullet 0 x" }, Shape(line, "- x"));
    }

    [Theory]
    [InlineData("[b]New[/b] [url=https://x.y]page[/url] **bold** `code`", "New page bold code")]
    [InlineData("[*] item", "item")]
    [InlineData("1. first", "first")]
    [InlineData("answer *Restore* or *Keep*", "answer Restore or Keep")]
    [InlineData("3*4*5 tubes", "3*4*5 tubes")]
    [InlineData("v.117: Assigned CVW-8", "v.117: Assigned CVW-8")]
    [InlineData("C# fix", "C# fix")]
    [InlineData("#601 fixed", "#601 fixed")]
    [InlineData("-----", "")]
    [InlineData("[hr][/hr]", "")]
    [InlineData("###", "")]
    public void Marks_go_and_the_words_stay(string line, string words)
    {
        Assert.Equal(words, string.Join(" ", NoteReader.Read(new[] { line }).Select(l => l.Text)));
    }

    [Theory]
    [InlineData("- **Glass mode**: in the menu", "Glass mode")]
    [InlineData("- Fixed: the crash", "Fixed:")]
    [InlineData("- a plain point", "")]
    [InlineData("- a sentence that is much too long to be a lead before its colon: x", "")]
    public void The_opening_words_are_known(string line, string lead)
    {
        NoteLine note = NoteReader.Read(new[] { line }).Single();
        Assert.Equal(lead, note.Text.Substring(0, note.Lead));
    }

    [Fact]
    public void A_long_line_is_cut_at_a_word()
    {
        Assert.Equal("one two…", new NoteLine(NoteKind.Plain, "one two three four").Short(10));
        Assert.Equal("short", new NoteLine(NoteKind.Plain, "short").Short(10));
    }

    [Fact]
    public void Several_versions_are_told_apart_one_is_not_named_again()
    {
        string[] log = { "## 1.2.0 - today", "- new", "## 1.1.0", "- older", "## 1.0.0", "- had" };
        Assert.Equal(new[] { "1.2.0 - today", "new", "1.1.0", "older" }, WhatsNew.ChangelogLines(log, "1.0.0").Select(l => l.Text));
        Assert.Equal(new[] { "new" }, WhatsNew.ChangelogLines(log, "1.1.0").Select(l => l.Text));
    }
}
