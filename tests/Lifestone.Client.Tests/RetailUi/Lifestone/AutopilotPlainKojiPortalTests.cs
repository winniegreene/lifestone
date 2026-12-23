using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>Koji's portals on the autopilot HUD (docs/session.md section 212): each move says why, by the places' names, in a player's words. The ground and portal names are placeholders.</summary>
public sealed class AutopilotPlainKojiPortalTests
{
    /// <summary>Every name an ask can end short with (<c>RungChangeStation.KojiAsk</c>).</summary>
    public static TheoryData<string> Misses => new()
    {
        "koji-portal:refused:not-set", "koji-portal:refused:no-tie", "koji-portal:refused:low-mana", "koji-portal:refused:failed", "koji-portal:absent", "koji-portal:no-answer", "koji-portal:no-gateway",
        "koji-portal:gate", "koji-portal:no-teleport", "koji-portal:tell-refused", "koji-portal:walk",
    };

    [Fact]
    public void The_ask_names_the_ground_and_the_places_the_walk_would_have_taken()
    {
        Assert.Equal("Asked Koji for a portal to Placeholder Cave: saves the walk through Town Network and Facility Hub.", AutopilotPlain.KojiPortalAsked("Placeholder Cave", ["Town Network", "Facility Hub"]));
        Assert.Equal("Asked Koji for a portal to Placeholder Cave: saves the walk through A, B and C.", AutopilotPlain.KojiPortalAsked("Placeholder Cave", ["A", "B", "C"]));
        Assert.Equal("Asked Koji for a portal to Placeholder Cave: saves the walk there.", AutopilotPlain.KojiPortalAsked("Placeholder Cave", []));
        Assert.Equal("Took Koji's portal to Placeholder Hall on the way to Placeholder Cave.", AutopilotPlain.KojiPortalTaken("Placeholder Hall", "Placeholder Cave"));
        Assert.Equal("Koji's portal led somewhere off the way to Placeholder Cave: finding the way from here.", AutopilotPlain.KojiPortalWrongPlace("Placeholder Cave"));
    }

    [Theory]
    [MemberData(nameof(Misses))]
    public void Every_way_an_ask_ends_short_has_its_words_and_none_is_jargon(string miss)
    {
        var text = AutopilotPlain.KojiPortalWalks("Placeholder Cave", miss);
        Assert.DoesNotContain(AutopilotPlain.NotExplained, text, StringComparison.Ordinal);
        Assert.StartsWith("No portal from Koji (", text, StringComparison.Ordinal);
        Assert.EndsWith("): walking to Placeholder Cave instead.", text, StringComparison.Ordinal);
        foreach (var sentence in new[] { text, AutopilotPlain.KojiTurnWaits, AutopilotPlain.KojiPortalAsked("Placeholder Cave", ["Town Network"]), AutopilotPlain.KojiPortalTaken("Placeholder Hall", "Placeholder Cave"), AutopilotPlain.KojiPortalWrongPlace("Placeholder Cave") })
        {
            Assert.True(AutopilotPlain.Jargon(sentence) is null, $"jargon '{AutopilotPlain.Jargon(sentence)}' in: {sentence}");
        }
    }
}
