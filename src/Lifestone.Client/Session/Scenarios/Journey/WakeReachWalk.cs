using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What a walk that reads the wake discs lends the rule (<see cref="WakeReachWalk"/>): the travel leg's guarded walk and the quest steps' walk.</summary>
internal interface IWakeReachHost
{
    /// <summary>The session the walk plays in.</summary>
    IGameSessionView Session { get; }

    /// <summary>The journey's context (the guard's race and reads, the dats).</summary>
    JourneyContext Context { get; }

    /// <summary>Where the client draws her, or null when unread.</summary>
    CellFrame? WhereSheStands();

    /// <summary>True when <paramref name="guid"/> is on her by the host's own reads: heard attacking her.</summary>
    /// <param name="guid">The creature.</param>
    bool OnHer(uint guid);

    /// <summary>How far the bolt the host's fight-back would open on a creature of <paramref name="wcid"/> with reaches (<c>Skirmish.OpeningReach</c>), 0 when none is castable.</summary>
    /// <param name="wcid">The creature's weenie class.</param>
    /// <param name="why">The bolt and its reach in words.</param>
    float OpeningReach(uint wcid, out string why);

    /// <summary>The casts the host's fight-backs made (the pull's end line).</summary>
    int Casts { get; }

    /// <summary>The kills the host's fight-backs made (the pull's end line).</summary>
    int Kills { get; }

    /// <summary>Writes one line to the host's log.</summary>
    /// <param name="text">The line.</param>
    void Log(string text);

    /// <summary>Tells a move in a player's words for the HUD's story (<see cref="Autopilot.AutopilotPlain"/>); a host whose station tells none drops it.</summary>
    /// <param name="sentence">The sentence.</param>
    void Say(string sentence);

    /// <summary>True when the pull in <paramref name="instead"/> is not made because the walk's portal ends the chase (the portal run, docs/session.md section 196.6); the host says so. False by default.</summary>
    /// <param name="kind">The decision's key: each is said once a walk.</param>
    /// <param name="instead">The pull in words.</param>
    bool RunsIntoPortal(string kind, string instead) => false;
}

/// <summary>What the last <see cref="WakeReachWalk.Stops"/> asked of the walk.</summary>
internal enum WakeStop
{
    /// <summary>Nothing: the walk goes on.</summary>
    None,

    /// <summary>She is at a group's spot and pulls it: the host's fight-back opens on <see cref="WakeReachWalk.PullTarget"/>.</summary>
    Pull,

    /// <summary>A group she does not take at once: the walk is planned again, no fight (<see cref="WakeReachWalk.TakeStop"/>).</summary>
    Reroute,

    /// <summary>A group she does not take at once that no way goes round, under <c>--walk-losing-group=wall</c>: the host's walk leaves by its own retreat (<see cref="WakeReachWalk.TakeStop"/>).</summary>
    Leave,

    /// <summary>A creature she cannot beat (<see cref="PullCall.Deadly"/>) whose disc the route still enters after its reroute: the walk stops before the disc and fails by <see cref="WakeReachWalk.DeadlyOnRoute"/> (<see cref="WakeReachWalk.TakeStop"/>).</summary>
    Deadly,
}

/// <summary>The one group verdict for a creature chasing her (<see cref="WakeReachWalk.ChaserGroup"/>): the members its fight brings and the judgement of them all on her at once.</summary>
/// <param name="Group">The group, by the rule's composition.</param>
/// <param name="Answer">Its judgement.</param>
internal readonly record struct WakeVerdict(WakeGroup Group, PullAnswer Answer);

/// <summary>
/// The wake rule on a walk. Once a second, or at once on a new route, it plans the walker's route against the creatures the client draws
/// (<see cref="WakeReach.Plan"/>), logs the bypasses, judges the first group (<see cref="PullOnPurpose.Decide"/>), and then pulls it from its spot,
/// walks round it, takes it in pieces, or leaves it to the run past; each wake is read against the plan (<see cref="Witness"/>). Its hosts are the
/// travel leg's guarded walk and the quest steps' walk (<see cref="IWakeReachHost"/>). docs/session.md section 200.6. Not thread-safe: game thread.
/// </summary>
internal sealed class WakeReachWalk(IWakeReachHost host)
{
    /// <summary>The seconds a plan stands on the same route (Lifestone's own: the as-they-come rule's read, a second).</summary>
    internal const double ReadSeconds = 1.0;

    /// <summary>How near the spot along the route counts as at it, in metres (a waypoint's pass tolerance, <see cref="NavGoal.DefaultPassTolerance"/>).</summary>
    internal const float SpotArriveMetres = NavGoal.DefaultPassTolerance;

    /// <summary>
    /// The reroutes one leg makes at most, over all its groups. Each group is walked round once a leg, known by its members (<see cref="TooMany"/>), so this bound only stops a leg that meets group after group from planning
    /// without end; past it a group she does not take gets what one whose reroute opened no way gets. Not retail: Lifestone's own.
    /// </summary>
    internal const int MaxLegReroutes = 6;

    /// <summary>The retreat's why for a leg that leaves a group no way goes round (<see cref="TakeStop"/>, <see cref="NoWayRound"/>).</summary>
    internal const string NoWayRoundWhy = "no-way-round";

    /// <summary>The failure's name of a walk stopped before a creature she cannot beat (<see cref="WakeStop.Deadly"/>): the stop's words begin <c>aggro: deadly-on-route:</c>.</summary>
    public const string DeadlyOnRoute = "deadly-on-route";

    private readonly List<WakePoint> _route = [];
    private readonly List<WakeCreature> _creatures = [];
    private readonly HashSet<uint> _bypassSaid = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (PullAnswer Answer, double At)> _judged = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, (WakeGroup Group, bool Chased)> _groupOf = []; // each creature's whole group, the last judged on this leg that holds it (Chased: composed round a creature chasing her)
    private readonly Dictionary<uint, double> _loneAt = []; // a creature chasing her whose call brought no one, and when that was read
    private readonly Dictionary<string, (PullAnswer Answer, double At)> _shadowJudged = new(StringComparer.Ordinal); // --walk-group=report: the chased groups' judgements, kept apart so the rule's own stay as they were
    private readonly Dictionary<uint, WakeGroup> _shadowOf = [];
    private readonly HashSet<uint> _reroutedMembers = [];
    private readonly HashSet<string> _pulled = new(StringComparer.Ordinal);
    private readonly HashSet<uint> _pulledMembers = [];
    private readonly Dictionary<uint, (WakeCreature Creature, float Closest)> _asleep = [];
    private readonly Dictionary<uint, Vector2> _wokeAt = [];
    private readonly HashSet<uint> _seen = [];
    private readonly Dictionary<(uint Guid, int X, int Y, int TargetX, int TargetY), bool> _lines = []; // the lines swept on this leg, by the point and the target's place to the metre
    private Func<WakePoint, WakeCreature, bool>? _line;
    private string? _leg;
    private WakeReachPlan? _plan;
    private double _planAt = double.NegativeInfinity;
    private int _routeVersion = -1;
    private Vector2? _lastHer;
    private string _reachWhy = "not read";
    private Func<uint, float?>? _setupRadius;
    private (WakeStop Kind, string Words)? _pendingStop;
    private (WakeGroup Group, string Sentence)? _wall;
    private (WakeGroup Group, uint Waker, int Casts, int Kills, double At, string? Of)? _pull;
    private Tally _tally;

    private struct Tally
    {
        public int Bypassed;
        public float Clearance;
        public string Name;
        public int Groups;
        public int Pulls;
        public int Splits;
        public int Kills;
        public int Reroutes;
        public int Walls;
        public int Left;
        public int Deadly;
        public int RanPast;
        public int WokeInside;
        public int WokeCalled;
        public int WokePulled;
        public int WokeOutside;
    }

    private IGameSessionView S => host.Session;

