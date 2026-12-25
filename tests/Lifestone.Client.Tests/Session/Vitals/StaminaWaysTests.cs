using DatReaderWriter.Enums;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The one rule for the stamina of a character that casts nothing in the field (<see cref="StaminaWays"/>).</summary>
public sealed class StaminaWaysTests
{
    // Power and base mana of Health to Stamina Self I to IV (the SpellTable); the scripted table has the names alone
    private static readonly (uint Id, uint Power, uint Mana)[] Levels = [(1272, 1, 10), (1273, 50, 20), (1274, 100, 30), (1275, 150, 40)];

    private static List<WindLevel> Known(uint lifeMagic, int levels) =>
    [
        .. Levels.Take(levels).Select((l, i) => new WindLevel(
            WorldActionRig.Spell(l.Id, SpellType.Transfer) with { Name = "Health to Stamina Self " + (i + 1), School = MagicSchool.LifeMagic, BaseMana = l.Mana, Power = l.Power },
            BuffStatMods.TransferOf(l.Id)!.Value,
            GearCasts.Chance(lifeMagic, l.Power),
            MeasuredHeals.SelfSecondsSeedOf(i + 1))),
    ];

    /// <summary>
    /// His sheet with his own buffs (the simulator's <c>her</c> at level 12, 30 and 60: health, stamina, mana, Life Magic), an empty bar and a kit of 25 health a second. The second level gives more only once half his health
    /// is over the first one's cap of 50, and it costs twice the mana.
    /// </summary>
    [Theory]
    [InlineData(48u, 57u, 35, 61u, 2, 1272u, 24u, 22u)]
    [InlineData(132u, 155u, 78, 133u, 3, 1272u, 50u, 45u)]
    [InlineData(194u, 243u, 124, 202u, 4, 1273u, 97u, 97u)]
    public void The_level_is_the_one_that_spares_most_for_its_mana(uint health, uint stamina, double mana, uint lifeMagic, int known, uint spell, uint takes, uint gives)
    {
        var pick = StaminaWays.Pick(Known(lifeMagic, known), new WindInput(health, 0, stamina, mana, 20, 1.8, 1 / 25.0, 0.2, 1.9), out var why);

        Assert.Equal(string.Empty, why);
        Assert.Equal((spell, takes, gives), (pick!.Value.Level.Info.Id, pick.Value.Takes, pick.Value.Gives));
        Assert.True(pick.Value.Saves > 0);
    }

    /// <summary>None is cast that leaves him no more than a blow takes, that the mana does not pay for, or that spares no second.</summary>
    [Theory]
    [InlineData(100u, 0u, 78, 50, 1.8, "it would leave 50 health, and a blow here takes up to 50")]
    [InlineData(100u, 0u, 9, 23, 1.8, "Health to Stamina Self 1 takes 10 mana, and 9 is free")]
    [InlineData(100u, 0u, 78, 23, 30, "Health to Stamina Self 1 with its heal takes 5.4 s, and a rest gives as much stamina in 1.2 s")]
    [InlineData(100u, 155u, 78, 23, 1.8, "he can cast no level of it")]
    public void None_is_cast_where_it_does_not_pay(uint health, uint stamina, double mana, double blow, double rest, string said)
    {
        Assert.Null(StaminaWays.Pick(Known(133, 1), new WindInput(health, stamina, 155, mana, blow, rest, 1 / 25.0, 0.2, 1.9), out var why));
        Assert.Equal(said, why);
    }

    /// <summary>What his kits and his mana do not give back at once comes back at 0.18 health a second as he lies, 5.6 s a point: two of the 50 points short still pay, three do not.</summary>
    [Theory]
    [InlineData(50, true)]
    [InlineData(48, true)]
    [InlineData(47, false)]
    [InlineData(0, false)]
    public void Health_that_nothing_gives_back_at_once_is_priced_lying_down(double repays, bool pays)
    {
        var pick = StaminaWays.Pick(Known(133, 1), new WindInput(132, 0, 155, 78, 20, 1.8, 1 / 25.0, 0.2, 1.9) { Repays = repays, LyingSeconds = 1 / 0.18 }, out var why);

        Assert.Equal((pays, pays), (pick is not null, why.Length == 0));
    }

    /// <summary>A level he often fails is passed over for a lower one: each fizzle takes 5 mana and the seconds of a cast.</summary>
    [Fact]
    public void Its_chance_counts()
    {
        Assert.Equal(1273u, StaminaWays.Pick(Known(202, 2), new WindInput(194, 0, 243, 124, 20, 1.8, 1 / 25.0, 0.2, 1.9), out _)!.Value.Level.Info.Id);
        Assert.Equal(1272u, StaminaWays.Pick(Known(45, 2), new WindInput(194, 0, 243, 124, 20, 1.8, 1 / 25.0, 0.2, 1.9), out _)!.Value.Level.Info.Id);
    }

    /// <summary>With nothing on him what costs no coin goes before a drink; with his hands full a drink is the quickest.</summary>
    [Theory]
    [InlineData(false, true, true, true, StaminaWay.Spell)]
    [InlineData(false, false, true, true, StaminaWay.Rest)]
    [InlineData(false, false, false, true, StaminaWay.Drink)]
    [InlineData(false, false, false, false, StaminaWay.None)]
    [InlineData(true, true, true, true, StaminaWay.Drink)]
    [InlineData(true, true, true, false, StaminaWay.Spell)]
    [InlineData(true, false, true, false, StaminaWay.None)]
    public void The_ways_go_in_this_order(bool onHim, bool spell, bool rest, bool drink, StaminaWay way) => Assert.Equal(way, StaminaWays.Choose(onHim, spell, rest, drink));
}
