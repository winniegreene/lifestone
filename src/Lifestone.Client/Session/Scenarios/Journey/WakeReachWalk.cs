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
}

/// <summary>What the last <see cref="WakeReachWalk.Stops"/> asked of the walk.</summary>
internal enum WakeStop
{
    /// <summary>Nothing: the walk goes on.</summary>
    None,

    /// <summary>She is at a group's spot and pulls it: the host's fight-back opens on <see cref="WakeReachWalk.PullTarget"/>.</summary>
    Pull,

    /// <summary>A group she does not take at once: the walk is planned again, no fight (<see cref="WakeReachWalk.TakeReroute"/>).</summary>
    Reroute,
}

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

    /// <summary>The reroutes one leg makes at most (Lifestone's own: a group the walker cannot go round once or twice is not gone round by a third plan).</summary>
    internal const int MaxReroutes = 2;

    private readonly List<WakePoint> _route = [];
    private readonly List<WakeCreature> _creatures = [];
    private readonly HashSet<uint> _bypassSaid = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (PullAnswer Answer, double At)> _judged = new(StringComparer.Ordinal);
    private readonly HashSet<string> _rerouted = new(StringComparer.Ordinal);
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
    private string? _rerouteStop;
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
        (_plan, _planAt, _routeVersion, _rerouteStop, _pull, _lastHer, Stop) = (null, double.NegativeInfinity, -1, null, null, null, WakeStop.None);
        _bypassSaid.Clear();
        _said.Clear();
        _judged.Clear();
        _rerouted.Clear();
        _pulled.Clear();
        _pulledMembers.Clear();
        _asleep.Clear();
        _wokeAt.Clear();
        _lines.Clear();
        _line = null;
        _tally = new Tally { Clearance = float.PositiveInfinity, Name = string.Empty };
        S.State.Objects.WalkAwareness.ClearHarder();
    }

    /// <summary>The end of the walk (also when it fails): its line when it met any creature, and no creature avoided harder after it.</summary>
    public void End()
    {
        if (_leg is not { } what)
        {
            return;
        }

        _leg = null;
        S.State.Objects.WalkAwareness.ClearHarder();
        var t = _tally;
        if (t.Bypassed == 0 && t.Groups == 0 && t.WokeInside + t.WokeCalled + t.WokePulled + t.WokeOutside == 0)
        {
            return;
        }

        var c = CultureInfo.InvariantCulture;
        host.Log(string.Create(c, $"aggro: {what}: bypassed {t.Bypassed} creature(s){(t.Bypassed > 0 ? string.Create(c, $" (the closest pass '{t.Name}' {t.Clearance:0.0} m clear of its disc)") : string.Empty)}; met {t.Groups} group(s) it could not keep out of: {t.Pulls} pulled on purpose ({t.Splits} of them a piece of a larger group; {t.Kills} kill(s)), {t.Reroutes} rerouted, {t.RanPast} left to the run past; woke: {t.WokeInside} inside their disc, {t.WokeCalled} called by a kin, {t.WokePulled} of her pulls, {t.WokeOutside} outside the plan; mode={ModeWord()} bypassed={t.Bypassed} groups={t.Groups} pulls={t.Pulls} splits={t.Splits} pull_kills={t.Kills} reroutes={t.Reroutes} ran_past={t.RanPast} woke_inside={t.WokeInside} woke_called={t.WokeCalled} woke_pulled={t.WokePulled} woke_outside={t.WokeOutside} (M6 aggro reach)"));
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
                return PullAtSpot(plan, group, her, of: null);
            case PullCall.TooMany:
                return TooMany(plan, group, answer, her);
            default:
                if (Once("ran-past:" + key, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is not pulled ({CallWord(answer.Call)}: {answer.Why}): the run past stands for it, as before (M6 aggro reach)"))
                {
                    _tally.RanPast++;
                }

                return null;
        }
    }

    /// <summary>True when <paramref name="stopped"/> is the reroute's stop (consumed): the host plans the walk again with no fight.</summary>
    /// <param name="stopped">The walk's stop words.</param>
    public bool TakeReroute(string stopped)
    {
        if (_rerouteStop is not { } words || !string.Equals(words, stopped, StringComparison.Ordinal))
        {
            return false;
        }

        _rerouteStop = null;
        return true;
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
            return (skip is null || !skip(pull.Waker)) && At(pull.Waker, her, out guid, out name, out metres);
        }

        var best = double.PositiveInfinity;
        foreach (var m in pull.Group.Members)
        {
            if ((skip is not null && skip(m.Guid)) || !state.Objects.TryGet(m.Guid, out var o) || !HostileReach.LivingCreature(state, o) || !Chasing(o, self) || !At(m.Guid, her, out var g, out var n, out var d) || d >= best)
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
        return string.Create(c, $"aggro: pull: she stops at the spot {spot.Why} and opens the fight on '{group.Waker.Name}' 0x{group.Waker.Guid:X8} {metres:0.0} m off with her bolt ({_reachWhy}); the group of {group.Count} ({friends}{piece}) is taken on her terms: {again.Why}; {plan.Groups.Count - 1} more group(s) ahead (M6 aggro reach, D145)");
    }

    /// <summary>A group she does not take at once: another way first; when there is none, a piece of it; else the run past, said once.</summary>
    private string? TooMany(WakeReachPlan plan, WakeGroup group, PullAnswer answer, Vector2 her)
    {
        var c = CultureInfo.InvariantCulture;
        var key = group.Key;
        if (Mode != TravelAggroMode.Pull)
        {
            Once("report-reroute:" + key, $"aggro: report: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is more than she takes at once ({answer.Why}): she would walk round it, else take it in pieces; --travel-aggro=report decides nothing (M6 aggro reach)");
            return null;
        }

        if (!_rerouted.Contains(key) && _tally.Reroutes < MaxReroutes)
        {
            _rerouted.Add(key);
            _tally.Reroutes++;
            S.State.Objects.WalkAwareness.AvoidHarder(group.Members.Select(m => m.Guid));
            Stop = WakeStop.Reroute;
            _rerouteStop = string.Create(c, $"aggro: reroute: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count}) is more than she takes at once ({answer.Why}): its discs cost the walker {WalkAwareness.AvoidWeight:0} times more and the walk is planned again for another way (reroute {_tally.Reroutes} of at most {MaxReroutes}; M6 aggro reach, D145)");
            return _rerouteStop;
        }

        if (Split(group, her) is { } piece)
        {
            Once("split:" + piece.Key, string.Create(c, $"aggro: split: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} ({group.Count}) is more than she takes at once ({answer.Fits} of {group.Count}) and the walker's route still meets it: she opens on '{piece.Waker.Name}' 0x{piece.Waker.Guid:X8} instead, whose own call wakes {piece.Count} of them ({string.Join(", ", piece.Members.Select(m => string.Create(c, $"'{m.Name}' 0x{m.Guid:X8}")))}), a piece the race reads won; the rest is judged again when it is dead (M6 aggro reach, D145)"));
            return PullAtSpot(plan, piece, her, of: group);
        }

        if (Once("no-route:" + key, string.Create(c, $"aggro: the group of '{group.Waker.Name}' 0x{group.Waker.Guid:X8} is more than she takes at once ({answer.Fits} of {group.Count}), the walker's route still meets it after {_tally.Reroutes} reroute(s) with it avoided {WalkAwareness.AvoidWeight:0} times harder, and no member's own call wakes a piece she takes from a spot in reach: the run past stands for it, as before (an idle group never moves, ACE's Monster_Tick, so waiting does not open the way; M6 aggro reach)")))
        {
            _tally.RanPast++;
        }

        return null;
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
    /// <paramref name="again"/>: read again now (the check before the act at the spot).
    /// </summary>
    private PullAnswer Judge(WakeGroup group, Vector2 her, bool again, WakeGroup? of)
    {
        var key = group.Key;
        var now = S.Clock.Now;
        if (!again && _judged.TryGetValue(key, out var held) && (held.Answer.Call is PullCall.Pull or PullCall.TooMany || now - held.At < ReadSeconds))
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
            var asleep = m.Guid == group.Waker.Guid ? (of is null ? "asleep: the route enters its disc" : "asleep: she opens on it") : "asleep: it wakes with the call";
            reads.Add(read?.Invoke(S, now, m.Guid, metres, false, asleep) ?? new ComingCreature(m.Guid, m.Name, metres, false, null, 0, null, null, asleep + "; the vitals guard does not read it here"));
        }

        var answer = PullOnPurpose.Decide(live, reads);
        var known = _judged.TryGetValue(key, out var before);
        var changed = !known || before.Answer.Call != answer.Call || before.Answer.Fits != answer.Fits;
        _judged[key] = (answer, now);
        if (!changed)
        {
            return answer;
        }

        if (!known && of is null)
        {
            _tally.Groups++;
        }

        var calls = group.Friends.Count == 0
            ? "it calls no friend (none of its kind or friend kind hears it)"
            : string.Join("; ", group.Friends.Select(f => string.Create(c, $"'{f.Creature.Name}' 0x{f.Creature.Guid:X8} (class {f.Creature.Wcid}) {f.CallMetres:0.0} m from it, its hearing {f.Creature.HearingMetres:0.#} m")));
        var each = string.Join("; ", reads.Select(r => string.Create(c, $"'{r.Name}' 0x{r.Guid:X8}: {r.Why}")));
        var w = group.Waker;
        var what = of is null
            ? string.Create(c, $"group{(again ? " (read again at its spot)" : string.Empty)}: '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid}) wakes when the route comes within {group.DiscMetres:0.0} m of it (its sight {w.SightMetres:0.#} m + its body {w.BodyRadius:0.00} m + hers {NavCreatures.PlayerRadiusMetres:0.00} m), {group.EntryArcMetres:0.0} m along")
            : string.Create(c, $"piece{(again ? " (read again at its spot)" : string.Empty)} of the group of '{of.Waker.Name}' 0x{of.Waker.Guid:X8}: opened on '{w.Name}' 0x{w.Guid:X8} (class {w.Wcid})");
        host.Log(string.Create(c, $"aggro: {what}; {calls}; {group.Count} at once: {CallWord(answer.Call)} ({answer.Fits} of {answer.Count}: {answer.Why}); the spot: {group.Spot?.Why ?? "none clear"}; each: {each} (M6 aggro reach)"));
        return answer;
    }

    private static string CallWord(PullCall call) => call switch
    {
        PullCall.Pull => "pull",
        PullCall.TooMany => "too-many",
        PullCall.Losing => "losing",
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
    /// decides there. Null when the session has no physics world to sweep, or she is not outdoors.
    /// </summary>
    private Func<WakePoint, WakeCreature, bool>? LineRead()
    {
        if (S.Actions.Shots is not { } shots || shots.ReachWorld(S) is not { } world || host.WhereSheStands() is not { } here || !LandDefs.IsOutdoorCell(here.CellId))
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
    /// Every hostile creature the client holds (as the creature feed counts one: <see cref="HostileCreatureFeed.IsHostile"/>) into <see cref="_creatures"/>, each where the client draws it, with the bestiary's read of its kind
    /// (<see cref="Bestiary.Alerting"/>) and its body's radius (its Setup's radius times its scale, the feed's lookup; <see cref="NavCreatures.UnknownCreatureRadiusMetres"/> when not read). On her: chasing her, or on her by the host's reads.
    /// </summary>
    private void Gather()
    {
        _creatures.Clear();
        var state = S.State;
        var self = state.Self.Guid;
        var radius = _setupRadius ??= Context.Dats is { } dats ? HostileCreatureFeed.SetupRadii(dats) : static _ => null;
        foreach (var o in state.Objects.All)
        {
            if (!HostileCreatureFeed.IsHostile(o, self) || S.Live.At(o) is not { } body)
            {
                continue;
            }

            var g = body.ToGlobal();
            var wcid = o.Weenie.WeenieClassId;
            var facts = Bestiary.Alerting(wcid);
            var physics = o.Created.Physics;
            var setup = physics.SetupId is { } id and not 0 ? id : facts.SetupId;
            var scale = physics.Scale is { } s and > 0f ? s : facts.BodyScale;
            var bodyRadius = setup != 0 && radius(setup) is { } r and > 0f ? r * scale : NavCreatures.UnknownCreatureRadiusMetres;
            var onHer = Chasing(o, self) || host.OnHer(o.Guid);
            _creatures.Add(new WakeCreature(o.Guid, wcid, o.Name ?? "creature", new Vector2((float)g.X, (float)g.Y), bodyRadius, facts.SightMetres, facts.HearingMetres, facts.Kind, facts.FriendKind, facts.ToleranceBits, onHer, LandDefs.IsOutdoorCell(body.CellId) ? float.NaN : body.Origin.Z));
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
