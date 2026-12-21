using System.Collections.Generic;
using SeaPowerKeel.Sound.Playing;
using Xunit;

namespace SeaPowerKeel.Tests.Sound;

public class SpeechCutTests
{
    private sealed record Line(string Speaker, int Priority);

    private static SpeechQueue<Line> Waiting(Line line, bool cutIn = true)
    {
        var queue = new SpeechQueue<Line>();
        queue.Add(line, line.Priority, 0f, 0f, null, cutIn);
        return queue;
    }

    private static bool SameSpeaker(Line on, Line waiting) => on.Speaker == waiting.Speaker;

    [Fact]
    public void A_warning_stops_the_less_urgent_line_that_holds_it_and_no_other()
    {
        Line own = new("Yorktown", 6), other = new("Drover", 7);

        Line cut = Waiting(new Line("Yorktown", 2)).ToCut(new[] { other, own }, l => l.Priority, SameSpeaker);

        Assert.Same(own, cut);
    }

    [Fact]
    public void Of_several_that_hold_it_the_least_urgent_stops()
    {
        Line reply = new("Drover", 3), routine = new("Invader", 6);

        Line cut = Waiting(new Line("Yorktown", 2)).ToCut(new List<Line> { reply, routine }, l => l.Priority, (_, _) => true);

        Assert.Same(routine, cut);
    }

    [Theory]
    [InlineData(2, true)]     // as urgent as the line on air
    [InlineData(1, false)]    // more urgent, but does not cut in
    public void Nothing_stops_for_a_line_that_may_not_cut_in(int priority, bool cutIn)
    {
        Line onAir = new("Yorktown", 2);

        Assert.Null(Waiting(new Line("Yorktown", priority), cutIn).ToCut(new[] { onAir }, l => l.Priority, SameSpeaker));
    }
}
