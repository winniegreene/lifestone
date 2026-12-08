using System.Globalization;
using Lifestone.Client.Avatars;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.World;
using Lifestone.Data.Dat;
using Lifestone.Data.Terrain;
using Lifestone.Data.World;
using Lifestone.Game.Audio;
using Lifestone.Game.Core;
using Lifestone.Game.Player;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The Godot host's runner for a journey (M4 P5b J5, J5b; docs/session.md section 40): the player's own body is the walker. A leg is the shared
/// <see cref="JourneyRunLeg"/> with the shared <see cref="JourneyLegPlanner"/> (the headless host's goal, path source and exit route, confirm to an object's range and
/// named failures), over a <see cref="NavRunner"/> of <see cref="ControllerNavBody"/> of the play's <c>PlayerMovementController</c>, pressing keys through the session's
/// <c>IActionApi.Move</c>, confirming its routes on the play's own collision world with the <see cref="RouteConfirmer"/> sliced to <see cref="ConfirmBudgetMilliseconds"/> a frame.
/// The nav tiles are built on the game's workers as the player's own <see cref="CollisionStreamer"/> attaches landblocks (a <see cref="HeadlessStreamer"/> in its external-collision
/// form, made at the first leg), and the runner's route feeds that streamer's corridor. Every leg waits before it plans until the player is present, its body placed where the server
/// has it and the focus round it settled (<see cref="HeadlessStreamer.IsFocusSettled"/>, the headless body's rule, J5b), bounded by <see cref="SettleSeconds"/>: the failure is
/// <c>travel:run:not-settled:&lt;cell&gt;</c>, never a plan over missing tiles. A person's movement key ends a leg <c>travel:run:interrupted</c> (R6: the player's keys win); a teleport
/// under a leg ends it <c>travel:run:moved</c> and the journey drops it. The den fight's and the death's walks are <see cref="GameFightWalk"/> over the same player (the M3 fight leg's),
/// placed by the play wherever the server has the player, so a recall into the den before the station needs no teleport during it (J5b).
/// </summary>
public sealed class GodotJourneyRunnerHost : IJourneyRunnerHost, IJourneyWalks, IJourneyServerSounds, IDisposable
{
    /// <summary>The milliseconds a frame may spend confirming a route (RouteConfirmer's sliced confirm, the Godot figure of P5a S5).</summary>
    public const double ConfirmBudgetMilliseconds = 2.0;

    /// <summary>The seconds between the runner's route being fed to the collision streamer's corridor.</summary>
    public const double CorridorSeconds = 0.5;

    /// <summary>How long a leg waits for the focus round the player to settle before it fails <c>travel:run:not-settled</c> (the headless body's wait, <see cref="JourneySettleGate"/>; Lifestone's own).</summary>
    public const double SettleSeconds = JourneySettleGate.Seconds;

    private const string LogCategory = HeadlessJourneyRunnerHost.LogCategory;
    private const int AdoptRadius = 2;

    private readonly PlayMode _mode;
    private readonly WorkerPool _workers;
    private readonly Task<RoomGraph>? _den;
    private readonly HuntingGround _ground;
    private readonly ILogSink _log;
    private readonly Func<uint, float?> _setupRadius;
    private readonly Func<uint, float?> _setupExtent;
    private readonly JourneyLegPlanner _planner;
    private readonly LegBody _body;
    private readonly JourneyGroundTours _tours;
    private readonly ThinkingThread? _thinking;
    private GhostPilotHost? _pilot;

    /// <summary>The physics steps the ghost pilot may run in one frame on a plan made again mid-walk (a ghost's step takes 72 microseconds in a Debug build: docs/physics.md section 17).</summary>
    public const long PilotStepsAFrame = 120;