    private JourneyContext Context => host.Context;

    private TravelAggroMode Mode => S.State.Objects.WalkAwareness.TravelAggro;

    /// <summary>What the last <see cref="Stops"/> asked of the walk.</summary>
    public WakeStop Stop { get; private set; }

    /// <summary>The group (or piece) pulled now, or null.</summary>
    public WakeGroup? Pulling => _pull?.Group;

    /// <summary>The start of a walk the rule reads (<paramref name="what"/>: the leg in words): nothing of the walk before carries over; no creature is avoided harder.</summary>
    /// <param name="what">The walk in words (<c>the run leg to entry-front</c>).</param>
    public void Begin(string what)
    {
        _leg = Mode == TravelAggroMode.Off ? null : what;
        (_plan, _planAt, _routeVersion, _pendingStop, _wall, _pull, _lastHer, Stop) = (null, double.NegativeInfinity, -1, null, null, null, null, WakeStop.None);
        _bypassSaid.Clear();
        _said.Clear();
        _judged.Clear();
        _groupOf.Clear();
        _loneAt.Clear();
        _shadowJudged.Clear();
        _shadowOf.Clear();
        _reroutedMembers.Clear();
        _pulled.Clear();
        _pulledMembers.Clear();
        _asleep.Clear();
        _wokeAt.Clear();
        _lines.Clear();
        _line = null;
        _tally = new Tally { Clearance = float.PositiveInfinity, Name = string.Empty };
        var board = S.State.Objects.WalkAwareness;
        board.ClearHarder();
        Context.Facts.Walls.Install(S, Context.Dats, host.Log); // the run's walls (one reader for every walk); a run with no autopilot gets them here
    }

    /// <summary>The end of the walk (also when it fails): its line when it met any creature, and no creature avoided harder after it.</summary>
    public void End()
    {
        if (_leg is not { } what)
        {
            return;
        }

        _leg = null;
        var board = S.State.Objects.WalkAwareness;
        board.ClearHarder();
        var t = _tally;
        if (t.Bypassed == 0 && t.Groups == 0 && t.WokeInside + t.WokeCalled + t.WokePulled + t.WokeOutside == 0)
        {
            return;
        }

        var c = CultureInfo.InvariantCulture;
        host.Log(string.Create(c, $"aggro: {what}: bypassed {t.Bypassed} creature(s){(t.Bypassed > 0 ? string.Create(c, $" (the closest pass '{t.Name}' {t.Clearance:0.0} m clear of its disc)") : string.Empty)}; met {t.Groups} group(s) it could not keep out of: {t.Pulls} pulled on purpose ({t.Splits} of them a piece of a larger group; {t.Kills} kill(s)), {t.Reroutes} rerouted ({t.Walls} of them round a wall), {t.Left} she left by her retreat, {t.Deadly} she stopped short of as one she cannot beat, {t.RanPast} left to the run past; woke: {t.WokeInside} inside their disc, {t.WokeCalled} called by a kin, {t.WokePulled} of her pulls, {t.WokeOutside} outside the plan; mode={ModeWord()} bypassed={t.Bypassed} groups={t.Groups} pulls={t.Pulls} splits={t.Splits} pull_kills={t.Kills} reroutes={t.Reroutes} ran_past={t.RanPast} woke_inside={t.WokeInside} woke_called={t.WokeCalled} woke_pulled={t.WokePulled} woke_outside={t.WokeOutside} walls={t.Walls} left={t.Left} deadly={t.Deadly} (M6 aggro reach)"));
    }

    private string ModeWord() => Mode switch { TravelAggroMode.Pull => "pull", TravelAggroMode.Report => "report", _ => "off" };

    /// <summary>
    /// The rule's frame (see the class): the stop's words when she is at a spot and pulls (<see cref="Stop"/> <see cref="WakeStop.Pull"/>) or when a group she does not take asks for another way (<see cref="WakeStop.Reroute"/>); null while she
    /// walks on.
    /// </summary>
    /// <param name="retreating">True on a retreat's walk back: the rule stands down.</param>
    public string? Stops(bool retreating)
    {
        Stop = WakeStop.None;
        if (_leg is null || retreating || _pull is not null || Her() is not { } her)
        {
            return null;
        }

        if (host.WhereSheStands() is { } at && !LandDefs.IsOutdoorCell(at.CellId))
        {
            // the rule is for outdoor walks only (docs/session.md section 200.6): indoors she runs to her point and answers only what attacks her
            Once("indoors:" + (at.CellId >> 16), string.Create(CultureInfo.InvariantCulture, $"aggro: she is indoors (0x{at.CellId:X8}): the wake rule stands down there; she runs on and answers only what attacks her"));
            _plan = null;
            return null;
        }

        var now = S.Clock.Now;
        var board = S.State.Objects.WalkAwareness;
        if (_plan is null || board.RouteVersion != _routeVersion || now - _planAt >= ReadSeconds)
        {
            _routeVersion = board.RouteVersion;
            _planAt = now;
            _plan = Plan(her);
            if (_plan is not null)
            {
                NotePlan(_plan);
            }
        }

        if (_plan is not { Groups.Count: > 0 } plan)
        {
            return null;
        }

        var group = plan.Groups[0];
        var key = group.Key;
        if (_pulled.Contains(key))
        {
            Once("pulled-again:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} was pulled once on this leg and some of it still sleeps on the route: the run past stands for it now, as before (M6 aggro reach)");
            return null;
        }

        var answer = Judge(group, her, again: false, of: null);
        switch (answer.Call)
        {
            case PullCall.Pull:
                if (Mode == TravelAggroMode.Pull && group.Members.Any(ResistsTravelSpells))
                {
                    return BypassResistant(group);
                }

                return PullAtSpot(plan, group, her, of: null);
            case PullCall.TooMany:
                return TooMany(plan, group, answer, her);
            case PullCall.Deadly:
                return Deadly(group, answer);
            default:
                if (Once("ran-past:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is not pulled ({CallWord(answer.Call)}: {answer.Why}): the run past stands for it, as before (M6 aggro reach)"))
                {
                    _tally.RanPast++;
                }

                return null;
        }
    }

    // Winning the health race doesn't mean the kill fits the walk's fight clock.
    // A Crystal Golem on the Desert March approach still had over half its health
    // after three minutes. Only bypass sleeping groups, never a pursuit or quest target.
    private static bool ResistsTravelSpells(WakeCreature creature) =>
        Bestiary.Find(creature.Wcid)?.Defence is { HealthDrainResist: <= 0, Resists: { Count: 7 } resists }
        && resists.All(r => r <= 0.05);

    private string? BypassResistant(WakeGroup group)
    {
        var w = group.Waker;
        if (!RerouteOpen(group, out _))
        {
            if (Once("resistant:" + group.Key, $"aggro: no further detour around '{w.Name}': no elective pull, running past"))
            {
                _tally.RanPast++;
            }

            return null;
        }

        var board = S.State.Objects.WalkAwareness;
        foreach (var member in group.Members)
        {
            _reroutedMembers.Add(member.Guid);
        }

        board.AvoidHarder(group.Members.Select(m => m.Guid));
        board.Wall(group.Members.Select(m => (m.Guid, m.Disc(NavCreatures.PlayerRadiusMetres))));
        _tally.Reroutes++;
        _tally.Walls++;
        Stop = WakeStop.Reroute;
        var words = $"aggro: reroute: '{w.Name}' 0x{w.Guid:X8} group resists all seven elements and health drain, skipping elective pull";
        host.Say(Autopilot.AutopilotPlain.GoesRoundGroup(w.Name, group.Count, group.Members.All(m => m.Name == w.Name)));
        _pendingStop = (Stop, words);
        return words;
    }

