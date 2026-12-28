using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SeaPowerKeel.Contract;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.ModManager;
using Xunit;

namespace SeaPowerKeel.Tests.ModManager;

public class ModFactsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "keel-mods-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private sealed class Update : IWorkshopUpdate
    {
        public Update(string text) => Text = text;
        public DateTime Time => new(2026, 11, 7, 12, 0, 0, DateTimeKind.Utc);
        public string Text { get; }
    }

    private ModEntry Mod(string name, params (string file, string text)[] files)
    {
        string folder = Path.Combine(root, name);
        foreach ((string file, string text) in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file)));
            File.WriteAllText(Path.Combine(folder, file), text);
        }
        return new ModEntry { Name = name, Folder = folder, On = true, Facts = FolderFacts.Read(folder) };
    }

    [Fact]
    public void Reads_version_picture_and_code_from_the_folder()
    {
        FolderFacts facts = Mod("a", ("_info.ini", "x"), ("Mod.dll", "x"), ("preview.jpg", "x"), ("ships/a.ini", "x"),
            ("CHANGELOG.md", "# Changes\n## Unreleased\n- soon\n## 1.2.0 (2025-03-04)\n- new\n## 1.1.0\n- old\n")).Facts;
        Assert.Equal("1.2.0", facts.Version);
        Assert.Equal("Mod.dll", Assert.Single(facts.Dlls));
        Assert.Equal("ships/a.ini", Assert.Single(facts.GameFiles));
        Assert.EndsWith("preview.jpg", facts.Picture);
        Assert.Equal(5, facts.FileCount);
        Assert.Equal(new[] { "1.2.0", "1.1.0" }, facts.Notes.Select(n => n.Title));
        Assert.Equal("4 Mar 2025", facts.Notes[0].Day);
        Assert.Equal("new", facts.Notes[0].Lines.Single().Text);
    }

    [Fact]
    public void A_folder_that_is_gone_says_nothing() => Assert.Equal(0, FolderFacts.Read(Path.Combine(root, "none")).FileCount);

    [Fact]
    public void Two_mods_with_the_same_file_are_a_pair_but_not_one_that_only_adds_to_it()
    {
        ModEntry upper = Mod("a", ("ships/x.ini", "[General]"), ("readme.txt", "x")), adds = Mod("b", ("ships/x.ini", "#!append\n[General]")),
            lower = Mod("c", ("Ships/X.ini", "[General]"), ("readme.txt", "x")), off = Mod("d", ("ships/x.ini", "[General]"));
        off.On = false;
        SameFiles pair = Assert.Single(SameFiles.Among(new[] { upper, adds, lower, off }));
        Assert.Equal((upper, lower, 1), (pair.Upper, pair.Lower, pair.Count));
    }

    [Fact]
    public void Reads_items_from_Steams_answer_and_leaves_out_hidden_ones()
    {
        WorkshopItem item = Assert.Single(WorkshopItem.Parse("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE response>\n<response><publishedfiledetails>" +
            "<publishedfile><publishedfileid>7</publishedfileid><result>1</result><title>A &amp; B</title><description>one&#x1;two</description><file_size>2048</file_size>" +
            "<time_updated>1794001000</time_updated><subscriptions>12</subscriptions><favorited>3</favorited></publishedfile>" +
            "<publishedfile><publishedfileid>8</publishedfileid><result>9</result></publishedfile></publishedfiledetails></response>"));
        Assert.Equal((7ul, "A & B", 2048L, 12, 3), (item.Id, item.Title, item.Bytes, item.Subscribers, item.Favourites));
    }

    [Fact]
    public void Takes_only_Steams_own_pictures_from_a_page()
    {
        const string page = "var rgScreenshotURLs = {\n '1': 'https://images.steamusercontent.com/ugc/1/A/?imw=637',\n '2': 'https://example.com/x.jpg',\n '' : ''\n};";
        Assert.Equal("https://images.steamusercontent.com/ugc/1/A/?imw=637", Assert.Single(WorkshopItem.ScreenshotsOn(page)));
        Assert.Empty(WorkshopItem.ScreenshotsOn(null));
        Assert.False(SteamWeb.IsPicture("http://images.steamusercontent.com/a"));
        Assert.False(SteamWeb.IsPicture("https://steamusercontent.com.example.com/a"));
    }

    [Fact]
    public void A_Steam_note_has_its_first_line_as_title()
    {
        List<ChangeNote> notes = ChangeNote.FromSteam(new[] { new Update("1.0: new\n- one\n- two"), new Update("") });
        Assert.Equal("1.0: new", notes[0].Title);
        Assert.Equal(2, notes[0].Lines.Count);
        Assert.Equal("No notes", notes[1].Title);
    }

    [Fact]
    public void The_start_choice_reads_and_writes_both_settings()
    {
        (string at, string name) now = (ModProfiles.Default, "B");
        var start = new ProfileStart(new[] { "A", "B" }, () => now, (at, name) => now = (at, name));
        Assert.Equal(3, start.Selected);
        start.Choose(1);
        Assert.Equal((ModProfiles.Ask, "B"), now);
        start.Choose(2);
        Assert.Equal((ModProfiles.Default, "A"), now);
        now.name = "gone";
        Assert.Equal(-1, start.Selected);
    }
}
