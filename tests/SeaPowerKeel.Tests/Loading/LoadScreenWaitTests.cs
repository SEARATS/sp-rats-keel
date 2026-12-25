using SeaPowerKeel.Loading;
using Xunit;

namespace SeaPowerKeel.Tests.Loading;

public class LoadScreenWaitTests
{
    private readonly LoadScreenWait wait = new(180);

    private bool Look(double now, bool done = false, bool box = false) => wait.Over(now, done, box);

    [Fact]
    public void A_question_first_seen_after_the_limit_still_holds_the_mods()
    {
        Assert.False(Look(0));
        Assert.False(Look(179.875));
        Assert.False(Look(180.125, box: true));
        Assert.False(Look(420, box: true));
        Assert.False(Look(420.25));             // answered: the game loads again
        Assert.True(Look(450, done: true));
    }

    [Fact]
    public void A_game_that_froze_for_minutes_and_then_asks_is_waited_for()
    {
        Assert.False(Look(0));
        Assert.False(Look(400, box: true));
    }

    [Fact]
    public void After_the_answer_the_load_gets_the_whole_time_again()
    {
        Look(0);
        Look(179);
        Look(179.25, box: true);
        Assert.False(Look(180));
        Assert.False(Look(359.75));
        Assert.True(Look(360));
    }

    [Fact]
    public void A_load_that_hangs_without_a_question_ends_the_wait()
    {
        Assert.False(Look(0));
        Assert.False(Look(179.75));
        Assert.True(Look(180));
    }

    [Fact]
    public void Done_ends_the_wait_even_with_a_box_left_behind() => Assert.True(Look(5, done: true, box: true));
}
