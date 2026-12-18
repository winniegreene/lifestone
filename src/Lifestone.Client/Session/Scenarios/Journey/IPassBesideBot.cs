using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The owner's ruling that she casts her own buffs while the bot casts (docs/autopilot-rules.md): the owner of her buff pass, as the buff bot's stop asks it (<see cref="JourneyFacts.PassBesideBot"/>).
/// The stop asks once the bot has its word, steps the run it is given each frame of the round, and tells the owner how both ended. docs/session.md section 201.
/// </summary>
public interface IPassBesideBot
{
    /// <summary>The seconds the stop waits, past the round, for the pass to end: the buff station's own limit (Lifestone's, as the autopilot's watchdog reads it).</summary>
    double LimitSeconds { get; }

    /// <summary>Her own pass beside the round, started; or null, with the reason logged, when none of her lines outside the round is due or the pass is not hers to run here.</summary>
    /// <param name="session">The session.</param>
    /// <param name="profile">The profile the bot was told: its lines are the round's, never the pass's.</param>
    IStationRun? Begin(IGameSessionView session, BuffBotProfile profile);

    /// <summary>The check after: how the pass and the round ended.</summary>
    /// <param name="session">The session.</param>
    /// <param name="passOk">True when the pass ended with its verdict ok.</param>
    /// <param name="roundLanded">True when every line of the round landed fresh.</param>
    /// <param name="fields">The pass's verdict fields.</param>
    void Ended(IGameSessionView session, bool passOk, bool roundLanded, string fields);
}
