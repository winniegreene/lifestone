using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>The portal a walk ends at, which she uses next (<see cref="PortalRun"/>).</summary>
/// <param name="Key">The portal's key: a walk to the same portal keeps the route read before it (the front, then the last steps; the door, then its recharge).</param>
/// <param name="Name">The portal in the log's words.</param>
/// <param name="Plain">The portal in a player's words (<see cref="Autopilot.AutopilotPlain.PortalWords"/>).</param>
/// <param name="Cell">The cell of the walk's goal.</param>
/// <param name="At">The walk's goal in its cell.</param>
internal sealed record PortalGoal(string Key, string Name, string Plain, uint Cell, Vector3 At)
{
    /// <summary>The goal's planar global position.</summary>
    public Vector2 Global
    {
        get
        {
            var g = new CellFrame(Cell, new AcFrame(At, Quaternion.Identity)).ToGlobal();
            return new Vector2((float)g.X, (float)g.Y);
        }
    }
}

/// <summary>What the portal run answers now (<see cref="PortalRun.Read"/>).</summary>
internal enum PortalRunCall
{
    /// <summary>The portal does not end the chase: the walk ends at no portal she uses next, its route left is not under the limit, or its plan did not come in time.</summary>
    Stands,

    /// <summary>The walk is not planned yet and the straight line to its goal is under the limit: a stop waits for the plan, at most <see cref="PortalRun.PlanWaitSeconds"/>.</summary>
    Waits,

    /// <summary>The walk's route left to its goal is under the limit: she runs on into the portal.</summary>
    Runs,
}

/// <summary>The portal run's answer (<see cref="PortalRun.Read"/>).</summary>
/// <param name="Call">The answer.</param>
/// <param name="Goal">The portal the walk ends at, or null.</param>
/// <param name="Metres">The metres left to the walk's goal: on its route when one is known, else by straight line; null with no portal.</param>
/// <param name="Why">The answer in the log's words.</param>
internal readonly record struct PortalRunRead(PortalRunCall Call, PortalGoal? Goal, double? Metres, string Why)
{
    /// <summary>True when the portal ends the chase, or may once the walk is planned: a new stop to fight is not made.</summary>
    public bool EndsTheChase => Call != PortalRunCall.Stands;
}

/// <summary>
/// The one read of the portal run (docs/session.md section 196.6): does this walk's portal end the chase? A walk that ends at a portal she uses next names it (<see cref="Begin"/>); the read
/// measures the metres left to the walk's goal on the walk's own planned route, the one its runner publishes (<see cref="WalkAwareness.Route"/>), kept through the walk's fight-backs, with her distance off it counted. ACE lets
/// her use a portal while creatures attack her: <c>Portal.CheckUseRequirements</c> (Portal.cs:122-161 @95ef426d) refuses only during a teleport, too soon after one, or under the player-killer timer; and no creature
/// follows her through it. Its hosts (the travel leg, the quest steps' walk) ask it at each decision to stop and fight (<see cref="Asks"/>) and before each cast of a fight-back (<see cref="EndsFight"/>), under
/// <see cref="WalkAwareness.WalkPortalRun"/>. Not thread-safe: game thread.
/// </summary>
internal sealed class PortalRun
{
    /// <summary>The owner's ruling of 2026-12-07: she runs into a portal less than 50 m away.</summary>
    internal const double LimitMetres = 50;

    /// <summary>The token every line of the report starts with (<c>--walk-portal-run=report</c>).</summary>
    internal const string Shadow = "walk-portal-run-shadow: ";

    /// <summary>The token every line of the act starts with (<c>--walk-portal-run=on</c>).</summary>
    internal const string Line = "walk-portal-run: ";

    /// <summary>
    /// How long a walk not planned yet holds a stop for its plan, in seconds (Lifestone's own). Sprint run-fresh-m6r6 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>): each of the 11 walks to an entry's front that
    /// nothing stopped planned within 0.09 s of its request; the stops at 18:17:04 and 20:03:57 UTC came in the walk's first frame, before its plan. The raised start's check plan on the thinking thread took 0.91 s
    /// (<c>JourneyRunLeg.BeforeRun</c>'s note).
    /// </summary>
    internal const double PlanWaitSeconds = 2;

