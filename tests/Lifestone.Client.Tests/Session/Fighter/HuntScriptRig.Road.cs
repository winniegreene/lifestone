using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The rig around a fight-back on the road: a trip's walk, a quest's steps or a station's look round, played by a character of the swinging role on a dungeon's floor. Its travel seam moves him as a run does.
/// </summary>
internal sealed partial class HuntScriptRig
{
    private OnARoad _road = null!;

    /// <summary>Runs until he stands on the floor of the default ground; the run's first step comes after.</summary>
    /// <param name="run">The run, over the journey it is handed.</param>
    /// <param name="ready">What stands there when he comes.</param>
    /// <param name="policy">Who he is; a swordsman by default.</param>
    public static HuntScriptRig OnTheRoad(Func<HuntScriptRig, JourneyContext, IStationRun> run, Action<HuntScriptRig>? ready = null, CharacterPolicy? policy = null)
    {
        OnARoad? road = null;
        var rig = new HuntScriptRig(log => road = new OnARoad(log, run, ready), FighterTemplate.BrawlerName, 4000)
        {
            BusyCounts = true,
            PlaceLifestone = false,
        };
        rig._road = road!;
        road!.Rig = rig;
        rig.Session.State.Policy = policy ?? Policies.Swordsman();
        rig.Session.Actions.UseShots(new Floor(rig));
        Assert.True(rig.RunUntil(() => road.Arrived, 60), rig.Tail());
        return rig;
    }

    public ScriptRoad Road => _road.Road;

    public IStationRun Station => _road.Run;

    public JourneyContext Journey => _road.Context;

    /// <summary>A place on the floor, <paramref name="north"/> and <paramref name="east"/> metres from where he stands.</summary>
    public CellFrame Floors(double north, double east = 0)
    {
        var at = Here.Frame.Origin + new Vector3((float)east, (float)north, 0);
        return Here with { CellId = CellAt(at), Frame = Here.Frame with { Origin = at } };
    }

    /// <summary>The run, once he stands on the floor and the client has told the server that it is there.</summary>
    private sealed class OnARoad(RecordingLogSink log, Func<HuntScriptRig, JourneyContext, IStationRun> run, Action<HuntScriptRig>? ready) : IScenario
    {
        private static readonly AcePosition Floor = new(FloorCell, 100, 20, 0);
        private ActionHandle? _login;
        private ActionHandle? _enter;
        private bool _asked;

        public HuntScriptRig Rig { get; set; } = null!;

        public ScriptRoad Road { get; private set; } = null!;

        public IStationRun Run { get; private set; } = null!;

        public JourneyContext Context { get; private set; } = null!;

        public bool Arrived { get; private set; }

        public string Name => "on-the-road";

        public string Stage => Run?.Stage ?? "placed";

        public string? Failure => Run?.Failure;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            _login ??= session.Actions.Login(ActionSource.Host);
            if (!_login.IsCompleted)
            {
                return ScenarioStatus.Running;
            }

            _enter ??= session.Actions.EnterWorld(FighterGuid, ActionSource.Host);
            if (!_enter.IsCompleted || session.State.Self.Travel != SelfTravel.Present)
            {
                return ScenarioStatus.Running;
            }

            if (!_asked)
            {
                (_asked, Rig._where, Rig._teleportDue) = (true, Floor, true);
                return ScenarioStatus.Running;
            }

            if (!Arrived)
            {
                if (session.State.Self.Travel != SelfTravel.Present || session.State.Self.Position is not { CellId: FloorCell } || session.Actions.BusyReason is not null)
                {
                    return ScenarioStatus.Running;
                }

                Arrived = true;
                Road = new ScriptRoad(Rig);
                Context = new JourneyContext { Character = FighterTemplate.BrawlerName, Account = "test", Log = log, Travel = Road, Spells = new Dictionary<uint, SpellInfo>() };
                Run = run(Rig, Context);
                ready?.Invoke(Rig);
            }

            return Rig.RunIsHeld?.Invoke() == true ? ScenarioStatus.Running : Run.Step(session, now);
        }
    }

    /// <summary>While it answers true the run is not stepped, as the survival layer holds a station for a heal.</summary>
    public Func<bool>? RunIsHeld { get; set; }

    /// <summary>A walk that goes straight at the speed of a run, over the floor there is.</summary>
    internal sealed class ScriptRoad(HuntScriptRig rig) : IJourneyTravel
    {
        private const double MetresASecond = 4;

        /// <summary>The walks asked for, in order.</summary>
        public List<TravelRequest> Requests { get; } = [];

        /// <summary>The frames he walked while the server held a target of his.</summary>
        public int UnderHold { get; private set; }

        /// <summary>Why a walk is refused, or null.</summary>
        public Func<TravelRequest, string?> Refuses { get; set; } = static _ => null;

        /// <summary>Called on each frame of a walk, with the metres it went before.</summary>
        public Action<TravelRequest, double>? OnWalk { get; set; }

        public bool Busy => false;

        public ITravelLeg GoTo(IGameSessionView session, TravelRequest request, double now)
        {
            Requests.Add(request);
            return new Leg(this, rig, request, Refuses(request));
        }

        private sealed class Leg(ScriptRoad road, HuntScriptRig rig, TravelRequest request, string? refused) : ITravelLeg
        {
            private double _gone;

            public TravelMeans Means => TravelMeans.Run;

            public string? Failure => refused;

            public string Fields => string.Empty;

            public TravelStatus Step(IGameSessionView session, double now)
            {
                if (refused is not null)
                {
                    return TravelStatus.Failed;
                }

                road.OnWalk?.Invoke(request, _gone);
                road.UnderHold += rig.ServerHolds ? 1 : 0;
                var point = request.Destination.Location.Position;
                var goal = request.ObjectGuid != 0 && session.State.Objects.TryGet(request.ObjectGuid, out var o) && o.Position is { } at ? at.Frame.Origin : point.Local;
                var here = rig.Here;
                var way = goal - here.Frame.Origin;
                var left = way.Length() - (request.ObjectGuid != 0 ? (float)Math.Max(request.Range, 1) : 0);
                var step = Math.Min((float)(MetresASecond * HuntScriptRig.Step), left);
                if (step > 0)
                {
                    _gone += step;
                    var to = here.Frame.Origin + (Vector3.Normalize(way) * step);
                    rig.Moved(session.State.Self.Guid, session.State.Self.Stamps, here with { CellId = rig.CellAt(to), Frame = here.Frame with { Origin = to } });
                }

                return left - step > 1e-3 ? TravelStatus.Running : TravelStatus.Arrived;
            }

            public void Pause()
            {
            }

            public void Resume(double now)
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
