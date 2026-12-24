using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The swordsman turns health into stamina and heals himself (<see cref="SecondWind"/>), before a pull and in the vitals keeper's pass on every walk alike: docs/hazzard.md, "His stamina".
/// </summary>
public sealed class SecondWindTests
{
    /// <summary>From an empty bar: the wand in his hand, the spell while it pays, sword and shield back, a kit until his health is over the line, and then no rest is left to take.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void He_gets_his_stamina_by_the_spell_and_heals_himself(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        var health = rig.Vital(MageTemplate.MaxHealth, out var most);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0), "the move did not end\n" + string.Join("\n", rig.P.R.H.Log.Lines.Where(l => l.Contains("stamina", StringComparison.OrdinalIgnoreCase)).Take(30)));

        Assert.All(rig.Casts, c => Assert.Equal(WindRig.First, c));
        var did = rig.Wind.Totals;
        Assert.True((rig.Casts.Count, 0) == (did.Casts, did.Fizzles), string.Join("\n", rig.P.R.H.Log.Lines.Where(l => l.Contains("[stamina]", StringComparison.Ordinal) || l.Contains("rest", StringComparison.Ordinal))));
        Assert.True(did is { Casts: > 0, Took: > 0, Gave: > 0, Seconds: > 0 });
        Assert.True(rig.HandsFull, "sword and shield are not back");
        Assert.True(rig.Run(() => rig.P.State.Self.Qualities.CombatMode == (hunt ? CombatModes.Melee : CombatModes.NonCombat), 10), "not in the stance he was in");
        Assert.True(rig.KitsUsed > 0);
        Assert.True(rig.Vital(MageTemplate.MaxHealth, out _) * 100 >= most * 80, $"health {rig.Vital(MageTemplate.MaxHealth, out _)} of {most}, {health} before");
        Assert.False(rig.Rests);
        var told = AutopilotPlain.TurnedHealth(rig.Wind.Last.Did.Took, rig.Wind.Last.Did.Gave, rig.Wind.Last.Healed);
        Assert.Equal($"Turned {did.Took} health into {did.Gave} stamina, then healed.", told.Story);
        Assert.Null(AutopilotPlain.Jargon(told.Doing + " " + told.Why));
        if (hunt)
        {
            Assert.Contains($"wind_casts={did.Casts} wind_fizzles=0 wind_health={did.Took} wind_stamina={did.Gave} wind_s=", rig.Fight!.VerdictFields(), StringComparison.Ordinal);
        }
    }

    /// <summary>Where the spell can not go he rests, his hands untouched, and the log says why.</summary>
    [Theory]
    [InlineData("no spell", "he knows no level of Health to Stamina Self")]
    [InlineData("no mana", "takes 10 mana, and 9 is free")]
    [InlineData("no wand", "no caster")]
    [InlineData("no room", "free pack slots are needed")]
    [InlineData("off", null)]
    public void Without_what_it_needs_he_rests_as_ever(string lacks, string? said)
    {
        foreach (var hunt in new[] { true, false })
        {
            var rig = new WindRig(hunt, lacks == "no spell" ? [WindRig.HealSelf] : [WindRig.First], file: lacks == "off" ? ["stamina_from_health = off"] : []);
            if (lacks == "no mana")
            {
                rig.P.Caster.SetVitals(9, 0);
            }
            else if (lacks == "no wand")
            {
                rig.P.Hands.Lose(rig.P.Wand);
            }
            else if (lacks == "no room")
            {
                for (var i = 0; i < 101; i++)
                {
                    _ = rig.P.Hands.Give(SwordsmanSheet.LeadScarabs with { Name = "Stone " + i });
                }
            }

            Assert.True(rig.Run(() => rig.Rests), "he does not rest");
            _ = rig.Run(() => false, 20);
            Assert.True(rig.Rests && rig.HandsFull);
            Assert.Empty(rig.Casts);
            Assert.Equal(0, rig.Wind.Moves);
            Assert.Equal(said is null ? 0 : 1, rig.Lines("the spell waits: "));
            Assert.True(said is null || rig.Lines(said) > 0, string.Join("\n", rig.P.R.H.Log.Lines.Where(l => l.Contains("the spell waits", StringComparison.Ordinal))));
        }
    }

    /// <summary>The mana that a due line of his own needs is not free for the spell. The line cast, or paid for beside it, the spell goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void His_own_lines_have_the_mana_first(bool hunt)
    {
        const uint ArmorSelf = 24;
        var rig = new WindRig(hunt, [WindRig.First, ArmorSelf]);
        _ = BuffPasses.Reading(rig.P.View, rig.P.Caster.Table, new BuffOptions(), rig.P.R.H.Log).RebuffDue(rig.P.Now, 60);
        var owed = (uint)BuffPasses.For(rig.P.State).ManaOwed(rig.P.Now);
        Assert.True(owed > 0);
        rig.P.Caster.SetVitals(owed + 9, 0);
        _ = rig.Run(() => false, 20);
        Assert.True(rig.Rests && rig.Casts.Count == 0);
        Assert.Equal(1, rig.Lines($"the spell waits: the lines of his own that are due need {owed} of his {owed + 9} mana"));

        rig.P.Caster.SetVitals(owed + 10, 0);
        Assert.True(rig.Run(() => rig.Casts.Count > 0, 20));
    }

    /// <summary>A fizzle takes no health and is cast again; the health the spell takes and what a fizzle takes of the mana are the server's own.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fizzle_is_cast_again(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        rig.P.Caster.FizzleNext(WindRig.First, 1);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0));
        Assert.Equal(1, rig.Wind.Totals.Fizzles);
        Assert.True(rig.Wind.Totals.Casts > 0 && rig.HandsFull);
    }

    /// <summary>An attack in the middle: the cast in flight finishes, the hands come back, no kit is used, and the health he gave counts for his lines from then on.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_attack_in_the_middle_gives_him_his_hands_back(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        Assert.True(rig.Run(() => rig.Casts.Count > 0));
        var cast = rig.Casts.Count;
        rig.Hit();
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, 20));
        Assert.True(rig.HandsFull);
        Assert.InRange(rig.Casts.Count, cast, cast + 1);
        Assert.Equal(0, rig.KitsUsed);
        var health = rig.Vital(MageTemplate.MaxHealth, out _);
        Assert.True(OwnHealthSpent.TryLevels(rig.P.View, out var read, out _));
        Assert.Equal(health, read);
    }

    /// <summary>
    /// Nothing takes the health he gives for a hit: its trend never falls, and what the emergency line, the retreat, the survival layer and the race read of it is what he had. At every frame of the move, before the cast's line came too.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_health_he_gives_is_no_hit(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        var trend = new HealthTrend();
        var before = rig.Vital(MageTemplate.MaxHealth, out _);
        var (fell, lowest) = (0.0, before);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, each: () =>
        {
            trend.Sample(rig.P.State, rig.P.Now);
            fell = Math.Min(fell, trend.TryRead(rig.P.Now, out var slope, out _) ? slope : 0);
            lowest = Math.Min(lowest, rig.Vital(MageTemplate.MaxHealth, out _));
            Assert.True(OwnHealthSpent.TryLevels(rig.P.View, out var read, out _));
            Assert.True(read >= before, $"the lines read {read} of {before}");
        }));
        Assert.True(lowest < before);
        Assert.Equal(0.0, fell, 6);
    }
}
