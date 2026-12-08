using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// An order's errand on the autopilot HUD (docs/session.md section 212): the panel says what was asked, by the item's name, and never the errand's internal name. The item names are placeholders.
/// </summary>
public sealed class AutopilotPlainErrandTests
{
    private const string Internal = "order mcp-1-2.1: items mcp-1-2.1 to mcp-1-2.1";

    public static TheoryData<string[], string?[], string> Rows => new()
    {
        { ["equip"], ["Placeholder Helm"], "putting on Placeholder Helm" },
        { ["equip"], [null], "putting on a piece" },
        { ["equip", "equip"], ["Placeholder Helm", "Placeholder Coat"], "putting on Placeholder Helm and Placeholder Coat" },
        { ["equip", "equip", "equip"], ["A", "B", "C"], "putting on 3 pieces" },
        { ["equip", "equip"], ["Placeholder Helm", null], "putting on 2 pieces" },
        { ["buy", "equip"], ["Placeholder Robe", "Placeholder Robe"], "buying Placeholder Robe, then putting on Placeholder Robe" },
        { ["go", "give"], [null, "Placeholder Stone"], "travelling where you sent her, then handing over Placeholder Stone" },
        { ["get", "use", "use", "use"], [null, null, null, null], "getting an item, then using 3 items" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void The_errand_says_what_was_asked_by_name_and_never_its_internal_name(string[] kinds, string?[] things, string asked)
    {
        var errand = new PlainErrand([.. kinds.Select((k, i) => new PlainErrandItem(k, things[i]))]);
        var facts = new PlainFacts(AutopilotState.Travel, AutopilotState.Fight, StationKinds.Quest, null, null, false, false, false, null, null, "A ground", null, true,
            QuestName: Internal, Quest: QuestPurpose.Order, Errand: errand);

        var plain = AutopilotPlain.Describe(facts);

        Assert.Equal(new PlainNow($"Doing what you asked: {asked}.", "You asked for it.", $"Began what you asked: {asked}."), plain);
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! })
        {
            Assert.DoesNotContain("mcp-", text, StringComparison.Ordinal);
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }
}
