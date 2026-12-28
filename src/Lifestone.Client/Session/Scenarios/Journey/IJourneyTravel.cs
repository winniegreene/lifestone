using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>Why a scenario travels (the travel seam decides the means from it: M4 P5b 3.4).</summary>
public enum TravelPurpose
{
    /// <summary>To the hunting ground or the den (the journey's one budgeted teleport, or a recall).</summary>
    Ground,

    /// <summary>A hunt's seek: next to a creature it saw (on foot in a journey: closes <c>m4-seek-terrain-only</c>).</summary>
    Seek,

    /// <summary>A hunt's next cell (on foot in a journey).</summary>
    Cell,

    /// <summary>Home to Holtburg (Lifestone Recall in a journey).</summary>
    Home,

    /// <summary>To a shop (on foot from the lifestone in a journey).</summary>
    Vendor,

    /// <summary>To the player's corpse (on foot over the room graph in a journey).</summary>
    Corpse,

    /// <summary>To a fight spot inside the den (on foot in a journey).</summary>
    Spot,

    /// <summary>To Holtburg's lifestone to bind (on foot in a journey).</summary>
    Bind,
}

/// <summary>How a travel leg moved the player (the verdict's <c>teleports=</c> and <c>recalls=</c> count by it).</summary>
public enum TravelMeans
{
    /// <summary>The mod's <c>place</c> (a teleport; budgeted in a journey).</summary>
    Place,

    /// <summary>On foot: the wayfinder's runner through the player's keys.</summary>
    Run,

    /// <summary>A recall spell (Lifestone Recall, Primary Portal Recall).</summary>
    Recall,

    /// <summary>Nothing to do: the player already stands at the destination.</summary>
    None,
}

/// <summary>Where a travel leg stands after a step.</summary>
public enum TravelStatus
{
    /// <summary>Still moving: step it again next frame.</summary>
    Running,

    /// <summary>Arrived (see <see cref="ITravelLeg"/> for what arrival means for each means).</summary>
    Arrived,

    /// <summary>Stopped on a failure (<see cref="ITravelLeg.Failure"/> says why); a refusal of the teleport budget is one.</summary>
    Failed,
}

/// <summary>
/// A travel request at one of the scenarios' teleport choke points (M4 P5b 3.4: <c>HuntScenario.BeginPlace</c>,
/// <c>DeathScenario</c>'s places, <c>FightScenario</c>'s place, <c>GroundExit</c>).
/// </summary>
/// <param name="Destination">Where to: the same destination the scenario places at today.</param>
/// <param name="Purpose">Why (the seam picks the means from it).</param>
/// <param name="ObjectGuid">An object goal (a creature, a vendor, a portal), or 0 for a point goal.</param>
/// <param name="Range">For an object goal: arrive within this range, in metres.</param>
/// <param name="NeedSight">For an object goal: arrive with a clear line of sight to it (the missile pick: closes <c>m4-missile-clear-line</c>).</param>
/// <param name="KeepOff">M6 7 AI: for a walk to a portal, the other portals its plans keep clear of (<see cref="RungPortal.KeepOffTheOthers"/>), or null. Only a walk reads it.</param>
/// <param name="Way">M6 8 B1: the points of a way the room graph cannot plan (<see cref="AuthoredWaySource"/>), or null: the planner plans the walk.</param>
/// <param name="Use">The hub walk (2026-11-18): the object the walk ends by Using (<see cref="NavRunner.UseTarget"/>): the walk hands over to the server's walk-to-use once the line to it is clear. Null: walked to the end.</param>
/// <param name="UseReach">For an object goal the caller then Uses, gives to or picks up: the distance from which it sends that act and lets the server's move-to walk the rest (<c>QuestStepLeg.UseReachMetres</c>). A walk on foot ends inside it once the straight line to the object is clear (<see cref="NavUseTarget.MaxMetres"/>). 0: walked to its range.</param>
/// <param name="Person">M6 sprint (<c>m6-quest-person-reach</c>): for a point walk to a person not in view when it began, that person (<see cref="TravelPerson"/>): a walk on foot makes him its goal once he is in view, and a contact with him ends it as arrived. Null: none.</param>
public sealed record TravelRequest(TeleportDestination Destination, TravelPurpose Purpose, uint ObjectGuid = 0, double Range = 0, bool NeedSight = false, PortalKeepOff? KeepOff = null, IReadOnlyList<CellFrame>? Way = null, NavUseTarget? Use = null, TravelPerson? Person = null, double UseReach = 0)
{
    /// <summary>For a place to be rather than an exact spot (an outdoor cell visited to look for targets): the metres within which the walk may stand instead when a static covers the spot (<c>NavGoal.OpenWithin</c>); 0: exact.</summary>
    public double OpenWithin { get; init; }