    /// <summary>Consume only the interruption issued by this walk. Door, rest and quest
    /// interruptions may arrive through the same callback and must not consume a pending reroute.</summary>
    public WakeStop TakeStop(string stopped)
    {
        if (_pendingStop is not { } pending || pending.Words != stopped)
        {
            return WakeStop.None;
        }

        _pendingStop = null;
        return pending.Kind;
    }

    /// <summary>
    /// The words of a walk that failed with no plan while a group's discs are a wall (<c>--walk-losing-group=wall</c>), logged and told once a leg: the host leaves by its own retreat. Null for any other failure, or with no wall:
    /// the walk's own failure stands.
    /// </summary>
    /// <param name="failure">The walk's failure (a runner that found no plan ends <c>travel:run:blocked: no path: ...</c>).</param>
    /// <param name="walk">The walk in words (<c>the walk to entry-front</c>).</param>
    public string? NoWayRound(string failure, string walk)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (_leg is null || _wall is not { } wall || !failure.Contains("no path", StringComparison.Ordinal))
        {
            return null;
        }

        var g = wall.Group;
        var words = string.Create(CultureInfo.InvariantCulture, $"aggro: no way round: {walk} has no plan with the discs of the group of '{g.Waker.Name}' 0x{g.Waker.Guid:X8} ({g.Count}) as a wall ({failure}): she does not run past a group she does not take at once; she leaves by the leg's retreat (--walk-losing-group=wall; M6 aggro reach)");
        if (Once("left:" + g.Key, words))
        {
            _tally.Left++;
            host.Say(wall.Sentence);
        }

