using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// What the rating reads of a creature's items and of the spreads of a fight (docs/rating.md, sections 3 and 4): the spells its items cast on it as ACE builds it, the spread of her kill's seconds, and what
/// each spawn rolled. The bestiary's numbers here are ACE's own, as <c>tools\fight-sim.ps1 rate-check</c> set them beside the built creatures on 2026-11-30 (L0: health, Magic Defense and resistance of
/// 2,343 kinds, none apart).
/// </summary>
public sealed class CreatureMagicTests
{
    private const uint AcolyteOfBreath = 34295, MasterOfWind = 87649, Orisis = 73184, Guard = 1629;

    private static readonly CreatureAttackTimes Times = CreatureAttackTimes.For(null);
    private static readonly CreaturePaces Paces = CreaturePaces.For(null);

    [Fact]
    public void A_kind_s_health_and_Magic_Defense_hold_what_its_items_cast_on_it()
    {
        // ACE's Creature.Health.MaxValue 250 and GetEffectiveMagicDefense 215 (rate-check L0, 2026-11-30): the weenies' own rows give 230 and 208
        Assert.Equal(250, Bestiary.Find(AcolyteOfBreath)!.Vitals.MaxHealth);
        Assert.Equal(215, Bestiary.Find(MasterOfWind)!.Defence.MagicDefence);
        var spawn = CreatureArms.WornOf(MasterOfWind)[0];
        Assert.Equal(2, spawn.MagicWards); // two of its pieces hold the Magic Defense imbue
        Assert.Equal(40, CreatureArms.WornAdd(spawn.Spells, SpellFact.Attribute, 6)); // Mind Blossom: Self + 40
        Assert.Equal((420, 215), CreatureTable.OnSpawn(MasterOfWind, spawn));
        Assert.Null(CreatureTable.OnSpawn(Guard, default)); // a kind nothing is cast on: its row holds both
    }

    [Fact]
    public void A_spell_an_item_casts_on_its_wielder_multiplies_its_resistance()
    {
        // Orisis's caster holds Numbing Chill, which doubles what cold does to its wielder, and Major Flame Ward (0.85): ACE's 0.3 and 0.765 against the weenie's own 0.15 and 0.9
        Assert.Equal(2 * CreatureResists.Stated(Orisis, "cold"), CreatureResists.Of(Orisis, "cold"), 9);
        Assert.Equal(0.85 * CreatureResists.Stated(Orisis, "fire"), CreatureResists.Of(Orisis, "fire"), 9);
        Assert.Equal(CreatureResists.Stated(Guard, "fire"), CreatureResists.Of(Guard, "fire"));
    }

    [Fact]
    public void A_worn_kind_s_outcomes_are_its_arms_split_by_the_spells_on_it()
    {
        var kinds = Bestiary.All.Where(k => CreatureArms.WornOf(k.Wcid).Count > 0).ToList();
        Assert.True(kinds.Count > 700);
        foreach (var kind in kinds)
        {
            var worn = CreatureArms.WornOf(kind.Wcid);
            Assert.Equal(1.0, worn.Sum(o => o.Chance), 3);
            Assert.Same(worn, CreatureArms.OutcomesOf(kind.Wcid)); // the rating's attack reads the spawn with its spells
            Assert.All(worn.SelectMany(o => o.Spells), s => Assert.NotNull(CreatureArms.WornSpellOf(s)));
        }
    }

    [Fact]
    public void The_hits_a_kill_takes_spread_as_their_chances_say()
    {
        Assert.Equal(1, KindRating.HitsAndSpread(10, 100, 0, 0, out var none));
        Assert.Equal(0, none);

        // one hit is under the health half the time, two never: 1.5 hits, with a mean square of 1 + 3 x 0.5
        Assert.Equal(1.5, KindRating.HitsAndSpread(150, 100, 0, 0.5, out var half));
        Assert.Equal(0.25, half, 9);
        Assert.Equal(KindRating.HitsToKill(150, 100, 0, 0.5), KindRating.HitsAndSpread(150, 100, 0, 0.5, out _));
    }

    [Fact]
    public void A_kill_s_seconds_spread_and_a_creature_s_heal_is_health_she_must_take_too()
    {
        var her = RatingFixtures.Synthetic();
        var kind = Bestiary.Find(Guard)!;
        var plain = KindRating.Of(her, kind);
        Assert.True(plain.Best.SecondsVariance > 0);
        Assert.True(plain.Best.SecondsThird > 0);

        var heals = new TargetMagic(HealPerSecond: 2, BuffsPerSecond: 0, RegenFactor: 1, MagicDefenceAdd: 0);
        var healed = KindRating.With(her, kind, in heals);
        Assert.False(heals.Wards);
        Assert.True(healed.Best.SecondsPerKill > plain.Best.SecondsPerKill);
        Assert.Equal(plain, KindRating.With(her, kind, default));
    }

    [Fact]
    public void A_group_s_loss_spreads_with_her_kills_seconds_and_with_what_each_spawn_rolled()
    {
        var her = RatingFixtures.Synthetic();
        var kind = Bestiary.Find(Guard)!;
        var member = new GroupMember(kind, 3, KindRating.Of(her, kind), Incoming.Of(her, kind, Times, Paces));
        var each = member.Rating.Best.SecondsPerKill;
        var rate = member.Incoming.PerSecond;
        GroupRating Fight(GroupMember m) => GroupRating.Of(her, [m], FightStart.Full(her, 0), 0.01);

        // her kills at their mean seconds: the hits' own spread alone
        var still = Fight(member with { Rating = member.Rating with { Best = member.Rating.Best with { SecondsVariance = 0, SecondsThird = 0 } } });
        Assert.Equal(member.Incoming.VariancePerSecond * each * 6, still.HealthLostVariance, 6);

        // each kill's seconds spread under every creature still alive: three, then two, then one
        var kills = Fight(member);
        Assert.Equal(still.HealthLostVariance + (member.Rating.Best.SecondsVariance * rate * rate * (9 + 4 + 1)), kills.HealthLostVariance, 6);
        Assert.Equal(still.HealthLost, kills.HealthLost, 9);

        // a spawn's own damage a second lasts until it dies: at one, two and three kills' seconds
        var spawns = Fight(member with { Incoming = member.Incoming with { SpawnVariance = 0.25 } });
        Assert.Equal(kills.HealthLostVariance + (0.25 * each * each * (1 + 4 + 9)), spawns.HealthLostVariance, 6);
        Assert.True(spawns.DeathTail >= kills.DeathTail);
    }

    [Fact]
    public void A_transfer_is_read_by_ACE_s_flags()
    {
        // Drain Health Other I (1237): the target is the source and the caster the destination, a drain. Health to Mana Other I (1705): her health into her own mana, which the dats do not mark resistable
        var drain = CreatureArms.SpellFactOf(1237)!.Value;
        Assert.True(drain is { IsDrain: true, TakesFromTarget: true, GivesToCaster: true, Resistable: true });
        var moved = CreatureArms.SpellFactOf(1705)!.Value;
        Assert.True(moved is { IsDrain: false, TakesFromTarget: true, GivesToCaster: false, Resistable: false, Proportion: 0.5, Destination: 6 });

        // Health to Mana Self II (1279) is the caster's own: no hit on her
        Assert.True(CreatureArms.SpellFactOf(1279)!.Value is { Self: true, TakesFromTarget: false });
    }
}
