using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The body recovery (<see cref="BodyRecovery"/>): after a death she goes for her body first; a failed try is followed by the vitae burn (<see cref="VitaeBurn"/>, which now comes after the first try, not before) and one more
/// try; two failed tries stop the run by <see cref="BodyLostStop"/>. No count of deaths stops her. A newer body found while an older one is owed waits behind it.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The run's stop when two tries at her body have not got it back.</summary>
    public const string BodyLostStop = "body-lost";

    private readonly List<VitaeOwed> _bodyQueue = [];
    private VitaeOwed? _bodyPendingQueue; // a newer body deferred behind the owed one: handed to the queue when its station ends
    private bool _bodyStop;
    private DeathFacts? _bodyTryFacts; // the owed body of the try that is running: the older one when she dies on its trip
    private bool _bodyRetryNow; // off the ladder's climb the cycle's check never runs, so the second try follows the first at once

    /// <summary>The rung below her own that the burn hunts, or null (the first rung, a ground not on the ladder, or no hunting ground below): then nothing is held.</summary>
    private LadderRung? BurnRungBelow()
    {
        if (!LadderClimb || _rung is not { } rung || !(string.Equals(rung.GroundKey, _ground.Key, StringComparison.Ordinal) || rung.Alternates.Any(a => string.Equals(a.GroundKey, _ground.Key, StringComparison.Ordinal))))
        {
            return null;
        }

        var ladder = _ladder ??= LadderLoader.WarMage;
        var index = IndexOfRung(ladder, rung.Key);
        return index <= 0 || rung.Band.From <= 1 ? null : ladder.Rungs.Take(index).LastOrDefault(r => r.GroundKey is { } g && !string.Equals(g, _ground.Key, StringComparison.Ordinal) && GroundCatalog.TryGet(g) is not null);
    }

    /// <summary>The handler's vitae-first question: the corpse is never put off for the vitae, so the answer is null (fetch now) except for a newer body while an older one is owed, which waits behind it.</summary>
    private string? DeferCorpseRule(IGameSessionView session, DeathFacts facts, double now)
    {
        var guid = facts.CorpseGuid;
        if (_bodyOpen && Burn.Owed is null && _bodyTryFacts is { } tried && guid != 0 && guid != tried.CorpseGuid)
        {
            return DiedOnTheTry(session, tried, facts);
        }

        if (_vitaeFetch)
        {
            return null; // the second try's own station
        }

        if (Burn.Owed is null)
        {
            if (!_bodyOpen)
            {
                _bodyTryFacts = facts;
                ReportBody(BodyEvent.Death, BodyTryEnd.None, "fetch", "the first death: her body first", guid, _tally.Deaths + 1, "items");
                _story.Add(_clock, AutopilotPlain.BodyFirstTry(_ground.Name));
            }

            return null;
        }

        if (!session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level) || level < 1 || guid == 0 || facts.CorpsePosition is not { } at || double.IsNaN(facts.DiedAt))
        {
            ReportBody(BodyEvent.Death, BodyTryEnd.None, "fetch", "no corpse is remembered (its guid, place or time)", guid, _tally.Deaths + 1, "items");
            return null;
        }

        _bodyPendingQueue = new VitaeOwed(_deathTally!, at.CellId, _ground.Key, _rung?.Key ?? string.Empty, level, facts.DiedAt);
        _vitaeDeferred = true;
        ReportBody(BodyEvent.Death, BodyTryEnd.None, "deferred", "an older body is owed first", guid, _tally.Deaths + 1, "items");
        _story.Add(_clock, AutopilotPlain.BodyDiedAgain(_ground.Name));
        return $"an older body (0x{Burn.Owed.Tally.LastCorpseGuid:X8}) is owed first; this one (0x{guid:X8}) waits behind it";
    }

    /// <summary>
    /// She died on a try's own trip: the older body stays owed and that try is a failed one (the burn, then the next try, or the stop after the second); the newer body waits behind it. The handler ends where the body stands.
    /// </summary>
    private string? DiedOnTheTry(IGameSessionView session, DeathFacts older, DeathFacts newer)
    {
        if (!session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level) || level < 1 || older.CorpsePosition is not { } olderAt || newer.CorpsePosition is not { } newerAt || double.IsNaN(newer.DiedAt) || _deathTally is null)
        {
            ReportBody(BodyEvent.Death, BodyTryEnd.None, "restart", "died on the way and no body is remembered: the newest is the one she goes for", newer.CorpseGuid, _tally.Deaths + 1, "items", tryRunning: true);
            return null;
        }

        _bodyPendingQueue = new VitaeOwed(_deathTally, newerAt.CellId, _ground.Key, _rung?.Key ?? string.Empty, level, newer.DiedAt);
        _vitaeDeferred = true;
        var answer = ReportBody(BodyEvent.Death, BodyTryEnd.None, "restart", "died on the way: the older body stays owed, the newer waits behind it", newer.CorpseGuid, _tally.Deaths + 1, "items", tryRunning: true);
        if (answer.Move == BodyMove.Stop)
        {
            _bodyStop = true;
        }
        else
        {
            var burn = answer;
            var below = burn.Hold ? BurnRungBelow() : null;
            Burn.Defer(new VitaeOwed(DeathTally.ForBody(older.CorpseGuid, older.CorpsePosition, older.DiedAt), olderAt.CellId, _ground.Key, _rung?.Key ?? string.Empty, level, older.DiedAt), below is not null);
            _vitaeOverLogged = false;
            _bodyTryFacts = null;
            if (!LadderClimb)
            {
                Burn.Release();
                _bodyRetryNow = true;
            }
            else
            {
                var left = EffectRules.VitaePercentage(EffectRules.VitaeValue(session.State.Self.Qualities));
                _story.Add(_clock, AutopilotPlain.BodyBurn(_ground.Name, AutopilotPlain.BodyWhy(BodyTryEnd.Aborted, null, diedOnTheWay: true), below?.GroundKey ?? _ground.Name, (int)left));
            }
        }

        _story.Add(_clock, AutopilotPlain.BodyDiedAgain(_ground.Name));
        return $"she died on the way to body 0x{older.CorpseGuid:X8}: it stays owed and the newer 0x{newer.CorpseGuid:X8} waits behind it";
    }

    /// <summary>The death station ended: the rule is asked about the try, and its answer sets the burn, the queue or the stop. The caller goes on to count the death.</summary>
    private void BodyActAtEnd(bool ok, string? why, string fields)
    {
        var corpse = Token(fields, "corpse_recovered");
        var abort = Token(fields, "trip_abort");
        if (!ok && DeathAnswer.Of(why, corpse, abort) is null)
        {
            return; // the station failed without an answer: its recovery enters it again, and the body is still owed
        }

        var end = BodyEndOf(corpse, abort);
        if (end == BodyTryEnd.None)
        {
            return; // a body deferred behind an older one (DeferCorpseRule) is not a try's end
        }

        var guid = _deathTally?.LastCorpseGuid ?? 0;
        var words = $"corpse_recovered={corpse ?? "n/a"} trip_abort={abort ?? "n/a"}";
        var answer = ReportBody(BodyEvent.TryEnded, end, "counted", words, guid, Int(fields, "deaths"), end is BodyTryEnd.NothingOwed or BodyTryEnd.CoinOnly ? "none" : "items");
        ActOnAnswer(answer, end, abort, Int(fields, "deaths") > 1);
    }

    private void ActOnAnswer(BodyAnswer a, BodyTryEnd end, string? abort, bool diedOnTheWay)
    {
        switch (a.Move)
        {
            case BodyMove.Burn:
                BodyBurn(end, abort, diedOnTheWay, a.Hold);
                break;
            case BodyMove.Stop:
                _bodyStop = true;
                break;
            case BodyMove.TryNow when _bodyQueue.Count > 0:
                var next = _bodyQueue[0];
                _bodyQueue.RemoveAt(0);
                Burn.Defer(next, hold: false);
                Burn.Release(); // taken at the cycle's check on its own ground, by the burn's usual road
                _bodyRetryNow = !LadderClimb;
                _bodyOpen = true;
                _bodyTries = 0;
                _story.Add(_clock, AutopilotPlain.BodySecondTry(_ground.Name, true));
                break;
            default:
                break;
        }
    }

    private void BodyBurn(BodyTryEnd end, string? abort, bool diedOnTheWay, bool hold)
    {
        if (_session is not { } session || _deathTally is not { } tally || DeathFacts.From(tally) is not { CorpsePosition: { } at } facts || double.IsNaN(facts.DiedAt)
            || !session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level) || level < 1)
        {
            _log.Warn(LogCategory, "death recovery: on: the try failed and no body is remembered (its place or time): no burn, no second try");
            return;
        }

        var below = hold ? BurnRungBelow() : null;
        Burn.Defer(new VitaeOwed(tally, at.CellId, _ground.Key, _rung?.Key ?? string.Empty, level, facts.DiedAt), below is not null);
        _vitaeDeferred = true;
        _vitaeOverLogged = false;
        var left = EffectRules.VitaePercentage(EffectRules.VitaeValue(session.State.Self.Qualities));
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"vitae burn: deferred after a failed try: the vitae is {left}% and the body 0x{tally.LastCorpseGuid:X8} in cell 0x{at.CellId:X8} is gone back for when it is gone, or by {Burn.Owed!.FetchBy:0} s on the session clock; {(below is null ? "no rung below is held: she hunts where the ladder puts her" : $"she hunts the rung below ({below.Key})")}"));
        if (!LadderClimb)
        {
            Burn.Release();
            _bodyRetryNow = true;
            _log.Info(LogCategory, "death recovery: on: this run is not the ladder's own climb: no burn, the second try follows at once");
            return;
        }

        _story.Add(_clock, AutopilotPlain.BodyBurn(_ground.Name, AutopilotPlain.BodyWhy(end, abort, diedOnTheWay), below?.GroundKey ?? _ground.Name, (int)left));
    }
}