        return words;
    }

    /// <summary>True when <paramref name="guid"/> is a member of the group pulled now.</summary>
    /// <param name="guid">The creature.</param>
    public bool IsPullMember(uint guid)
    {
        if (_pull is not { } pull)
        {
            return false;
        }

        foreach (var m in pull.Group.Members)
        {
            if (m.Guid == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The pull's next target for the host's fight-back when no attacker of its own reads is to be fought: its waker while it sleeps (not bound by the as-they-come reach: the fight-back's own spell reach rules), else the nearest living
    /// member chasing her; none set aside by <paramref name="skip"/>. The waker is read awake once it chases her, its health reads under full, or it is gone. False when none.
    /// </summary>
    /// <param name="skip">The host's set-aside rule, or null.</param>
    /// <param name="guid">The target.</param>
    /// <param name="name">Its name.</param>
    /// <param name="metres">Its planar distance from her.</param>
    public bool PullTarget(Func<uint, bool>? skip, out uint guid, out string name, out double metres)
    {
        (guid, name, metres) = (0u, string.Empty, double.NaN);
        if (_pull is not { } pull || Her() is not { } her)
        {
            return false;
        }

        var state = S.State;
        var self = state.Self.Guid;
        if (pull.Waker != 0 && (!state.Objects.TryGet(pull.Waker, out var w) || !HostileReach.LivingCreature(state, w) || w.Health is < 1f || Chasing(w, self)))
        {
            var how = state.Objects.TryGet(pull.Waker, out var seen) ? (HostileReach.LivingCreature(state, seen) ? (Chasing(seen, self) ? "it chases her" : "its health reads under full") : "it is dead") : "it is gone";
            host.Log($"aggro: pull: '{pull.Group.Waker.Name}' 0x{pull.Waker:X8} is awake ({how}): the ones it woke are fought as they come (M6 aggro reach)");
            _pull = pull with { Waker = 0 };
            pull = _pull.Value;
        }

        if (pull.Waker != 0)
        {
            return (skip is null || !skip(pull.Waker)) && !PullHeldByAttacker(pull.Group.Waker, her)
                && At(pull.Waker, her, out guid, out name, out metres);
        }

        var best = double.PositiveInfinity;
        foreach (var m in pull.Group.Members)
        {
            if ((skip is not null && skip(m.Guid)) || !state.Objects.TryGet(m.Guid, out var o) || !HostileReach.LivingCreature(state, o) ||
                !At(m.Guid, her, out var g, out var n, out var d) || d >= best)
            {
                continue;
            }

            // Damage can arrive before the chase motion. Keep the wounded
            // opener in reach until the next shot, even across that gap.
            if (!Chasing(o, self) && !(m.Guid == pull.Group.Waker.Guid && o.Health is > 0f and < 1f && d <= host.OpeningReach(m.Wcid, out _)))
            {
                continue;
            }

            (best, guid, name, metres) = (d, g, n, d);
        }

        return guid != 0;
    }

    /// <summary>The pull's end (the host's fight-back's end): one line with the group's dead and the ones still asleep, the casts and the seconds; the host plans the walk again.</summary>
    public void EndPull()
    {
        if (_pull is not { } pull)
        {
            return;
        }

        _pull = null;
        var state = S.State;
        var dead = 0;
        var asleep = new List<string>();
        foreach (var m in pull.Group.Members)
        {
            if (!state.Objects.TryGet(m.Guid, out var o) || !HostileReach.LivingCreature(state, o))
            {
                dead++;
            }
            else if (!Chasing(o, state.Self.Guid) && o.Health is not < 1f)
            {
                asleep.Add($"'{m.Name}' 0x{m.Guid:X8}");
            }
        }

        var kills = host.Kills - pull.Kills;
        _tally.Kills += kills;
        var of = pull.Of is { } whole ? $" (a piece of the group of {whole})" : string.Empty;
        host.Log(string.Create(CultureInfo.InvariantCulture, $"aggro: pull ended: the group of '{pull.Group.Waker.Name}' 0x{pull.Group.Waker.Guid:X8}{of}: {dead} of {pull.Group.Count} dead or gone ({kills} kill(s) of hers), {host.Casts - pull.Casts} cast(s), {S.Clock.Now - pull.At:0.0} s; {(asleep.Count == 0 ? "none of it still asleep" : "still asleep: " + string.Join(", ", asleep))}; health {VitalWord(MageTemplate.MaxHealth)}, mana {VitalWord(MageTemplate.MaxMana)} (M6 aggro reach)"));
    }

    // ------------------------------------------------------------------ a creature chasing her

    /// <summary>
    /// The one group verdict for <paramref name="chaser"/>, a creature chasing her that has not attacked her yet (the as-they-come rule asks it under <c>--walk-group</c>; docs/session.md section 196.1): the members its fight
    /// brings, by this rule's composition, and the judgement of them all on her at once (<see cref="Judge"/>). That is the whole group judged last on this leg that holds it, while each of its members lives. Else it is the group
    /// composed round it now (<see cref="WakeReach.Called"/>): it, and its kin within their own hearing of it, asleep or chasing her, none heard on her. ACE wakes those with it (<c>WakeUp</c> calls <c>AlertFriendly</c>,
    /// Monster_Awareness.cs:29-40 and 441-495 @95ef426d). Null when the rule reads no walk or stands down (indoors, a pull under way), when the creature is not drawn, or when its call brings no one: the as-they-come race with it
    /// alone is then the same judgement.
    /// </summary>
    /// <param name="chaser">The creature.</param>
    /// <param name="hold">True under <c>--walk-group=on</c>: the verdict is the rule's own and stands for the leg. False under report: the rule's held verdicts are read, and a new one is judged apart and silently.</param>
    internal WakeVerdict? ChaserGroup(uint chaser, bool hold)
    {
        if (_leg is null || _pull is not null || Her() is not { } her || (host.WhereSheStands() is { } at && !LandDefs.IsOutdoorCell(at.CellId)))
        {
            return null;
        }

        if (_groupOf.TryGetValue(chaser, out var held) && AllLive(held.Group))
        {
            if (hold)
            {
                return new WakeVerdict(held.Group, Judge(held.Group, her, again: false, of: null, held.Chased));
            }

            if (_judged.TryGetValue(held.Group.Key, out var its))
            {
                return new WakeVerdict(held.Group, its.Answer);
            }
        }

        if (!hold && _shadowOf.TryGetValue(chaser, out var shadow) && AllLive(shadow))
        {
            return new WakeVerdict(shadow, Judge(shadow, her, again: false, of: null, chased: true, hold: false));
        }

        var now = S.Clock.Now;
        if (_loneAt.TryGetValue(chaser, out var lone) && now - lone < ReadSeconds)
        {
            return null;
        }

        var drawn = new List<WakeCreature>(_creatures.Count);
        Gather(drawn); // apart from the rule's own list, which its plan reads
        var creatures = new List<WakeCreature>(drawn.Count);
        var index = -1;
        foreach (var k in drawn)
        {
            index = k.Guid == chaser ? creatures.Count : index;
            creatures.Add(k with { OnHer = k.Guid != chaser && host.OnHer(k.Guid) }); // a kin chasing her woke with it and is a member; one heard on her is on the live race already
        }

        if (index < 0)
        {
            return null;
        }

        var group = WakeReach.Called(creatures, index);
        if (group.Count == 1)
        {
            _loneAt[chaser] = now;
            return null;
        }

        return new WakeVerdict(group, Judge(group, her, again: false, of: null, chased: true, hold));
    }

    /// <summary>
    /// The rule's answer when <paramref name="chaser"/>, one of <paramref name="group"/> judged too many at once (<see cref="ChaserGroup"/>), chases her and will catch her anyway (the as-they-come rule asks it under
    /// <c>--walk-group=on</c>, on a walk's frame): the answer to a group too many ahead (<see cref="TooMany"/>), its reroute and then, under <c>--walk-losing-group=wall</c>, its leave, else the run past. Never a piece: the chaser's
    /// call has woken the rest. The stop's words, which <see cref="TakeStop"/> consumes, or null.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="answer">Its judgement.</param>
    /// <param name="chaser">The member chasing her.</param>
    internal string? ChaserTooMany(WakeGroup group, PullAnswer answer, uint chaser)
    {
        Stop = WakeStop.None;
        if (_leg is null || _pull is not null || Her() is not { } her)
        {
            return null;
        }

        var who = group.Members.FirstOrDefault(m => m.Guid == chaser);
        return TooMany(plan: null, group, answer, her, who.Guid == chaser ? who : group.Waker);
    }

    /// <summary>What <see cref="ChaserTooMany"/> would do for <paramref name="group"/> now, in words, doing nothing (<c>--walk-group=report</c>): its reads in its order.</summary>
    /// <param name="group">The group.</param>
    internal string ChaserTooManyWould(WakeGroup group) =>
        _leg is null ? "nothing: the wake rule reads no walk"
        : Mode != TravelAggroMode.Pull ? "say so and decide nothing (--travel-aggro=report)"
        : RerouteOpen(group, out _) ? string.Create(CultureInfo.InvariantCulture, $"walk round the rest (reroute {_tally.Reroutes + 1} of at most {MaxLegReroutes} on this leg)")
        : S.State.Objects.WalkAwareness.LosingGroup == LosingGroupMode.Wall ? "leave it by the leg's retreat (--walk-losing-group=wall)"
        : "let the run past stand for it (its reroute is spent)";

    /// <summary>True when every member of <paramref name="group"/> is drawn and alive.</summary>
    private bool AllLive(WakeGroup group)
    {
        var state = S.State;
        foreach (var m in group.Members)
        {
            if (!state.Objects.TryGet(m.Guid, out var o) || !HostileReach.LivingCreature(state, o))
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------ the act

    /// <summary>The walk to the spot of <paramref name="group"/> (a group, or a piece <paramref name="of"/> one), and at it the check before and the act (see the class).</summary>
    private string? PullAtSpot(WakeReachPlan plan, WakeGroup group, Vector2 her, WakeGroup? of)
    {
        var c = CultureInfo.InvariantCulture;
        var key = group.Key;
        if (group.Spot is not { } spot)
        {
            if (Once("no-spot:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8}: no point of the route before its disc stands outside every disc still asleep: no pull; the run past stands for it, as before (M6 aggro reach)"))
            {
                _tally.RanPast++;
            }

            return null;
        }

        if (spot.LineBlocked)
        {
            if (Once("no-line:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8}: no pull, the spot: {spot.Why}; the walk goes on and the run past stands for it, as before (M6 aggro reach)"))
            {
                _tally.RanPast++;
            }

            return null;
        }

        var ahead = spot.ArcMetres - ArcAlong(her);
        if (ahead > SpotArriveMetres)
        {
            return null; // she walks on to the spot
        }

        if (Mode == TravelAggroMode.Pull && PullHeldByAttacker(group.Waker, her))
        {
            return null;
        }

        if (spot.Clear && _line is { } line && !line(new WakePoint(her), group.Waker))
        {
            // the check before the act: she stops up to SpotArriveMetres short of the spot, and the line is read again from where she stands
            Once("no-line-here:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8}: at its spot her bolt has no clear line to it from where she stands: no stop; the walk goes on and the spots ahead are read again (M6 aggro reach)");
            return null;
        }

        var again = Judge(group, her, again: true, of);
        if (!again.Pulls)
        {
            return null; // the judgement changed at the spot: the next frame acts on it (logged by the judgement)
        }

        if (Mode != TravelAggroMode.Pull)
        {
            Once("report-pull:" + key, string.Create(c, $"aggro: report: she would stop here and pull the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count} at once; {again.Why}); --travel-aggro=report decides nothing (M6 aggro reach)"));
            return null;
        }

        if (host.RunsIntoPortal("pull:" + key, string.Create(c, $"a pull of the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count} at once) at its spot {spot.Why}")))
        {
            return null; // the walk's portal ends the chase: no fight is opened on the way to it
        }

        var whole = of is null ? null : string.Create(c, $"'{of.Waker.Name}' 0x{of.Waker.Guid:X8} ({of.Count})");
        _pull = (group, group.Waker.Guid, host.Casts, host.Kills, S.Clock.Now, whole);
        _pulled.Add(key);
        foreach (var m in group.Members)
        {
            _pulledMembers.Add(m.Guid);
        }

        _tally.Pulls++;
        _tally.Splits += of is null ? 0 : 1;
        Stop = WakeStop.Pull;
        var metres = Vector2.Distance(her, group.Waker.Centre);
        var friends = group.Friends.Count == 0 ? "no friend wakes with it" : string.Join(", ", group.Friends.Select(f => string.Create(c, $"'{f.Creature.Name}' 0x{f.Creature.Guid:X8}")));
        var piece = whole is null ? string.Empty : $", a piece of the group of {whole}";
        return string.Create(c, $"aggro: pull: she stops at the spot {spot.Why} and opens the fight on '{group.Waker.Name}' 0x{group.Waker.Guid:X8} {metres:0.0} m off with {(S.State.Policy.Role.Attack == RoleAttack.Swing ? "his swings" : "her bolt")} ({_reachWhy}); the group of {group.Count} ({friends}{piece}) is taken on her terms: {again.Why}; {plan.Groups.Count - 1} more group(s) ahead (M6 aggro reach, D145)");
    }

    /// <summary>
    /// A group she does not take at once: another way first, once a group (by its members: a group that grew or lost one since is the same group) and at most <see cref="MaxLegReroutes"/> a leg; when there is none, a piece of it;
    /// else, under <c>--walk-losing-group=wall</c>, the leave; else the run past, said once. With <paramref name="chaser"/>, a member of it chasing her (<see cref="ChaserTooMany"/>; no <paramref name="plan"/>), no piece is sought.
    /// </summary>
    private string? TooMany(WakeReachPlan? plan, WakeGroup group, PullAnswer answer, Vector2 her, WakeCreature? chaser = null)
    {
        var c = CultureInfo.InvariantCulture;
        var key = group.Key;
        var chased = chaser is { } k ? string.Create(c, $"; '{k.Name}' 0x{k.Guid:X8} of it chases her and will catch her anyway, so she does not stand for it as it comes (--walk-group=on)") : string.Empty;
        if (Mode != TravelAggroMode.Pull)
        {
            Once((chaser is null ? "report-reroute:" : "report-chased:") + key, $"aggro: report: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is more than she takes at once ({answer.Why}){chased}: she would walk round it, else {(chaser is null ? "take it in pieces" : "leave it or run on")}; --travel-aggro=report decides nothing (M6 aggro reach)");
            return null;
        }

        var board = S.State.Objects.WalkAwareness;
        var wall = board.LosingGroup == LosingGroupMode.Wall;
        var alike = group.Members.All(m => string.Equals(m.Name, group.Waker.Name, StringComparison.Ordinal));
        string Told(Autopilot.ChasedMove move) => chaser is null
            ? move == Autopilot.ChasedMove.GoesRound ? Autopilot.AutopilotPlain.GoesRoundGroup(group.Waker.Name, group.Count, alike) : Autopilot.AutopilotPlain.NoWayRoundGroup(group.Waker.Name, group.Count, alike)
            : Autopilot.AutopilotPlain.ChasedByGroup(group.Waker.Name, group.Count, alike, move);
        if (RerouteOpen(group, out var rerouted))
        {
            foreach (var m in group.Members)
            {
                _reroutedMembers.Add(m.Guid);
            }

            _tally.Reroutes++;
            board.AvoidHarder(group.Members.Select(m => m.Guid));
            var how = string.Create(c, $"its discs cost the walker {WalkAwareness.AvoidWeight:0} times more");
            if (wall)
            {
                var herRadius = NavCreatures.PlayerRadiusMetres;
                board.Wall(group.Members.Select(m => (m.Guid, m.Disc(herRadius))));
                _wall = (group, Told(Autopilot.ChasedMove.TurnsBack));
                _tally.Walls++;
                how = string.Create(c, $"its discs, each {WalkAwareness.WallMarginMetres:0.0} m wider, are a wall to the walker's planner (--walk-losing-group=wall): it goes round them, or with no plan she leaves");
            }

            Stop = WakeStop.Reroute;
            var words = string.Create(c, $"aggro: reroute: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count}) is more than she takes at once ({answer.Why}){chased}: {how}, and the walk is planned again for another way (reroute {_tally.Reroutes} of at most {MaxLegReroutes} on this leg, one a group; M6 aggro reach, D145)");
            host.Say(Told(Autopilot.ChasedMove.GoesRound));
            _pendingStop = (Stop, words);
            return words;
        }

        if (chaser is null && plan is not null && Split(group, her) is { } piece)
        {
            Once("split:" + piece.Key, string.Create(c, $"aggro: split: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count}) is more than she takes at once ({answer.Fits} of {group.Count}) and the walker's route still meets it: she opens on '{piece.Waker.Name}' 0x{piece.Waker.Guid:X8} instead, whose own call wakes {piece.Count} of them ({string.Join(", ", piece.Members.Select(m => string.Create(c, $"'{m.Name}' 0x{m.Guid:X8}")))}), a piece the race reads won; the rest is judged again when it is dead (M6 aggro reach, D145)"));
            return PullAtSpot(plan, piece, her, of: group);
        }

        var after = rerouted
            ? string.Create(c, $"{(chaser is null ? "the walker's route still meets it" : "one of it still chases her")} after its reroute with it {(wall ? "a wall" : string.Create(c, $"avoided {WalkAwareness.AvoidWeight:0} times harder"))}")
            : string.Create(c, $"the leg's {MaxLegReroutes} reroutes are spent ({_tally.Reroutes} made), so it is not walked round");
        var noPiece = chaser is null
            ? "no member's own call wakes a piece she takes from a spot in reach"
            : "no piece of it wakes alone, as the call of the one chasing her has woken the rest (ACE's WakeUp calls AlertFriendly)";
        if (wall)
        {
            // the wall's rule: a group she does not take at once is never run past into; the leg leaves by its own retreat
            Stop = WakeStop.Leave;
            var words = string.Create(c, $"aggro: no way round: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is more than she takes at once ({answer.Fits} of {group.Count}){chased}, {after}, and {noPiece}: she does not run past it; she leaves by the leg's retreat (--walk-losing-group=wall; M6 aggro reach)");
            if (Once("left:" + key, words))
            {
                _tally.Left++;
                host.Say(Told(Autopilot.ChasedMove.TurnsBack));
            }

            _pendingStop = (Stop, words);
            return words;
        }

        var stands = chaser is null ? "an idle group never moves, ACE's Monster_Tick, so waiting does not open the way" : "--walk-group=on";
        if (Once((chaser is null ? "no-route:" : "no-route-chased:") + key, string.Create(c, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is more than she takes at once ({answer.Fits} of {group.Count}){chased}, {after}, and {noPiece}: the run past stands for it, as before ({stands}; M6 aggro reach)")))
        {
            _tally.RanPast++;
            if (chaser is not null)
            {
                host.Say(Told(Autopilot.ChasedMove.RunsOn));
            }
        }

        return null;
    }

    /// <summary>
    /// A group with a member she cannot beat (<see cref="PullCall.Deadly"/>): never pulled, never split. Another way while it holds a member not walked round on this leg and the leg's <see cref="MaxLegReroutes"/> are not spent, its discs
    /// walls; when the route still enters a disc of it, the walk stops before the disc by <see cref="DeadlyOnRoute"/> and the host fails the walk by it, so the step is set aside rather than walked into the same fight. docs/session.md section 200.6.
    /// </summary>
    private string? Deadly(WakeGroup group, PullAnswer answer)
    {
        var c = CultureInfo.InvariantCulture;
        var key = group.Key;
        var w = group.Waker;
        var level = Bestiary.Find(w.Wcid)?.Identity.Level;
        var levelWords = level is { } l ? string.Create(c, $"level {l}") : "level unread";
        if (Mode != TravelAggroMode.Pull)
        {
            Once("report-deadly:" + key, $"aggro: report: the group of '{w.Name}' 0x{w.Guid:X8} ({levelWords}) holds one she cannot beat ({answer.Why}): she would walk round it, else stop before its disc; --travel-aggro=report decides nothing (M6 aggro reach)");
            return null;
        }

        var alike = group.Members.All(m => string.Equals(m.Name, w.Name, StringComparison.Ordinal));
        var fresh = group.Members.Any(m => !_reroutedMembers.Contains(m.Guid));
        if (fresh && _tally.Reroutes < MaxLegReroutes)
        {
            // a group that shares a member with one walked round before is still walked round: live, the Mire Hill walk's second camp held one Cynic of the first, and the walk failed after one reroute (F-1172)
            foreach (var m in group.Members)
            {
                _reroutedMembers.Add(m.Guid);
            }

            _tally.Reroutes++;
            var board = S.State.Objects.WalkAwareness;
            board.AvoidHarder(group.Members.Select(m => m.Guid));
            var herRadius = NavCreatures.PlayerRadiusMetres;
            board.Wall(group.Members.Select(m => (m.Guid, m.Disc(herRadius))));
            Stop = WakeStop.Reroute;
            var words = string.Create(c, $"aggro: reroute: the group of '{w.Name}' 0x{w.Guid:X8} ({group.Count}, {levelWords}) holds one she cannot beat ({answer.Why}): its discs are walls to the walker's planner, as is every other one she cannot beat the server has sent, and the walk is planned again for another way (reroute {_tally.Reroutes} of at most {MaxLegReroutes} on this leg; M6 aggro reach)");
            host.Say(Autopilot.AutopilotPlain.GoesRoundGroup(w.Name, group.Count, alike));
            _pendingStop = (Stop, words);
            return words;
        }

        var after = fresh ? string.Create(c, $"the leg's {MaxLegReroutes} reroutes are spent ({_tally.Reroutes} made)") : "after its reroute";
        Stop = WakeStop.Deadly;
        var deadlyWords = string.Create(c, $"aggro: {DeadlyOnRoute}: '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid}, {levelWords}) and its group of {group.Count}: the route enters its disc of {group.DiscMetres:0.0} m {Math.Max(0, group.EntryArcMetres):0.0} m ahead {after}, and she cannot beat it: {answer.Why}; she stops before the disc and the walk fails by this name (M6 aggro reach)");
        if (Once("deadly:" + key, deadlyWords))
        {
            _tally.Deadly++;
            host.Say(Autopilot.AutopilotPlain.DeadlyOnRoute(w.Name, level));
        }

        _pendingStop = (Stop, deadlyWords);
        return deadlyWords;
    }

    /// <summary>
    /// The words of a walk that found no plan while the wake discs of creatures she cannot beat are walls on it (<see cref="WalkAwareness.Reader"/>), logged and told once a leg: she does not walk in, and the host fails the walk by
    /// <see cref="DeadlyOnRoute"/> with the walled creatures named. Null for any other failure, or with no such wall.
    /// </summary>
    /// <param name="failure">The walk's failure (a runner that found no plan ends <c>travel:run:blocked: no path: ...</c>).</param>
    /// <param name="walk">The walk in words (<c>the walk to entry-front</c>).</param>
    public string? DeadlyNoWay(string failure, string walk)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var walled = Context.Facts.Walls.WalledNow();
        if (_leg is null || walled.Count == 0 || !failure.Contains("no path", StringComparison.Ordinal))
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        const int named = 8;
        var list = string.Join(", ", walled.Take(named).Select(w => string.Create(c, $"'{w.Name}' 0x{w.Guid:X8} (class {w.Wcid})")));
        var more = walled.Count > named ? string.Create(c, $" and {walled.Count - named} more") : string.Empty;
        var words = string.Create(c, $"aggro: {DeadlyOnRoute}: {walk} has no plan that keeps out of the wake discs of the {walled.Count} creature(s) she cannot beat ({failure}): {list}{more}; she does not walk in, and the walk fails by this name (M6 aggro reach)");
        if (Once("deadly-no-way", words))
        {
            _tally.Deadly++;
            var first = walled[0];
            host.Say(Autopilot.AutopilotPlain.DeadlyOnRoute(first.Name, Bestiary.Find(first.Wcid)?.Identity.Level));
        }

        return words;
    }

    /// <summary>True when <paramref name="group"/> may be walked round: none of its members was walked round on this leg (<paramref name="rerouted"/> false), and the leg's <see cref="MaxLegReroutes"/> are not spent.</summary>
    private bool RerouteOpen(WakeGroup group, out bool rerouted)
    {
        rerouted = group.Members.Any(m => _reroutedMembers.Contains(m.Guid));
        return !rerouted && _tally.Reroutes < MaxLegReroutes;
    }

    /// <summary>
    /// The piece of <paramref name="group"/> to pull (see the class): of its openers other than the waker's, the ones her bolt wakes, with a spot clear and in reach, whose call wakes fewer than the whole and that were not pulled yet; of
    /// those the race reads won, the largest, then the one opened on from farthest; null when none.
    /// </summary>
    private WakeGroup? Split(WakeGroup group, Vector2 her)
    {
        WakeGroup? best = null;
        for (var i = 1; i < group.Openers.Count; i++)
        {
            var opener = group.Openers[i];
            if (!opener.Opens || opener.Spot is not { InReach: true, Clear: true } spot || opener.Count >= group.Count)
            {
                continue;
            }

            var piece = opener.AsGroup(group);
            if (_pulled.Contains(piece.Key) || !Judge(piece, her, again: false, of: group).Pulls)
            {
                continue;
            }

            if (best is null || piece.Count > best.Count || (piece.Count == best.Count && spot.WakerMetres > best.Spot!.Value.WakerMetres))
            {
                best = piece;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ the judgement

    /// <summary>
    /// The judgement of <paramref name="group"/> (a piece <paramref name="of"/> one, or a group), logged when it is new or changed: a pull or too many stands for the leg; a race lost or not read is read again each <see cref="ReadSeconds"/>;
    /// <paramref name="again"/>: read again now (the check before the act at the spot). A whole group is kept as each member's group (<see cref="ChaserGroup"/>); <paramref name="chased"/>: one composed round a creature chasing her,
    /// not counted among the groups the route meets; not <paramref name="hold"/>: judged apart from the rule's own and not logged (<c>--walk-group=report</c>).
    /// </summary>
    private PullAnswer Judge(WakeGroup group, Vector2 her, bool again, WakeGroup? of, bool chased = false, bool hold = true)
    {
        var key = group.Key;
        var now = S.Clock.Now;
        var judged = hold ? _judged : _shadowJudged;
        if (!again && judged.TryGetValue(key, out var held) && (held.Answer.Call is PullCall.Pull or PullCall.TooMany or PullCall.Deadly || now - held.At < ReadSeconds))
        {
            return held.Answer;
        }

        var c = CultureInfo.InvariantCulture;
        var live = (Context.Facts.WakeRace ?? Context.Facts.Race)?.Invoke(S, now)?.Input;
        var read = Context.Facts.WakeRead ?? Context.Facts.ComingRead;
        var reads = new List<ComingCreature>(group.Count);
        foreach (var m in group.Members)
        {
            var metres = Vector2.Distance(her, m.Centre);
            var asleep = chased ? (m.Guid == group.Waker.Guid ? "awake: it chases her and will catch her anyway" : "its call brings it: they woke together")
                : m.Guid == group.Waker.Guid ? (of is null ? "asleep: the route enters its disc" : "asleep: she opens on it") : "asleep: it wakes with the call";
            reads.Add(read?.Invoke(S, now, m.Guid, metres, false, asleep) ?? new ComingCreature(m.Guid, m.Name, metres, false, null, 0, null, null, asleep + "; the vitals guard does not read it here"));
        }

        var answer = PullOnPurpose.Decide(live, reads, S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var full) ? full : null);
        var known = judged.TryGetValue(key, out var before);
        var changed = !known || before.Answer.Call != answer.Call || before.Answer.Fits != answer.Fits;
        judged[key] = (answer, now);
        if (of is null)
        {
            foreach (var m in group.Members)
            {
                if (hold)
                {
                    _groupOf[m.Guid] = (group, chased);
                }
                else
                {
                    _shadowOf[m.Guid] = group;
                }
            }
        }

        if (!changed || !hold)
        {
            return answer;
        }

        if (!known && of is null && !chased)
        {
            _tally.Groups++;
        }

        var calls = Calls(group);
        var each = string.Join("; ", reads.Select(r => string.Create(c, $"'{r.Name}' 0x{r.Guid:X8}: {r.Why}")));
        var w = group.Waker;
        var what = chased ? string.Create(c, $"the group of a creature chasing her: '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid}) chases her and will catch her anyway, and its call woke its kin with it (ACE's AlertFriendly)")
            : of is null
            ? string.Create(c, $"group{(again ? " (read again at its spot)" : string.Empty)}: '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid}) wakes when the route comes within {group.DiscMetres:0.0} m of it (its sight {w.SightMetres:0.#} m + its body {w.BodyRadius:0.00} m + hers {NavCreatures.PlayerRadiusMetres:0.00} m), {group.EntryArcMetres:0.0} m along")
            : string.Create(c, $"piece{(again ? " (read again at its spot)" : string.Empty)} of the group of '{of.Waker.Name}' 0x{of.Waker.Guid:X8}: opened on '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid})");
        var spot = chased ? string.Empty : "; the spot: " + (group.Spot?.Why ?? "none clear");
        host.Log(string.Create(c, $"aggro: {what}; {calls}; {group.Count} at once: {CallWord(answer.Call)} ({answer.Fits} of {answer.Count}: {answer.Why}){spot}; each: {each} (M6 aggro reach)"));
        return answer;
    }

    /// <summary>The friends <paramref name="group"/>'s waker calls, in words: each with how far from it, against its own hearing.</summary>
    internal static string Calls(WakeGroup group) => group.Friends.Count == 0
        ? "it calls no friend (none of its kind or friend kind hears it)"
        : string.Join("; ", group.Friends.Select(f => string.Create(CultureInfo.InvariantCulture, $"'{f.Creature.Name}' 0x{f.Creature.Guid:X8} (class {f.Creature.Wcid}) {f.CallMetres:0.0} m from it, its hearing {f.Creature.HearingMetres:0.#} m")));

    private static string CallWord(PullCall call) => call switch
    {
        PullCall.Pull => "pull",
        PullCall.TooMany => "too-many",
        PullCall.Losing => "losing",
        PullCall.Deadly => "deadly",
        _ => "unread",
    };

    // ------------------------------------------------------------------ the plan and its reads

    /// <summary>The plan now (see the class), with the witness of what woke since the last read; null when the route is not read.</summary>
    private WakeReachPlan? Plan(Vector2 her)
    {
        if (!RouteAhead(her))
        {
            return null;
        }

        Gather();
        Witness(her);
        var plan = WakeReach.Plan(_route, _creatures);
        if (plan.Groups.Count == 0)
        {
            return plan;
        }

        // her reach is the bolt the fight-back would open on the first waker with (its element, its range); the spots keep inside it by the stop's tolerance and a sample: she stops up to SpotArriveMetres short of a spot, so up to that
        // much farther from its target (a stop at a spot chosen at the reach's very edge stood 1.0 m beyond it, and ACE refused the bolt: RungChangeTests' pieces rig)
        var reach = host.OpeningReach(plan.Groups[0].Waker.Wcid, out _reachWhy);
        var kept = Math.Max(0f, reach - SpotArriveMetres - NavCreatures.SampleMetres);
        _reachWhy = string.Create(CultureInfo.InvariantCulture, $"{_reachWhy}; the spots keep within {kept:0.#} m of it");
        _line = LineRead();
        return WakeReach.Plan(_route, _creatures, new WakeReachOptions { ReachMetres = kept, LineClear = _line });
    }

    /// <summary>
    /// Whether her bolt flies clear from a point of the route to a creature, swept as the fight-back's step for a line sweeps it (the session's shot check's world, <c>Skirmish.FindLineSpot</c>): the point placed on the outdoor ground,
    /// the creature where the shot check aims (the server's last report of it). Each answer is kept for the leg by the point and the creature's place to the metre. A point or a creature not read counts clear: the cast's own check
    /// decides there. Null when the session has no physics world to sweep, she is not outdoors, or her role swings: it walks up to what it opens on.
    /// </summary>
    private Func<WakePoint, WakeCreature, bool>? LineRead()
    {
        if (S.State.Policy.Role.Attack == RoleAttack.Swing || S.Actions.Shots is not { } shots || shots.ReachWorld(S) is not { } world || host.WhereSheStands() is not { } here || !LandDefs.IsOutdoorCell(here.CellId))
        {
            return null;
        }

        var g = here.ToGlobal();
        var origin = new Vector2((float)g.X, (float)g.Y);
        return (p, target) =>
        {
            if (!S.State.Objects.TryGet(target.Guid, out var o) || o.Position is not { } at)
            {
                return true;
            }

            var a = at.ToGlobal();
            var key = (target.Guid, (int)MathF.Round(p.At.X), (int)MathF.Round(p.At.Y), (int)Math.Round(a.X), (int)Math.Round(a.Y));
            if (_lines.TryGetValue(key, out var known))
            {
                return known;
            }

            var clear = shots.GroundAt(in here, p.At - origin) is not { } spot || world.Clear(in spot, in at, target.Wcid);
            _lines[key] = clear;
            return clear;
        };
    }

    /// <summary>The bypasses and the idle creatures near the route, each once a leg (see the class).</summary>
    private void NotePlan(WakeReachPlan plan)
    {
        var c = CultureInfo.InvariantCulture;
        foreach (var b in plan.Bypassed)
        {
            if (b.ClearanceMetres > b.DiscMetres || !_bypassSaid.Add(b.Creature.Guid))
            {
                continue; // farther than twice its disc: no near pass; or said on this leg
            }

            var k = b.Creature;
            _tally.Bypassed++;
            if (b.ClearanceMetres < _tally.Clearance)
            {
                (_tally.Clearance, _tally.Name) = (b.ClearanceMetres, k.Name);
            }

            host.Log(string.Create(c, $"aggro: bypass: '{k.Name}' 0x{k.Guid:X8} (class {k.Wcid}): its wake disc {b.DiscMetres:0.0} m (sight {k.SightMetres:0.#} m + its body {k.BodyRadius:0.00} m + hers {NavCreatures.PlayerRadiusMetres:0.00} m); the route passes {b.ClosestMetres:0.0} m from it {b.ClosestArcMetres:0.0} m along, {b.ClearanceMetres:0.0} m clear: it sleeps as she passes (M6 aggro reach)"));
        }

        foreach (var idle in plan.NeverWake)
        {
            var k = idle.Creature;
            if (_bypassSaid.Add(k.Guid))
            {
                host.Log(string.Create(c, $"aggro: idle: '{k.Name}' 0x{k.Guid:X8} (class {k.Wcid}): its Tolerance {k.ToleranceBits} holds a bit that keeps it idle as a player passes (ACE's PlayerCombatPet_MoveExclude: NoAttack, Appraise, Provoke, Retaliate, Monster): no disc; {(k.Answers ? "a friend's call still wakes it" : "no call wakes it either")} (M6 aggro reach)"));
            }
        }
    }

    /// <summary>
    /// The witness (see the class): each creature read asleep at the last read and awake now is logged with how the plan explains it. The nearest she can have been to it is the nearest of her reads less the metres she moved since the last
    /// one (she may have passed closer between two reads). In order: of her pull (a member of a group she pulled on this leg); inside its disc; called (a kin of it awake now, or woken at the same read, within its hearing of it); else outside
    /// the plan, a finding. A creature first seen awake is not counted.
    /// </summary>
    private void Witness(Vector2 her)
    {
        var c = CultureInfo.InvariantCulture;
        var moved = _lastHer is { } last ? Vector2.Distance(last, her) : 0f;
        _lastHer = her;
        var herRadius = NavCreatures.PlayerRadiusMetres;
        _seen.Clear();
        foreach (var k in _creatures)
        {
            _seen.Add(k.Guid);
            if (!k.OnHer)
            {
                var now = Vector2.Distance(her, k.Centre);
                _asleep[k.Guid] = _asleep.TryGetValue(k.Guid, out var was) ? (k, Math.Min(was.Closest, now)) : (k, now);
            }
        }

        foreach (var k in _creatures)
        {
            if (!k.OnHer || !_asleep.Remove(k.Guid, out var was))
            {
                continue;
            }

            var asleepAt = was.Creature.Centre;
            _wokeAt[k.Guid] = asleepAt;
            var disc = was.Creature.Disc(herRadius);
            var nearest = Math.Max(0f, Math.Min(was.Closest, Vector2.Distance(her, asleepAt)) - moved);
            string how;
            if (_pulledMembers.Contains(k.Guid))
            {
                _tally.WokePulled++;
                how = "of her pull";
            }
            else if (nearest <= disc)
            {
                _tally.WokeInside++;
                how = string.Create(c, $"inside its disc, as planned: she came within {nearest:0.0} m of it (its disc {disc:0.0} m)");
            }
            else if (CalledBy(was.Creature) is { } caller)
            {
                _tally.WokeCalled++;
                how = string.Create(c, $"called, as planned: '{caller.Name}' 0x{caller.Guid:X8}, its kin, woke within its hearing {was.Creature.HearingMetres:0.#} m; she came no nearer than {nearest:0.0} m (its disc {disc:0.0} m)");
            }
            else
            {
                _tally.WokeOutside++;
                host.Log(string.Create(c, $"aggro: woke outside the plan: '{k.Name}' 0x{k.Guid:X8} (class {k.Wcid}) is on her, and she came no nearer than {nearest:0.0} m of it while it slept (its disc {disc:0.0} m: its sight {was.Creature.SightMetres:0.#} m), no kin of it awake within its hearing and no pull of hers took it: a finding for the plan's model (she moved {moved:0.0} m since the last read; M6 aggro reach)"));
                continue;
            }

            host.Log(string.Create(c, $"aggro: woke: '{k.Name}' 0x{k.Guid:X8} (class {k.Wcid}) is on her: {how} (M6 aggro reach)"));
        }

        foreach (var guid in _asleep.Keys.Where(g => !_seen.Contains(g)).ToList())
        {
            _asleep.Remove(guid); // dead or out of her view: no wake to witness
        }
    }

    /// <summary>The kin of <paramref name="sleeper"/> awake now (on her) within its hearing of where that kin slept, or null.</summary>
    private WakeCreature? CalledBy(WakeCreature sleeper)
    {
        foreach (var k in _creatures)
        {
            if (!k.OnHer || k.Guid == sleeper.Guid || !WakeReach.Kin(k, sleeper) || !sleeper.Answers)
            {
                continue;
            }

            var from = _wokeAt.TryGetValue(k.Guid, out var slept) ? slept : k.Centre;
            if (Math.Max(0f, Vector2.Distance(from, sleeper.Centre) - k.BodyRadius - sleeper.BodyRadius) <= sleeper.HearingMetres)
            {
                return k;
            }
        }

        return null;
    }

    /// <summary>The route ahead into <see cref="_route"/>: her place, then the walker's waypoints past the segment nearest her; false when no route is published.</summary>
    private bool RouteAhead(Vector2 her)
    {
        _route.Clear();
        if (S.State.Objects.WalkAwareness.Route is not { Waypoints: { Count: > 0 } points })
        {
            return false;
        }

        var nearest = 0;
        var best = float.PositiveInfinity;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var a = points[i].Point.Global;
            var d = points[i + 1].Point.Global - a;
            var dd = Vector2.Dot(d, d);
            var t = dd <= 0f ? 0f : Math.Clamp(Vector2.Dot(her - a, d) / dd, 0f, 1f);
            var metres = Vector2.Distance(a + (t * d), her);
            if (metres < best)
            {
                (best, nearest) = (metres, i);
            }
        }

        var at = host.WhereSheStands();
        _route.Add(new WakePoint(her, at is { } here && !LandDefs.IsOutdoorCell(here.CellId) ? here.Origin.Z : float.NaN));
        for (var i = points.Count == 1 ? 0 : nearest + 1; i < points.Count; i++)
        {
            var p = points[i];
            _route.Add(new WakePoint(p.Point.Global, p.Indoor ? p.At.Origin.Z : float.NaN));
        }

        return true;
    }

    /// <summary>Her distance along <see cref="_route"/> from its start (the plan's), projected onto its nearest segment.</summary>
    private float ArcAlong(Vector2 her)
    {
        var arc = 0f;
        var best = float.PositiveInfinity;
        var at = 0f;
        for (var i = 0; i + 1 < _route.Count; i++)
        {
            var a = _route[i].At;
            var d = _route[i + 1].At - a;
            var dd = Vector2.Dot(d, d);
            var length = MathF.Sqrt(dd);
            var t = dd <= 0f ? 0f : Math.Clamp(Vector2.Dot(her - a, d) / dd, 0f, 1f);
            var metres = Vector2.Distance(a + (t * d), her);
            if (metres < best)
            {
                (best, at) = (metres, arc + (t * length));
            }

            arc += length;
        }

        return at;
    }

    /// <summary>
    /// Every hostile creature the client holds (as the creature feed counts one: <see cref="HostileCreatureFeed.IsHostile"/>) into <paramref name="into"/> (<see cref="_creatures"/> when null), each where the client draws it, with the bestiary's read of its kind
    /// (<see cref="Bestiary.Alerting"/>) and its body's radius (its Setup's radius times its scale, the feed's lookup; <see cref="NavCreatures.UnknownCreatureRadiusMetres"/> when not read). On her: chasing her, or on her by the host's reads.
    /// </summary>
    private void Gather(List<WakeCreature>? into = null)
    {
        into ??= _creatures;
        into.Clear();
        var state = S.State;
        var self = state.Self.Guid;
        var radius = _setupRadius ??= Context.Dats is { } dats ? HostileCreatureFeed.SetupRadii(dats) : static _ => null;
        foreach (var o in state.Objects.All)
        {
            if (!HostileCreatureFeed.IsHostile(o, self) || S.Live.At(o) is not { } body)
            {
                continue;
            }

            var onHer = Chasing(o, self) || host.OnHer(o.Guid);
            into.Add(HostileCreatureFeed.WakeAt(o, body, radius, onHer));
        }
    }

    // ------------------------------------------------------------------ small reads

    private Vector2? Her()
    {
        if (host.WhereSheStands() is not { } at)
        {
            return null;
        }

        var g = at.ToGlobal();
        return new Vector2((float)g.X, (float)g.Y);
    }

    /// <summary>True when <paramref name="o"/> chases her: the server's order to move to her (a MoveToObject naming her guid, ACE's <c>Monster_Navigation.StartTurn</c>).</summary>
    internal static bool Chasing(WorldObject o, uint self) => o.Motion is { MovementType: MovementType.MoveToObject, MoveTo: { TargetGuid: { } target } } && target == self;

    // The route forecast leaves out creatures already on her. Re-read the live objects before
    // committing a pull and again before its opener because a creature can wake between the two.
    private bool PullHeldByAttacker(WakeCreature waker, Vector2 her)
    {
        var state = S.State;
        var self = state.Self.Guid;
        foreach (var creature in state.Objects.All)
        {
            if (!HostileCreatureFeed.IsHostile(creature, self)
                || (!HostileReach.Names(creature.Motion, self) && !host.OnHer(creature.Guid))
                || S.Live.At(creature) is not { } body)
            {
                continue;
            }

            var pos = body.ToGlobal();
            var distance = Vector2.Distance(her, new Vector2((float)pos.X, (float)pos.Y));
            if (distance <= HostileReach.DefaultMetres)
            {
                Once($"pull-held:{waker.Guid}:{creature.Guid}", string.Create(CultureInfo.InvariantCulture,
                    $"aggro: holding the pull on '{waker.Name}' 0x{waker.Guid:X8} while '{creature.Name}' 0x{creature.Guid:X8} is on her {distance:0.0} m away"));
                return true;
            }
        }

        return false;
    }

    /// <summary>The creature <paramref name="guid"/> where the client draws it, its name and its planar distance from <paramref name="her"/>; false when it is not drawn.</summary>
    private bool At(uint guid, Vector2 her, out uint found, out string name, out double metres)
    {
        (found, name, metres) = (0u, string.Empty, double.NaN);
        if (!S.State.Objects.TryGet(guid, out var o) || S.Live.At(o) is not { } body)
        {
            return false;
        }

        var g = body.ToGlobal();
        (found, name, metres) = (guid, o.Name ?? "creature", Vector2.Distance(new Vector2((float)g.X, (float)g.Y), her));
        return true;
    }

    private string VitalWord(uint id) => S.State.Self.Qualities.TryGetVitalLevels(id, out var cur, out var max) ? string.Create(CultureInfo.InvariantCulture, $"{cur}/{max}") : "unread";

    /// <summary>Writes <paramref name="line"/> once a leg by <paramref name="key"/>; true when written now.</summary>
    private bool Once(string key, string line)
    {
        if (!_said.Add(key))
        {
            return false;
        }

        host.Log(line);
        return true;
    }
}
