using System;
using System.IO;
using SeaPowerKeel.Discovery;
using SeaPowerKeel.Running;
using Xunit;

namespace SeaPowerKeel.Tests.Running;

public sealed class LibraryIndexTests : IDisposable
{
    private readonly TempFolder temp = new();
    private readonly LibraryIndex index = new();

    public void Dispose() => temp.Dispose();

    private ModFolder Mod(string name, params string[] dlls)
    {
        temp.Folder(name);
        foreach (string dll in dlls)
            temp.Write(Path.Combine(name, dll), "");
        return new ModFolder { Name = name, Path = Path.Combine(temp.Path, name) };
    }

    private string In(string folder, string dll) => Path.Combine(temp.Path, folder, dll);

    [Fact]
    public void A_library_only_a_switched_off_folder_has_is_no_longer_found()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("AB", "Other.dll");
        index.Add([a, b], []);

        index.Drop([a], [b], []);

        Assert.Null(index.Find("Lib"));
        Assert.Equal(In("AB", "Other.dll"), index.Find("Other"));
    }

    [Fact]
    public void The_next_folder_in_the_list_that_has_the_library_takes_over()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("B", "Lib.dll"), c = Mod("C", "Lib.dll");
        index.Add([a, b, c], []);

        index.Drop([a], [b, c], []);

        Assert.Equal(In("B", "Lib.dll"), index.Find("Lib"));
    }

    [Fact]
    public void A_copy_made_for_another_game_version_never_takes_over()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("B", "Lib.dll"), c = Mod("C", "Lib.dll");
        SkippedDll[] skipped = [new() { Path = Path.Combine(temp.Path, "B", ".", "Lib.dll"), Folder = b, VersionFiltered = true }];
        index.Add([a, b, c], skipped);

        index.Drop([a], [b, c], skipped);

        Assert.Equal(In("C", "Lib.dll"), index.Find("Lib"));
    }

    [Fact]
    public void A_copy_a_compat_pack_kept_out_never_takes_over()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("B", "Lib.dll");
        index.Add([a, b], []);
        index.Replace(In("B", "Lib.dll"), null);

        index.Drop([a], [b], []);

        Assert.Null(index.Find("Lib"));
    }

    [Fact]
    public void A_name_a_compat_pack_took_out_stays_out()
    {
        ModFolder a = Mod("A", "Held.dll", "Lib.dll"), b = Mod("B", "Held.dll");
        index.Add([a, b], []);
        index.Replace(In("A", "Held.dll"), null);
        index.Set("Held", null);

        index.Drop([a], [b], []);

        Assert.Null(index.Find("Held"));
    }

    [Fact]
    public void An_image_goes_with_the_folder_it_was_made_from_and_the_next_copys_image_is_used()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("B", "Lib.dll");
        string imageA = temp.Write(Path.Combine("cache", "a", "Lib.dll"), ""), imageB = temp.Write(Path.Combine("cache", "b", "Lib.dll"), "");
        index.Add([a, b], []);
        index.Replace(In("A", "Lib.dll"), imageA);
        index.Replace(In("B", "Lib.dll"), imageB);
        index.Set("Lib", imageA);

        index.Drop([a], [b], []);

        Assert.Equal(imageB, index.Find("Lib"));
    }

    [Fact]
    public void An_image_that_also_stands_for_a_folder_that_is_on_stays()
    {
        ModFolder a = Mod("A", "Lib.dll"), b = Mod("B", "Lib.dll");
        string image = temp.Write(Path.Combine("cache", "Lib.dll"), "");
        index.Add([a, b], []);
        index.Replace(In("A", "Lib.dll"), image);
        index.Replace(In("B", "Lib.dll"), image);
        index.Set("Lib", image);

        index.Drop([a], [b], []);

        Assert.Equal(image, index.Find("Lib"));
    }

    [Fact]
    public void A_folder_switched_on_again_gives_its_libraries_again()
    {
        ModFolder a = Mod("A", "Lib.dll");
        index.Add([a], []);
        index.Drop([a], [], []);

        index.Add([a], []);

        Assert.Equal(In("A", "Lib.dll"), index.Find("Lib"));
    }
}
