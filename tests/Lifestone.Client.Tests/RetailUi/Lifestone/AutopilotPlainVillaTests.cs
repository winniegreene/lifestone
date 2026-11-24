using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// The villa's steps on the autopilot HUD (docs/session.md section 212): each station step says what she does and why, her own schedule's and an ordered one's; the stone fetch keeps its quest's words and, ordered, says so;
/// a step the HUD cannot name keeps the generic villa words. Every sentence passes the jargon check. The quest's name is a placeholder.
/// </summary>
public sealed class AutopilotPlainVillaTests
{
    private const string Stone = "The Minor Smoldering Stone (the stone a placeholder)";

    private static readonly QuestReason Writs = new(QuestPurpose.VillaWrit, WritsHeld: 4, WritsWanted: 7, WritGoal: "purchase+rent");

    private static PlainFacts Facts(string kind, VillaStep? step, bool ordered, QuestReason quest = default) =>
        new(AutopilotState.Trip, AutopilotState.Travel, kind, null, null, false, false, false, false, null, null, "Crater Caves", null, false, QuestName: kind == StationKinds.Quest ? Stone : null, Quest: quest, Villa: step, VillaOrdered: ordered);

    public static TheoryData<VillaStep, bool, string, string, string> Steps => new()
    {
        { VillaStep.Rent, false, "Paying the villa's rent.", "Its rent is due soon, and she carries it.", "Went to pay the villa's rent: it is due soon." },
        { VillaStep.Rent, true, "Paying the villa's rent.", "You asked for it.", "Ordered to pay the villa's rent." },
        { VillaStep.Purchase, false, "Buying the villa.", "She carries its full price.", "Went to buy the villa: she carries its full price." },
        { VillaStep.Purchase, true, "Buying the villa.", "You asked for it.", "Ordered to buy the villa." },
        { VillaStep.LockpickBuy, false, "Buying a Crude Lockpick from the Merchant.", "The villa's price takes a Crude Lockpick.", "Went to the Merchant: the villa's price takes a Crude Lockpick." },
        { VillaStep.LockpickBuy, true, "Buying a Crude Lockpick from the Merchant.", "You asked for it.", "Ordered to buy a Crude Lockpick from the Merchant." },
        { VillaStep.WritHandIn, false, "Handing stones to the Agent of the Arcanum.", "Her minor stones buy Writs of Refuge for the villa.", "Went to the Agent of the Arcanum: her minor stones buy Writs of Refuge." },
        { VillaStep.WritHandIn, true, "Handing stones to the Agent of the Arcanum.", "You asked for it.", "Ordered to hand stones to the Agent of the Arcanum." },
        { VillaStep.Storage, false, "Storing her finds at the villa.", "Her best finds go into the villa's chests.", "Went to her villa: to store her best finds." },
        { VillaStep.Storage, true, "Storing her finds at the villa.", "You asked for it.", "Ordered to store her finds at the villa." },
    };

    [Theory]
    [MemberData(nameof(Steps))]
    public void A_villa_station_step_says_what_she_does_and_why_her_own_or_ordered(VillaStep step, bool ordered, string doing, string why, string story)
    {
        var plain = AutopilotPlain.Describe(Facts(StationKinds.Villa, step, ordered));
        Assert.Equal(new PlainNow(doing, why, story), plain);
        AssertPlain(plain);
    }

    [Fact]
    public void The_stone_fetch_keeps_its_quest_words_and_ordered_says_you_asked_for_it()
    {
        var own = AutopilotPlain.Describe(Facts(StationKinds.Quest, VillaStep.WritFetch, ordered: false, Writs));
        Assert.Equal(AutopilotPlain.Describe(Facts(StationKinds.Quest, null, ordered: false, Writs)), own); // her own fetch: the quest's words, unchanged
        Assert.Equal("Two stones buy a Writ of Refuge, and writs buy the villa and its first rent: 4 of 7 writs held.", own.Why);

        var ordered = AutopilotPlain.Describe(Facts(StationKinds.Quest, VillaStep.WritFetch, ordered: true, Writs));
        Assert.Equal(
            new PlainNow("On a quest: The Minor Smoldering Stone.", "You asked for it. Two stones buy a Writ of Refuge, and writs buy the villa and its first rent: 4 of 7 writs held.", "Ordered to fetch a stone for the villa: The Minor Smoldering Stone."),
            ordered);
        Assert.Equal("You asked for it.", AutopilotPlain.Describe(Facts(StationKinds.Quest, VillaStep.WritFetch, ordered: true)).Why); // no writ count read: the order alone
        AssertPlain(own);
        AssertPlain(ordered);
    }

    [Fact]
    public void A_villa_step_the_hud_cannot_name_keeps_the_generic_words_which_the_scenario_logs()
    {
        foreach (VillaStep? step in new VillaStep?[] { null, VillaStep.None, VillaStep.WritFetch })
        {
            foreach (var ordered in new[] { false, true })
            {
                var plain = AutopilotPlain.Describe(Facts(StationKinds.Villa, step, ordered));
                Assert.Equal(new PlainNow("Working at her house.", AutopilotPlain.VillaUnnamed, "Went to her house."), plain);
                Assert.Same(AutopilotPlain.VillaUnnamed, plain.Why); // NotePlain's TODO(hud-plain-why) reads it by reference
                AssertPlain(plain);
            }
        }

        Assert.Null(AutopilotPlain.VillaWords(VillaStep.None));
        Assert.Null(AutopilotPlain.VillaWords(VillaStep.WritFetch)); // the fetch is a quest's move, not a villa station's
        foreach (var step in Enum.GetValues<VillaStep>().Where(s => s is not (VillaStep.None or VillaStep.WritFetch)))
        {
            Assert.NotNull(AutopilotPlain.VillaWords(step)); // every station step has its words
        }
    }

    private static void AssertPlain(PlainNow plain)
    {
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story ?? "-" })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }
}
