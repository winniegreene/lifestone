using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// The ground's tour over its respawn schedule (M5 item 2 g6, D25, D40, D46, D47), the <see cref="IGroundTour"/> the walks take for a dungeon (<see cref="For"/>). Any ground's: the storeys, their order, the slots, the generators'
/// delays and ticks are the profile's; the rule is Lifestone's own.
/// </summary>
/// <remarks>
/// <para><b>The purposes</b> (F5, D47: the character always moves with purpose). Every offer of <see cref="Next"/> carries a <see cref="TourPurpose"/>, in this order: the wanted trophy's carrier while the item is not held
/// (<see cref="Prefer"/>; <c>m6-carrier-walk</c>: before the timed return, and dropped by name when its walks stop getting nearer), <see cref="TourPurpose.Return"/> (the timed return),
/// <see cref="TourPurpose.Seen"/> (the nearest living target the object table holds, <see cref="Look"/>; before any presumed slot), <see cref="TourPurpose.Presumed"/> (a slot standing by the schedule, not yet seen: walk to look),
/// <see cref="TourPurpose.Due"/> (a dead slot due within the walk plus <see cref="ReturnMarginSeconds"/>). With none of these the tour holds (<see cref="TourPurpose.Hold"/>, the offer is the player's own cell): where the
/// earliest due slot's cell is in view, or after one walk (purpose <see cref="TourPurpose.Due"/>) to that cell; the hold is logged once with its slot and due time. There is no walk without a purpose. M6 14 pit-hold: that slot is
/// the earliest due one she can walk to now (<see cref="RoomMetres"/> over the jumps she can make); a dead slot no walk reaches is named in the hold and never waited for.</para>
/// <para><b>The order.</b> The profile's storeys in their order (<see cref="HuntingGround.Storeys"/>, the arrival's first for the den and Tusker Temple), down to the last storey that has a hunted slot and back up, round and round.
/// A presumed waypoint is the nearest cell (by the walk on the room graph) holding a standing hunted slot (<see cref="RespawnSchedule.IsHunted"/>) on the storey the player stands on; when none stands there, the nearest such cell
/// of the next storey in the order that has one.</para>
/// <para><b>Seen empty and looked at</b> (F5). The fight tells the tour what the player sees (<see cref="Look"/>: the player's cell and its visible-cell list from the dat), and the schedule takes the slots in view with no creature
/// of their own as seen empty (<see cref="RespawnSchedule.Look"/>). A cell a leg arrived at is looked at: it is offered again (seen or presumed) only once one of its slots is due or a create is seen in it.</para>
/// <para><b>The loop guard.</b> The same cells offered in a repeating cycle (period 2 or 3, e.g. A, B, A, B) with no kill and no create between them is logged once by name and the tour holds (<see cref="WalkLoops"/>) until a kill, a
/// create, the earliest due slot or <see cref="LoopHoldSeconds"/>.</para>
/// <para><b>The timed return</b> (D25): while the player is off the arrival's storey, the tour turns back for it when that storey's earliest due slot (<see cref="RespawnSchedule.EarliestDueOn"/>) comes due within the walk back
/// plus <see cref="ReturnMarginSeconds"/>; the walk back is the room graph's walk from the player's cell to that slot's cell at <see cref="RunMetresPerSecond"/>, which the tour measures from its own arrived legs' walking time
/// (<see cref="DefaultRunMetresPerSecond"/> until measured), and the waypoint is that slot's cell. On the arrival's storey the tour waits for slots due within the same window before it leaves again, and then goes down; a slot due in
/// the very cell the player stands in is a hold, so the tour does not leave only to be turned back, and <see cref="Returns"/> counts only returns from another storey (2-R3).</para>
/// <para><b><c>--fight-storeys-min</c></b> (<see cref="StoreysMin"/>): after one kill on a storey the tour leaves it for the next until that many distinct storeys are visited (the mage journey's station tours two); <see cref="WantsToLeave"/> tells the fight's target pick, which then prefers targets off the storey (2-R2).</para>
/// <para>A waypoint whose leg failed is not offered for <see cref="FailedCellRestSeconds"/>; within one leg's asking (the same cell and clock) a waypoint is offered once.</para>
/// <para>Game thread only; one instance serves one walk. The fight feeds it (<see cref="Killed"/>, <see cref="Created"/>, <see cref="Look"/>) and sets <see cref="StoreysMin"/>.</para>
/// </remarks>
public sealed class GroundTour : IGroundTour
{
    /// <summary>The run speed the walk back is measured at when her Run skill is not read: <see cref="CreaturePace.RunSpeed"/> of Run 0, the slowest there is. The tour logs it once, loudly, when it has to use it.</summary>
    public static readonly double UnreadRunMetresPerSecond = CreaturePace.RunSpeed(0);

    private bool _unreadRunLogged;

    /// <summary>Her qualities, which the fight sets: the walk back is measured at her live run (<see cref="CreaturePace.Her"/>) until the tour has measured one. Null: none given (offline callers).</summary>
    public PlayerQualities? Her { get; set; }

    /// <summary>The run speed the walk back is measured at until the tour has measured one: her live Run skill's speed, else <see cref="UnreadRunMetresPerSecond"/>.</summary>
    public double DefaultRunMetresPerSecond
    {
        get
        {
            if (Her is { } her && CreaturePace.Her(her, out _) is { } speed)
            {
                return speed;
            }

            if (!_unreadRunLogged)
            {
                _unreadRunLogged = true;
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: her Run skill is not read, so the walk back is measured at the slowest run, {UnreadRunMetresPerSecond:0.0} m/s"));
            }

            return UnreadRunMetresPerSecond;
        }
    }

    /// <summary>The margin added to the walk back before a slot of the arrival's storey comes due (Lifestone's own: one 60 s tick, about four kills on the way at 14.5 s a kill).</summary>
    public const double ReturnMarginSeconds = 60;

    /// <summary>A waypoint whose leg failed is not offered again for this long (Lifestone's own).</summary>
    public const double FailedCellRestSeconds = 120;

    /// <summary>An arrived leg shorter than this on the room graph does not count toward the measured run speed (the dwell and the turns dominate a short one).</summary>
    public const double MinSpeedSampleMetres = 20;

    /// <summary>F5: the schedule looks at the view at most this often while the player stands in one cell (Lifestone's own; a new cell looks at once).</summary>
    public const double LookIntervalSeconds = 0.25;

    /// <summary>F5: the longest repeating cycle of offers the loop guard knows (A, B, A, B is a period of 2; Lifestone's own).</summary>
    public const int MaxLoopPeriod = 3;

    /// <summary>F5: the longest a hold after a walk loop lasts with no kill, no create and no slot due (Lifestone's own: one tick).</summary>
    public const double LoopHoldSeconds = 60;

    /// <summary>
    /// <c>m6-carrier-walk</c>: the walks to the wanted trophy's carrier that may begin in a row no nearer to it than the nearest one before (by the room graph's walk), kills between them allowed, before the walk is dropped by name
    /// (Lifestone's own: the loop guard's window, twice <see cref="MaxLoopPeriod"/>). Run 11's carrier walks, cut by a fight and begun again, began no nearer at most 3 times in a row while nothing pulled her back.
    /// </summary>
    public const int CarrierStallWalks = 2 * MaxLoopPeriod;

    private const string LogCategory = "fight";

    private readonly HuntingGround _ground;
    private readonly Func<uint, uint, double> _metres;
    private readonly Func<uint, IReadOnlyList<uint>?>? _visible;
    private readonly ILogSink _log;
    private readonly bool[] _visited;
    private readonly bool[] _hasHunted;
    private readonly int _arrival;
    private readonly int _waypoints;
    private readonly List<uint> _roundOffered = [];
    private readonly Dictionary<uint, double> _failedAt = [];
    private readonly HashSet<uint> _worthAside = []; // m6-walk-worth: the cells this asking's walk worth set aside, so the next offers are weighed in their order
    private readonly Dictionary<uint, double> _avoidedAt = []; // M5 7 P7b (D139 g): creatures a stuck walk toward was given up
    private uint _purposeGuid;
    private CellSet _keepOut = CellSet.Empty;
    private IReadOnlySet<uint>? _huntKinds;

    // A tour survives between fights. Update the choices without losing its observed respawn times.
    internal void SetHuntKinds(IReadOnlySet<uint>? kinds)
    {
        _huntKinds = kinds;
        KeepOut(_keepOut);
    }

    private bool Hunted(uint wcid, uint cell) => _ground.Hunts(wcid, cell, _huntKinds);
    private readonly Dictionary<uint, double> _lookedAt = [];
    private readonly Dictionary<uint, HashSet<uint>> _views = [];
    private readonly List<uint> _history = [];
    private readonly int[] _walksByPurpose = new int[Enum.GetValues<TourPurpose>().Length];
    private HashSet<uint>? _view;
    private uint _viewCell;
    private double _lastLook = double.NaN;
    private WorldObjectTable? _objects;

