using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The read of the rung again at the trip's home (<see cref="JourneyFacts.NextRungGroundAfterPass"/>) comes after her own pass (<see cref="JourneyFacts.GatePass"/>). Qwinnie's run of 2026-12-07
/// (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>): at 10:36:00.578 the first read was <c>gate-held:burrow</c> (Impenetrability and Bludgeon Bane up: level 0 of 3, both just learned); at 10:36:00.579 "the buff bot is not due",
/// so no pass ran, and the read again in the same millisecond read the gate held again; her pass at home then cast both, and the cycle's check read <c>rung-moved:burrow</c> at 10:36:29.374, after the trip had bought for the outskirts.
/// The owner's pass here is scripted; the autopilot's own choice is <c>AutopilotGatePassTests</c>'.
/// </summary>
public sealed partial class LogisticsStationTests
{
    private sealed class GateOwner(Trip trip, bool runs) : IGatePassOwner
    {
        public double LimitSeconds => 200;

        public int Begun { get; private set; }

        public bool EndedOk { get; private set; }

        public IStationRun? Begin(IGameSessionView session)
        {
            Begun++;
            return runs ? new OwnRun(trip, 1, casts: false) : null;
        }

        public void Ended(IGameSessionView session, bool ok, string fields) => EndedOk = ok;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the owner runs none (no read again due, or nothing to cast): the read again is made as before
    public void With_the_bot_not_due_her_pass_runs_before_the_rung_is_read_again(bool runs)
    {
        var next = GroundCatalog.Get(Retreat);
        var trip = Make(Redoubt);
        StockShopsFor(trip, next);
        var context = trip.Context();
        var owner = new GateOwner(trip, runs);
        var endedAtRead = (bool?)null;
        context.Facts.NextRungGround = _ => null; // the first read keeps her: gate-held
        context.Facts.NextRungGroundAfterPass = _ =>
        {
            endedAtRead = owner.EndedOk;
            return next;
        };
        context.Facts.GatePass = owner;
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(1, owner.Begun);
        Assert.Equal(runs, endedAtRead); // the read again saw her pass ended
        Assert.Equal(runs, trip.Logged("logistics: her pass before the rung is read again ended Succeeded ok=yes"));
        Assert.Equal("tusker-retreat", Field(run.VerdictFields(), "next_rung"));
    }
}