    /// <summary>How near the walk's goal a published route ends to be the walk's own, in metres (Lifestone's own: the runner plans to its goal; a step for a line plans to another point).</summary>
    internal const float RouteEndMetres = 5;

    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private PortalGoal? _goal;
    private PortalGoal? _last;
    private NavRoute? _route;
    private int _routeVersion;
    private double _since;
    private bool _walks;
    private (double At, PortalRunRead Read)? _now;
    private bool _told;

    /// <summary>The portal the open walk ends at, or null.</summary>
    public PortalGoal? Goal => _goal;

    /// <summary>A walk (or a stand at a portal's door) begins that ends at <paramref name="goal"/>, or at no portal she uses next (null). One to the same portal as the last keeps the route read for it until its own is published.</summary>
    /// <param name="goal">The portal, or null.</param>
    /// <param name="board">The walks' board, whose route the read follows.</param>
    /// <param name="now">The session's clock.</param>
    /// <param name="walks">True when a walk will publish its route: until it does, a stop waits for it (<see cref="PortalRunCall.Waits"/>).</param>
    public void Begin(PortalGoal? goal, WalkAwareness board, double now, bool walks = true)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (goal is null || _last is null || !string.Equals(goal.Key, _last.Key, StringComparison.Ordinal))
        {
            _route = null;
        }

