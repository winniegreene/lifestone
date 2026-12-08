using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The lever step (docs/wayfinding.md, "Lever doors"): a route that crosses a shut door the player cannot Use goes to the door's lever first, Uses it, sees the door open and walks on to its goal.
/// Check, act, check, with one recovery (the lever Used once more) and a failure by name for each way it can end. The levers come from the door feed (<see cref="INavDoorFeed.LeversOf"/>), which
/// knows none unless the lever rule is on.
/// </summary>
public sealed partial class NavRunner
{
    /// <summary>The failure name of a shut lever door whose lever the walk cannot come to: no way there, the way there crosses the door itself, or the lever is beyond its use radius from where the way ends.</summary>
    public const string LeverUnreachableFailure = "door-lever-unreachable";

    /// <summary>The failure name of a lever door still shut after the lever was Used twice.</summary>
    public const string LeverNoOpenFailure = "door-lever-no-open";

    /// <summary>The failure name of a lever door that shut again before she was through it.</summary>
    public const string LeverShutAgainFailure = "door-lever-shut-again";

    private LeverTrip? _lever;
    private uint? _leverWanted;
    private string? _leverPlanWhy;
    private readonly HashSet<uint> _leverTried = [];

    /// <summary>Walks begun to a lever in this run. Report-only.</summary>
    public int LeverTrips { get; private set; }

    /// <summary>Uses sent to levers in this run. Report-only.</summary>
    public int LeverUses { get; private set; }

    /// <summary>Lever doors seen open after this run's Use of their lever. Report-only.</summary>
    public int LeverDoorsOpened { get; private set; }

    private enum LeverPhase
    {
        /// <summary>Walking to the lever.</summary>
        ToLever,

        /// <summary>Standing by the lever: the Use and the wait for the door.</summary>
        Using,

        /// <summary>The door opened: walking to the run's own goal.</summary>
        Through,
    }

    private sealed class LeverTrip(NavGoal back, uint door, NavLever lever)
    {
        public NavGoal Back { get; } = back;

        public uint Door { get; } = door;

        public NavLever Lever { get; } = lever;

        public LeverPhase Phase { get; set; } = LeverPhase.ToLever;

        public int Uses { get; set; }

        public double UsedAt { get; set; }

        public double FirstUse { get; set; }

        public ActionHandle? Handle { get; set; }
    }

    private void ResetLevers()
    {
        _lever = null;
        _leverWanted = null;
        _leverPlanWhy = null;
        _leverTried.Clear();
        LeverTrips = 0;
        LeverUses = 0;
        LeverDoorsOpened = 0;
    }

    /// <summary>
    /// What a route's crossing of the shut, unusable <paramref name="door"/> means for the run: true when its lever is to be worked (the trip begins at the next step), false when the run ended by name.
    /// </summary>
    private bool NoteLeverDoor(in NavDoor door, string where, double now)
    {
        var levers = Doors!.LeversOf(door.Guid);
        if (levers.Count == 0)
        {
            End(NavRunState.Blocked, DoorLeverReason(door.Guid, where), now);
            return false;
        }

        if (_lever is { Phase: LeverPhase.ToLever } trip)
        {
            End(
                NavRunState.Blocked,
                string.Create(CultureInfo.InvariantCulture, $"the way to the lever crosses the shut door 0x{door.Guid:X8}{(door.Guid == trip.Door ? " it opens" : ", which cannot be used either")}: the lever stands beyond it"),
                now);
            return false;
        }

        if (_lever is { Phase: LeverPhase.Through } through && through.Door == door.Guid)
        {
            End(NavRunState.Blocked, string.Create(CultureInfo.InvariantCulture, $"{LeverShutAgainFailure}: {where} door 0x{door.Guid:X8}, which its lever 0x{through.Lever.Guid:X8} opened and which shut again before she was through"), now);
            return false;
        }

        if (!_leverTried.Contains(door.Guid))
        {
            _leverWanted = door.Guid;
            return true;
        }

        End(NavRunState.Blocked, string.Create(CultureInfo.InvariantCulture, $"{LeverShutAgainFailure}: {where} door 0x{door.Guid:X8}, whose lever this walk worked once already"), now);
        return false;
    }

