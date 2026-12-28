using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;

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
            Assert.Contains($" health_min={WindRig.Health}", rig.Fight.VerdictFields(), StringComparison.Ordinal); // nothing hit him
        }
        else
        {
            Assert.Equal(100, rig.Keeper!.MinHealthPercent);
        }
    }

    /// <summary>Where the spell can not go he rests, his hands untouched, and the log says why.</summary>
    [Theory]
    [InlineData("no spell", "he knows no level of Health to Stamina Self")]
    [InlineData("no mana", "takes 10 mana, and 9 is free")]
    [InlineData("no wand", "no caster")]
    [InlineData("no room", "free pack slots are needed")]
    [InlineData("no creature met", "he has seen no creature yet whose blows are known")]
    [InlineData("off", null)]
    public void Without_what_it_needs_he_rests_as_ever(string lacks, string? said)
    {
        foreach (var hunt in new[] { true, false })
        {
            var rig = new WindRig(hunt, lacks == "no spell" ? [WindRig.HealSelf] : [WindRig.First], met: lacks != "no creature met", file: lacks == "off" ? ["stamina_from_health = off"] : []);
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

    /// <summary>
    /// A walk that halts the keeper in the middle: the cast in flight finishes, his hands come back, and no kit is used for it. One whose hunt is gone altogether is over, and the watch over his hands gives them back. The health
    /// that nothing healed is gone for his lines then.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_move_its_caller_ends_leaves_no_hand_open(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        Assert.True(rig.Run(() => rig.Casts.Count > 0));
        if (hunt)
        {
            rig.Instead = static _ => { };
            Assert.True(rig.Run(() => rig.Wind.Dropped(rig.P.Now), 5) && !rig.Wind.Holds(rig.P.Now));
            rig.Wind.Stop(rig.P.View, rig.P.Now, "its caller is gone");
            Assert.True(HandsAside.Of(rig.P.State).Left);
        }
        else
        {
            _ = rig.Keeper!.Halt(rig.P.Now, "a creature came");
            Assert.True(rig.Run(() => rig.Wind.Moves > 0, 20));
            Assert.True(rig.HandsFull && !rig.Keeper.Busy);
        }

        Assert.Equal((1, 0), (rig.Wind.Moves, rig.KitsUsed));
        Assert.True(OwnHealthSpent.TryLevels(rig.P.View, out var read, out _));
        Assert.Equal(rig.Vital(MageTemplate.MaxHealth, out _), read);
        Assert.True(read < WindRig.Health);
    }

    /// <summary>A sword or a shield that the server does not let go of: nothing is cast, his hands are as they were, he rests, and the next try waits.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_swap_the_server_refuses_ends_in_a_rest(bool hunt, bool shield)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        _ = rig.P.Hands.RefusesPack.Add(shield ? SwordsmanSheet.Shield.Name : HandItem.AcademyDirk.Name);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, 30));
        Assert.True(rig.Run(() => rig.Rests, 10), "he does not rest");
        _ = rig.Run(() => false, 20);
        Assert.True(rig.Rests && rig.HandsFull);
        Assert.Equal((0, 1, 1), (rig.Casts.Count, rig.Wind.Moves, rig.Lines("no such cast for 60 s")));
        Assert.Equal((0, hunt ? 1 : 0), (rig.Lines("ended: he turned health into stamina"), rig.Lines("ended: he turned no health into stamina: the caster did not come to his hand")));
    }

    /// <summary>One slow answer of the server after another moves the price of his hands by a fifth of that swap, and one that failed moves it not at all: the next empty bar sends him to the spell again.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_slow_swap_does_not_price_the_spell_out(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        var seed = rig.Wind.HandSeconds;
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, each: () => rig.P.Hands.Answers = rig.P.Now % 3 < 0.1));
        Assert.True(rig.Wind.Last is { Did.Casts: > 0, Did.Seconds: > 15 }, $"{rig.Wind.Last}");
        Assert.InRange(rig.Wind.HandSeconds, seed + 1, seed + 5);

        (rig.P.Hands.Answers, var casts) = (true, rig.Casts.Count);
        _ = rig.Run(() => false, 20);
        rig.Spent();
        Assert.True(rig.Run(() => rig.Casts.Count > casts, 30), string.Join("\n", rig.P.R.H.Log.Lines.TakeLast(5)));
    }

    /// <summary>Hands that are not filled again after the casts end no heal: his kits give the health back all the same.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_swap_that_fails_after_the_casts_leaves_his_health_healed(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        Assert.True(rig.Run(() => rig.Wind.Totals.Casts > 0));
        _ = rig.P.Hands.RefusesPack.Add(HandItem.TrainingWand.Name);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0));
        Assert.Contains("his hands were not filled again", rig.Wind.Last.Why, StringComparison.Ordinal);
        Assert.True(rig.KitsUsed > 0 && rig.Vital(MageTemplate.MaxHealth, out var most) * 100 >= most * 80);
    }

    /// <summary>
    /// A creature that comes near ends the move with his health not healed. From there on his lines read what he has left, and the emergency's kit follows at once: the hunt's own, and the guard's on a walk.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_move_that_a_creature_ends_leaves_him_to_the_emergency(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        Assert.True(rig.Run(() => rig.Wind.Totals.Casts > 0));
        rig.Comes(0x80007009, 80);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, 20));
        var left = rig.Vital(MageTemplate.MaxHealth, out var most);
        Assert.True(left * 2 < most && rig.HandsFull, $"health {left} of {most}");
        Assert.Equal(0, rig.KitsUsed);

        var guard = rig.Guard();
        rig.Instead = hunt ? null : now => guard.Step(rig.P.View, now, "travel");
        Assert.True(rig.Run(() => rig.KitsUsed > 0, 10), "no kit follows");
    }

    /// <summary>
    /// The last half of a kit is kept for his fights, and he gives no more health than the uses over it give back: an average use heals him 51. With none over it the spell waits, the log says so, and he rests.
    /// </summary>
    [Theory]
    [InlineData(true, 10, 0)]
    [InlineData(false, 10, 0)]
    [InlineData(true, 11, 1)]
    [InlineData(false, 11, 1)]
    [InlineData(true, 12, 2)]
    [InlineData(false, 12, 2)]
    [InlineData(true, 20, 4)]
    [InlineData(false, 20, 4)]
    public void He_gives_what_his_kits_give_back_and_keeps_half_a_kit(bool hunt, int uses, int casts)
    {
        var rig = new WindRig(hunt, [WindRig.First], kits: uses);
        Assert.True(rig.Run(() => casts == 0 ? rig.Rests : rig.Wind.Moves > 0));
        _ = rig.Run(() => casts > 0, 20);
        Assert.Equal(casts, rig.Casts.Count);
        Assert.InRange(rig.KitsUsed, casts > 0 ? 1 : 0, uses - 10);
        Assert.Equal(casts > 0 ? 1 : 0, rig.Lines($"by kits, {uses - rig.KitsUsed} uses left, 10 of them kept for his fights)"));
        Assert.True(casts > 0 || rig.Lines("the spell waits: 10 of the 10 uses left of his kits are kept for his fights: ") == 1);
        Assert.True(rig.Vital(MageTemplate.MaxHealth, out var most) * 100 >= most * 60, "under the emergency's line");
    }

    /// <summary>His health alone calls for a rest, with stamina over its own line: it comes back before his health does, and he gives none of that for it.</summary>
    [Theory]
    [InlineData(true, 100u)]
    [InlineData(false, 140u)] // the kits of a walk take some of it
    public void Low_health_alone_sends_him_to_no_spell(bool hunt, uint stamina)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        rig.P.Caster.SetVitals(WindRig.Mana, stamina);
        rig.P.Caster.SetHealth(60);
        _ = rig.Run(() => false, 30);
        Assert.Empty(rig.Casts);
    }

    /// <summary>The blow he keeps health for is one on him as he fights, also with his shield in the pack for the next cast.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_blow_he_keeps_health_for_meets_his_shield(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        rig.P.Examine();
        var (blow, open) = (0.0, 0);
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, each: () =>
        {
            var now = rig.Wind.LargestBlow(rig.P.View, rig.P.Now);
            blow = rig.Wind.Holds(rig.P.Now) ? blow : now;
            open += rig.HandsFull ? 0 : 1;
            Assert.Equal(blow, now, 9);
        }));
        Assert.True(open > 0);
    }

    /// <summary>A creature gives him a blow where he is: under a roof in its own dungeon, outdoors also from the next landblock.</summary>
    [Theory]
    [InlineData(0x7F7F0101, 0x7F7F0250, true)]
    [InlineData(0x7F7F0101, 0x80800001, false)] // it stands outside the portal he came in by
    [InlineData(0x7F7F0101, 0x7F800101, false)] // the next number is another dungeon
    [InlineData(0xA9B40019, 0xAAB50020, true)]
    [InlineData(0xA9B40019, 0xABB40020, false)]
    [InlineData(0xA9B40019, 0xA9B30120, false)] // in a house of the next landblock
    [InlineData(0x7F7F0101, 0, false)] // its place is not known
    public void Only_what_stands_where_he_is_strikes_him(uint his, uint its, bool here)
    {
        Assert.Equal(here, SecondWind.SamePlace(his, its));
        if (his != 0x7F7F0101)
        {
            return;
        }

        var rig = new WindRig(true, [WindRig.First], met: false);
        rig.Comes(0x80007001, 70);
        var h = rig.P.R.H.R;
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(0x80007001, 1, 2, 2, 1, cell: its, x: 60));
        Assert.Equal(here, rig.Wind.LargestBlow(rig.P.View, rig.P.Now) > 0);
    }

    /// <summary>The spell waits until the last attack on him is ten seconds old. In a rest he lies as long as it waits, and gets up for it.</summary>
    [Fact]
    public void In_a_rest_soon_after_an_attack_he_lies_until_the_spell_may_go()
    {
        var w = new WindRig(hunt: true, [WindRig.First]);
        SwordsmanPullRestTests.HasABody(w.P.R);
        w.Spent();
        w.Hit();

        Assert.True(w.Run(() => w.Lines("rest: lying down (0x") == 1, 5));
        Assert.Empty(w.Casts);
        Assert.True(w.Run(() => w.Casts.Count > 0, 60));
        Assert.Equal(1, w.Lines("rest: standing up ("));
    }

    /// <summary>Of the lines that change no blow only two have his mana before the spell: the one that cuts his rests short and the one his strikes land by. They are cast before what still stands is renewed, and Focus goes last.</summary>
    [Fact]
    public void The_spell_waits_for_no_line_that_neither_guards_him_nor_serves_his_swings()
    {
        const uint ArmorSelf = 24;
        uint First(string line) => BuffProfiles.Swordsman.LineNamed(line)!.Spells[0].Id;
        double Owed(params uint[] known)
        {
            var rig = Trained(new WindRig(true, [WindRig.First, .. known]));
            _ = BuffPasses.Reading(rig.P.View, rig.P.Caster.Table, new BuffOptions(), rig.P.R.H.Log).RebuffDue(rig.P.Now, 60);
            return BuffPasses.For(rig.P.State).ManaOwed(rig.P.Now);
        }

        Assert.Equal(0, Owed(First("Focus Self"), First("Willpower Self")));
        Assert.All(BuffProfiles.SwordsmanFirst, line => Assert.True(Owed(First(line)) > 0, line));
        Assert.Equal(Owed(ArmorSelf), Owed(ArmorSelf, First("Focus Self")));

        var options = new BuffOptions();
        var all = Trained(new WindRig(true, [WindRig.First, First("Focus Self"), First("Rejuvenation Self"), ArmorSelf]));
        var cycle = BuffPasses.Reading(all.P.View, all.P.Caster.Table, options, all.P.R.H.Log);
        static WindRig Trained(WindRig rig)
        {
            var creature = GearCasts.SkillOf(DatReaderWriter.Enums.MagicSchool.CreatureEnchantment);
            rig.P.State.Self.Qualities.Skills[creature] = new SkillDesc(creature, 103, 1, SkillRules.TrainedClass, 0, 0u, 0, 0);
            return rig;
        }

        string[] Due()
        {
            _ = cycle.RebuffDue(all.P.Now, options.RebuffMarginSeconds);
            return [.. cycle.DueNames];
        }

        Assert.Equal(["Armor Self", "Rejuvenation Self", "Focus Self"], Due());
        all.Stands(ArmorSelf, options.RebuffMarginSeconds / 2);
        Assert.Equal(["Rejuvenation Self", "Armor Self", "Focus Self"], Due());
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
        Assert.Equal(1, rig.Lines($"the spell waits: the lines of his own that are due now or soon need {owed} of his {owed + 9} mana"));

        rig.P.Caster.SetVitals(owed + 10, 0);
        Assert.True(rig.Run(() => rig.Casts.Count > 0, 20));
    }

    /// <summary>A line of his own that stands finds the mana for its next cast as it comes due: what will not be back by then is held from now on. The spell goes with the rest of it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void His_own_line_that_comes_due_soon_has_its_mana_kept(bool hunt)
    {
        const uint ArmorSelf = 24;
        const double Soon = 20;
        var rig = new WindRig(hunt, [WindRig.First, ArmorSelf]);
        var options = new BuffOptions();
        _ = BuffPasses.Reading(rig.P.View, rig.P.Caster.Table, options, rig.P.R.H.Log);
        double Owed() => BuffPasses.For(rig.P.State).ManaOwed(rig.P.Now);
        var price = Owed();
        Assert.True(price > Soon * VitalsPolicy.ManaAtOne);

        rig.Stands(ArmorSelf, options.RebuffMarginSeconds + (price / VitalsPolicy.ManaAtOne) + 60);
        Assert.Equal(0, Owed()); // all of it is back before the line comes due

        rig.Stands(ArmorSelf, options.RebuffMarginSeconds + Soon);
        Assert.Equal(price - (Soon * VitalsPolicy.ManaAtOne), Owed(), 0.1);
        rig.P.Caster.SetVitals((uint)Owed() + 9, 0);
        _ = rig.Run(() => false, 5);
        Assert.True(rig.Rests && rig.Casts.Count == 0);
        Assert.True(rig.Lines("the spell waits: the lines of his own that are due now or soon need ") > 0);
        Assert.Equal(1, rig.Wind.InFight(rig.P.View, rig.P.Caster.Table, rig.P.R.H.Log, rig.P.Now).Count); // for his life that mana is free

        rig.P.Caster.SetVitals((uint)price + 10, 0);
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
            Assert.True(read >= before || rig.Wind.Moves > 0, $"the lines read {read} of {before}");
        }));
        Assert.True(lowest < before);
        Assert.Equal(0.0, fell, 6);
    }

    /// <summary>
    /// The same beside the vitals guard, from a health at which a cast leaves him under every line: the guard holds him for no heal, sends him nowhere and reads no fall in its race, and no emergency and no cut of a rest is in the
    /// log. The same health after a hit is the guard's at once. On a walk his health was due too, and with no stamina a kit heals nothing: the spell goes first there as well.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_he_gives_wakes_no_guard(bool hunt)
    {
        var rig = new WindRig(hunt, [WindRig.First]);
        rig.P.Caster.SetHealth(WindRig.Health * 6 / 10);
        var guard = rig.Guard();
        var (woken, lowest) = (0, WindRig.Health);
        bool Wakes() => guard.Step(rig.P.View, rig.P.Now, "travel") || guard.Holding || guard.RaceLost || guard.NothingPaid;
        Assert.True(rig.Run(() => rig.Wind.Moves > 0, each: () =>
        {
            woken += Wakes() || (guard.Race(rig.P.View, rig.P.Now, out _, out var race) && (race.Falling || race.Losing || race.Lost)) ? 1 : 0;
            lowest = Math.Min(lowest, rig.Vital(MageTemplate.MaxHealth, out _));
        }));
        Assert.True(lowest * 100 < WindRig.Health * 40, $"never under {lowest}");
        Assert.Equal((0, hunt ? 2 : 0, 0), (woken, rig.Lines("emergency: "), rig.Lines("health fell"))); // the hunt's two are of the health he began with: its line, and a kit that heals nothing at no stamina
        Assert.Equal(0, rig.Fight?.PullRestsCut ?? 0);

        rig.P.Caster.SetHealth(lowest);
        rig.Hit();
        Assert.True(rig.Run(Wakes, 5), "the guard does nothing for the same health after a hit");
    }

    /// <summary>
    /// With something on him he casts only where the race calls for it, in a hunt and in the fight-back of a walk alike: one cast of the level that gives the most for the seconds without his shield, no kit in the move, and
    /// sword and shield back at once. Uncalled he swings on with an empty bar.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void In_a_fight_he_casts_only_where_the_race_calls_for_it(bool hunt, bool called)
    {
        var rig = new WindRig(hunt: true, [WindRig.First, WindRig.Second]);
        var fightBack = new FieldStamina(rig.P.R.H.Log, "fight-back");
        rig.Instead = hunt ? null : now => fightBack.Step(rig.P.View, now, 0, null);
        var (next, kitsThen) = (0.0, -1);
        void Strikes()
        {
            if (rig.P.Now >= next)
            {
                rig.Hit();
                next = rig.P.Now + 2;
            }

            if (called && rig.Wind.Moves == 0)
            {
                rig.RaceCalls();
            }

            kitsThen = rig.Wind.Moves > 0 && kitsThen < 0 ? rig.KitsUsed : kitsThen;
        }

        Strikes();
        Assert.Equal(called, rig.Run(() => rig.Wind.Moves > 0, 20, Strikes));
        _ = rig.Run(() => false, 10, Strikes);
        Assert.Equal(called ? [WindRig.Second] : [], rig.Casts);
        Assert.Equal(called ? (66, 66, true) : (0, 0, false), ((int)rig.Wind.Totals.Took, (int)rig.Wind.Totals.Gave, rig.Wind.Last.InFight));
        Assert.True(rig.HandsFull && rig.P.State.Self.Qualities.CombatMode == CombatModes.Melee);
        Assert.True(kitsThen <= 0);
        Assert.Equal(called ? 1 : 0, rig.Lines("fight: turned 66 health into 66 stamina in 1 cast(s)"));
    }

    /// <summary>What a fight says on the panel names no rest: there was none to have.</summary>
    [Fact]
    public void The_panel_says_why_he_cast_in_a_fight()
    {
        var told = AutopilotPlain.TurnedHealth(66, 73, healed: false, inFight: true);
        Assert.Equal(("Turned 66 health into 73 stamina.", "His stamina was gone, and with more of it he can win this fight."), (told.Story, HisWords.Of(told.Why)));
        Assert.Null(AutopilotPlain.Jargon(told.Doing + " " + told.Why));
    }
}
