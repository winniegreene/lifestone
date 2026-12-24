using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>A station that is dropped in the middle of a fight-back, as a leave or an order's cut drops it: its script is never stepped again.</summary>
public sealed partial class SwingFightBackTests
{
    /// <summary>The driver drops the station while he swings and walks on at once: the attack is taken back by one cancel, and the walk begins after its end message.</summary>
    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_station_dropped_in_the_middle_of_a_swing_ends_the_attack_and_the_next_walk_waits_for_that(Host host) =>
        Dropped((r, context) => RunOf(host, r, context), r =>
        {
            Slave(r, First, 1.5, health: 100_000);
            r.AttacksPlayer(First);
            r.Follows(First);
        });

    /// <summary>The same for the hunt a quest's step runs, at a creature that never attacked him.</summary>
    [Fact]
    public void A_quest_dropped_in_the_middle_of_its_hunt_ends_the_attack_too()
    {
        FightScenario? hunt = null;
        Dropped((r, context) => HuntsForABowl(r, context, made => hunt = made), r => Slave(r, First, 12, health: 100_000));
        Assert.NotNull(hunt);
        Assert.False(_rig!.Logged("fight-back"));
    }

    private void Dropped(Func<HuntScriptRig, JourneyContext, IStationRun> station, Action<HuntScriptRig> ready)
    {
        Driver? driver = null;
        using var rig = _rig = HuntScriptRig.OnTheRoad((r, context) => driver = new Driver(r, context, station(r, context)), ready);
        Assert.True(rig.RunUntil(() => rig.Swings == 2, 60), rig.Tail(60));
        Assert.True(rig.ServerHolds, rig.Tail(20));

        driver!.DropsItsStation();

        Assert.True(rig.RunUntil(() => driver.Arrived, 60), rig.Tail(60));
        Clean(rig);
        Assert.Equal(2, rig.Swings);
        Assert.Equal(1, rig.Sends.Count(s => s.Type == GameActionTypes.CancelAttack));
        Assert.Equal(1, rig.LineCount("the walk waits until the server lets go of"));
        Assert.True(rig.Lives(First));
    }

    /// <summary>A journey whose one station is the host's run and, once that is dropped, the walk to the next: both the client's own, over the rig's floor.</summary>
    private sealed class Driver(HuntScriptRig rig, JourneyContext context, IStationRun station) : IStationRun, IStation, IStationFactory, IJourneyRunnerHost
    {
        private JourneyScenario? _journey;
        private ITravelLeg? _walk;
        private bool _dropped;

        public bool Arrived { get; private set; }

        public string Name => "driver";

        public StationNeeds Needs => StationNeeds.None;

        public string Stage => _journey?.Stage ?? "start";

        public string? Failure => _journey?.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => false;

        public string VerdictFields() => string.Empty;

        public IStation Create(StationSpec spec) => this;

        public IStationRun Start(JourneyContext journey) => station;

        public ITravelLeg Run(IGameSessionView session, TravelRequest request, double now) => rig.Road.GoTo(session, request, now);

        public void DropsItsStation()
        {
            _journey!.Dispose();
            _dropped = true;
        }

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (!_dropped)
            {
                var plan = new JourneyPlan("test", context.Character, context.Account, StationWhere.Here, 0, [new StationSpec("test", "test", null, 600)]) { CheatFree = true };
                _journey ??= new JourneyScenario(plan, this, context, endSession: false);
                return _journey.Step(session, now);
            }

            var to = rig.Floors(20);
            _walk ??= new JourneyTravel(context.Character, context.Facts, context.Log, this).GoTo(
                session,
                new TravelRequest(new TeleportDestination("the next station", [], new WorldLocation("the next station", new CellPosition(to.CellId, to.Frame.Origin), HasHeight: true, HeadingDegrees: 0), "test"), TravelPurpose.Cell),
                now);
            Arrived |= _walk.Step(session, now) == TravelStatus.Arrived;
            return ScenarioStatus.Running;
        }
    }
}
