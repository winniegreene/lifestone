using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Her damage line names its victim by name alone ("You scorch Tusker Guard for 40 points with ..."), so a line is put on the creature her cast was aimed at, not on the nearest of that name (<c>FightScenario.DealtGuid</c>). Over
/// the same scripted ACE as the other fight tests; nothing here needs the dats or a server.
/// </summary>
public sealed partial class FightScenarioTests
{
    /// <summary>
    /// Dora at level 55 in the Tusker Barracks: a guard beside her target took the target's damage lines in the live model, so at its own first decision it read hurt and the vulnerability lost to the bolt or a streak (22 of 107
    /// first decisions within 5 m read 1 % to 69 % on a guard she had never cast at; after her first cast at it the server pushed 38 % to 100 %). Here the second guard stands 12 m from her behind a wall while she kills the
    /// first 28 m off; then the wall is passed and it is her next target. Before: the first's five damage lines went on the second, the nearer of the name (200 of its 400), it read half its health and got no vulnerability. The session's health picture took
    /// them by the nearest rule too until the fight's ledger named them for it (<c>IDealtLines</c>).
    /// </summary>
    [Theory]
    [InlineData(0.0)] // each line comes with the bolt's projectile, before the fight confirms the cast (a bolt at point-blank)
    [InlineData(1.0)] // each line comes while the bolt is in flight, its cast in the ledger
    public void A_tusker_beside_her_target_does_not_take_her_target_s_damage_lines_and_gets_its_own_vulnerability(double hitDelay)
    {
        var r = new Rig(fight: new FightOptions { Kills = 2 }, openers: true) { HitDelay = hitDelay };
        var first = r.Add(TuskerGuid, TuskerGuard, FloorCell, 48, "Tusker Guard", hitsToKill: 6);
        r.Add(SecondTuskerGuid, TuskerGuard, OtherFloorCell, 32, "Tusker Guard");
        var walk = new FakeWalk { BlockedCell = OtherFloorCell, KeepBlockedCell = true };
        var scenario = r.Scenario(walk);

        for (var i = 0; i < 800 && !first.Dead; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(first.Dead);
        Assert.Equal(0, scenario.LiveHealth.DealtSince(SecondTuskerGuid)); // none of the first's lines went on it
        Assert.False(scenario.LiveHealth.TryGet(SecondTuskerGuid, 400, out _, out _)); // never told, never hit: unknown, which the picker reads as full
        var picture = ThreatBoard.For(r.View).Health; // the session's one picture, which the guard and the travel legs read, names the lines by the fight's casts too
        var second = picture.Read(SecondTuskerGuid, r.View.Clock.Now);
        Assert.Equal(0.0, second.Dealt); // before: the nearest rule put the first's lines on it
        Assert.NotEqual(HealthBasis.Counted, second.Basis);
        Assert.True(picture.LedgerLines >= 5, $"the fight's ledger named {picture.LedgerLines} line(s)");

        walk.BlockedCell = 0;
        Assert.Equal(ScenarioStatus.Succeeded, r.Run(scenario));

        var openerTargets = r.CastTargets.Where((_, i) => OpenerIds.Contains(r.CastSpells[i])).Distinct();
        Assert.Equal(new[] { TuskerGuid, SecondTuskerGuid }, openerTargets);
        Assert.Equal(2, scenario.OpenersLanded);
        var decided = r.Log.Lines.First(l => l.Contains("decide: ", StringComparison.Ordinal) && l.Contains(" on Tusker Guard 0x80001003 ", StringComparison.Ordinal));
        Assert.Contains("(health 100 % unknown, 12 m", decided, StringComparison.Ordinal);
        Assert.Contains("| chosen Debuff ", decided, StringComparison.Ordinal);
    }

    /// <summary>A weapon's blow is told by the name alone too. It comes off the creature the server holds for him, never off another of the name, and a blow at another name comes off neither.</summary>
    [Fact]
    public void A_blow_comes_off_the_creature_the_server_holds_for_him()
    {
        var r = new Rig();
        r.Add(TuskerGuid, TuskerGuard, FloorCell, 48, "Tusker Guard");
        r.Add(SecondTuskerGuid, TuskerGuard, FloorCell, 32, "Tusker Guard");
        var scenario = r.Scenario(new FakeWalk());
        for (var i = 0; i < 800 && scenario.LiveHealth.Selected == 0; i++)
        {
            r.Frame(scenario); // until the fight has picked its creature: from then on it hears the blows
        }

        SwingHold.Of(r.View).Ask(new ActionHandle(1, ActionKind.Attack, ActionSource.Test, "the test's attack", 0), TuskerGuid, 1);

        foreach (var name in new[] { "Tusker Guard", "Drudge Skulker" })
        {
            r.R.Server((p, s) => AceM3Writers.AttackerNotification(p, s, name, 1, 0.1, 40, false, 0));
        }

        Assert.Equal((40.0, 0.0), (scenario.LiveHealth.DealtSince(TuskerGuid), scenario.LiveHealth.DealtSince(SecondTuskerGuid)));
    }
}
