using System;
using System.Collections.Generic;
using System.Linq;
using SeaPowerKeel.Audio;
using SeaPowerKeel.Audio.Clips;
using SeaPowerKeel.Audio.Game;
using SeaPowerKeel.Audio.Observing;
using SeaPowerKeel.Audio.Playing;
using Xunit;

namespace SeaPowerKeel.Tests.Audio;

// Keel Audio's pure parts. Whether every game part it hooks exists in a game build: offline-check --audiocheck.
public class PointNameTests
{
    [Theory]
    [InlineData("unit", "unit.vessel.engine", true)]
    [InlineData("unit.vessel", "unit.vessel.engine", true)]
    [InlineData("unit.vessel.engine", "unit.vessel.engine", true)]
    [InlineData("*", "voice.line", true)]
    [InlineData("unit.vessel", "unit.vessels.engine", false)]
    [InlineData("unit.vessel.engine", "unit.vessel", false)]
    [InlineData("effect", "effect.explosion-large", true)]
    public void A_pattern_covers_its_own_branch_only(string pattern, string name, bool matches)
    {
        Assert.Equal(matches, PointNames.Matches(pattern, name));
    }

    [Fact]
    public void Related_names_lie_one_under_the_other()
    {
        Assert.True(PointNames.Related("unit.vessel.engine", "unit"));
        Assert.True(PointNames.Related("unit", "unit.vessel.engine"));
        Assert.False(PointNames.Related("unit.vessel", "unit.sub"));
    }

    [Theory]
    [InlineData(" Unit.Vessel ", "unit.vessel")]
    [InlineData("*", "*")]
    [InlineData("unit..engine", null)]
    [InlineData("unit.", null)]
    [InlineData("", null)]
    public void Patterns_are_compared_in_lower_case_and_must_name_something(string pattern, string normal)
    {
        Assert.Equal(normal, PointNames.Normalize(pattern));
    }

    [Theory]
    [InlineData("Explosion Large", "explosion-large")]
    [InlineData("ship.fire", "ship-fire")]
    [InlineData(null, "unknown")]
    public void A_game_key_cannot_split_a_name(string text, string segment)
    {
        Assert.Equal(segment, PointNames.Segment(text));
    }
}