    private LivePositions _live = LivePositions.ReportsOnly;
    private int _storey;
    private int _dir = 1;
    private int _killsHere;
    private uint _roundFrom;
    private double _roundAt = double.NaN;
    private uint? _lastOffer;
    private uint _offerFrom;
    private double _offerAt = double.NaN;
    private double _sampleMetres;
    private double _sampleSeconds;
    private int _samples;
    private TourPurpose _purpose;
    private string _note = string.Empty;
    private double _holdSince = double.NaN;
    private double _holdTotal;
    private double _loopHoldUntil = double.NaN;
    private IReadOnlySet<uint>? _leftFar; // LeaveFar's two
    private Func<uint, uint, bool>? _farRound;
    private readonly HashSet<uint> _prefer = []; // M6 audit: the wanted trophy's carriers (Prefer)
    private string _preferWhy = string.Empty;
    private readonly List<uint> _backCells = []; // m6-respawn-ace-rule: the cells of the slots Expire took as back
    private double _lastFed = double.NaN; // m6-respawn-reload: the last time a fight fed the tour a look or a seed (every fight frame looks)
    private double _carrierBest = double.PositiveInfinity; // m6-carrier-walk: the nearest a walk to the carrier began from, in this errand
    private int _carrierWalks; // the walks of this errand
    private int _carrierStalls; // the walks in a row that began no nearer than _carrierBest
    private double _carrierRestUntil = double.NaN; // a dropped errand's carriers wait until then
    private bool _carrierCounted; // the last offer was a carrier walk, counted (a same-leg re-ask undoes it)
    private double _carrierBestBefore = double.PositiveInfinity;
    private int _carrierStallsBefore;