    /// <summary>For a point walk that ends beside a creature, that creature (<see cref="Movement.Wayfinding.NavGoal.Beside"/>), or 0.</summary>
    public uint Beside { get; init; }

    /// <summary>Use a steady walk in the rooms of a crowded building. Keep the normal pace outdoors.</summary>
    public bool WalkIndoors { get; init; }

    /// <summary>Return a blocked lane to the caller as soon as the plan finds that a body closes it.</summary>
    public bool SkipNpcLaneWait { get; init; }

    /// <summary>A sidestep for a shot must not take the fighter down a different shaft.</summary>
    public bool WalkOnly { get; init; }

    /// <summary>Additional, offline-checked transitions for this dungeon walk. Live movement still proves each before taking it.</summary>
    internal IReadOnlyList<PilotLeg> SupplementalLegs { get; init; } = [];

    /// <summary>One exact authored crossing, checked and driven by the ordinary movement runner.</summary>
    internal PilotLeg? AuthoredCrossing { get; init; }

    /// <summary>The object a quest will work on at this point. It may only come into view along the way.</summary>
    public (uint Wcid, uint? Guid)? InteractionTarget { get; init; }
}

/// <summary>
/// M6 sprint (<c>m6-quest-person-reach</c>; runs 6 and 11: the quest's walk to Shoichi in Lin, 0xDA3B0116, run 11 2026-11-21 14:45:08 to 14:45:44 UTC, and the Worcer heirlooms step in Holtburg, 0xA9B40169, run 6 2026-11-19
/// 21:51:11 to 21:51:50 UTC): the person a point walk goes to see, by his weenie class, when he was not in view as the walk began. The station asked for a point walk to his standing point (no object), so the walk-to-a-person
/// arrival (docs/session.md section 122: an object goal arrives within its range with nothing between, or on a contact with him) never applied: she pressed into his body for 12 and 15 stuck rungs about 1 m from him and the walk
/// ended Blocked. A walk on foot (<see cref="JourneyRunLeg"/>) now makes him its goal once he is in view (<see cref="Find"/>, the station's own lookup), and a contact with an object of his weenie class, made while she moves, ends
/// the walk as arrived even before.
/// </summary>
/// <param name="Name">His name, for the log.</param>
/// <param name="Wcid">His weenie class (the contact's test).</param>
/// <param name="Find">His guid once he is in view, else 0 (the station's lookup by his weenie class near his standing point).</param>
/// <param name="Range">The object goal's range once he is the goal, in metres.</param>
public sealed record TravelPerson(string Name, uint Wcid, Func<uint> Find, double Range);

/// <summary>
/// One travel in progress. The scenario steps it every frame until it ends.
/// <para><b>The arrival contract</b> (the scenarios keep today's checks for a place): for <see cref="TravelMeans.Place"/>,
/// <see cref="TravelStatus.Arrived"/> means only that the place action was Confirmed; the scenario's own existing check
/// (the teleport seen, travel Present in the destination's landblock, the settle) still decides the arrival, exactly as
/// before the seam. For <see cref="TravelMeans.Run"/>, <see cref="TravelMeans.Recall"/> and <see cref="TravelMeans.None"/>,
/// Arrived is authoritative: the player stands at the destination (a run within its tolerance or object range; a recall
/// present in the destination's landblock) and the scenario goes on without waiting for a teleport.</para>
/// </summary>
public interface ITravelLeg : IDisposable
{
    /// <summary>How this leg moves the player.</summary>
    TravelMeans Means { get; }

