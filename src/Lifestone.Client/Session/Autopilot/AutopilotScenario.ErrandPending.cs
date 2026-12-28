using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// An errand's call kept while a visit at home goes first (docs/session.md section 195.1). Two things send an errand from home to town before it starts: the hunt's stock trip (<see cref="ErrandStocksFirst"/>), and the
/// town stop (<see cref="ErrandHomeFirst"/>): an errand called on a ground goes home by the autopilot's way home, and an errand called at home before the stay's stop has run waits for it. The town stop sells, the buff bot's stop
/// banks and her pass is cast; the errand starts from home when the visit ends (docs/autopilot-rules.md, "Errands do not wait for a sale"). The call lives in <see cref="_errandPending"/>, starts at the trip's end or at the way out
/// of home (<see cref="ErrandPendingStarts"/>) and is dropped by name when it cannot (<see cref="ErrandPendingDropped"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>What an errand's kept call waits for.</summary>
    private enum ErrandWait
    {
        /// <summary>The logistics trip that buys a hunt's stock (<see cref="ErrandStocksFirst"/>).</summary>
        Stock,

        /// <summary>The town stop: the way home from a ground (the fight's trip, or the travel home) and the stop at home, or the stop of a stay she is in already (<see cref="ErrandHomeFirst"/>).</summary>
        Home,
    }

    /// <summary>An errand's call, kept while the visit it waits for is made.</summary>
    private sealed record ErrandCall(QuestThen Then, bool Forced, string Key, string From, bool Ladder, QuestReason Reason, string Why, string? Steps, ErrandWait Wait);

    /// <summary>The errand called while a trip or a visit at home goes first, started when it ends; null when none waits.</summary>
    private ErrandCall? _errandPending;

    /// <summary>The token of a quest order whose errand's own check held it (<see cref="ErrandPendingStarts"/>, the sub-fight's call again): <c>failed:quest:&lt;key&gt;:held</c>.</summary>
    private const string HeldToken = "held";

    /// <summary>
    /// An errand from home waits for the town stop (docs/autopilot-rules.md, "Errands do not wait for a sale"). Called on a ground, it goes home by the autopilot's way home: the quest station's own first leg from a ground is the
    /// rung change home, which passes through town with no stop. At the fight's trip, that trip is the way home and the errand starts from home when it ends; anywhere else on a ground the way home is made (<see cref="HomeSpec"/>),
    /// and the known state at home runs the stop before the way out starts the errand (<see cref="ErrandAfterHome"/>). Called at home before the stay's stop has run (<see cref="_townStopDone"/>: the cycle's check of a new cycle,
    /// an order, a cut errand resumed), it waits there for the same way out. A call after the stop starts at once, and so does a trophy from the ground (<c>from=ground</c>), a call made in a town that is not home (its way on is
    /// the travel file's) and the villa's stone fetch, whose own state (<c>_villaFetchKey</c>, the villa order's watch) is set before the errand starts. True: the errand waits, <paramref name="status"/> the way home begun or the
    /// known state asked again, or null when the caller's trip is made next.
    /// </summary>
    private bool ErrandHomeFirst(QuestThen then, string key, string from, bool ladder, QuestReason reason, string why, string? steps, out ScenarioStatus? status)
    {
        status = null;
        if (from != JourneyPlans.FromHome || then == QuestThen.Final || _villaFetchKey == key || _session is not { } session)
        {
            return false;
        }

        var place = Classify(session.State, _ground);
        var stopOwed = place == AutopilotPlace.Home && !_townStopDone;
        if (!stopOwed && place != AutopilotPlace.Ground)
        {
            return false;
        }

        if (_errandPending is { } waiting && !string.Equals(waiting.Key, key, StringComparison.Ordinal))
        {
            ErrandPendingDropped($"was replaced before the errand {key} (one call at a time)");
        }

        _errandPending = new ErrandCall(then == QuestThen.Trip ? QuestThen.Home : then, Forced: false, key, from, ladder, reason, why, steps, ErrandWait.Home);
        if (stopOwed)
        {
            _log.Info(LogCategory, $"autopilot quest: key={key}: errand home: check before: it starts from home and she stands at home before the town stop has run: the stop's sale and the bot's stop first; the errand from home at her way out");
            _story.Add(_clock, AutopilotPlain.TownStopFirst(QuestPlain(key), Banks));
            status = EnterKnown($"{why}: the town stop first, the errand {key} from home after it");
            return true;
        }

        if (then == QuestThen.Trip)
        {
            _log.Info(LogCategory, $"autopilot quest: key={key}: errand home: check before: it starts from home and she stands on {_ground.Key}: the trip the fight stopped for is her way home and sells and banks at its visit; the errand from home when it ends");
            return true;
        }

        _log.Info(LogCategory, $"autopilot quest: key={key}: errand home: check before: it starts from home and she stands on {_ground.Key}: the way home first, where the town stop sells and the bot's stop banks; the errand from home at her way out");
        status = BeginRun(AutopilotState.Travel, HomeSpec(), $"{why}: the way home first, the errand {key} from home after the town stop");
        return true;
    }

    /// <summary>An order's detail while its errand's call waits for the town stop: a state of the order, not a failure.</summary>
    internal const string TownStopWaitDetail = "it waits for the town stop: she sells and banks first, then the errand starts from home";

    /// <summary>True when the kept call is the errand <paramref name="key"/> of <paramref name="order"/> and it waits for the town stop; the log says so.</summary>
    private bool OrderWaitsForStop(ScenarioOrder order, string key)
    {
        if (_errandPending is not { Wait: ErrandWait.Home } call || !string.Equals(call.Key, key, StringComparison.Ordinal))
        {
            return false;
        }

        _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: {TownStopWaitDetail}");
        return true;
    }

    /// <summary>The way out of home (<see cref="BeginTravelOut"/>): the errand that waited for the visit's stops starts from home now; null when none waits for it.</summary>
    private ScenarioStatus? ErrandAfterHome() => _errandPending is { Wait: ErrandWait.Home } ? ErrandPendingStarts() : null;

    /// <summary>The trip or the visit an errand waited for ended well: the errand is asked again, with its own checks; null when none waited or its check holds it (the line names it).</summary>
    private ScenarioStatus? ErrandPendingStarts()
    {
        if (_errandPending is not { } call)
        {
            return null;
        }

        _errandPending = null;
        _townStopDone = true; // the visit the call waited for is made: the call is never kept for the stop a second time
        var stock = call.Wait == ErrandWait.Stock;
        var after = stock ? "after the stock trip" : "after her visit at home";
        var started = StartErrand(call.Then, call.Forced, call.Key, call.From, call.Ladder, call.Reason, $"{after}{(stock ? $" ({HuntStockRule.Trigger})" : string.Empty)}: {call.Why}", call.Steps);
        if (started is null)
        {
            _log.Info(LogCategory, $"autopilot quest: key={call.Key}: errand {(stock ? "stock" : "home")}: {after} the errand's own check holds it (the line above names it); the ordinary ways home ask it again");
            OrderQuestDropped(call.Key, HeldToken, $"{after} the errand's own check held it"); // an order's errand is never asked by those ways: the order ends by name, not left taken
        }
        else
        {
            OrderErrandBegan(call.Key);
        }

        return started;
    }

    /// <summary>The trip or the visit did not end well or made no visit: the errand that waited for it is not asked by it (the ordinary ways home ask it again); a quest order's errand is never asked by them, so the order ends by name.</summary>
    private void ErrandPendingDropped(string what)
    {
        if (_errandPending is { } call)
        {
            _errandPending = null;
            var stock = call.Wait == ErrandWait.Stock;
            _log.Warn(LogCategory, $"autopilot quest: key={call.Key}: errand {(stock ? "stock" : "home")}: {(stock ? "the stock trip" : "her way home")} {what}: the errand is not started by it; the ordinary ways home ask it again");
            OrderQuestDropped(call.Key, (stock ? "stock:" : "home:") + StockDropToken(what), $"{(stock ? "the stock trip before" : "her way home before")} the errand {what}"); // failed:quest:<key>:stock:<token>
        }
    }

    /// <summary>
    /// An errand's end, cut or drop cleared the owed trip (<c>_tripPending</c>) while a stock call still waits for its trip (a trip cut by a death, then another errand run and ended before the trip was made again): no trip's end
    /// will ask that errand now, so its call is lost here and is dropped by name (<see cref="ErrandPendingDropped"/>; a quest order's errand ends <c>failed:quest:&lt;key&gt;:stock:lost</c>). With a trip still owed the call waits for that trip's end.
    /// </summary>
    /// <param name="errand">The errand whose end left the trip unowed.</param>
    private void ErrandPendingOutlived(string errand)
    {
        if (!_tripPending && _errandPending is { Wait: ErrandWait.Stock })
        {
            ErrandPendingDropped($"is lost (the errand {errand} ended and no trip is owed for the stock any more)");
        }
    }

    /// <summary>
    /// The short token of a drop, from the words its callers give (<c>TripEnded</c>: <c>made no visit (skipped=...)</c>, <c>ended in a death</c>, <c>failed</c>; <c>TripGivenUp</c>: <c>was given up</c>;
    /// <see cref="ErrandStocksFirst"/> and <see cref="ErrandHomeFirst"/>: <c>was replaced ...</c>; <see cref="ErrandPendingOutlived"/>: <c>is lost ...</c>): <c>no-visit</c>, <c>death</c>, <c>failed</c>, <c>given-up</c>, <c>replaced</c>,
    /// <c>lost</c>; any other words are tokenised whole, so a new caller's drop is still named.
    /// </summary>
    private static string StockDropToken(string what) =>
        what.StartsWith("made no visit", StringComparison.Ordinal) ? "no-visit"
        : what == "ended in a death" ? "death"
        : what == "was given up" ? "given-up"
        : what == "failed" ? "failed"
        : what.StartsWith("was replaced", StringComparison.Ordinal) ? "replaced"
        : what.StartsWith("is lost", StringComparison.Ordinal) ? "lost"
        : JourneyVerdict.Token(what);
}