public class SoundPointTests
{
    [Fact]
    public void Every_point_name_is_normal_and_unique()
    {
        IReadOnlyList<SoundPoint> all = SoundPoints.All;
        Assert.All(all, p => Assert.Equal(p.Name, PointNames.Normalize(p.Name)));
        Assert.Equal(all.Count, all.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void An_effect_name_finds_its_family_and_the_far_sound_its_own_point()
    {
        Assert.Equal(SoundPoints.Effect, SoundPoints.Find("effect.explosion-large").Name);
        Assert.Equal(SoundPoints.EffectFar, SoundPoints.Find("effect.far").Name);
        Assert.Null(SoundPoints.Find("unit.vessel.horn"));
    }

    [Fact]
    public void Branches_with_points_below_are_covered()
    {
        Assert.True(SoundPoints.Covers("unit"));
        Assert.True(SoundPoints.Covers("effect.gun-medium"));
        Assert.False(SoundPoints.Covers("radar"));
    }
}

public class ObserverTests
{
    [Fact]
    public void A_handler_gets_the_news_of_its_branch_until_disposed()
    {
        var list = new Observers<string>(_ => { });
        var got = new List<string>();
        IDisposable sub = list.Add("unit.vessel", got.Add, "test");

        list.Raise("unit.vessel.engine", "a");
        list.Raise("unit.sub.engine", "b");
        sub.Dispose();
        list.Raise("unit.vessel.engine", "c");

        Assert.Equal(new[] { "a" }, got);
        Assert.False(list.Wants("unit.vessel.engine"));
    }

    [Fact]
    public void A_handler_that_throws_is_logged_once_and_the_others_still_run()
    {
        var warnings = new List<string>();
        var list = new Observers<int>(warnings.Add);
        int seen = 0;
        list.Add("*", _ => throw new InvalidOperationException("boom"), "bad");
        list.Add("*", _ => seen++, "good");

        list.Raise("voice.line", 1);
        list.Raise("voice.line", 2);

        Assert.Equal(2, seen);
        Assert.Single(warnings);
        Assert.Contains("bad: * (2 errors)", list.Describe());
    }

    [Fact]
    public void A_new_pattern_asks_for_its_hooks()
    {
        var list = new Observers<int>(_ => { });
        var wanted = new List<string>();
        list.Wanted = wanted.Add;

        list.Add("effect", _ => { }, "test");

        Assert.Equal(new[] { "effect" }, wanted);
        Assert.True(list.WantsBranch("effect.explosion-large"));
        Assert.True(list.WantsBranch("*"));
        Assert.False(list.WantsBranch("unit"));
    }
}

public class ClipBudgetTests
{
    [Fact]
    public void The_least_recently_used_clips_go_first()
    {
        var budget = new ClipBudget(100);
        budget.Add("a", 40);
        budget.Add("b", 40);
        budget.Add("c", 40);
        budget.Touch("a");

        Assert.Equal(new[] { "b" }, budget.Over(_ => false));
    }

    [Fact]
    public void A_playing_clip_stays_even_over_the_budget()
    {
        var budget = new ClipBudget(50);
        budget.Add("a", 40);
        budget.Add("b", 40);

        Assert.Equal(new[] { "b" }, budget.Over(k => k == "a"));
        Assert.Empty(budget.Over(_ => true));
    }

    [Fact]
    public void Adding_a_key_again_replaces_its_size()
    {
        var budget = new ClipBudget(100);
        budget.Add("a", 40);
        budget.Add("a", 10);

        Assert.Equal(10, budget.Used);
        Assert.Equal(1, budget.Count);
    }
}

public class BusTests
{
    [Theory]
    [InlineData("radionet.alarms", true)]
    [InlineData("my_mod-2", true)]
    [InlineData("has space", false)]
    [InlineData("a=b", false)]
    [InlineData("", false)]
    public void A_bus_id_is_a_plain_settings_key(string id, bool ok)
    {
        Assert.Equal(ok, SoundBuses.BadId(id) == null);
    }

    [Fact]
    public void A_higher_priority_gets_a_lower_unity_number()
    {
        int[] order = new[] { BusPriority.Critical, BusPriority.High, BusPriority.Normal, BusPriority.Low }.Select(SoundBus.SourcePriority).ToArray();
        Assert.Equal(order.OrderBy(n => n), order);
        Assert.True(SoundBus.SourcePriority(BusPriority.Normal) > 128);   // the game's own sources keep the edge
    }
}

public class HoldTests
{
    [Fact]
    public void A_short_gap_is_no_end()
    {
        var hold = new Hold(3f);

        Assert.Equal(1, hold.Step(true, 0f));
        Assert.Equal(0, hold.Step(false, 1f));
        Assert.Equal(0, hold.Step(true, 2f));
        Assert.Equal(0, hold.Step(false, 3f));
        Assert.Equal(0, hold.Step(false, 5.9f));
        Assert.Equal(-1, hold.Step(false, 6f));
        Assert.Equal(0, hold.Step(false, 10f));
    }
}

public class VerbTests
{
    [Theory]
    [InlineData("unit.vessel.engine", SoundVerb.TakeOver, true)]
    [InlineData("effect.explosion-large", SoundVerb.Replace, true)]
    [InlineData("effect", SoundVerb.TakeOver, false)]
    [InlineData("weather.rain", SoundVerb.Layer, true)]
    [InlineData("weather.rain", SoundVerb.Replace, false)]
    [InlineData("voice.line", SoundVerb.TakeOver, true)]
    [InlineData("voice.line", SoundVerb.Shape, false)]
    [InlineData("music.track", SoundVerb.Layer, false)]
    [InlineData("ui.sensor-filter", SoundVerb.Mute, true)]
    [InlineData("video.tutorial", SoundVerb.Mute, false)]
    public void Each_point_names_the_verbs_it_takes(string name, SoundVerb verb, bool takes)
    {
        Assert.Equal(takes, Array.IndexOf(SoundPoints.Find(name).Verbs, verb) >= 0);
    }

    [Fact]
    public void Every_point_can_be_observed()
    {
        Assert.All(SoundPoints.All, p => Assert.Contains(SoundVerb.Observe, p.Verbs));
    }

    [Theory]
    [InlineData("unit", SoundVerb.TakeOver, true)]
    [InlineData("*", SoundVerb.Layer, true)]
    [InlineData("video", SoundVerb.Replace, false)]
    [InlineData("weather", SoundVerb.Replace, true)]
    public void A_pattern_reaches_a_verb_when_one_point_below_takes_it(string pattern, SoundVerb verb, bool covers)
    {
        Assert.Equal(covers, SoundPoints.Covers(pattern, verb));
    }
}

// A sound event holds Unity types the tests cannot load: the rules here look at strings.
public class RuleTests
{
    [Fact]
    public void The_first_answer_wins_and_no_answer_passes_on()
    {
        var rules = new Rules<string, string>(_ => { });
        rules.Add("unit", _ => null, "a");
        rules.Add("unit.vessel", _ => "b", "b");
        rules.Add("*", _ => "c", "c");

        Assert.Equal("b", rules.First("unit.vessel.engine", null));
        Assert.Equal("c", rules.First("music.track", null));
    }

    [Fact]
    public void A_rule_that_throws_is_skipped_and_counted()
    {
        var warnings = new List<string>();
        var rules = new Rules<string, bool>(warnings.Add);
        rules.Add("*", _ => throw new InvalidOperationException("boom"), "bad");
        rules.Add("*", _ => true, "good");

        Assert.True(rules.First("voice.line", null));
        Assert.True(rules.First("voice.line", null));
        Assert.Single(warnings);
        Assert.Contains("bad: * (2 errors)", rules.Describe());
    }

    [Fact]
    public void A_disposed_rule_tells_and_stops()
    {
        int removed = 0;
        var rules = new Rules<string, bool>(_ => { });
        rules.Wire(_ => { }, () => removed++);
        IDisposable mute = rules.Add("effect", _ => true, "m");

        mute.Dispose();

        Assert.Equal(1, removed);
        Assert.False(rules.Wants("effect.explosion-large"));
    }
}

public class SpeechQueueTests
{
    [Fact]
    public void The_most_urgent_speaks_first_then_the_oldest()
    {
        var q = new SpeechQueue<string>();
        q.Add("report", 5, 0f, 0f, null, false);
        q.Add("alarm", 1, 1f, 0f, null, false);
        q.Add("report2", 5, 2f, 0f, null, false);

        Assert.Equal("alarm", q.Next(_ => true));
        Assert.Equal("report", q.Next(_ => true));
        Assert.Equal("report2", q.Next(_ => true));
        Assert.Null(q.Next(_ => true));
    }

    [Fact]
    public void A_newer_line_with_the_same_key_takes_the_old_ones_place()
    {
        var q = new SpeechQueue<string>();
        q.Add("range 10", 5, 0f, 0f, "range", false);

        Assert.Equal("range 10", q.Add("range 8", 5, 1f, 0f, "range", false));
        Assert.Equal(1, q.Count);
        Assert.Equal("range 8", q.Next(_ => true));
    }

    [Fact]
    public void Old_news_is_dropped()
    {
        var q = new SpeechQueue<string>();
        q.Add("old", 5, 0f, 10f, null, false);
        q.Add("forever", 5, 0f, 0f, null, false);

        Assert.Empty(q.DropStale(10f));
        Assert.Equal(new[] { "old" }, q.DropStale(10.5f));
        Assert.Equal(1, q.Count);
    }

    [Fact]
    public void Only_a_more_urgent_cut_in_line_cuts()
    {
        var q = new SpeechQueue<string>();
        q.Add("urgent but polite", 1, 0f, 0f, null, false);
        var onAir = new[] { "on air" };
        Assert.Null(q.ToCut(onAir, _ => 5, (_, _) => true));
        q.Add("missile", 1, 0f, 0f, null, true);
        Assert.Equal("on air", q.ToCut(onAir, _ => 5, (_, _) => true));
        Assert.Null(q.ToCut(onAir, _ => 1, (_, _) => true));
        Assert.Null(q.ToCut(onAir, _ => 5, (_, waiting) => waiting != "missile"));   // another channel's line cuts nothing here
    }

    [Fact]
    public void A_line_not_ready_waits_while_others_go()
    {
        var q = new SpeechQueue<string>();
        q.Add("waits for the game", 1, 0f, 0f, null, false);
        q.Add("goes now", 5, 0f, 0f, null, false);

        Assert.Equal("goes now", q.Next(v => v == "goes now"));
        Assert.Equal(1, q.Count);
    }
}