    /// <summary>Runs one frame of the leg.</summary>
    TravelStatus Step(IGameSessionView session, double now);

    /// <summary>Why the leg failed (<c>travel:&lt;means&gt;:&lt;reason&gt;</c>, e.g. <c>travel:place:over-budget</c>), or null.</summary>
    string? Failure { get; }

    /// <summary>The leg's verdict fields (a run's <c>route_m= run_s= rungs= blocked=</c>; a recall's <c>recalls= recall_s=</c>), or empty.</summary>
    string Fields { get; }

    /// <summary>
    /// True when the leg failed because a run reached its object range without the clear line of sight the request needs (the runner's <c>NavRunState.ArrivedWithoutSight</c>):
    /// the typed end the hunt's sightless seek reads (M4 P5b fix FA, P5b-R5; never the failure's text). False for every other end and for the legs that do not run.
    /// </summary>
    bool ArrivedWithoutSight => false;

    /// <summary>A jump or drop owns the keys through its landing check. Wait to interrupt the walk.</summary>
    bool JumpCommitted => false;

    /// <summary>Releases the keys and holds the route (a station's interruption); a run only.</summary>
    void Pause();

    /// <summary>Resumes after <see cref="Pause"/> (a run replans when 3 m off).</summary>
    void Resume(double now);
}

/// <summary>
/// The travel seam (M4 P5b 3.4): injected at the scenarios' teleport choke points. The default, <see cref="PlaceTravel"/>,
/// is today's <c>Tools.Place</c>, so <c>--scenario=hunt</c> and the leg runners behave as before; a journey injects its own
/// (the runner on foot, a recall, the budgeted teleport; over budget is refused loudly).
/// </summary>
public interface IJourneyTravel
{
    /// <summary>Starts a travel; the caller steps the returned leg until it ends and disposes it.</summary>
    ITravelLeg GoTo(IGameSessionView session, TravelRequest request, double now);

    /// <summary>True while a leg this seam started is running.</summary>
    bool Busy { get; }

    /// <summary>M6 8 K: the survival layer holds the activity: the walk in flight, if any, lets go of the keys and keeps its route (<see cref="ITravelLeg.Pause"/>). Every walk starts here, so no station needs code of its own for a hold. A seam that does not walk does nothing.</summary>
    void HoldWalk()
    {
    }

    /// <summary>M6 8 K: the hold is over: the same walk goes on (<see cref="ITravelLeg.Resume"/>; a run replans when she is off its route).</summary>
    /// <param name="now">The session clock.</param>
    void ReleaseWalk(double now)
    {
    }
}

/// <summary>The default travel seam: today's <c>Tools.Place</c> for every request (no budget, no runner). One per scenario (<see cref="Busy"/> is its own leg's).</summary>
public sealed class PlaceTravel : IJourneyTravel
{
    private PlaceLeg? _leg;

    /// <inheritdoc />
    public bool Busy => _leg is { Done: false };

    /// <inheritdoc />
    public ITravelLeg GoTo(IGameSessionView session, TravelRequest request, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        _leg = new PlaceLeg(session.Tools.Place(request.Destination, ActionSource.Host), request.Destination.Name);
        return _leg;
    }

    private sealed class PlaceLeg(ActionHandle handle, string name) : ITravelLeg
    {
        public bool Done { get; private set; }

        public TravelMeans Means => TravelMeans.Place;

        public string? Failure { get; private set; }

        public string Fields => string.Empty;

        public TravelStatus Step(IGameSessionView session, double now)
        {
            if (handle.Outcome is not { } outcome)
            {
                return TravelStatus.Running;
            }

            Done = true;
            if (outcome.Kind == ActionOutcomeKind.Confirmed)
            {
                return TravelStatus.Arrived;
            }

            Failure ??= $"travel:place:{name}: {outcome.Kind}" + (outcome.Code == 0 ? string.Empty : $" (code 0x{outcome.Code:X})") + (outcome.Detail is null ? string.Empty : ": " + outcome.Detail);
            return TravelStatus.Failed;
        }

        public void Pause()
        {
        }

        public void Resume(double now)
        {
        }

        public void Dispose() => Done = true;
    }
}