    /// <summary>Begins the walk to the lever of the door the route crosses (<see cref="NoteLeverDoor"/>): the goal becomes the lever, within its use radius, and the next step plans. True when it took the step.</summary>
    private bool BeginLeverTrip(double now, NavPoint here)
    {
        if (_leverWanted is not { } doorGuid || Doors is not { } feed)
        {
            return false;
        }

        _leverWanted = null;
        var levers = feed.LeversOf(doorGuid);
        if (levers.Count == 0 || !_leverTried.Add(doorGuid))
        {
            return false;
        }

        var lever = levers[0];
        foreach (var candidate in levers)
        {
            if (here.HorizontalDistance(NavMap.FromCellFrame(candidate.At)) < here.HorizontalDistance(NavMap.FromCellFrame(lever.At)))
            {
                lever = candidate;
            }
        }

        var back = _lever?.Back ?? _goal!;
        _lever = new LeverTrip(back, doorGuid, lever);
        LeverTrips++;
        var at = NavMap.FromCellFrame(lever.At);
        _goal = NavGoal.ToObject(lever.Guid, at, lever.UseRadius, needSight: false, lever.At.CellId);
        _log.Info(
            LogCategory,
            "the route crosses a shut door that only its lever opens: going to the lever",
            new LogField("name", Options.Name),
            new LogField("purpose", "lever"),
            new LogField("door", "0x" + doorGuid.ToString("X8", CultureInfo.InvariantCulture)),
            new LogField("lever", "0x" + lever.Guid.ToString("X8", CultureInfo.InvariantCulture)),
            new LogField("lever_at", lever.At.ToString()),
            new LogField("use_radius_m", lever.UseRadius),
            new LogField("levers", levers.Count));
        DropRouteFor("door-lever", now);
        return true;
    }

    /// <summary>Drops the route so the next step plans to the goal as it now is, named <paramref name="why"/>.</summary>
    private void DropRouteFor(string why, double now)
    {
        _path = null;
        _route = null;
        _confirming = false;
        _rung = Rung.None;
        _doorSteps = [];
        ResetDoorStep();
        _leverPlanWhy = why;
        ReleaseAll();
        _lastProgressTime = now;
    }

    /// <summary>
    /// The end of a run on a lever trip: an arrival at the lever is not the run's end but the start of the Use (true: the run goes on); any other end of the walk to the lever is named
    /// <see cref="LeverUnreachableFailure"/>.
    /// </summary>
    private bool EndAtLever(NavRunState state, ref string? why, double now)
    {
        if (_lever is not { Phase: LeverPhase.ToLever } trip)
        {
            return false;
        }

        if (state == NavRunState.Arrived)
        {
            trip.Phase = LeverPhase.Using;
            ReleaseAll();
            _lastProgressTime = now;
            return true;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"{LeverUnreachableFailure}: the walk to lever 0x{trip.Lever.Guid:X8}, which opens the shut door 0x{trip.Door:X8}, ended {state}: {why ?? "no reason given"}");
        return false;
    }

