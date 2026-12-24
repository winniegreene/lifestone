using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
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
    /// <param name="outdoors">On flat land in the open instead, where a walk also publishes its route.</param>
    public static HuntScriptRig OnTheRoad(Func<HuntScriptRig, JourneyContext, IStationRun> run, Action<HuntScriptRig>? ready = null, CharacterPolicy? policy = null, bool outdoors = false)
    {
        OnARoad? road = null;
        var rig = new HuntScriptRig(log => road = new OnARoad(log, run, ready), FighterTemplate.BrawlerName, 4000)
        {
            BusyCounts = true,
            PlaceLifestone = false,
        };
        rig._road = road!;
        if (outdoors)
        {
            rig.CellAt = static at =>
            {
                var (cell, local) = (FloorCell & 0xFFFF0000 | 1, at);
                AcCoordinates.AdjustToOutside(ref cell, ref local);
                return cell;
            };
        }

        road!.Rig = rig;
        rig.Session.State.Policy = policy ?? Policies.Swordsman();
        rig.Session.Actions.UseShots(new SeenFloor(rig));
        rig.Server.HealthHook = guid => rig._creatures.TryGetValue(guid, out var creature) ? creature.Fraction : 1;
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

    /// <summary>The floor of a hunt, on which he also sees what stands behind nothing (<see cref="Passes"/>).</summary>
    private sealed class SeenFloor(HuntScriptRig rig) : IShotCheck, IReachWorld
    {
        private readonly Floor _floor = new(rig);

        public ShotBody Player => new(1.8f, BodyRadius, BodyRadius);

        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) => _floor.Check(session, spellId, target);

        public ShotBody? Body(WorldObject o) => _floor.Body(o);

        public BoltSweepResult? SweepPlayer(IGameSessionView session, in CellFrame from, in CellFrame to) => _floor.SweepPlayer(session, in from, in to);

        public CellFrame? FloorUnder(IGameSessionView session, in CellFrame at) => _floor.FloorUnder(session, in at);

        public IReachWorld? ReachWorld(IGameSessionView session) => this;

        public bool Clear(in CellFrame caster, in CellFrame target, uint wcid) => rig.Passes(caster.Origin, target.Origin);

        public bool Chases(in CellFrame from, in CellFrame to, uint wcid) => rig.Passes(from.Origin, to.Origin);
    }

    /// <summary>The run, once he stands on the floor and the client has told the server that it is there.</summary>
    private sealed class OnARoad(RecordingLogSink log, Func<HuntScriptRig, JourneyContext, IStationRun> run, Action<HuntScriptRig>? ready) : IScenario
    {
        private static readonly Vector3 Start = new(100, 20, 0);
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
                (_asked, Rig._where, Rig._teleportDue) = (true, new AcePosition(Rig.CellAt(Start), Start.X, Start.Y, Start.Z), true);
                return ScenarioStatus.Running;
            }

            if (!Arrived)
            {
                if (session.State.Self.Travel != SelfTravel.Present || session.State.Self.Position?.CellId != Rig.CellAt(Start) || session.Actions.BusyReason is not null)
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

    private readonly Dictionary<uint, string?> _followers = [];
    private readonly Dictionary<uint, uint> _staminaDrinks = [];

    /// <summary>The creature keeps its place beside him on his walks: on every one, or on those to <paramref name="to"/>.</summary>
    public void Follows(uint guid, string? to = null) => _followers[guid] = to;

    public int StaminaDrinks { get; private set; }

    /// <summary>
    /// The server shows the kits and the drinks of his pack for what they are, and a stamina drink works. What each gives back is its weenie's <c>PropertyInt</c> 90, to the vital of 89: 25 health for the Potion of Healing (377), 25
    /// stamina for the Stamina Potion (378), 50 to the skill for the kit (628).
    /// </summary>
    public void ShowsRemedies()
    {
        Show(FighterKit.PotionWcid, Remedies.FoodFlag, Remedies.Health, 25);
        Show(FighterKit.StaminaPotionWcid, Remedies.FoodFlag, Remedies.Stamina, 25);
        Show(FighterKit.HealingKitWcid, Remedies.HealerFlag, Remedies.Health, 50);
        foreach (var stack in Fighter.Items.Where(i => i.Kind.Wcid == FighterKit.StaminaPotionWcid))
        {
            _staminaDrinks[stack.Guid] = (uint)stack.Stack;
        }

        var others = Server.UseHook;
        Server.UseHook = guid => DrinksStamina(guid) || others?.Invoke(guid) == true;

        void Show(uint wcid, uint flag, int vital, int boost)
        {
            foreach (var item in Fighter.Items.Where(i => i.Kind.Wcid == wcid))
            {
                if (!Session.State.Objects.TryGet(item.Guid, out var o))
                {
                    continue;
                }

                Sink.OnCreateObject(Ctx, o.Created with { Weenie = o.Weenie with { ObjectDescriptionFlags = flag } }, isUpdate: true);
                Sink.OnIdentifyResponse(Ctx, Header(0x00C9), new IdentifyResponseMsg(
                    item.Guid,
                    IdentifyResponseFlags.IntStatsTable,
                    true,
                    ImmutableDictionary<uint, int>.Empty.Add(89, vital).Add(90, boost),
                    ImmutableDictionary<uint, long>.Empty,
                    ImmutableDictionary<uint, bool>.Empty,
                    ImmutableDictionary<uint, double>.Empty,
                    ImmutableDictionary<uint, string>.Empty,
                    ImmutableDictionary<uint, uint>.Empty,
                    [],
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null));
            }
        }
    }

    /// <summary>A stamina drink, as the rig's own of health (<c>Player_Use.cs</c> 268-311 @95ef426d).</summary>
    private bool DrinksStamina(uint guid)
    {
        if (_staminaDrinks.GetValueOrDefault(guid) == 0)
        {
            return false;
        }

        At(0.05, () =>
        {
            if (Busy)
            {
                WeenieError(YoureTooBusy);
                UseDone();
                return;
            }

            _busyUntil = Now + DrinkDoneSeconds;
            StaminaDrinks++;
            StanceMotion(StanceNow(), DrinkMotion);
            At(DrinkEffectSeconds, () =>
            {
                VitalDelta(Stamina, 25);
                Sink.OnSetStackSize(Ctx, new SetStackSizeMsg(Next(0x40000 + guid, 0), guid, --_staminaDrinks[guid], 0));
                At(0.02, () => StanceMotion(StanceNow(), MotionCommands.Ready));
            });
            At(DrinkDoneSeconds, () => UseDone());
        });
        return true;
    }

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

        /// <summary>True while something in the way holds him: the walk goes on and he does not move.</summary>
        public bool Stuck { get; set; }

        public bool Busy => false;

        public ITravelLeg GoTo(IGameSessionView session, TravelRequest request, double now)
        {
            Requests.Add(request);
            if (AcCoordinates.IsOutdoorCell(rig.Here.CellId))
            {
                var goal = request.Destination.Location.Position;
                var end = new CellFrame(goal.CellId, new AcFrame(goal.Local, Quaternion.Identity));
                session.State.Objects.WalkAwareness.PublishRoute(this, new NavPath(NavPathStatus.Found, [new NavWaypoint(rig.Here, false), new NavWaypoint(end, false)], null, []));
            }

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
                var step = road.Stuck ? 0 : Math.Min((float)(MetresASecond * HuntScriptRig.Step), left);
                if (step > 0)
                {
                    _gone += step;
                    var to = here.Frame.Origin + (Vector3.Normalize(way) * step);
                    rig.Moved(session.State.Self.Guid, session.State.Self.Stamps, here with { CellId = rig.CellAt(to), Frame = here.Frame with { Origin = to } });
                    foreach (var (follower, _) in rig._followers.Where(f => f.Value is null || f.Value == request.Destination.Location.Name))
                    {
                        rig.MoveCreature(follower, to - here.Frame.Origin);
                    }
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
