using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Scenarios;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-cast-wait</c>): the cast-wait watch reads the spell's own measured answer, not a typed 5.0 s. Run 11 named 59 casts, 37 of them Vitality Siphon, whose 347 answered casts took 4.35 s
/// on average and 5.91 s at the longest (the action log's <c>ms=</c>, 14:38 to 18:24 UTC 2026-11-21). Over the scripted caster.
/// </summary>
public sealed partial class FightScenarioTests
{
    [Fact]
    public void A_spell_whose_casts_take_longer_than_the_seed_is_named_once_then_judged_by_its_own_answers_M6_sprint()
    {
        var (r, scenario, _, _) = Engaged(attackable: true); // the board answers who attacks her: an attacker is a creature that may be attacked
        r.Caster.CastSeconds = 5.5; // every cast answered 5.5 s after it reaches the server, as Vitality Siphon's 5.0 to 5.9 s answers
        var answered = r.BoltAnswers.Count();

        for (var i = 0; i < 70; i++)
        {
            Hit(r, scenario, 1, 1.0); // an attacker on her the whole time
        }

        var bolts = r.BoltAnswers.Count() - answered;
        Assert.True(bolts >= 8, $"{bolts} casts answered");
        Assert.InRange(scenario.CastWaitLines, 1, 3); // the first slow cast at the seed, and at most a frame's rounding of the answer after; a 5.0 s rule names every one of them
        var line = r.Log.Lines.First(l => l.Contains("(m6-cast-wait)", StringComparison.Ordinal));
        Assert.Contains("over the seed 5.0 s", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cast_waiting_far_past_its_spells_longest_answer_is_still_named_M6_sprint()
    {
        var (r, scenario, _, _) = Engaged(attackable: true); // the board answers who attacks her: an attacker is a creature that may be attacked
        r.Caster.CastSeconds = 2.0;
        for (var i = 0; i < 45; i++)
        {
            Hit(r, scenario, 1, 1.0); // a dozen answers of 2 s measured: the spell's own measure stands
        }

        var spell = scenario.SpellId;
        Assert.True(r.R.Api.CastAnswers.Of(spell).Count >= CastAnswerMeasure.SampleBeforeLongest, $"{r.R.Api.CastAnswers.Of(spell).Count} answers measured");
        var before = scenario.CastWaitLines;
        r.Caster.CastSeconds = 4.5; // a stall of more than twice the spell's own time, under the old 5.0 s

        for (var i = 0; i < 10; i++)
        {
            Hit(r, scenario, 1, 1.0);
        }

        Assert.True(scenario.CastWaitLines > before, "the late cast is named though it is under 5.0 s");
        Assert.Contains(r.Log.Lines, l => l.Contains("(m6-cast-wait)", StringComparison.Ordinal) && l.Contains("own longest answer", StringComparison.Ordinal));
    }

    [Fact]
    public void The_measure_takes_the_longest_answer_once_its_sample_is_in_and_the_seed_before_M6_sprint()
    {
        var measure = new CastAnswerMeasure();
        Assert.Equal(FightScenario.CastWaitSeconds, measure.LateAfter(2328, FightScenario.CastWaitSeconds, out var seeded));
        Assert.True(seeded);

        measure.Note(2328, 5.91);
        Assert.Equal(5.91, measure.LateAfter(2328, FightScenario.CastWaitSeconds, out seeded), 3); // the longer of the seed and the longest measured, before the sample is in
        Assert.True(seeded);

        for (var i = 1; i < CastAnswerMeasure.SampleBeforeLongest; i++)
        {
            measure.Note(2328, 2.0);
        }

        Assert.Equal(5.91, measure.LateAfter(2328, FightScenario.CastWaitSeconds, out seeded), 3);
        Assert.False(seeded);
        measure.Note(1801, 1.6);
        Assert.Equal(FightScenario.CastWaitSeconds, measure.LateAfter(1801, FightScenario.CastWaitSeconds, out _)); // another spell keeps its own measure
    }
}
