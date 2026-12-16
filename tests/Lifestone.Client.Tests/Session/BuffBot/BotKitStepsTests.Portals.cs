using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>The kit's portal steps: Item Enchantment trained with the credits left before any raise, and the ties last, read first and cast only while ACE's tie of a side names another portal.</summary>
public sealed class BotKitPortalStepsTests
{
    private const uint Bot = 0x50000009;
    private const uint SidePack = 0x80000100;
    private static readonly Lifestone.Data.CharacterCreation.XpTableData Xp = Lifestone.Client.Tests.Session.ScriptedMage.SyntheticTable();
    private static readonly KojiPortal Left = new(BuffBotPortalSide.Left, 22657, "Tusker Armory");
    private static readonly KojiPortal Right = new(BuffBotPortalSide.Right, 31042, "Mite Hive");

    private static BotKitPlan Plan(params KojiPortal[] ties)
    {
        var classes = Enumerable.Repeat(Lifestone.Client.Session.Scenarios.HeadlessCharacter.UntrainedSkill, Lifestone.Client.Session.Contracts.CharacterCreateIntent.RequiredSkillCount).ToArray();
        var (picks, left) = BotKit.Credits(50, _ => 6, _ => 16);
        return new BotKitPlan(BotKit.Intent("Koji the Enchanter", classes, picks), picks, left, BotKit.Raises(Xp), [2066, BotPortals.PrimaryTie], [new(BotKit.PackWcid, 1, "its side pack", false)])
        {
            Trains = [new BotTrain(MageTemplate.ItemEnchantment, "Item Enchantment", 8)],
            Ties = ties,
        };
    }

    // A whole kit but the portals: every stat at its top, the spells known, the pack held, gives allowed.
    private static BotKitSnapshot Whole(BotKitPlan plan, (uint, uint)? ties = null) =>
        new(Bot, 0, plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new BotStat(r.Ranks, (uint)r.Xp, false)), plan.Spells.ToHashSet(), [new BotHeld(SidePack, BotKit.PackWcid, 1, false, Bot, 0, SidePack: true, Capacity: 24)], BotKitSteps.AllowGiveOption, Ties: ties);

    [Fact]
    public void An_untrained_item_enchantment_is_trained_first_and_too_few_credits_is_a_fault_by_name()
    {
        var plan = Plan();
        var stats = plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new BotStat(0, 0, r.Id == MageTemplate.ItemEnchantment));
        var bare = new BotKitSnapshot(Bot, 0, stats, new HashSet<uint>(), [], 0, Credits: 10);
        var train = BotKitSteps.Next(plan, Xp, bare);
        Assert.Equal((BotKitStepKind.Train, MageTemplate.ItemEnchantment, 8L), (train.Kind, train.Train!.Skill, train.Amount));

        var poor = BotKitSteps.Next(plan, Xp, bare with { Credits = 7 });
        Assert.Equal(BotKitStepKind.Fault, poor.Kind);
        Assert.Contains("costs 8 credits to train and it holds 7", poor.Label, StringComparison.Ordinal);

        // Trained: the experience its raise costs is next, as for every raise.
        var trained = bare with { Stats = plan.Raises.ToDictionary(r => (r.Kind, r.Id), r => new BotStat(0, 0, false)) };
        Assert.Equal(BotKitStepKind.Xp, BotKitSteps.Next(plan, Xp, trained).Kind);
    }

    [Fact]
    public void With_no_portals_set_a_whole_kit_is_done_without_reading_the_ties()
    {
        var plan = Plan();
        Assert.Equal(BotKitStepKind.Done, BotKitSteps.Next(plan, Xp, Whole(plan)).Kind);
    }

    [Fact]
    public void Its_ties_are_read_then_each_side_tied_only_while_ace_names_another_portal()
    {
        var plan = Plan(Left, Right);
        Assert.Equal(BotKitStepKind.ReadTies, BotKitSteps.Next(plan, Xp, Whole(plan)).Kind);

        var first = BotKitSteps.Next(plan, Xp, Whole(plan, (0, 0)));
        Assert.Equal((BotKitStepKind.Tie, Left), (first.Kind, first.Portal));

        var second = BotKitSteps.Next(plan, Xp, Whole(plan, (Left.Wcid, 0)));
        Assert.Equal((BotKitStepKind.Tie, Right), (second.Kind, second.Portal));

        Assert.Equal(BotKitStepKind.Done, BotKitSteps.Next(plan, Xp, Whole(plan, (Left.Wcid, Right.Wcid))).Kind);

        // The setting's left portal changed: only the left side is tied again.
        var moved = Plan(Left with { Wcid = 1234 }, Right);
        var again = BotKitSteps.Next(moved, Xp, Whole(moved, (Left.Wcid, Right.Wcid)));
        Assert.Equal((BotKitStepKind.Tie, 1234u), (again.Kind, again.Wcid));
    }
}