    /// <summary>A tour of <paramref name="ground"/>.</summary>
    /// <param name="ground">The ground (a dungeon with storeys; its slots may be none, then the tour holds).</param>
    /// <param name="metres">The walk in metres between two cells on the ground's room graph, or infinity when none joins them (<see cref="RoomMetres"/>; the tests give their own).</param>
    /// <param name="log">Where the tour logs its turns.</param>
    /// <param name="known">The session's object table when the tour is made with one (F4): the creatures already in it are seeded into the schedule (<see cref="RespawnSchedule.Seed(WorldObjectTable, double)"/>). Null: none known.</param>
    /// <param name="now">The session clock, for the seed.</param>
    /// <param name="visible">F5: a cell's visible-cell list from the dat (full ids), or null for none known; the view of a cell is the cell and that list. Null: the view is the player's cell alone.</param>
    public GroundTour(HuntingGround ground, Func<uint, uint, double> metres, ILogSink log, WorldObjectTable? known = null, double now = 0, Func<uint, IReadOnlyList<uint>?>? visible = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(metres);
        ArgumentNullException.ThrowIfNull(log);
        (_ground, _metres, _log, _visible) = (ground, metres, log, visible);
        Schedule = new RespawnSchedule(ground, log, known, now);
        _visited = new bool[ground.Storeys.Count];
        _hasHunted = new bool[ground.Storeys.Count];
        var cells = new HashSet<uint>();
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.IsHunted(i) && Schedule.StoreyOf(i) >= 0)
            {
                _hasHunted[Schedule.StoreyOf(i)] = true;
                cells.Add(Schedule.Slot(i).Cell);
            }
        }

        _arrival = ground.StoreyOf(ground.Arrival.Cell);
        _storey = Math.Max(0, _arrival);
        _dir = _arrival >= 0 && _arrival == ground.Storeys.Count - 1 ? -1 : 1;
        _waypoints = Math.Max(1, cells.Count + ground.Tour.Count);
    }

    /// <summary>The ground's tour for a walk over <paramref name="rooms"/>: a <see cref="GroundTour"/> for a dungeon with storeys and generator slots (its view is the room graph's cells' visible-cell lists), else the profile's order (<see cref="ProfileTour"/>).</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="rooms">The ground's room graph (the walk back and the nearest cell are measured on it; its cells carry the dat's visible-cell lists).</param>
    /// <param name="log">Where the tour logs.</param>
    /// <param name="known">The session's object table when the tour is made with one (F4); null: the fight seeds the schedule when it starts (<see cref="Seed"/>).</param>
    /// <param name="now">The session clock, for the seed.</param>
    public static IGroundTour For(HuntingGround ground, RoomGraph rooms, ILogSink log, WorldObjectTable? known = null, double now = 0)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(rooms);
        return ground.HuntDepth is null && ground.Kind == GroundKind.Dungeon && ground.Storeys.Count > 0 && ground.Respawn.Slots.Count > 0
            ? new GroundTour(ground, RoomMetres(rooms), log, known, now, cell => rooms.Cells.GetCell(cell)?.VisibleCellIds) { HoldReach = RoomReach(rooms), ReturnPath = rooms.FindPath }
            : new ProfileTour(ground);
    }

    /// <summary>
    /// M6 sprint (<c>m6-walk-worth</c>, <see cref="HoldReach"/>): the respawns she takes from where she stands without a walk: her own room's, and those of a room one way of the room graph joins to hers (<see cref="RoomGraph.Edges"/>).
    /// A visible-cell list reaches farther than a clear line: the Redoubt's bench (docs/session.md section 195) walks 66% of the fight with the tour of master when only these are shot, as run 5 did live (65%), and 18% when every slot of the
    /// view within the cast range is. Each room's ways are read once and kept.
    /// </summary>
    /// <param name="rooms">The ground's room graph.</param>
    public static Func<uint, uint, bool> RoomReach(RoomGraph rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var joined = new Dictionary<uint, HashSet<uint>>();
        return (from, cell) =>
        {
            if (from == cell)
            {
                return true;
            }

            if (!joined.TryGetValue(from, out var set))
            {
                set = [.. rooms.Edges(from).Select(e => e.ToCell)];
                joined[from] = set;
            }

            return set.Contains(cell);
        };
    }

    /// <summary>
    /// The walk between two cells on <paramref name="rooms"/>: the room graph's cell path (<see cref="RoomGraph.FindPath"/>) measured from room middle to room middle (<see cref="RoomGraph.RoomFrame"/>), infinity when no path joins
    /// them. Each pair is worked out once and kept (a lower bound of the runner's walk, which the measured run speed absorbs). M6 14 pit-hold: the pairs are kept for the jumps the body can make (<see cref="RoomGraph.JumpReachMetres"/>,
    /// which the walk sets before it asks the tour): when that set changes (a buff run out, a load past 100%) they are worked out again, so a slot past a jump she cannot make now is no walk, not a walk the tour remembers.
    /// </summary>
    /// <param name="rooms">The ground's room graph.</param>
    public static Func<uint, uint, double> RoomMetres(RoomGraph rooms)
    {
        var ways = Ways(rooms);
        return (from, to) => ways(from, to).Metres;
    }

    /// <summary>
    /// The way on foot between two rooms that is far round, as a multiple of the line between their middles. Two sides of a square room are 1.4 times its diagonal, three sides three times the fourth. Not retail: Lifestone's own.
    /// </summary>
    public const double FarRoundTimes = 2;

    /// <summary>
    /// Whether the way on foot between two rooms is far longer than the line between them (<see cref="FarRoundTimes"/>), as from a ledge to the floor below it. For one who has to stand beside a creature to fight it. Where no way is known
    /// it is not far round: whoever walks there finds out.
    /// </summary>
    /// <param name="rooms">The ground's room graph.</param>
    public static Func<uint, uint, bool> FarRound(RoomGraph rooms)
    {
        var ways = Ways(rooms);
        return (from, to) => ways(from, to).FarRound;
    }

    /// <summary>
    /// The way between two rooms from middle to middle, and whether it is far round. A room without a floor has no middle and adds no metres. As the end of a way it is where its cell is: the Redoubt's bridge stands in such a cell, over the hall.
    /// </summary>
    private static Func<uint, uint, (double Metres, bool FarRound)> Ways(RoomGraph rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        var middles = new Dictionary<uint, Vector3?>();
        var known = new Dictionary<ulong, (double Metres, bool FarRound)>();
        var directed = rooms.Jumps.Any(j => j.Drop);
        var jumpsKnown = -1L;
        long JumpsMade()
        {
            var made = 0L;
            var jumps = rooms.Jumps;
            for (var i = 0; i < jumps.Count && i < 63; i++)
            {
                made |= rooms.JumpReachMetres is not { } reach || reach >= jumps[i].NeedMetres ? 1L << i : 0L;
            }

            return made;
        }

        Vector3? Middle(uint cell)
        {
            if (!middles.TryGetValue(cell, out var m))
            {
                m = rooms.RoomFrame(cell)?.Origin;
                middles[cell] = m;
            }

            return m;
        }

        return (from, to) =>
        {
            if (from == to)
            {
                return (0, false);
            }

            if (JumpsMade() is var made && made != jumpsKnown)
            {
                known.Clear(); // M6 14 pit-hold: the walks over the jumps she can make now
                jumpsKnown = made;
            }

            var key = directed || from < to ? ((ulong)from << 32) | to : ((ulong)to << 32) | from;
            if (known.TryGetValue(key, out var way))
            {
                return way;
            }

            way = (double.PositiveInfinity, false);
            if (rooms.FindPath(from, to) is { Count: > 0 } path)
            {
                var metres = 0d;
                Vector3? first = null, last = null;
                foreach (var cell in path)
                {
                    if (Middle(cell) is { } here)
                    {
                        metres += last is { } before ? Vector3.Distance(before, here) : 0;
                        first ??= here;
                        last = here;
                    }
                }

                way = (metres, first is { } a && last is { } b && (Middle(from) ?? rooms.Cells.GetCell(from)?.Frame.Origin) is { } start && (Middle(to) ?? rooms.Cells.GetCell(to)?.Frame.Origin) is { } end &&
                    Vector3.Distance(start, a) + metres + Vector3.Distance(b, end) > FarRoundTimes * Vector3.Distance(start, end));
            }

            known[key] = way;
            return way;
        };
    }

    /// <summary>M6 7 AR: the plain hunt leaves <paramref name="cells"/> alone (<see cref="GroundHunt.KeepOut"/>): no slot of them is offered, no target seen in them is walked to. <see cref="CellSet.Empty"/> gives them back.</summary>
    /// <param name="cells">The cells kept out.</param>
    public void KeepOut(CellSet cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        _keepOut = cells;
        Schedule.KeepOut(cells, _huntKinds);
        Array.Clear(_hasHunted);
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.IsHunted(i) && Schedule.StoreyOf(i) >= 0)
            {
                _hasHunted[Schedule.StoreyOf(i)] = true;
            }
        }
    }

    /// <summary>The respawn schedule the tour reads (fed by <see cref="Killed"/>, <see cref="Created"/> and <see cref="Look"/>).</summary>
    public RespawnSchedule Schedule { get; }

    /// <summary><c>--fight-storeys-min</c>: after one kill on a storey the tour leaves it until this many distinct storeys are visited (1, the default: never).</summary>
    public int StoreysMin { get; set; } = 1;

    /// <summary>The timed returns made (<c>returns=</c>).</summary>
    public int Returns { get; private set; }

    /// <summary>True while the tour heads back for the arrival's storey.</summary>
    public bool Returning { get; private set; }

    private int _returnSlot = -1;

    /// <summary>The run speed the walk back is measured at: the arrived legs' room-graph metres over their walking seconds, or <see cref="DefaultRunMetresPerSecond"/> until a leg of <see cref="MinSpeedSampleMetres"/> arrived.</summary>
    public double RunMetresPerSecond => _sampleSeconds > 0 ? _sampleMetres / _sampleSeconds : DefaultRunMetresPerSecond;

    /// <summary>The distinct storeys the tour saw the player on (its own view; the fight's <c>storeys_visited=</c> is the body's).</summary>
    public int StoreysVisited { get; private set; }

    /// <summary>
    /// M5 7 P7o: the distinct storeys the BODY stood on, as the fight counts them (<c>storeys_visited=</c>, the field the gate judges), or null when no fight tells it. The leave for <see cref="StoreysMin"/> uses the lower of it and
    /// <see cref="StoreysVisited"/>: a kill made from range on another storey raises the tour's own count, not the body's, so the tour still leaves until the body has stood on that many storeys.
    /// </summary>
    public int? BodyStoreysVisited { get; set; }

    /// <summary>The storeys the leave for <see cref="StoreysMin"/> counts (M5 7 P7o): the lower of the tour's and the body's.</summary>
    private int VisitedForMin => BodyStoreysVisited is { } body ? Math.Min(StoreysVisited, body) : StoreysVisited;

    /// <summary>The index of the arrival's storey, or -1 when the arrival is on none.</summary>
    public int ArrivalStorey => _arrival;

    /// <inheritdoc/>
    public int Waypoints => _waypoints;

    /// <inheritdoc/>
    public TourPurpose Purpose => _purpose;

    /// <inheritdoc/>
    public string PurposeNote => _note;

    /// <inheritdoc/>
    public uint PurposeGuid => _purposeGuid;

    /// <inheritdoc/>
    /// <remarks>The creature is not walked toward (<see cref="TourPurpose.Seen"/>) for <see cref="FailedCellRestSeconds"/>; the fight also rests the leg's cell (<see cref="LegFailed"/>).</remarks>
    public void Avoid(uint guid, double now) => _avoidedAt[guid] = now;

    /// <inheritdoc/>
    public void LeaveFar(IReadOnlySet<uint> creatures, Func<uint, uint, bool> farRound) => (_leftFar, _farRound) = (creatures, farRound);

    /// <summary>The holds begun (<c>holds=</c>, F5): each a run of hold offers with no walk, kill or create between them.</summary>
    public int Holds { get; private set; }

    /// <summary>The walk loops the guard caught (<c>walk_loops=</c>, F5, report-only).</summary>
    public int WalkLoops { get; private set; }

    /// <summary>The seconds spent holding (<c>hold_s=</c>, F5): from a hold's first offer to the next walk, kill or target create.</summary>
    /// <param name="now">The session clock (a hold still open counts to it).</param>
    public double HoldSeconds(double now) => _holdTotal + (double.IsNaN(_holdSince) ? 0 : Math.Max(0, now - _holdSince));

    /// <summary>
    /// M6 hold where they come (<c>--fight-hold-spot</c>, set by the fight; default <see cref="HoldSpotMode.Off"/>): with <see cref="HoldSpotMode.On"/> and a hold spot in the profile, the tour walks to the spot's cell
    /// (purpose <see cref="TourPurpose.Spot"/>) and holds there, so the respawns come to her a tick at a time (the dungeon maps' tick rule, <see cref="Maps.PackTick"/>) instead of her walking into the groups that build up out of her
    /// sight (docs/session.md section 155: runs 9 to 12, 5 or 6 on her within 2 to 9 s of a fight walk's first clear line). <see cref="HoldSpotMode.Report"/> logs each walk the hold would not make.
    /// </summary>
    public HoldSpotMode HoldSpot { get; set; }

    /// <summary>M6 hold where they come: the walks to the hold spot offered (on).</summary>
    public int SpotWalks { get; private set; }

    /// <summary>M6 hold where they come: the walks the tour offered that the hold would not have made (report).</summary>
    public int SpotPassed { get; private set; }

    /// <summary>M6 hold where they come: the walks to a wanted trophy's carrier made before the hold (on; <see cref="Prefer"/>).</summary>
    public int SpotCarrierWalks { get; private set; }

    /// <summary>M6 hold where they come: the offers on which the spot could not be walked to, so the tour's own walk went (on).</summary>
    public int SpotUnreached { get; private set; }

    /// <summary>M6 hold where they come: the hold spot's line for the fight's end, or null when the mode is off or the ground has no hold spot.</summary>
    public string? SpotFields => HoldSpot == HoldSpotMode.Off || _ground.HoldSpots.Count == 0
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"hold spot: mode={HoldSpot.ToString().ToLowerInvariant()} spot=0x{_ground.HoldSpots[0].Cell:X8} walks_to_spot={SpotWalks} walks_the_hold_would_not_make={SpotPassed} carrier_walks={SpotCarrierWalks} spot_unreached={SpotUnreached} (m6-hold-spot)");

    /// <summary>The walks offered with <paramref name="purpose"/> (a same-leg offer that had no walk is not counted).</summary>
    /// <param name="purpose">The purpose.</param>
    public int WalksBy(TourPurpose purpose) => _walksByPurpose[(int)purpose];

    /// <summary>F5's report-only fields: <c>walks_by_purpose=seen:n,presumed:n,due:n,return:n holds=n hold_s=s slots_seen_empty=n walk_loops=n</c>.</summary>
    /// <param name="now">The session clock.</param>
    public string PurposeFields(double now) => string.Create(
        CultureInfo.InvariantCulture,
        $"walks_by_purpose=seen:{WalksBy(TourPurpose.Seen)},presumed:{WalksBy(TourPurpose.Presumed)},due:{WalksBy(TourPurpose.Due)},return:{WalksBy(TourPurpose.Return)} holds={Holds} hold_s={HoldSeconds(now):0} slots_seen_empty={Schedule.SeenEmpty} walk_loops={WalkLoops}");

    /// <inheritdoc/>
    public uint? Next(uint from, double now)
    {
        if (from == _roundFrom && now == _roundAt)
        {
            if (_lastOffer is { } previous)
            {
                _roundOffered.Add(previous); // the same leg asks again: its last offer had no walk
                if (_carrierCounted)
                {
                    (_carrierWalks, _carrierBest, _carrierStalls) = (_carrierWalks - 1, _carrierBestBefore, _carrierStallsBefore); // m6-carrier-walk: nor did its carrier walk
                }

                if (_worthCounted == 1)
                {
                    WorthWalks--; // m6-walk-worth: nor was its weighed walk made
                }
                else if (_worthCounted == 2)
                {
                    WorthHolds--;
                }

                if (_purpose != TourPurpose.Hold)
                {
                    _walksByPurpose[(int)_purpose]--;
                    if (_history.Count > 0)
                    {
                        _history.RemoveAt(_history.Count - 1);
                    }
                }
            }
        }
        else
        {
            _roundOffered.Clear();
            (_roundFrom, _roundAt) = (from, now);
        }

        _backCells.Clear();
        if (Schedule.Expire(now, _backCells) > 0)
        {
            foreach (var cell in _backCells)
            {
                _lookedAt.Remove(cell); // m6-respawn-ace-rule: a slot back by ACE's rule stands in its cell again, so a cell arrived at before is worth a look
            }
        }

        var storey = _ground.StoreyOf(from);
        if (storey >= 0)
        {
            Visit(storey);
        }

        _purposeGuid = 0;
        _carrierCounted = false;
        _worthCounted = 0;
        var offer = Choose(from, now);
        if (_purpose != TourPurpose.Hold)
        {
            _history.Add(offer);
            if (_history.Count > 2 * MaxLoopPeriod)
            {
                _history.RemoveAt(0);
            }
            if (LoopIn(_history) is { } cycle)
            {
                WalkLoops++;
                var due = Schedule.EarliestDueOn(-1);
                _loopHoldUntil = Math.Min(now + LoopHoldSeconds, due >= 0 ? Schedule.DueAt(due) : double.PositiveInfinity);
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: a walk loop: {cycle} offered again with no kill and no create between them; the tour holds until a kill, a create or {_loopHoldUntil:0} s (walk_loops={WalkLoops})"));
                _history.Clear();
                offer = Hold(from, LoopNote(now));
            }
        }

        if (_purpose == TourPurpose.Hold)
        {
            if (double.IsNaN(_holdSince))
            {
                _holdSince = now;
                Holds++;
                _log.Info(LogCategory, $"tour: holding in 0x{from:X8} on '{StoreyName(_ground.StoreyOf(from))}': {_note}");
            }
        }
        else
        {
            EndHold(now);
            _walksByPurpose[(int)_purpose]++;
        }

        (_lastOffer, _offerFrom, _offerAt) = (offer, from, now);
        return offer;
    }

    /// <inheritdoc/>
    public void LegFailed(uint cell, double now) => _failedAt[cell] = now;

    /// <inheritdoc/>
    public void LegArrived(uint cell, double now) => LegWalked(cell, now, double.NaN);

    /// <inheritdoc/>
    /// <remarks>The speed sample is the leg's room-graph metres over <paramref name="walkSeconds"/> (the runner's own walking time); a walk that does not give one (NaN) is timed from the offer to the arrival.</remarks>
    public void LegWalked(uint cell, double now, double walkSeconds)
    {
        if (_lastOffer != cell || double.IsNaN(_offerAt))
        {
            return;
        }

        _lookedAt[cell] = now; // F5: not offered again until one of its slots is due or a create is seen in it
        var metres = _metres(_offerFrom, cell);
        var walked = double.IsFinite(walkSeconds) && walkSeconds > 0;
        var seconds = walked ? walkSeconds : now - _offerAt;
        _offerAt = double.NaN;
        if (double.IsFinite(metres) && metres >= MinSpeedSampleMetres && seconds > 0)
        {
            _sampleMetres += metres;
            _sampleSeconds += seconds;
            if (++_samples == 1)
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: the run speed measured on the first leg: {RunMetresPerSecond:0.0} m/s ({metres:0} m on the room graph in {seconds:0.0} s {(walked ? "of the runner's own walking" : "from the offer to the arrival")}; {DefaultRunMetresPerSecond:0.0} until now)"));
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks><c>m6-respawn-create-cell</c>: a creature the schedule never heard created (no fight fed the tour at its create) is offered first with its own create's cell from the object table (<see cref="RespawnSchedule.LateCreate"/>).</remarks>
    public void Killed(uint wcid, uint cell, double now, uint guid = 0)
    {
        if (guid != 0 && Schedule.SlotOfGuid(guid) < 0 && _objects is { } table && table.TryGet(guid, out var o) && o.Weenie.WeenieClassId == wcid)
        {
            Schedule.LateCreate(o, now);
        }

        Schedule.Killed(wcid, cell, now, guid);
        Progress(now);
        var storey = _ground.StoreyOf(cell);
        if (storey >= 0)
        {
            Visit(storey);
            if (storey == _storey)
            {
                _killsHere++;
            }
        }
    }

    /// <inheritdoc/>
    public void Created(uint wcid, uint cell, double now, uint guid = 0)
    {
        Schedule.Created(wcid, cell, now, guid);
        if (Hunted(wcid, cell))
        {
            _lookedAt.Remove(cell); // F5: a create seen in a looked-at cell makes it offerable again
            Progress(now);
        }
    }

    /// <inheritdoc/>
    /// <remarks><c>m6-respawn-reload</c>: a seed after a gap longer than ACE's unload, with none of the remembered creatures in the table, first takes the ground as reloaded (<see cref="Reload"/>).</remarks>
    public void Seed(WorldObjectTable objects, double now)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
        Reload(objects, now);
        Schedule.Seed(objects, now);
    }

    /// <summary>
    /// <c>m6-respawn-reload</c>: when the fight feeds the tour again (a seed or a look) after more than <see cref="RespawnSchedule.UnloadSeconds"/> of nothing, and the object table holds none of the creatures the schedule remembers
    /// (a reload gives each a new guid; had she stayed in the ground, the ones near her would still be in it), ACE has unloaded the ground's landblock and loaded it again: every slot stands, no creature is remembered, the phases are
    /// unknown, and no cell is looked at (<see cref="RespawnSchedule.Reloaded"/>). The first feed only starts the clock.
    /// </summary>
    private void Reload(WorldObjectTable objects, double now)
    {
        var gap = now - _lastFed;
        _lastFed = now;
        if (!double.IsFinite(gap) || gap <= RespawnSchedule.UnloadSeconds)
        {
            return;
        }

        if (Schedule.RemembersAnyIn(objects))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: nothing was heard of the ground for {gap:0} s, but a creature the schedule remembers is still in the object table: the ground was not reloaded (m6-respawn-reload)"));
            return;
        }

        Schedule.Reloaded(now, gap);
        _lookedAt.Clear();
        _history.Clear();
        _loopHoldUntil = double.NaN;
    }

    /// <inheritdoc/>
    /// <remarks>Looks at once in a new cell, else at most every <see cref="LookIntervalSeconds"/>; allocates only the first time it sees a cell (its view set).</remarks>
    public void Look(uint cell, WorldObjectTable objects, double now, LivePositions? live = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        _objects = objects;
        _live = live ?? LivePositions.ReportsOnly;
        Reload(objects, now);
        if (_view is null || cell != _viewCell)
        {
            _view = ViewOf(cell);
            _viewCell = cell;
        }
        else if (now - _lastLook < LookIntervalSeconds)
        {
            return;
        }

        _lastLook = now;
        Schedule.Look(_view, objects, now);
    }

    /// <summary>True when <paramref name="cell"/> is in the view from <paramref name="from"/>: the cell itself or one of its visible-cell list (F5).</summary>
    /// <param name="from">The player's cell.</param>
    /// <param name="cell">The cell looked for.</param>
    public bool InView(uint from, uint cell) => from == cell || ViewOf(from).Contains(cell);

    /// <summary>Whether a respawn in <paramref name="cell"/> is waited for in <paramref name="from"/>: it is in view and, where the fight said so, not far round on foot (<see cref="LeaveFar"/>).</summary>
    private bool WaitsFor(uint from, uint cell) => InView(from, cell) && _farRound?.Invoke(from, cell) != true;

    /// <summary>
    /// 2-R2: true when the tour wants the player off the storey of <paramref name="cell"/> now: it is the storey the tour last saw the player on, a kill was made here, fewer storeys than <see cref="StoreysMin"/> are visited, the tour
    /// is not heading back for the arrival, and the next storey in the order has a standing hunted slot the tour could offer. The fight's target pick then prefers targets off this storey (the next one first), so the second kill is
    /// taken on another storey and the walk really leaves. False once <see cref="StoreysMin"/> storeys are visited, and false with no storey to go to (the pick then keeps to this one).
    /// </summary>
    /// <param name="cell">The cell the player stands in.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="next">The index of the storey the tour would go to (the pick prefers its targets), or -1.</param>
    public bool WantsToLeave(uint cell, double now, out int next)
    {
        next = -1;
        var storey = _ground.StoreyOf(cell);
        if (storey < 0 || storey != _storey || Returning || VisitedForMin >= StoreysMin || _killsHere < 1)
        {
            return false;
        }

        var peek = NextStorey(storey, _dir, cell, now, out _);
        if (peek < 0)
        {
            return false;
        }

        next = peek;
        return true;
    }

    /// <summary>
    /// M5 7 P7o (D44 c2b): the storey the tour would take the player to next from <paramref name="cell"/> (the next storey in the order with a standing hunted slot it could offer, as <see cref="WantsToLeave"/> peeks), or -1 when no other
    /// storey is reachable. The fight holds its win on it while fewer than <see cref="StoreysMin"/> storeys are visited.
    /// </summary>
    /// <param name="cell">The cell the player stands in.</param>
    /// <param name="now">The session clock.</param>
    public int OtherStorey(uint cell, double now)
    {
        var storey = _ground.StoreyOf(cell);
        return NextStorey(storey >= 0 ? storey : _storey, _dir, cell, now, out _);
    }

    private HashSet<uint> ViewOf(uint cell)
    {
        if (!_views.TryGetValue(cell, out var view))
        {
            view = [cell];
            if (_visible?.Invoke(cell) is { } list)
            {
                view.UnionWith(list);
            }

            _views[cell] = view;
        }

        return view;
    }

    private void Visit(int storey)
    {
        if (!_visited[storey])
        {
            _visited[storey] = true;
            StoreysVisited++;
        }

        if (storey == _storey)
        {
            return;
        }

        _storey = storey;
        _killsHere = 0;
        if (Returning && storey == _arrival)
        {
            Returning = false;
            _dir = _arrival == _ground.Storeys.Count - 1 ? -1 : 1;
            _log.Info(LogCategory, $"tour: back on the arrival's storey '{_ground.Storeys[storey].Name}'");
        }
    }

    /// <summary>A kill or a target's create: the loop guard starts again and a hold ends.</summary>
    private void Progress(double now)
    {
        _history.Clear();
        _loopHoldUntil = double.NaN;
        EndHold(now);
    }

    private void EndHold(double now)
    {
        if (!double.IsNaN(_holdSince))
        {
            _holdTotal += Math.Max(0, now - _holdSince);
            _holdSince = double.NaN;
        }
    }

    private uint Offer(uint cell, TourPurpose purpose, string note)
    {
        (_purpose, _note) = (purpose, note);
        return cell;
    }

    private uint Hold(uint from, string note) => Offer(from, TourPurpose.Hold, note);

    /// <summary>The offer: the hold spot's (<see cref="HoldSpot"/> on), else the tour's own walk (<see cref="ChooseWalk"/>), each walk the hold would not make logged (report).</summary>
    private uint Choose(uint from, double now)
    {
        if (HoldSpot == HoldSpotMode.Off || _ground.HoldSpots.Count == 0)
        {
            return ChooseWalk(from, now);
        }

        var spot = _ground.HoldSpots[0];
        if (HoldSpot == HoldSpotMode.On && _prefer.Count > 0 && Carrier(from, now) is { } carrier)
        {
            // A wanted trophy's carrier is walked to before the hold: none of the four tusker spots has a carrier's kind in line (cache/dungeons/tusk69: their hits are 1628, 11540, 1629 and 10810 only;
            // the carriers are 22605, 22611, 22593 and 22599), so the hold alone would never kill one. The next offer takes her back to the spot.
            SpotCarrierWalks++;
            if (SpotCarrierWalks == 1)
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: hold spot: the wanted trophy's carrier is walked to before the hold ({_preferWhy}); the hold takes her back to 0x{spot.Cell:X8} after it (m6-hold-trophy)"));
            }

            return carrier;
        }

        if (HoldSpot == HoldSpotMode.On && SpotOffer(spot, from, now) is { } held)
        {
            return held;
        }

        var offer = ChooseWalk(from, now);
        if (HoldSpot == HoldSpotMode.Report && _purpose != TourPurpose.Hold && offer != spot.Cell)
        {
            SpotPassed++;
            var instead = spot.Cell == from ? "hold here" : string.Create(CultureInfo.InvariantCulture, $"walk to its spot 0x{spot.Cell:X8} ({_metres(from, spot.Cell):0} m on the room graph) and hold");
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: hold spot (report-only): the hold would {instead} instead of this walk to 0x{offer:X8} (purpose {_purpose.ToString().ToLowerInvariant()}: {_note}) (m6-hold-spot)"));
        }

        return offer;
    }

    /// <summary>
    /// The hold's offer (<see cref="HoldSpotMode.On"/>): the hold where she stands in the spot's cell; else the walk to it when a walk reaches it now (the room graph's, over the jumps she can make) and it does not rest after a
    /// failed leg; else null, the tour's own walk (logged with the cause).
    /// </summary>
    private uint? SpotOffer(HoldSpot spot, uint from, double now)
    {
        if (spot.Cell == from)
        {
            var due = Schedule.EarliestDueOn(-1);
            return Hold(from, string.Create(CultureInfo.InvariantCulture, $"at the hold spot 0x{spot.Cell:X8}: the respawns come to her, a tick at a time (m6-hold-spot){(due >= 0 ? "; " + DueNote(due, now) : string.Empty)}"));
        }

        var metres = _metres(from, spot.Cell);
        if (double.IsFinite(metres) && Offerable(spot.Cell, from, now, looked: false))
        {
            SpotWalks++;
            return Offer(spot.Cell, TourPurpose.Spot, string.Create(CultureInfo.InvariantCulture, $"the hold spot 0x{spot.Cell:X8}, {metres:0} m on the room graph: she holds there and the respawns come to her (m6-hold-spot)"));
        }

        SpotUnreached++;
        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: hold spot: 0x{spot.Cell:X8} cannot be walked to now from 0x{from:X8} ({(double.IsFinite(metres) ? "it rests after a failed leg, or this leg's asking offered it already" : "no walk on the room graph joins them over the jumps she can make now")}): the tour's own walk goes (m6-hold-spot; spot_unreached={SpotUnreached})"));
        return null;
    }

    /// <summary>
    /// M6 sprint (<c>m6-walk-worth</c>, <c>--fight-walk-worth</c>, set by the fight): whether each of the tour's own walks is weighed against the hold where she stands (<see cref="WalkWorthMode"/>).
    /// </summary>
    public WalkWorthMode WalkWorth { get; set; }

    /// <summary>
    /// M6 sprint (<c>m6-walk-worth</c>): whether a slot's respawn in <c>cell</c> is a kill she takes from <c>from</c> without a walk, the hold's measure. <see cref="For"/> gives the room graph's: her own room, or a room one of its ways
    /// joins to hers (a doorway, a stair, a floor crossing: <see cref="RoomGraph.Edges"/>), and in her view. Null: her view alone (the cell or its visible-cell list).
    /// </summary>
    public Func<uint, uint, bool>? HoldReach { get; set; }

    /// <summary>The rooms crossed on a timed return, when the tour has a room graph.</summary>
    internal Func<uint, uint, IReadOnlyList<uint>?>? ReturnPath { get; init; }

    // Without hunted slots on the arrival floor there is no return cycle to plan around.
    private bool HasReturnRoute => _arrival >= 0 && _hasHunted[_arrival] && _ground.Storeys.Count > 1;

    /// <summary>M6 sprint (<c>m6-walk-worth</c>): the walks the rule replaced with a hold (on).</summary>
    public int WorthHolds { get; private set; }

    /// <summary>M6 sprint (<c>m6-walk-worth</c>): the walks the rule would have replaced with a hold (report).</summary>
    public int WorthPassed { get; private set; }

    /// <summary>M6 sprint (<c>m6-walk-worth</c>): the walks the rule weighed and let go (their kill came sooner than the hold's).</summary>
    public int WorthWalks { get; private set; }

    /// <summary>The walk worth's line for the fight's end, or null when the mode is off.</summary>
    public string? WorthFields => WalkWorth == WalkWorthMode.Off
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"walk worth: mode={WalkWorth.ToString().ToLowerInvariant()} walks_weighed_and_made={WorthWalks} held_instead={WorthHolds} would_hold={WorthPassed} run_mps={RunMetresPerSecond:0.0} (m6-walk-worth)");

    /// <summary>
    /// The tour's own walk (F5, D47), weighed against the hold (<see cref="Worth"/>): the timed return, the trophy's carrier, a seen target, a presumed slot, a due slot, else the hold where the earliest due slot is in view.
    /// </summary>
    /// <remarks>
    /// On, a walk the rule sets aside does not end the asking: the tour's next offers (a seen target, a presumed slot, a due slot) are weighed in their order, the carrier and the timed return not asked again, and the first whose
    /// kill comes sooner than the hold's is made, its note naming the walks set aside. She holds only when none does, and the hold's note names every walk weighed.
    /// </remarks>
    private uint ChooseWalk(uint from, double now)
    {
        var offer = TourWalk(from, now, again: false);
        if (WalkWorth != WalkWorthMode.Off && HasReturnRoute && !_carrierCounted && VisitedForMin >= StoreysMin &&
            (_purpose is TourPurpose.Seen or TourPurpose.Presumed) && EarlierRespawn(from, offer, now) is { } slot)
        {
            var note = $"{DueNote(slot, now)} before the walk to 0x{offer:X8} would arrive";
            if (WalkWorth == WalkWorthMode.On)
            {
                _purposeGuid = 0;
                offer = Offer(Schedule.Slot(slot).Cell, TourPurpose.Due, note);
            }
            else
            {
                _log.Info(LogCategory, $"tour: walk worth (report-only): would divert to {note} (m6-walk-worth)");
            }
        }

        if (WalkWorth == WalkWorthMode.Off || Worth(from, now, offer, out var holdNote, out var walkNote))
        {
            // Spend spare time on a visible target only if the walk there and back
            // fits before the spawn. Recheck the schedule when combat ends.
            if (_purpose == TourPurpose.Return && !(now < _loopHoldUntil) &&
                SeenTarget(from, now, -1, offer, (Schedule.DueAt(_returnSlot) - now) * RunMetresPerSecond) is { } seen)
            {
                return seen;
            }

            return offer;
        }

        if (WalkWorth == WalkWorthMode.Report)
        {
            WorthPassed++;
            _log.Info(LogCategory, $"tour: walk worth (report-only): the hold would wait here in 0x{from:X8} instead: {walkNote}; {holdNote} (m6-walk-worth)");
            return offer;
        }

        var aside = new List<string> { walkNote };
        try
        {
            while (true)
            {
                _worthAside.Add(offer);
                _purposeGuid = 0;
                offer = TourWalk(from, now, again: true);
                if (_purpose == TourPurpose.Hold || offer == from || _worthAside.Contains(offer))
                {
                    break;
                }

                if (Worth(from, now, offer, out _, out var next))
                {
                    _note += $"; weighed first and set aside, its kill no sooner than the hold's ({holdNote}): {string.Join("; ", aside)} (m6-walk-worth)";
                    return offer;
                }

                aside.Add(next);
            }
        }
        finally
        {
            _worthAside.Clear();
        }

        WorthHolds++;
        _worthCounted = 2;
        _purposeGuid = 0;
        return Hold(from, aside.Count == 1
            ? $"{holdNote}, no later than {walkNote}: the walk is not worth its seconds, she holds where the next respawn is due (m6-walk-worth)"
            : $"{holdNote}, no later than every walk weighed in turn, {string.Join("; ", aside)}: no walk is worth its seconds, she holds where the next respawn is due (m6-walk-worth)");
    }

    /// <summary>
    /// M6 sprint (<c>m6-walk-worth</c>; the fault review's "the Redoubt is mostly walking": run 5, 2026-11-19 14:29:56 to 15:09:45 UTC, the fight's verdict <c>walk_s=1545 fight_s=2381 kills=109</c>, 44 timed returns of 629 s and 67
    /// walks to a seen target of 856 s, <c>cache/m6/sprint/run5/step3-levelup.log</c>): a walk is worth its seconds only when it brings a kill sooner than the hold where she stands. Check before: the walk's kill comes after its walk at the
    /// tour's own measured run speed (<see cref="RunMetresPerSecond"/>, the room graph's metres) and, for a due slot or a timed return, after the slot's own due time by ACE's rule (<see cref="RespawnSchedule.DueAt"/>); the hold's next kill
    /// comes at the due time of the dead hunted slot in her view (her cell or its visible-cell list, the creates ACE sends her) due first. When the hold's kill comes no later, the walk is set aside (<see cref="ChooseWalk"/> weighs the next offers, else
    /// holds; report names what the hold would do). With no dead slot in view the walk goes: holding would wait for nothing she can see. The trophy's carrier, the loop guard's hold and the hold spot are not weighed. The walk
    /// a fight makes itself (self-defence, loot, a pull) is the fight's, not the tour's.
    /// </summary>
    /// <returns>True when the walk goes (it is not weighed, or its kill comes sooner); false with the two notes when the hold's kill comes no later.</returns>
    private bool Worth(uint from, double now, uint offer, out string holdNote, out string walkNote)
    {
        (holdNote, walkNote) = (string.Empty, string.Empty);
        if (offer == from || _purpose is not (TourPurpose.Return or TourPurpose.Seen or TourPurpose.Presumed or TourPurpose.Due))
        {
            return true;
        }

        var held = -1;
        var heldDue = double.PositiveInfinity;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (!Schedule.IsHunted(i) || Schedule.IsStanding(i))
            {
                continue;
            }

            var cell = Schedule.Slot(i).Cell;
            if ((cell == from || InView(from, cell)) && (HoldReach is not { } reach || reach(from, cell)) && Schedule.DueAt(i) is var due && due < heldDue)
            {
                (held, heldDue) = (i, due);
            }
        }

        var metres = _metres(from, offer);
        if (held < 0 || !double.IsFinite(metres))
        {
            return true; // nothing she can see comes back: no hold to weigh the walk against
        }

        var walk = metres / RunMetresPerSecond;
        var target = _purpose is TourPurpose.Due or TourPurpose.Return ? SlotDueIn(offer) : -1;
        var standing = target < 0 || Schedule.IsStanding(target);
        var wait = standing ? 0 : Math.Max(0, Schedule.DueAt(target) - now - walk);
        var walkKill = walk + wait;
        var holdKill = Math.Max(0, heldDue - now);
        if (holdKill > walkKill)
        {
            WorthWalks++;
            _worthCounted = 1;
            return true; // the walk's kill comes sooner: it is worth its seconds
        }

        var c = CultureInfo.InvariantCulture;
        walkNote = string.Create(c, $"the walk to 0x{offer:X8} (purpose {_purpose.ToString().ToLowerInvariant()}: {_note}) brings its kill in {walkKill:0} s ({metres:0} m at {RunMetresPerSecond:0.0} m/s{(wait > 0 ? string.Create(c, $", then {wait:0} s for its due time") : string.Empty)})");
        holdNote = string.Create(c, $"slot {held} in 0x{Schedule.Slot(held).Cell:X8}, in her view, is due in {holdKill:0} s{(Schedule.PhaseKnown(held) ? string.Empty : " (phase unknown: the latest tick)")}");
        return false;
    }

    /// <summary>
    /// The tour's own walk (F5, D47): the timed return, the trophy's carrier, a seen target, a presumed slot, a due slot, else the hold where the earliest due slot is in view. <paramref name="again"/>: the walk worth's next asking
    /// after a walk set aside, which asks neither the carrier nor the timed return again.
    /// </summary>
    private uint TourWalk(uint from, double now, bool again)
    {
        var here = _storey;
        if (!again && _prefer.Count > 0 && !(now < _loopHoldUntil) && CarrierWalk(from, now) is { } carrier)
        {
            return carrier; // M6 audit: the wanted trophy's carrier before any other target or slot (Prefer); m6-carrier-walk: the timed return too
        }

        if (!again && _arrival >= 0 && here != _arrival && Returned(from, now) is { } back)
        {
            return Offer(back, TourPurpose.Return, _note);
        }

        if (now < _loopHoldUntil)
        {
            return Hold(from, LoopNote(now));
        }

        var leaveForMin = VisitedForMin < StoreysMin && _killsHere >= 1 && NextStorey(here, _dir, from, now, out _) >= 0;
        if (SeenTarget(from, now, leaveForMin ? here : -1) is { } seen)
        {
            return seen;
        }

        var near = NearestStanding(from, here, now);
        if (near is { } presumed && !leaveForMin)
        {
            return Offer(presumed, TourPurpose.Presumed, PresumedNote(presumed));
        }

        if (here == _arrival && DueSoon(from, here, now) is { } wait)
        {
            // 2-R3: back in time, wait on the arrival's storey for its slots; a slot due in the very cell the player stands in is a hold, not a leave to be turned straight back
            return wait == from
                ? Hold(from, $"{DueNote(SlotDueIn(wait), now)}; it is due within the {ReturnMarginSeconds:0} s margin (2-R3: no leaving to be turned back)")
                : Offer(wait, TourPurpose.Due, DueNote(SlotDueIn(wait), now));
        }

        var next = NextStorey(here, _dir, from, now, out var dir);
        if (next >= 0 && NearestStanding(from, next, now) is { } there)
        {
            _dir = dir;
            if (next != here)
            {
                _log.Info(LogCategory, $"tour: leaving storey '{_ground.Storeys[here].Name}' for '{_ground.Storeys[next].Name}' ({(near is null ? "no hunted slot stands here that is not looked at" : $"one kill here; {VisitedForMin} of {StoreysMin} storeys visited")})");
            }

            return Offer(there, TourPurpose.Presumed, PresumedNote(there));
        }

        if (near is { } stay)
        {
            return Offer(stay, TourPurpose.Presumed, PresumedNote(stay)); // --fight-storeys-min with no other storey standing
        }

        if (DueSoon(from, -1, now) is { } soon)
        {
            return WaitsFor(from, soon) ? Hold(from, DueNote(SlotDueIn(soon), now) + "; in view") : Offer(soon, TourPurpose.Due, DueNote(SlotDueIn(soon), now));
        }

        // D47: no purpose to walk. Hold where the earliest due slot is in view; else walk once to its cell (purpose due) and hold there. M6 14 pit-hold: only a slot she can reach now is waited for (EarliestReachable).
        var first = EarliestReachable(from, now, out var unreached);
        if (first < 0)
        {
            return Hold(from, unreached > 0
                ? string.Create(CultureInfo.InvariantCulture, $"no dead hunted slot she can walk to now: {unreached} dead slot(s) lie where no walk from 0x{from:X8} reaches now or their cells rest after a failed leg (the first, {DueNote(Schedule.EarliestDueOn(-1), now)}), and none is waited for (m6-pit-hold); no standing one is left to walk to")
                : "no hunted slot is dead and none standing is left to look at (every standing one is looked at)");
        }

        var cell = Schedule.Slot(first).Cell;
        return WaitsFor(from, cell)
            ? Hold(from, DueNote(first, now) + (cell == from ? "; here" : "; in view"))
            : Offer(cell, TourPurpose.Due, DueNote(first, now) + (InView(from, cell) ? "; in view but far round on foot, so the walk there before the hold" : "; the walk to where it is in view before the hold"));
    }

    /// <summary>
    /// M6 14 pit-hold (live 2026-11-13, the Tusker Abode: 438 holds in the pit's cell on "its cell is not offerable now"): the dead hunted slot due first that she can reach now: its cell is hers, or a walk on the room graph joins
    /// the two (finite <c>metres</c>, over the jumps she can make) and the cell is in view (a hold) or may be offered (<see cref="Offerable"/>: not resting after a failed leg, not offered already in this leg's asking); -1 when none.
    /// <paramref name="unreached"/> counts the dead hunted slots left out, which the hold names and never waits for.
    /// </summary>
    private int EarliestReachable(uint from, double now, out int unreached)
    {
        unreached = 0;
        var best = -1;
        var bestDue = double.PositiveInfinity;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (!Schedule.IsHunted(i) || Schedule.IsStanding(i))
            {
                continue;
            }

            var cell = Schedule.Slot(i).Cell;
            if (cell != from && (!double.IsFinite(_metres(from, cell)) || (!WaitsFor(from, cell) && !Offerable(cell, from, now, looked: false)))) // a cell in view is held for, not walked to
            {
                unreached++;
                continue;
            }

            var due = Schedule.DueAt(i);
            if (due < bestDue)
            {
                (best, bestDue) = (i, due);
            }
        }

        return best;
    }

    /// <summary>
    /// Before chasing a living or presumed target down a branch, compare the time to reach it with
    /// the first kill available at a respawn. Only use a learned generator tick and an observed death
    /// for a diversion. An empty room alone gives an upper bound. Worth still compares the winner with holding.
    /// </summary>
    private int? EarlierRespawn(uint from, uint offer, double now)
    {
        var speed = RunMetresPerSecond;
        var best = _metres(from, offer) / speed;
        int? slot = null;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (!Schedule.IsHunted(i) || Schedule.IsStanding(i) || !Schedule.PhaseKnown(i) || Schedule.IsSeenEmpty(i))
            {
                continue;
            }

            var due = Schedule.DueAt(i) - now;
            var cell = Schedule.Slot(i).Cell;
            if (due >= best || !Offerable(cell, from, now, looked: false))
            {
                continue;
            }

            var ready = Math.Max(due, _metres(from, cell) / speed);
            if (ready < best)
            {
                (best, slot) = (ready, i);
            }
        }

        return slot;
    }

    private int _worthCounted; // m6-walk-worth: the last offer's count (1 a weighed walk made, 2 a hold instead), undone when the same leg asks again
    private int _returnWorthSlot = -1; // the slot whose return the rule last weighed and set aside (logged once a slot and due time)
    private double _returnWorthDue = double.NaN;

    /// <summary>
    /// M6 sprint (<c>m6-walk-worth</c>, on and report): the timed return is worth its seconds only when it goes where more of the creatures come back. Check before: the window is the return's own (the walk back plus
    /// <see cref="ReturnMarginSeconds"/>). Compare hunted slots standing or due on the arrival and intervening storeys with her own storey's. When her storey's count is no smaller, no return is begun (on; she hunts and holds where she is,
    /// the next offer weighs it again) or the line names it (report). Run 5's Redoubt: 44 timed returns of 629 s went up to the arrival's storey, which holds 2 of its 17 hunted slots (the profile's respawn slots).
    /// </summary>
    private bool ReturnNotWorth(uint from, int first, double walk, double now)
    {
        if (WalkWorth == WalkWorthMode.Off)
        {
            return false;
        }

        var until = now + walk + ReturnMarginSeconds;
        var there = ComingOn(_arrival, until);
        var here = ComingOn(_storey, until);
        // A return can pick up fights on the way. Count each crossed storey once,
        // even if the path doubles back, and never credit a floor the path skips.
        var passing = 0;
        if (there <= here && _ground.Storeys.Count > 2 && ReturnPath?.Invoke(from, Schedule.Slot(first).Cell) is { } path)
        {
            foreach (var storey in path.Select(_ground.StoreyOf).Distinct())
            {
                if (storey >= 0 && storey != _storey && storey != _arrival)
                {
                    passing += ComingOn(storey, until);
                }
            }
        }

        if (there + passing > here)
        {
            return false;
        }

        if (_returnWorthSlot != first || _returnWorthDue != Schedule.DueAt(first))
        {
            (_returnWorthSlot, _returnWorthDue) = (first, Schedule.DueAt(first)); // one line and one count a slot and due time, however often the offers ask
            var via = passing > 0 ? $" plus {passing} on the way" : string.Empty;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"tour: walk worth{(WalkWorth == WalkWorthMode.Report ? " (report-only)" : string.Empty)}: the timed return for slot {first} in 0x{Schedule.Slot(first).Cell:X8} (due in {Schedule.DueAt(first) - now:0} s, the walk back {walk:0} s) {(WalkWorth == WalkWorthMode.Report ? "would not be begun" : "is not begun")}: within its window of {until - now:0} s {there} hunted slot(s) of '{StoreyName(_arrival)}' stand or come back{via}, against {here} of '{StoreyName(_storey)}', where she stands (m6-walk-worth)"));
            if (WalkWorth == WalkWorthMode.Report)
            {
                WorthPassed++;
            }
            else
            {
                WorthHolds++;
            }
        }

        return WalkWorth == WalkWorthMode.On;
    }

    /// <summary>The hunted slots of storey <paramref name="storey"/> standing now or due back by <paramref name="until"/> (by ACE's rule, <see cref="RespawnSchedule.DueAt"/>). Allocates nothing.</summary>
    private int ComingOn(int storey, double until)
    {
        var n = 0;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.IsHunted(i) && Schedule.StoreyOf(i) == storey && (Schedule.IsStanding(i) || Schedule.DueAt(i) <= until))
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>The timed return: the cell to head for when the arrival's storey's earliest due slot comes due within the walk back plus the margin, or null. Sets the note.</summary>
    private uint? Returned(uint from, double now)
    {
        var first = Schedule.EarliestDueOn(_arrival);
        if (first < 0)
        {
            Returning = false;
            return null;
        }

        var cell = Schedule.Slot(first).Cell;
        var walk = _metres(from, cell) / RunMetresPerSecond;
        var due = Schedule.DueAt(first);
        // A fight can outlast the respawn. Never inherit the old commitment
        // for the next dead slot, which can be a full generator cycle away.
        if (!double.IsFinite(walk) || due - now > walk + ReturnMarginSeconds || !Offerable(cell, from, now, looked: false))
        {
            Returning = false;
            return null;
        }

        if (Returning && first != _returnSlot)
        {
            Returning = false;
            if (Schedule.IsStanding(_returnSlot))
            {
                return null; // rank living targets and standing slots again
            }
        }

        if (!Returning && _storey != _arrival && !ReturnNotWorth(from, first, walk, now))
        {
            Returning = true;
            _returnSlot = first;
            Returns++;
            _log.Info(
                LogCategory,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"tour: the timed return {Returns}: slot {first} in 0x{cell:X8} on '{_ground.Storeys[_arrival].Name}' is due at {due:0} s, in {due - now:0} s; the walk back is {walk:0} s at {RunMetresPerSecond:0.0} m/s plus a {ReturnMarginSeconds:0} s margin{(Schedule.PhaseKnown(first) ? string.Empty : " (phase unknown)")}"));
        }

        if (!Returning)
        {
            return null;
        }

        _note = $"the timed return {Returns}: " + DueNote(first, now);
        return cell;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Live (cache/m6/14/live/ladder31, 2026-11-15 19:55 to 22:10 UTC, the Tusker Guard kill task on the Tusker Barracks): the fight wanted the Guard Tusk (22425) three times and never held it; the 333 Guard corpses of those two hours
    /// all lay outside the five cells of its carrier's slots (22593 in 0x5A480101, 0x0108, 0x011D, 0x0132 and 0x0139, the profile's respawn slots, the far end from the arrival), because the nearest target or slot always came first
    /// and the 49 others of the same name (1629) stand between.
    /// </remarks>
    public void Prefer(IReadOnlyCollection<uint> wcids, string why)
    {
        ArgumentNullException.ThrowIfNull(wcids);
        if (!_prefer.SetEquals(wcids))
        {
            EndCarrierErrand(); // m6-carrier-walk: another want (or none) is another errand
            _carrierRestUntil = double.NaN;
        }

        _prefer.Clear();
        _prefer.UnionWith(wcids);
        _preferWhy = why ?? string.Empty;
    }

    /// <summary>The walks to the wanted trophy's carrier in the errand under way (<c>m6-carrier-walk</c>), 0 when none is.</summary>
    public int CarrierWalks => _carrierWalks;

    /// <summary>The carrier errands dropped by name because their walks stopped getting nearer (<c>m6-carrier-walk</c>).</summary>
    public int CarrierDrops { get; private set; }

    /// <summary>
    /// <c>m6-carrier-walk</c> (run 11, 2026-11-21 14:48:17 to 18:24:33 UTC, the Tusker Barracks: 105 walks to the Guard Tusk carrier's slot 0x5A48011D, 619 s, none arrived). The carrier comes before every other offer, the timed
    /// return included: the audit's rule is "before anything else while the tusk is not held" (cache/m6/sprint/leveling-audit.md 5.1), and the code had put the timed return first, so 27 of the run's 36 runs of carrier walks ended in a
    /// timed return to the arrival's storey (z 0), from as near as 62 m, and the next run began again from z 0 (221 m). A fight on the way cuts a walk (66 by a target in reach, 3 by self-defence); the next walk goes on from where she
    /// stands, numbered in the note, while it begins nearer than the nearest one before. <see cref="CarrierStallWalks"/> walks in a row that begin no nearer drop the errand by name: the carriers wait <see cref="FailedCellRestSeconds"/>
    /// and the tour goes by its own order. A timed return under way gives way, named. Null when no carrier is offered (none known, or resting).
    /// </summary>
    private uint? CarrierWalk(uint from, double now)
    {
        if (now < _carrierRestUntil)
        {
            return null;
        }

        if (Carrier(from, now) is not { } cell)
        {
            EndCarrierErrand();
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var metres = _metres(from, cell);
        (_carrierBestBefore, _carrierStallsBefore) = (_carrierBest, _carrierStalls);
        if (metres < _carrierBest - 1)
        {
            (_carrierBest, _carrierStalls) = (metres, 0);
        }
        else if (++_carrierStalls >= CarrierStallWalks)
        {
            CarrierDrops++;
            _carrierRestUntil = now + FailedCellRestSeconds;
            _log.Warn(LogCategory, string.Create(c, $"tour: the walk to the wanted trophy's carrier is dropped: {_carrierStalls} walks in a row began no nearer than {_carrierBest:0} m (this one {metres:0} m, to 0x{cell:X8}; {_carrierWalks} walks in this errand); the carriers wait {FailedCellRestSeconds:0} s and the tour goes by its own order (m6-carrier-walk)"));
            EndCarrierErrand();
            return null;
        }

        _carrierWalks++;
        _carrierCounted = true;
        if (Returning)
        {
            Returning = false;
            _log.Info(LogCategory, $"tour: the timed return {Returns} gives way to the wanted trophy's carrier (m6-carrier-walk: the carrier before anything else while the item is not held)");
        }

        _note += string.Create(c, $"; carrier walk {_carrierWalks} of this errand, the nearest begun from {_carrierBest:0} m{(_carrierStalls > 0 ? $", {_carrierStalls} in a row no nearer" : string.Empty)} (m6-carrier-walk)");
        return cell;
    }

    private void EndCarrierErrand() => (_carrierBest, _carrierWalks, _carrierStalls) = (double.PositiveInfinity, 0, 0);

    /// <summary>
    /// M6 audit: the wanted trophy's carrier (<see cref="Prefer"/>): the nearest living one the object table holds on an offerable cell, else the nearest standing hunted slot of one whose cell is offerable; null when none (the
    /// tour goes on by its own order). A slot kept out (<see cref="KeepOut"/>) is not hunted, so it is never offered here either.
    /// </summary>
    private uint? Carrier(uint from, double now)
    {
        var c = CultureInfo.InvariantCulture;
        if (_objects is not null)
        {
            WorldObject? best = null;
            var bestCell = 0u;
            var bestMetres = double.PositiveInfinity;
            foreach (var o in _objects.All)
            {
                if (_live.At(o) is not { } at || !_prefer.Contains(o.Weenie.WeenieClassId) || !Hunted(o.Weenie.WeenieClassId, at.CellId) || _keepOut.Contains(at.CellId) || o.Health is <= 0f
                    || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord } || (_avoidedAt.TryGetValue(o.Guid, out var avoided) && now - avoided < FailedCellRestSeconds) || !Offerable(at.CellId, from, now))
                {
                    continue;
                }

                var metres = _metres(from, at.CellId);
                if (double.IsFinite(metres) && metres < bestMetres)
                {
                    (best, bestCell, bestMetres) = (o, at.CellId, metres);
                }
            }

            if (best is not null)
            {
                _purposeGuid = best.Guid;
                return Offer(bestCell, TourPurpose.Seen, string.Create(c, $"the wanted trophy's carrier: a living {best.Name} ({best.Weenie.WeenieClassId}) 0x{best.Guid:X8} in 0x{bestCell:X8}, {bestMetres:0} m on the room graph ({_preferWhy}; m6-audit-tusk-carriers)"));
            }
        }

        uint? slotCell = null;
        var slotWcid = 0u;
        var slotMetres = double.PositiveInfinity;
        for (var i = 0; i < Schedule.Count; i++)
        {
            var slot = Schedule.Slot(i);
            if (!Schedule.IsHunted(i) || !Schedule.IsStanding(i) || !_prefer.Contains(slot.Wcid) || !Offerable(slot.Cell, from, now))
            {
                continue;
            }

            var metres = _metres(from, slot.Cell);
            if (double.IsFinite(metres) && metres < slotMetres)
            {
                (slotCell, slotWcid, slotMetres) = (slot.Cell, slot.Wcid, metres);
            }
        }

        return slotCell is { } cell
            ? Offer(cell, TourPurpose.Presumed, string.Create(c, $"the wanted trophy's carrier: a standing slot of {slotWcid} in 0x{cell:X8}, {slotMetres:0} m on the room graph ({_preferWhy}; m6-audit-tusk-carriers)"))
            : null;
    }

    /// <summary>F5: the nearest living target the object table holds (<see cref="Look"/>'s table, each where it stands now: <see cref="Look"/>'s live positions), on a walkable cell of the ground that is offerable, off storey <paramref name="notOn"/> when it is not -1; null for none.</summary>
    private uint? SeenTarget(uint from, double now, int notOn, uint? returnCell = null, double budgetMetres = double.PositiveInfinity)
    {
        if (_objects is null)
        {
            return null;
        }

        WorldObject? best = null;
        var bestCell = 0u;
        var bestMetres = double.PositiveInfinity;
        foreach (var o in _objects.All)
        {
            if (_live.At(o) is not { } at || !Hunted(o.Weenie.WeenieClassId, at.CellId) || _keepOut.Contains(at.CellId) || o.Health is <= 0f || o.Motion is { Forward: WorldObjectTable.DeadMotionLowWord }
                || (_avoidedAt.TryGetValue(o.Guid, out var avoided) && now - avoided < FailedCellRestSeconds))
            {
                continue;
            }

            var cell = at.CellId;
            if ((notOn >= 0 && _ground.StoreyOf(cell) == notOn) || !Offerable(cell, from, now, looked: _leftFar?.Contains(o.Guid) != true))
            {
                continue;
            }

            var metres = _metres(from, cell);
            if (double.IsFinite(metres) && metres < bestMetres &&
                (returnCell is not { } back || metres + _metres(cell, back) <= budgetMetres))
            {
                (best, bestCell, bestMetres) = (o, cell, metres);
            }
        }

        _purposeGuid = best?.Guid ?? 0;
        return best is null ? null : Offer(bestCell, TourPurpose.Seen, string.Create(CultureInfo.InvariantCulture, $"a living {best.Name} 0x{best.Guid:X8} in 0x{bestCell:X8}, {bestMetres:0} m on the room graph"));
    }

    /// <summary>
    /// The nearest cell of a dead slot due within the walk to it plus the margin on <paramref name="storey"/> (-1: any storey), or null. The cell the player stands in counts (2-R3): a slot due there within the margin is a hold.
    /// </summary>
    private uint? DueSoon(uint from, int storey, double now)
    {
        uint? best = null;
        var bestMetres = double.PositiveInfinity;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (!Schedule.IsHunted(i) || Schedule.IsStanding(i) || (storey >= 0 && Schedule.StoreyOf(i) != storey))
            {
                continue;
            }

            var cell = Schedule.Slot(i).Cell;
            var metres = _metres(from, cell);
            if (Offerable(cell, from, now, allowHere: true, looked: false) && Schedule.DueAt(i) - now <= (metres / RunMetresPerSecond) + ReturnMarginSeconds && metres < bestMetres)
            {
                (best, bestMetres) = (cell, metres);
            }
        }

        return best;
    }

    /// <summary>The dead hunted slot of <paramref name="cell"/> due first, or -1.</summary>
    private int SlotDueIn(uint cell)
    {
        var best = -1;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.IsHunted(i) && !Schedule.IsStanding(i) && Schedule.Slot(i).Cell == cell && (best < 0 || Schedule.DueAt(i) < Schedule.DueAt(best)))
            {
                best = i;
            }
        }

        return best;
    }

    private string DueNote(int slot, double now)
    {
        if (slot < 0)
        {
            return "no slot is due";
        }

        var s = Schedule.Slot(slot);
        var due = Schedule.DueAt(slot);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"slot {slot} (wcid {s.Wcid} in 0x{s.Cell:X8}) is due at {due:0} s, in {due - now:0} s{(Schedule.IsSeenEmpty(slot) ? " (at the latest: seen empty)" : string.Empty)}");
    }

    private string PresumedNote(uint cell)
    {
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.IsHunted(i) && Schedule.IsStanding(i) && Schedule.Slot(i).Cell == cell)
            {
                return $"slot {i} (wcid {Schedule.Slot(i).Wcid} in 0x{cell:X8}) stands by the schedule and is not yet seen";
            }
        }

        return $"a slot in 0x{cell:X8} stands by the schedule";
    }

    private string LoopNote(double now)
    {
        var first = Schedule.EarliestDueOn(-1);
        return "after a walk loop, until a kill or a create" + (first >= 0 ? "; " + DueNote(first, now) : string.Empty);
    }

    private string StoreyName(int storey) => storey >= 0 ? _ground.Storeys[storey].Name : "no storey";

    /// <summary>The last offers form a repeating cycle of period 2 to <see cref="MaxLoopPeriod"/> (each period twice in a row); the cycle's text, or null.</summary>
    private static string? LoopIn(List<uint> history)
    {
        for (var p = 2; p <= MaxLoopPeriod; p++)
        {
            if (history.Count < 2 * p)
            {
                break;
            }

            var repeats = true;
            for (var k = 0; k < p && repeats; k++)
            {
                repeats = history[history.Count - 1 - k] == history[history.Count - 1 - p - k];
            }

            if (repeats)
            {
                return string.Join(", ", history.Skip(history.Count - (2 * p)).Select(c => $"0x{c:X8}"));
            }
        }

        return null;
    }

    private uint? NearestStanding(uint from, int storey, double now)
    {
        uint? best = null;
        var bestMetres = double.PositiveInfinity;
        for (var i = 0; i < Schedule.Count; i++)
        {
            if (!Schedule.IsHunted(i) || !Schedule.IsStanding(i) || Schedule.StoreyOf(i) != storey)
            {
                continue;
            }

            var cell = Schedule.Slot(i).Cell;
            if (!Offerable(cell, from, now))
            {
                continue;
            }

            var metres = _metres(from, cell);
            if (metres < bestMetres)
            {
                (best, bestMetres) = (cell, metres);
            }
        }

        return best;
    }

    /// <summary>The next storey in the order (down, then back up) after <paramref name="here"/> from direction <paramref name="dir"/> that has a standing hunted slot the tour could offer, or -1; <paramref name="turned"/> is the direction after it.</summary>
    private int NextStorey(int here, int dir, uint from, double now, out int turned)
    {
        var n = _ground.Storeys.Count;
        var at = here;
        for (var steps = 0; steps < 2 * n; steps++)
        {
            var next = at + dir;
            if (next < 0 || next >= n)
            {
                dir = -dir;
                continue;
            }

            at = next;
            if (at != here && _hasHunted[at] && NearestStanding(from, at, now) is not null)
            {
                turned = dir;
                return at;
            }
        }

        turned = dir;
        return -1;
    }

    /// <summary>
    /// True when <paramref name="cell"/> may be offered: not the player's cell (unless <paramref name="allowHere"/>), not offered already in this leg's asking, not resting after a failed leg, and (with <paramref name="looked"/>) not looked at
    /// (F5: a cell a leg arrived at is offered again only once one of its slots is due or a create is seen in it).
    /// </summary>
    private bool Offerable(uint cell, uint from, double now, bool allowHere = false, bool looked = true) =>
        (allowHere || cell != from) && !_roundOffered.Contains(cell) && !_worthAside.Contains(cell) &&!(_failedAt.TryGetValue(cell, out var failed) && now - failed < FailedCellRestSeconds) && !(looked && LookedAt(cell, now));

    private bool LookedAt(uint cell, double now)
    {
        if (!_lookedAt.ContainsKey(cell))
        {
            return false;
        }

        for (var i = 0; i < Schedule.Count; i++)
        {
            if (Schedule.Slot(i).Cell == cell && !Schedule.IsStanding(i) && Schedule.DueAt(i) <= now)
            {
                _lookedAt.Remove(cell); // one of its slots is due: look again
                return false;
            }
        }

        return true;
    }
}
