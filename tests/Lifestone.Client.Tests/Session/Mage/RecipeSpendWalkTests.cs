using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Xunit.Abstractions;
using Server = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.Server;
using View = Lifestone.Client.Tests.Session.Mage.XpSpendRuleTests.View;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 roll push (live run 12, 2026-11-21, the climber at levels 65 and 66: the spend logged "xp: roll: ... buy first: ranks 0 -> 81 (skill 197, chance 0.804) for 342,089, in reach" at three calls and no Alchemy raise followed; her saved
/// Alchemy held 0 ranks). The wand errand waits for the roll's 0.80 floor and only the spend lifts the skill, so a push dropped without a word held the wand for good: a push lands only on a stat inside a share
/// (<see cref="MageSpendingPlanner.Compute"/>), Alchemy is in none, and the walk passed every stat off the named list but the Arcane Lore rule's target. What this proves: the walk sends the roll's ranks (off the named list, in no share),
/// each raise named for the roll, before the shares; a roll already at the floor buys nothing.
/// <para>On <see cref="LoreSpendTests"/>' rig: the rising table (a trained rank costs 15 x (2i + 1)), every stat at the plan of her total, Alchemy trained with no rank. ACE's recipe 789 rolls Alchemy against 150; 0.80 is skill 197
/// (<see cref="RecipeChance.SkillFor"/>; SkillCheck.GetSkillChance, SkillCheck.cs:7-12 @95ef426d: 0.804 at 197, 0.799 at 196).</para>
/// </summary>
public sealed class RecipeSpendWalkTests(ITestOutputHelper output)
{
    private const MageStatKind S = MageStatKind.Skill;
    private const uint Alchemy = MageTemplate.Alchemy, Difficulty = 150;

    [Fact]
    public void The_spend_raises_the_rolls_skill_to_its_floor_though_no_share_holds_it()
    {
        var floor = RecipeChance.SkillFor(Difficulty, RecipeChance.RollFloor);
        Assert.Equal(197u, floor);

        // At the floor: nothing is bought for the roll, and the walk raises no Alchemy.
        var (h0, s0) = LoreSpendTests.Qwinnie62([Alchemy]);
        var met = Spend(h0, s0, floor);
        Assert.Null(met.Failure);
        Assert.Null(met.RollPush);
        Assert.DoesNotContain(s0.Raised, r => r.Kind == S && r.Id == Alchemy);
        Assert.Contains(h0.Log.Lines, l => l.Contains("xp: roll: atlan-wand's roll (Alchemy 197 against 150: chance 0.804): at or over the 0.80 floor (skill 197): nothing is bought for it", StringComparison.Ordinal));

        // Ten points short: the ten trained ranks (15 x 10 x 10 = 1,500 on the rising table) are bought first, each named for the roll; none is passed over as off the list.
        var (h, server) = LoreSpendTests.Qwinnie62([Alchemy]);
        var rule = Spend(h, server, floor - 10);
        Assert.Null(rule.Failure);
        Assert.Equal(new SkillPush(Alchemy, 10, "atlan-wand's roll to 0.80"), rule.RollPush);
        Assert.Contains(h.Log.Lines, l => l.Contains("xp: roll: atlan-wand's roll (Alchemy 187 against 150: chance 0.752): buy first: ranks 0 -> 10 (skill 197, chance 0.804) for 1,500, in reach of ", StringComparison.Ordinal));
        Assert.Equal(Enumerable.Repeat((S, Alchemy), 10), server.Raised.Take(10).Select(r => (r.Kind, r.Id)));
        Assert.Equal(1_500L, server.Raised.Take(10).Sum(r => (long)r.Xp));
        Assert.DoesNotContain(server.Raised.Skip(10), r => r.Kind == S && r.Id == Alchemy);
        Assert.Equal(10u, server.RanksOf(S, Alchemy));
        Assert.Equal(10, h.Log.Lines.Count(l => l.Contains("xp: raise Alchemy", StringComparison.Ordinal) && l.Contains("(atlan-wand's roll to 0.80, before the shares)", StringComparison.Ordinal)));
        Assert.DoesNotContain(h.Log.Lines, l => l.Contains("xp: not on the list: Alchemy", StringComparison.Ordinal));
    }

    private XpSpendRule Spend(ActionHarness h, Server server, uint current)
    {
        var rule = new XpSpendRule(LoreSpendTests.Table, h.R.Log, maxRaises: 100_000, maxSeconds: 100_000, followLevel: true, healthLadder: LoreSpendTests.L, recipeFacts: () => new RecipeSpendFacts(Alchemy, current, Difficulty, "atlan-wand"));
        rule.Begin(new View(h));
        XpSpendRuleTests.Frames(h, server, rule.Tick);
        foreach (var line in h.Log.Lines.Where(l => l.Contains("xp: roll:", StringComparison.Ordinal) || l.Contains("xp: raise", StringComparison.Ordinal) || l.Contains("xp: not on the list", StringComparison.Ordinal) || l.Contains("xp: ended", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        return rule;
    }
}