    /// <summary>
    /// The stand at the lever. Check: the door is still shut, and her body is within the lever's use radius as the server measures it (<see cref="INavDoorFeed.LeverGap"/>), else no Use is sent and the
    /// run ends <see cref="LeverUnreachableFailure"/>. Act: the Use. Check: the door's Ethereal state. A door still shut <see cref="NavRunnerOptions.DoorOpenSeconds"/> after the Use gets the one
    /// recovery, the lever Used once more; still shut that long after it, the run ends <see cref="LeverNoOpenFailure"/>. True while the step holds the frame.
    /// </summary>
    /// <remarks>
    /// The second Use waits the whole open timeout and not the door step's short retry: ACE runs the lever's own animation before it activates the door (<c>Switch.OnActivate</c>, <c>Switch.cs</c> @95ef426d),
    /// and a Use of the lever while the door stands open shuts it (<c>Door.ActOnUse</c>: the activator is the player).
    /// </remarks>
    private bool StepLeverUse(double now)
    {
        if (_lever is not { Phase: LeverPhase.Using } trip)
        {
            return false;
        }

        ReleaseAll();
        _lastProgressTime = now;
        var feed = Doors!;
        var doorId = "0x" + trip.Door.ToString("X8", CultureInfo.InvariantCulture);
        var leverId = "0x" + trip.Lever.Guid.ToString("X8", CultureInfo.InvariantCulture);
        if (!feed.TryGet(trip.Door, out var door))
        {
            End(NavRunState.Blocked, $"{LeverNoOpenFailure}: door {doorId} left the object table while she stood at its lever {leverId}", now);
            return true;
        }

        if (door.Open)
        {
            if (trip.Uses > 0)
            {
                LeverDoorsOpened++;
            }

            _log.Info(
                LogCategory,
                trip.Uses > 0 ? "the lever opened the door: walking on to the goal" : "the door stands open at the lever: walking on to the goal",
                new LogField("name", Options.Name),
                new LogField("purpose", "lever"),
                new LogField("door", doorId),
                new LogField("lever", leverId),
                new LogField("uses", trip.Uses),
                new LogField("waited_s", trip.Uses > 0 ? now - trip.FirstUse : 0.0));
            trip.Phase = LeverPhase.Through;
            _goal = trip.Back;
            DropRouteFor("door-lever-open", now);
            return true;
        }

        if (trip.Handle is { IsCompleted: true, Outcome: { Kind: ActionOutcomeKind.Refused or ActionOutcomeKind.DryRun or ActionOutcomeKind.Cancelled or ActionOutcomeKind.NotImplemented } refused })
        {
            End(NavRunState.Blocked, string.Create(CultureInfo.InvariantCulture, $"door-use-refused: the Use of lever {leverId} was {refused.Kind}: {refused.Detail}"), now);
            return true;
        }

        if (trip.Uses == 0)
        {
            if (feed.LeverGap(trip.Lever.Guid, _body.Position) is { } gap && gap > trip.Lever.UseRadius)
            {
                End(
                    NavRunState.Blocked,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{LeverUnreachableFailure}: where the way to lever {leverId} ends she stands {gap:F2} m from it, body to body as the server measures a Use, beyond its use radius {trip.Lever.UseRadius:F2} m (the lever at {trip.Lever.At}); no Use sent, door {doorId} stays shut"),
                    now);
                return true;
            }

            trip.FirstUse = now;
            SendLeverUse(now, trip, again: false);
            return true;
        }

        if (now - trip.UsedAt < Options.DoorOpenSeconds)
        {
            return true;
        }

        if (trip.Uses < 2)
        {
            SendLeverUse(now, trip, again: true);
            return true;
        }

        End(
            NavRunState.Blocked,
            string.Create(CultureInfo.InvariantCulture, $"{LeverNoOpenFailure}: door {doorId} did not open within {Options.DoorOpenSeconds:F1} s of each of {trip.Uses} Uses of its lever {leverId}"),
            now);
        return true;
    }

    private void SendLeverUse(double now, LeverTrip trip, bool again)
    {
        trip.Handle = Doors!.UseLever(trip.Lever.Guid);
        trip.Uses++;
        trip.UsedAt = now;
        LeverUses++;
        _log.Info(
            LogCategory,
            again ? "the door is still shut: using the lever again" : "at the lever: using it",
            new LogField("name", Options.Name),
            new LogField("purpose", "lever"),
            new LogField("door", "0x" + trip.Door.ToString("X8", CultureInfo.InvariantCulture)),
            new LogField("lever", "0x" + trip.Lever.Guid.ToString("X8", CultureInfo.InvariantCulture)),
            new LogField("uses", trip.Uses));
    }
}