    /// <summary>The ghost pilot of the play mode's player (<c>--pilot</c>, on by default), made once for each player controller; null when the session has it off or her physics has no steady step.</summary>
    private GhostPilotHost? PilotOf(IGameSessionView session, PlayerMovementController controller)
    {
        if (!session.State.Objects.WalkAwareness.GhostPilot || controller.Options.SteadyStepSeconds <= 0.0)
        {
            return null;
        }

        if (!ReferenceEquals(_pilot?.Live, controller))
        {
            _pilot = new GhostPilotHost(controller);
        }

        return _pilot;
    }
    private NavMap? _map;
    private HeadlessStreamer? _streamer;
    private RouteConfirmer? _confirmer;
    private IDisposable? _moves;
    private int _teleports;
    private int _legs;

    /// <summary>A host over the play's player.</summary>
    /// <param name="mode">Play mode (its rig holds the player's controller, collision world and streamer).</param>
    /// <param name="services">The game services (the worker pool).</param>
    /// <param name="dats">The dats.</param>
    /// <param name="den">The fight ground's room graph being built on a worker, or null when the journey has no dungeon station.</param>
    /// <param name="ground">The fight ground (<c>--fight-ground</c>) the worker's graph is of.</param>
    /// <param name="log">The log.</param>
    /// <param name="thinking">
    /// The autopilot's thinking thread (docs/thinking-thread.md), or null: with it, a leg's first plan is worked out there (<see cref="NavRunnerOptions.Thinking"/>) and its rooms' warm-up runs there too, at its low priority;
    /// only a host that holds its decisions while the thread computes may pass it (the autopilot's, <see cref="AutopilotHost"/>).
    /// </param>
    public GodotJourneyRunnerHost(PlayMode mode, GameServices services, DatSet dats, Task<RoomGraph>? den, HuntingGround ground, ILogSink log, ThinkingThread? thinking = null)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(dats);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(log);
        (_mode, _workers, _den, _ground, _log, _thinking) = (mode, services.Workers, den, ground, log, thinking);
        _setupRadius = HostileCreatureFeed.SetupRadii(dats); // each creature's own radius for the runner's creature layer (nav-creature-radius-host)
        _setupExtent = DoorCrossings.SetupExtents(dats); // M5 5 d2 (closes TODO(door-extent-host)): built once per host, every leg's door feed and the fight walk read the doors' own sizes
        _planner = new JourneyLegPlanner(dats, services.CellStructures, g => g.Key == _ground.Key && _den is { } built ? built.Result : null, ground: _ground); // M5 3 p1: the journey's own ground (2-R12); M6 14 body: any other ground's graph (or the journey ground's with no den station) is built from the dats at its first use
        _body = new LegBody(this);
        _tours = new JourneyGroundTours(log, LogCategory);
        if (thinking is not null)
        {
            WarmHubAhead(log);
        }
    }

    /// <summary>
    /// The owner, 2026-11-22 (the route planning while other things happen, ideally while she gets buffed; docs/thinking-thread.md section 5): the Town Network's rooms worked out ahead, from each room a hop drops her in to the front of
    /// each of its portals (<see cref="JourneyLegPlanner.HubWarmUp"/>), on a thread of its own below normal priority, while the run's first stops (the Academy, the buff bot) go on: it holds nothing, the memo being safe on several threads.
    /// A leg in the Town Network meanwhile works out what it still needs as before. Logged at its end with its time; a failure is logged loudly and costs only the head start.
    /// </summary>
    private void WarmHubAhead(ILogSink log)
    {
        if (_planner.HubWarmUp(TravelRoutes.Default, JourneyLegPlanner.TownNetwork) is not { } warm)
        {
            log.Warn(LogCategory, "the Town Network's rooms cannot be worked out ahead: the travel file names no portal into or out of it");
            return;
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        log.Info(LogCategory, "the Town Network's rooms are worked out ahead on a thread of their own (below normal), while the run's first stops go on", new LogField("walks_asked", warm.Walks));
        _ = LowPriorityWork.Run("hub-rooms", () =>
        {
            try
            {
                var planned = warm.Work(); // the cells, the memo, the fronts and the plans, all on this thread: the game thread only takes the memo up at its next ask
                log.Info(LogCategory, "the Town Network's rooms were worked out ahead", new LogField("walks", planned), new LogField("of", warm.Walks), new LogField("ms", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds));
            }
            catch (ObjectDisposedException e) when (e.ObjectName == typeof(DatSet).FullName)
            {
                // The game closed its dats while the work ran: a host made in the run's last seconds (a hunt's end) has no legs left to warm.
                log.Info(LogCategory, "the Town Network's rooms were not worked out ahead: the game closed its dats first", new LogField("ms", System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                log.Error(LogCategory, "the Town Network's rooms could not be worked out ahead: the legs there work them out as before", new LogField("error", e.GetType().Name), new LogField("message", e.Message));
            }

            return true;
        });
    }

    /// <summary>The nav tile feeder's figures for the journey's end line, or empty before the first leg.</summary>
    public string StreamerStats => _streamer?.StatsLine() ?? string.Empty;

    /// <summary>The last runner made for a leg (null before the first): the run clip's watch reads it (<see cref="ShowpieceEvents.Run"/>).</summary>
    public NavRunner? CurrentRunner { get; private set; }

    /// <inheritdoc />
    public ITravelLeg Run(IGameSessionView session, TravelRequest request, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        if (_mode.Rig is not { } rig)
        {
            return new Refused("travel:run:no-player");
        }

        if (rig.Controller.Walker.Physics.Setup is null)
        {
            return new Refused("travel:run:no-body-setup");
        }

        _moves ??= session.Events.Subscribe<ObjectMoved>((in ObjectMoved e) =>
        {
            if (e.IsSelf && e.Verdict == PositionVerdict.SelfTeleport)
            {
                _teleports++;
            }
        });
        var name = string.Create(CultureInfo.InvariantCulture, $"{request.Purpose.ToString().ToLowerInvariant()}-{++_legs}");
        _log.Info(LogCategory, $"journey runner: {request.Purpose} run to '{request.Destination.Name}' asked (leg {name}; it waits for the focus round the player to settle, then plans)");
        return new JourneyRunLeg(_planner, _body, request, name, session.Clock.Now, _log);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The M3 Godot fight leg's walk over the player (<see cref="GameFightWalk"/>) for ANY ground (M6 14 body, live ladder49 01:58:53 UTC: the quest's mote hunt in the Crater Caves got the offline walker, which moved the server player 40.7 m
    /// from the drawn body): the journey's own ground walks on the graph its loading worker built; any other ground (a quest's hunt-until ground, a rung's) on the leg planner's graph of it, built from the dats at its first use and kept.
    /// Null, logged, only when the journey ground's worker failed or has not finished: the station's choice then gives the fight no walk (never the offline walker under the drawn body, <see cref="FightWalkChoice"/>).
    /// M5 7 P7v: every walk takes the ground's one tour for the journey (<see cref="JourneyGroundTours"/>), so the death station's wait and the corpse trip's fight know the den fight's kills and their due times.
    /// </remarks>
    public IFightWalk? FightWalk(JourneyContext context, HuntingGround ground)
    {
        RoomGraph graph;
        if (ground.Key == _ground.Key && _den is { } den)
        {
            if (!den.IsCompletedSuccessfully)
            {
                _log.Warn(LogCategory, $"fight walk: the room graph of ground {ground.Key} is not built ({(den.IsFaulted ? "its worker failed: " + (den.Exception?.GetBaseException().Message ?? "unknown") : "its worker has not finished")}): no walk over the player (TODO({FightWalkChoice.NoDrawnWalkTodo}))");
                return null;
            }

            graph = den.Result;
        }
        else
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            graph = _planner.GroundGraph(ground);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"fight walk: ground {ground.Key} is not the journey's {_ground.Key}: its room graph is the leg planner's (built from the dats at its first use, kept) ms={System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0.0}"));
        }

        return new GameFightWalk(new RoutePlayHost(() => _mode.Rig?.Controller.Walker, () => _mode.MovementGate?.Held ?? 0), graph, ground, _log, _setupRadius, _tours.For(ground, () => GroundTour.For(ground, graph, _log)), _setupExtent, FightWalkOptions);
    }

    /// <summary>The fight's walk: as every walk of this host, and its pilot's plan keeps only the walk waiting, so the fight goes on deciding while it is made (docs/thinking-thread.md, "The pilot's plan").</summary>
    private NavRunnerOptions FightWalkOptions(IGameSessionView session, PlayerMovementController controller, NavRunnerOptions options) =>
        PilotOptions(session, controller, options) with { PilotPlanHoldsDecisions = false };

    /// <summary>The ghost pilot and the thinking thread on a runner's options: every journey walk of this host has them, and the fight's walk.</summary>
    private NavRunnerOptions PilotOptions(IGameSessionView session, PlayerMovementController controller, NavRunnerOptions options) =>
        options with { Thinking = _thinking, Pilot = PilotOf(session, controller), PilotStepsPerStep = PilotStepsAFrame, PilotDoors = session.State.Objects.WalkAwareness.GhostPilotDoors, Health = () => HealthOf(session) };

    /// <summary>Her health now and at most (the vital 1, <c>PropertyAttribute2nd</c> MaxHealth), or null before the qualities arrive: a walk's leg that is no walk reads it before and after a fall.</summary>
    private static (int Current, int Max)? HealthOf(IGameSessionView session) =>
        session.State.Self.Qualities.TryGetVitalLevels(1, out var current, out var max) && max > 0 ? ((int)current, (int)max) : null;

    /// <inheritdoc />
    /// <remarks>True: the walker is the play's player, the body the screen draws (M6 14 body).</remarks>
    public bool DrawsBody => true;

    /// <inheritdoc />
    /// <remarks>The play's hook-sound router, counted as the retired login-buff leg did (<c>AudioService.ReadSources</c>'s server count); null when the router does not count sounded voices.</remarks>
    public int? ServerSounds => AudioService.ReadSources(_mode.HookSounds, null, null).Server;

    /// <inheritdoc />
    /// <remarks>None: the hunt station reads the player from the session in the game, as before J5b. The recall-home station's view of the body is <see cref="BodyPosition"/>.</remarks>
    public IHuntFollow? HuntFollow(JourneyContext context) => null;

    /// <inheritdoc />
    /// <remarks>The player's walker (the rig's controller), once placed: the hunt leg's view of it (a placement pending, or no cell yet, is not a position). M5 item 5 c1, closes <c>TODO(m5-godot-body-position)</c>.</remarks>
    public CellFrame? BodyPosition(JourneyContext context) =>
        _mode.Rig?.Controller.Walker is { } walker && !walker.Physics.PlacementPending && walker.Physics.Cell is not null ? walker.Position : null;

    /// <inheritdoc />
    /// <remarks>The play's avatar set's physics cost and jump counts (<c>PlayMode.Avatars</c>, read only); null before the set exists.</remarks>
    public AvatarPhysicsCost? PhysicsCost => _mode.Avatars?.Stats.PhysicsCost;

    /// <inheritdoc />
    public void Dispose()
    {
        _moves?.Dispose();
        _moves = null;
        _streamer?.Dispose();
        _streamer = null;
    }

    private HeadlessStreamer EnsureStreamer(PlayerRig rig)
    {
        if (_streamer is null)
        {
            _map = new NavMap();
            _streamer = new HeadlessStreamer(rig.Physics, rig.Controller.Streamer, _workers, _map, _log);
        }

        return _streamer;
    }

    /// <summary>The player as the shared leg's body: present, placed where the server has it and the focus round it settled before a leg plans.</summary>
    private sealed class LegBody(GodotJourneyRunnerHost host) : IJourneyLegBody
    {
        public string LogCategory => GodotJourneyRunnerHost.LogCategory;

        public double WaitSeconds => SettleSeconds;

        public double CorridorSeconds => GodotJourneyRunnerHost.CorridorSeconds;

        public Func<uint, float?>? SetupExtent => host._setupExtent;

        public Func<Action, Task>? OffThread => host._thinking is { } thinking
            ? work => thinking.Run("rooms warm-up", work) // the thinking thread: one thread at its low priority, in turn with the plans (it holds nothing: the leg waits for it, as on the workers)
            : work => host._workers.RunSync(_ =>
            {
                work();
                return true;
            }); // M6 14 hub plan: a leg's rooms are worked out on the game's workers, not in a frame

        public NavMap? Map => host._map;

        public ThinkingThread? Thinking => host._thinking; // the raised start's check plan on the thinking thread too (docs/thinking-thread.md section 3)

        public CellFrame Position => Walker!.Position;

        public uint TouchedObject => IJourneyLegBody.ObjectTouchedBy(Walker?.Controller); // M6 sprint (m6-quest-person-reach): the same contact the runner reads (ControllerNavBody over rig.Controller.Controller)

        public bool Placed => Walker is { } w && !w.Physics.PlacementPending && w.Physics.Cell is not null;

        public int Moves => host._teleports;

        private OfflineWalker? Walker => host._mode.Rig?.Controller.Walker;

        public void Frame(IGameSessionView session, double now) => host._streamer?.PumpTiles();

        public string? WaitReason(IGameSessionView session)
        {
            if (host._mode.Rig is not { } rig)
            {
                return "no-player: play mode has no player";
            }

            return JourneySettleGate.Reason(session, Placed ? rig.Controller.Walker.Position : null, cell =>
            {
                var streamer = host.EnsureStreamer(rig);
                streamer.AdoptAttached(LandblockCoord.FromId(cell), AdoptRadius); // the landblocks the player's streamer attached before the feeder saw them
                streamer.PumpTiles();
                return streamer.IsFocusSettled(cell);
            });
        }

        public string WaitFailure(IGameSessionView session, string reason) =>
            JourneySettleGate.Failure(Walker is { } w && Placed ? w.Position.CellId : session.State.Self.Position?.CellId ?? 0, reason);

        public NavRunner NewRunner(IGameSessionView session, INavPathSource source, string name)
        {
            var rig = host._mode.Rig ?? throw new InvalidOperationException("play mode has no player");
            host._confirmer ??= new RouteConfirmer(rig.Physics, rig.Controller.Walker.Physics.Setup!, host._log);
            return host.CurrentRunner = new NavRunner(
                session.Actions.Move,
                new ControllerNavBody(rig.Controller.Controller),
                source,
                host._confirmer,
                null,
                host.PilotOptions(session, rig.Controller.Controller, new NavRunnerOptions { Name = name, ConfirmBudgetMilliseconds = ConfirmBudgetMilliseconds, PredictiveSteering = true, PredictiveOutdoors = true }),
                host._log,
                new HostileCreatureFeed(session.State.Objects, session.State.Self.Guid, host._log, host._setupRadius)) // the run's creature layer (nav-creature-avoid), each creature's own radius
            {
                BodyFeed = new NpcBodyFeed(session.State.Objects, session.State.Self.Guid, host._log, host._setupRadius), // the NPCs' bodies on the plan (M6 4 W2, m6-npc-in-door-lane)
            };
        }

        public void FollowRoute(NavRunner runner)
        {
            if (host._streamer is { } streamer && Walker is { } w)
            {
                streamer.FollowRoute(runner, w.Position);
            }
        }
    }

    private sealed class Refused(string failure) : ITravelLeg
    {
        public TravelMeans Means => TravelMeans.Run;

        public string? Failure => failure;

        public string Fields => string.Empty;

        public TravelStatus Step(IGameSessionView session, double now) => TravelStatus.Failed;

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
