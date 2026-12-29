using System;
using SeaPowerKeel.Discovery;
using Xunit;

namespace SeaPowerKeel.Tests.Discovery;

public class ItemGetTests
{
    private sealed class Steam : ISteamDownloads
    {
        public bool Connected { get; set; } = true;
        public bool Online { get; set; } = true;
        public bool There;
        public int? Done;
        public int Asked;
        public void Get(ulong id) => Asked++;
        public bool Ready(ulong id) => There;
        public int? Percent(ulong id) => Done;
    }

    private static ulong next = 1000;       // the downloads are kept by id for the whole game

    private readonly Steam steam = new();

    private ItemGet Start(Func<bool> changed = null) => ItemGet.Start(next++, "Rigging", steam, 0, changed);

    [Fact]
    public void Runs_until_Steam_has_it()
    {
        ItemGet get = Start();
        Assert.Equal((1, "asking Steam ..."), (steam.Asked, get.Text));
        steam.Done = 40;
        Assert.True(get.Look(1));
        Assert.Equal("40 %", get.Text);
        Assert.False(get.Look(2));
        steam.There = true;
        Assert.True(get.Look(3));
        Assert.True(get.Done);
        Assert.False(get.Look(4));
    }

    [Fact]
    public void One_that_is_here_already_is_done_at_once()
    {
        steam.There = true;
        Assert.True(Start().Done);
        Assert.Equal(0, steam.Asked);
    }

    [Fact]
    public void An_immediate_result_notifies_the_open_menu()
    {
        steam.There = true;
        int seen = ItemGet.News;
        ItemGet get = Start();
        Assert.True(ItemGet.News > seen);
        Assert.Contains(get, ItemGet.Arrived());
    }

    [Fact]
    public void One_failed_poll_does_not_hold_up_the_other_downloads()
    {
        steam.There = true;
        ItemGet bad = Start(() => throw new InvalidOperationException("unreadable"));
        ItemGet good = Start(() => true);
        ItemGet.LookAtAll(1);
        Assert.Equal("unreadable", bad.Problem);
        Assert.True(good.Done);
    }

    [Fact]
    public void Offline_it_says_so_and_asks_nothing()
    {
        steam.Online = false;
        Assert.Equal("Steam is offline", Start().Problem);
        steam.Connected = false;
        Assert.Contains("no connection to Steam", Start().Problem);
        Assert.Equal(0, steam.Asked);
    }

    [Fact]
    public void An_update_waits_for_another_file()
    {
        bool changed = false;
        steam.There = true;
        ItemGet get = Start(() => changed);
        get.Look(1);
        Assert.True(get.Running);
        changed = true;
        get.Look(2);
        Assert.True(get.Done);
    }

    [Fact]
    public void An_update_Steam_does_not_have_ends_with_what_to_do()
    {
        steam.There = true;
        ItemGet get = Start(() => false);
        get.Look(ItemGet.SecondsForUpdate + 1);
        Assert.Contains("Steam has no newer version", get.Problem);
    }

    [Fact]
    public void Without_any_news_it_gives_up_and_can_be_started_again()
    {
        ItemGet get = Start();
        steam.Done = 10;
        get.Look(100);
        get.Look(200);
        Assert.True(get.Running);           // the last news was at 100
        get.Look(300);
        Assert.NotNull(get.Problem);
        ItemGet again = ItemGet.Start(get.Id, "Rigging", steam, 300);
        Assert.True(again.Running);
        Assert.Same(again, ItemGet.Of(get.Id));
        Assert.Same(again, ItemGet.Start(get.Id, "Rigging", steam, 301));
    }
}
