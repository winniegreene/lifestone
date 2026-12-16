using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class RungChangeTests
{
    /// <summary>
    /// The way out's cast rules (<c>ManaWayOut.RecallCastRules</c>) hold for the rung change's Lifestone Recall, as they do for the recall station's: under the pound rule (no Mana Potion held) the cast is the pound, recast on a fizzle or a
    /// refusal for mana up to the fizzles her mana pays; under the potion rule (a potion held, her level at or under the file's) the recall's five fizzles. A live rung change cast it as <c>Travel(3)</c> under both (a Lifestone Recall cast at mana 313, logged <c>journey cast: try 1 ... (Travel(3), Automation)</c>).
    /// </summary>
    [Theory]
    [InlineData(0u, "Pound")]
    [InlineData(1u, "Travel(5)")]
    public void A_rung_changes_lifestone_recall_is_cast_under_the_way_outs_rules(uint potions, string rules)
    {
        var burrow = GroundCatalog.Get("tusker-burrow");
        var t = new RungRig(20, at: (0x8A020212, new System.Numerics.Vector3(58.6391f, -89.9231f, 6.005f)), manaPotions: potions);
        t.R.H.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse("[Settings]\nplan_cast_chance = 90\npotions_max_level = 40").Settings); // level 20 is at or under it: the potion rule applies while a potion is held
        var book = t.R.H.State.Self.Spellbook;
        book.IsKnown = true;
        book.Learn(RecallHome.LifestoneRecallSpell);
        t.R.CombatModeIs(Lifestone.Client.Session.Contracts.CombatModes.NonCombat);
        t.Portals(TravelRoutes.Default, "holtburg-to-network");
        t.RecallTo[RecallHome.LifestoneRecallSpell] = (0xA9B40019, new System.Numerics.Vector3(84f, 7.7f, 94f));

        t.RunStation(new RungChangeStation(), t.Context(burrow), maxSeconds: 120);

        var casts = t.R.H.Log.Lines.Where(l => l.Contains("journey cast: try 1", StringComparison.Ordinal) && l.Contains("(1635)", StringComparison.Ordinal)).ToList();
        var line = Assert.Single(casts);
        Assert.Contains($"({rules}, Automation)", line, StringComparison.Ordinal);
    }
}
