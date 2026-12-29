using System;
using System.IO;
using System.Linq;
using SeaPowerKeel.Discovery;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class ModFilesTests
{
    private static readonly DateTime LongAgo = DateTime.UtcNow.AddDays(-1);

    private readonly TempFolder temp = new();
    private string Mod => Path.Combine(temp.Path, "mod");
    private string Cache => Path.Combine(temp.Path, "cache.txt");

    public ModFilesTests()
    {
        temp.Write("mod/Mod.dll", "");
        temp.Write("mod/lib/Deep.DLL", "");
        temp.Write("mod/voices/a/1.mp3", "");
        temp.Write("mod/voices/a/2.mp3", "");
        Settle();
    }

    private void Settle()
    {
        foreach (string dir in Directory.GetDirectories(Mod, "*", SearchOption.AllDirectories).Append(Mod))
            Directory.SetLastWriteTimeUtc(dir, LongAgo);
    }

    private ModFiles NextStart(bool ntfs = true) => new(Cache, _ => ntfs);

    private static string[] Names(string[] dlls) => dlls.Select(Path.GetFileName).OrderBy(n => n).ToArray();

    [Fact]
    public void Finds_what_a_plain_search_finds()
    {
        string[] plain = Directory.GetFiles(Mod, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToArray();

        Assert.Equal(plain.OrderBy(f => f), NextStart().Dlls(Mod).OrderBy(f => f));
        Assert.Equal(plain.OrderBy(f => f), NextStart().Dlls(Mod).OrderBy(f => f));
    }

    [Fact]
    public void The_next_start_lists_nothing_that_did_not_change()
    {
        NextStart().Dlls(Mod);
        ModFiles second = NextStart();

        Assert.Equal(new[] { "Deep.DLL", "Mod.dll" }, Names(second.Dlls(Mod)));
        Assert.Equal((0, 4), (second.Listed, second.Remembered));
    }

    [Fact]
    public void A_new_DLL_is_found_and_only_its_directory_listed()
    {
        NextStart().Dlls(Mod);
        temp.Write("mod/voices/a/New.dll", "");
        ModFiles second = NextStart();

        Assert.Contains("New.dll", Names(second.Dlls(Mod)));
        Assert.Equal((1, 3), (second.Listed, second.Remembered));
    }

    [Fact]
    public void A_DLL_and_a_folder_that_are_gone_are_forgotten()
    {
        NextStart().Dlls(Mod);
        File.Delete(Path.Combine(Mod, "Mod.dll"));
        Directory.Delete(Path.Combine(Mod, "lib"), true);

        Assert.Empty(NextStart().Dlls(Mod));
        Assert.DoesNotContain("Deep.DLL", File.ReadAllText(Cache));
    }

    [Fact]
    public void A_directory_that_has_just_changed_is_listed_again()
    {
        Directory.SetLastWriteTimeUtc(Mod, DateTime.UtcNow);
        NextStart().Dlls(Mod);
        ModFiles second = NextStart();
        second.Dlls(Mod);

        Assert.Equal((1, 3), (second.Listed, second.Remembered));
    }

    [Fact]
    public void On_a_drive_without_directory_times_every_start_lists_everything()
    {
        NextStart(ntfs: false).Dlls(Mod);
        ModFiles second = NextStart(ntfs: false);
        second.Dlls(Mod);

        Assert.Equal((4, 0), (second.Listed, second.Remembered));
    }

    [Theory]
    [InlineData("")]
    [InlineData("something else")]
    [InlineData("keel-folders 1\nx\tno number\t1\t\t")]
    public void A_damaged_memory_costs_only_time(string text)
    {
        File.WriteAllText(Cache, text);

        Assert.Equal(2, NextStart().Dlls(Mod).Length);
    }

    [Fact]
    public void A_missing_folder_throws_like_a_plain_search() =>
        Assert.Throws<DirectoryNotFoundException>(() => NextStart().Dlls(Path.Combine(temp.Path, "none")));

    [Fact]
    public void Tells_how_far_it_is()
    {
        ModFiles files = NextStart();
        (int Files, double Share) last = default;
        files.Seen = (folder, seen, share) =>
        {
            Assert.Equal(Mod, folder);
            Assert.InRange(share, 0, 1);
            last = (seen, share);
        };
        files.Dlls(Mod);

        Assert.Equal((4, 1.0), last);
    }
}