        (_goal, _last, _routeVersion, _since, _walks) = (goal, goal, board.RouteVersion, now, walks);
        _said.Clear();
        (_now, _told) = (null, false);
    }

    /// <summary>The walk ends: nothing is read until the next <see cref="Begin"/>, which keeps the route for the same portal.</summary>
    public void End() => _goal = null;

    /// <summary>The answer now for her at <paramref name="her"/> (planar global metres).</summary>
    /// <param name="board">The walks' board.</param>
    /// <param name="her">Where she stands.</param>
    /// <param name="now">The session's clock.</param>
    public PortalRunRead Read(WalkAwareness board, Vector2 her, double now)
    {
        ArgumentNullException.ThrowIfNull(board);
        if (_goal is not { } goal)
        {
            return new PortalRunRead(PortalRunCall.Stands, null, null, "the walk ends at no portal she uses next");
        }

        NoteRoute(board, goal);
        var c = CultureInfo.InvariantCulture;
        if (_route is { } route)
        {
            var p = NavPoint.FromGlobal(her, 0f);
            double left = route.ArcLength - route.NearestArcLength(p) + route.DistanceFrom(p);
            return left < LimitMetres
                ? new PortalRunRead(PortalRunCall.Runs, goal, left, string.Create(c, $"{goal.Name}: {left:0.0} m left on the walk's route, under the {LimitMetres:0} m"))
                : new PortalRunRead(PortalRunCall.Stands, goal, left, string.Create(c, $"{goal.Name}: {left:0.0} m left on the walk's route, not under the {LimitMetres:0} m"));
        }

        double straight = Vector2.Distance(her, goal.Global);
        if (straight >= LimitMetres)
        {
            return new PortalRunRead(PortalRunCall.Stands, goal, straight, string.Create(c, $"{goal.Name}: {straight:0.0} m off by straight line, not under the {LimitMetres:0} m (no route is shorter)"));
        }

        var waited = now - _since;
        return _walks && waited <= PlanWaitSeconds
            ? new PortalRunRead(PortalRunCall.Waits, goal, straight, string.Create(c, $"{goal.Name}: {straight:0.0} m off by straight line, under the {LimitMetres:0} m, and the walk is not planned yet ({waited:0.0} s of at most {PlanWaitSeconds:0} s)"))
            : new PortalRunRead(PortalRunCall.Stands, goal, straight, string.Create(c, $"{goal.Name}: no route of the walk is known ({straight:0.0} m off by straight line){(_walks ? string.Create(c, $": it was not planned within {PlanWaitSeconds:0} s") : string.Empty)}"));
    }

    /// <summary>
    /// The askers' one door: true when the stop to fight in <paramref name="instead"/> is not made because the walk's portal ends the chase (<see cref="WalkPortalRunMode.On"/>; one <see cref="Line"/> a decision). Under report, one
    /// <see cref="Shadow"/> line a decision, and false; under off, false and no read.
    /// </summary>
    /// <param name="kind">The decision's key: each is said once a walk.</param>
    /// <param name="instead">The stop's words.</param>
    /// <param name="board">The walks' board (the mode and the route).</param>
    /// <param name="her">Where she stands, or null when unread.</param>
    /// <param name="now">The session's clock.</param>
    /// <param name="log">The host's log.</param>
    /// <param name="read">The read the answer stands on.</param>
    public bool Asks(string kind, string instead, WalkAwareness board, Vector2? her, double now, Action<string> log, out PortalRunRead read)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(log);
        read = default;
        if (board.WalkPortalRun == WalkPortalRunMode.Off)
        {
            return false;
        }

        read = Now(board, her, now);
        if (!read.EndsTheChase)
        {
            return false;
        }

        var waits = read.Call == PortalRunCall.Waits;
        var said = _said.Add(kind + (waits ? "|waits" : "|runs"));
        if (board.WalkPortalRun == WalkPortalRunMode.Report)
        {
            if (said)
            {
                log(Shadow + (waits ? $"would hold this stop for the walk's plan ({read.Why})" : $"would run on into {read.Why}") + $", instead of: {instead}; nothing is decided by it (--walk-portal-run=report)");
            }

            return false;
        }

        if (said)
        {
            log(Line + (waits ? $"the stop waits for the walk's plan ({read.Why})" : $"she runs on into {read.Why}") + $", instead of: {instead} (the owner's ruling of 2026-12-07; the safety lines stand)");
        }

        return true;
    }

    /// <summary>
    /// Asked before each cast of fight-back <paramref name="fightBack"/> under way: under on, when the walk's route left is under the limit, the words that end it (one <see cref="Line"/>); under report, one shadow line a
    /// fight-back, and null; under off, null. A walk not planned yet ends none (<see cref="PortalRunCall.Waits"/>).
    /// </summary>
    /// <param name="fightBack">The fight-back's number on the leg.</param>
    /// <param name="board">The walks' board.</param>
    /// <param name="her">Where she stands, or null when unread.</param>
    /// <param name="now">The session's clock.</param>
    /// <param name="log">The host's log.</param>
    /// <param name="read">The read the answer stands on.</param>
    public string? EndsFight(int fightBack, WalkAwareness board, Vector2? her, double now, Action<string> log, out PortalRunRead read)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(log);
        read = default;
        if (board.WalkPortalRun == WalkPortalRunMode.Off || (read = Now(board, her, now)).Call != PortalRunCall.Runs)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var said = _said.Add(string.Create(c, $"fight-back:{fightBack}"));
        if (board.WalkPortalRun == WalkPortalRunMode.Report)
        {
            if (said)
            {
                log(Shadow + string.Create(c, $"would end fight-back {fightBack} here and run on into {read.Why}; nothing is decided by it (--walk-portal-run=report)"));
            }

            return null;
        }

        var words = $"she runs on into {read.Why}";
        if (said)
        {
            log(Line + string.Create(c, $"fight-back {fightBack} ends: {words} (the owner's ruling of 2026-12-07; the safety lines stand)"));
        }

        return words;
    }

    /// <summary>True once a walk, the first time it is asked: the host tells the HUD then.</summary>
    public bool TellsNow()
    {
        if (_told)
        {
            return false;
        }

        _told = true;
        return true;
    }

    /// <summary>The read now, once a frame.</summary>
    private PortalRunRead Now(WalkAwareness board, Vector2? her, double now)
    {
        if (_now is { } kept && kept.At == now)
        {
            return kept.Read;
        }

        var read = her is { } at ? Read(board, at, now) : new PortalRunRead(PortalRunCall.Stands, _goal, null, "her place is not read");
        _now = (now, read);
        return read;
    }

    /// <summary>Takes a route published since the last read when it ends at the goal (the walk's own); keeps the last one through the walk's end.</summary>
    private void NoteRoute(WalkAwareness board, PortalGoal goal)
    {
        if (board.RouteVersion == _routeVersion)
        {
            return;
        }

        _routeVersion = board.RouteVersion;
        if (board.Route is { Waypoints.Count: > 0 } path && Vector2.Distance(path.Waypoints[^1].Point.Global, goal.Global) <= RouteEndMetres)
        {
            _route = path.ToRoute();
        }
    }
}
