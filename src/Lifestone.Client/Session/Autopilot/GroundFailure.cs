namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The ways a ground fails her, all treated alike (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle"): the first one gives the ground up in <see cref="ApproachHolds"/> for one buff cycle,
/// and nothing counts them.
/// </summary>
public enum GroundFailure
{
    /// <summary>A retreat on the ground by the fight's own rule (<c>AutopilotScenario.TakeRetreat</c>).</summary>
    FightRetreat,

    /// <summary>A retreat on the trip out to the ground, from home, alive: a leg's own (<c>retreat:&lt;leg&gt;:recall</c>, <c>retreat:&lt;leg&gt;:walked-back</c>).</summary>
    TripOutRetreat,

    /// <summary>A race lost on the way in (<c>AutopilotScenario.RaceLostOnRoute</c>).</summary>
    LostRace,

    /// <summary>The walk in gave up: the crossing would end under its mana reserve (<c>TravelLegCrossing</c>).</summary>
    WalkGaveUp,

    /// <summary>The survival layer's leave from the ground: the vitals guard's retreat when no heal is payable or the race is lost (<c>AutopilotScenario.GuardRetreat</c>).</summary>
    SurvivalLeave,

    /// <summary>She died on the ground or on the way in.</summary>
    Death,

    /// <summary>A station of the trip out ended by a failure of its own that is no retreat (a hop, a run), for a kill task's ground (<c>AutopilotScenario.KillTaskSetsGroundAside</c>).</summary>
    TripOutFailed,

    /// <summary>A station of the hunt on the ground ended by a failure of its own that is no retreat, for a kill task's ground (<c>AutopilotScenario.KillTaskSetsGroundAside</c>).</summary>
    HuntFailed,
}

/// <summary>The words of a <see cref="GroundFailure"/>.</summary>
public static class GroundFailures
{
    /// <summary>The kind's token in the log and in an ordered hunt's end name (<c>fight-retreat</c>, <c>trip-out-retreat</c>, <c>lost-race</c>, <c>walk-gave-up</c>, <c>survival-leave</c>, <c>death</c>, <c>trip-out-failed</c>, <c>hunt-failed</c>).</summary>
    /// <param name="kind">The kind.</param>
    public static string Token(this GroundFailure kind) => kind switch
    {
        GroundFailure.FightRetreat => "fight-retreat",
        GroundFailure.TripOutRetreat => "trip-out-retreat",
        GroundFailure.LostRace => "lost-race",
        GroundFailure.WalkGaveUp => "walk-gave-up",
        GroundFailure.SurvivalLeave => "survival-leave",
        GroundFailure.Death => "death",
        GroundFailure.TripOutFailed => "trip-out-failed",
        GroundFailure.HuntFailed => "hunt-failed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a failure kind with no token"),
    };

    /// <summary>True when she failed on the ground itself (a fight retreat, a survival leave, a death or a failed hunt), not on the way in: the set-aside's sentence names the hunt there, not the way to it.</summary>
    /// <param name="kind">The kind.</param>
    public static bool OnTheGround(this GroundFailure kind) => kind is GroundFailure.FightRetreat or GroundFailure.SurvivalLeave or GroundFailure.Death or GroundFailure.HuntFailed;
}
