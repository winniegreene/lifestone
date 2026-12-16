using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The one reading of a refused Lifestone Recall (<see cref="JourneyFacts.NoteRecallRefused"/>): the tie is lost by the refusal's code 0x049E, and not when a teleport began since the cast (ACE's refused cast starts none). The
/// stations that cast the recall ask it; two of them are driven here, the journey's travel and the recall-home station, with the refusal alone and with a teleport that began before it.
/// </summary>
public sealed class RecallTieLostTests
{
    /// <summary>The caller whose recall is refused.</summary>
    public enum Caller
    {
        JourneyTravel,
        RecallHomeStation,
    }

    [Theory]
    [InlineData(0x049Eu, false, true)]
    [InlineData(0x049Eu, true, false)] // a teleport began since the cast: the refusal was not the cast's answer
    [InlineData(0x04A3u, false, false)] // the portal's tie, not the lifestone's
    [InlineData(0x049Fu, false, false)]
    [InlineData(0x0400u, false, false)] // a missing component
    [InlineData(0u, false, false)]
    public void Only_a_049E_with_no_teleport_since_the_cast_marks_the_tie_lost(uint refusal, bool teleportBegan, bool lost)
    {
        var facts = new JourneyFacts { LifestoneTied = true };

        Assert.Equal(lost, facts.NoteRecallRefused(refusal, teleportBegan));
        Assert.Equal(!lost, facts.LifestoneTied);
    }

    [Theory]
    [InlineData(Caller.JourneyTravel, false, false)]
    [InlineData(Caller.RecallHomeStation, false, false)]
    [InlineData(Caller.JourneyTravel, true, true)]
    [InlineData(Caller.RecallHomeStation, true, true)]
    public void A_recall_refused_049E_loses_the_tie_at_each_caller_unless_a_teleport_began_since_the_cast(Caller caller, bool teleportFirst, bool tied)
    {
        // teleportFirst: the server teleports her (a tie held), then a stale 0x049E reaches the recall before it ends: the cast used its tie
        var got = caller == Caller.JourneyTravel ? ByJourneyTravel(teleportFirst) : ByRecallHomeStation(teleportFirst);

        Assert.Equal(tied, got);
    }

    private static bool? ByJourneyTravel(bool teleportFirst)
    {
        var t = new J1JourneyRig(J1JourneyRig.BeltCell) { LifestoneTied = teleportFirst }; // untied: ACE refuses the cast at once
        t.Context();
        t.Facts.LifestoneTied = true;
        var leg = t.Travel!.GoTo(t.View, new TravelRequest(JourneyGrounds.Holtburg, TravelPurpose.Home), t.Now);
        var injected = false;
        var end = t.Now + 300;
        TravelStatus status;
        while ((status = leg.Step(t.View, t.Now)) == TravelStatus.Running && t.Now < end)
        {
            t.Frame();
            if (teleportFirst && !injected && t.R.H.State.Self.Travel != SelfTravel.Present)
            {
                injected = true;
                t.R.WeenieError(0x049E);
            }
        }

        Assert.Equal(TravelStatus.Failed, status);
        Assert.Equal(teleportFirst, injected);
        return t.Facts.LifestoneTied;
    }

    private static bool? ByRecallHomeStation(bool teleportFirst)
    {
        var t = new J3bRig { Bound = teleportFirst }; // unbound: ACE refuses the cast at once
        var ctx = t.Context(f => f.LifestoneTied = true);
        var injected = false;
        var (_, status) = t.RunStation(new RecallHomeStation(), ctx, perFrame: _ =>
        {
            if (teleportFirst && !injected && t.Events.Any(e => e.StartsWith("teleport:", StringComparison.Ordinal)))
            {
                injected = true;
                t.R.WeenieError(0x049E);
            }
        });

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(teleportFirst, injected);
        return ctx.Facts.LifestoneTied;
    }
}
