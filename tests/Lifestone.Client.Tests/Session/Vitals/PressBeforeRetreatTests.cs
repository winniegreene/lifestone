using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// M6 sprint (<c>m6-press-before-retreat</c>, <c>docs/session.md</c> section 152): the press the way out admits, on the live logs' own numbers. Runs 8 and 9 left for home three times with stamina 96 to 99% full because the fight's gate
/// admitted a press only when its whole base mana and the recall's need were both in hand (<c>base + recall &lt;= mana</c>), as if the press gave nothing:
/// <list type="bullet">
/// <item>run 8, <c>cache/m6/sprint/run8/step3-levelup.log</c> 2026-11-20 19:11:26.046 UTC: mana 86 of 367, line=84 (Lifestone Recall 74 + Drain Health Other I 10), stamina 336 of 348 (the policy line of 19:11:23.695);</item>
/// <item>run 9, <c>cache/m6/sprint/run9/step3-levelup.log</c> 2026-11-20 21:03:30.235 UTC: mana 87 of 369, line=84, stamina 348 of 350 (21:03:28.569); and 2026-11-21 06:22:21.898: mana 91 of 379, line=86 (76 + 10), stamina 99%.</item>
/// </list>
/// Her book holds Stamina to Mana Self II to VI and no I (<c>tools\fight-sim.ps1 cast "Stamina to Mana Self I" --her Qwinnie</c>, 2026-11-21: "her spell book holds no spell named"), base mana 20 to 60
/// (<see cref="BuffStatMods.StaminaToManaBaseMana"/>; the simulator's <c>cast</c> lines read the same).
/// </summary>
public sealed class PressBeforeRetreatTests
{
    private static readonly WayOutLine Run8 = ManaWayOut.LineOf(74, 10);

    private static readonly WayOutLine Run9Late = ManaWayOut.LineOf(76, 10);

    /// <summary>Her levels II to VI: (base mana, row).</summary>
    private static readonly (uint Base, TransferRow Row)[] Hers = [.. Enumerable.Range(2, 5).Select(level => (BuffStatMods.StaminaToManaBaseMana[level - 1], BuffStatMods.StaminaToMana[level - 1]))];

    /// <summary>The old test, kept here only to show what it said on these numbers.</summary>
    private static bool OldTest(uint mana, uint baseMana, in WayOutLine line) => (ulong)baseMana + line.RecallCost <= mana;

    [Theory]
    [InlineData(86u, 336u, false)] // run 8, 19:11:26
    [InlineData(87u, 348u, false)] // run 9, 21:03:30
    [InlineData(91u, 371u, true)] // run 9, 06:22:21 (line 86)
    public void On_the_three_retreats_the_old_test_admitted_no_level_and_the_worst_try_leaves_the_recall_paid_at_every_level(uint mana, uint stamina, bool late)
    {
        var line = late ? Run9Late : Run8;
        foreach (var (baseMana, row) in Hers)
        {
            Assert.False(OldTest(mana, baseMana, in line), $"the old test at base {baseMana}"); // 74 + 20 = 94 is over 86, 87 and (76 + 20) 91: no press at any stamina
            var give = ManaOrder.Give(in row, stamina);
            Assert.True(give > baseMana, $"base {baseMana} gives {give} from stamina {stamina}");
            Assert.True(ManaWayOut.PressKeepsRecall(mana, baseMana, give, in line), $"base {baseMana}, give {give}");
        }
    }

    [Fact]
    public void A_fizzle_that_would_take_the_recall_is_never_admitted_and_the_fizzles_paid_are_counted_from_the_mana()
    {
        var (baseMana, row) = Hers[0]; // Stamina to Mana Self II, 20
        var give = ManaOrder.Give(in row, 336);

        Assert.Equal(5u, ManaConversionModel.FizzleMana); // ACE Player.CalculateManaUsage: CastFailed costs 5 (Player_Magic.cs 566-572 @95ef426d)
        Assert.False(ManaWayOut.PressKeepsRecall(78, baseMana, give, in Run8)); // a fizzle leaves 73, under the recall's 74
        Assert.True(ManaWayOut.PressKeepsRecall(79, baseMana, give, in Run8)); // a fizzle leaves 74: paid
        Assert.False(ManaWayOut.PressKeepsRecall(73, baseMana, give, in Run8)); // under the recall already

        Assert.Equal(2, ManaWayOut.FizzlesPaid(86, in Run8)); // 86 - 10 = 76 is paid, 86 - 15 = 71 is not
        Assert.Equal(1, ManaWayOut.FizzlesPaid(79, in Run8));
        Assert.Equal(0, ManaWayOut.FizzlesPaid(78, in Run8));
        Assert.Equal(0, ManaWayOut.FizzlesPaid(74, in Run8));
        Assert.Equal(0, ManaWayOut.FizzlesPaid(10, in Run8));
    }

    [Fact]
    public void A_landing_that_gives_less_than_its_cost_is_not_admitted_where_it_would_take_the_recall()
    {
        // A press from almost no stamina: the landing at its whole base costs more than it gives.
        var (baseMana, row) = Hers[4]; // Stamina to Mana Self VI, 60
        var give = ManaOrder.Give(in row, 20);
        Assert.True(give < baseMana, $"give {give}");
        Assert.False(ManaWayOut.PressKeepsRecall(86, baseMana, give, in Run8)); // 86 - 60 + give is under 74
        Assert.True(ManaWayOut.PressKeepsRecall(200, baseMana, give, in Run8)); // with the mana over it, the same press keeps the recall
    }
}
