using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The run's failed objectives (docs/session.md section 213): a quest errand or a villa step that failed is set aside for one buff cycle on the session clock (<see cref="SetAsides"/>), never for the run. Each tick
/// hands back the ones whose time has passed, in one line each, and their own rules weigh them again. A restart and a re-seat carry the time left and the counts.
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly SetAsides _aside = new();
    private IReadOnlyList<SetAsideCarry>? _seatAside; // a re-seat's set-asides, taken at the first tick: the seat is applied before the clock is read

    /// <summary>The set-asides a re-seat carried are taken on this run's clock, once.</summary>
    private void AsideSeated()
    {
        if (_seatAside is { } carried)
        {
            _seatAside = null;
            AsideCarried(carried, "carried by the re-seat");
        }

        if (_seatWalks is { } walks)
        {
            _seatWalks = null;
            ErrandWalksCarried(walks, "carried by the re-seat");
        }
    }

    /// <summary>True while the quest <paramref name="key"/> is set aside after a failure.</summary>
    private bool AsideNow(string key) => _aside.Stands(key, _clock);

    /// <summary>The standing set-aside of <paramref name="key"/> in a log's words, or <c>not set aside</c>.</summary>
    private string AsideText(string key) => _aside.Standing(key, _clock)?.Text(_clock) ?? "not set aside";

    /// <summary>Every set-aside standing now, by key, in a log's words: what <see cref="AutopilotQuestRule.LadderCalls"/> reads.</summary>
    private IReadOnlyDictionary<string, string> QuestsAside => _aside.Texts(_clock);

    /// <summary>The villa steps set aside now, each in a log's words: what the villa schedule reads.</summary>
    private IReadOnlyDictionary<VillaStep, string> VillaAside()
    {
        var steps = new Dictionary<VillaStep, string>();
        foreach (var step in Enum.GetValues<VillaStep>())
        {
            if (step != VillaStep.None && _aside.Standing(SetAsides.VillaKey(VillaSchedule.Name(step)), _clock) is { } aside)
            {
                steps[step] = aside.Text(_clock);
            }
        }

        return steps;
    }

    /// <summary>The objective <paramref name="key"/> failed by <paramref name="stop"/>: set aside from now for one buff cycle, with its sentence for the story.</summary>
    /// <param name="key">The objective's key.</param>
    /// <param name="stop">The failure's stop name.</param>
    /// <param name="plain">The story's sentence from the objective's words and the minutes left, when the failure has its own why; null: <see cref="AutopilotPlain.SetAsideFor"/>.</param>
    /// <param name="gated">True when a portal on its way asks a quest she does not hold: it stands until the quest is seen held (<see cref="GateWatch"/>), not for a buff cycle.</param>
    private SetAside SetAsideNow(string key, string stop, Func<string, int, string>? plain = null, bool gated = false)
    {
        var aside = gated ? _aside.FailGated(key, stop, _clock) : _aside.Fail(key, stop, _clock);
        _story.Add(_clock, GemGivenUp(key) ?? (plain ?? (gated ? (what, _) => AutopilotPlain.PortalNeedsQuestUnnamed(what) : AutopilotPlain.SetAsideFor))(AsidePlain(key), aside.MinutesLeft(_clock)));
        return aside;
    }

    private readonly Dictionary<string, string> _gateFlags = new(StringComparer.Ordinal); // gated key -> the quest its portal asks
    private readonly Dictionary<string, int> _gateAskedAt = new(StringComparer.Ordinal); // gated key -> TripsMade when its quest was last asked
    private ToolHandle<QuestResult>? _gateAsk;
    private string? _gateAskKey;

    /// <summary>
    /// A gated set-aside stands until its quest is seen held: once a trip, in a town trip's boundary, the server's <c>quest has</c> (a read) is asked for it, and one answer of held hands it back in one line.
    /// A re-seat carries a gated key for one buff cycle only (<see cref="SetAsides.Carry"/>), and the next failure sets it aside again.
    /// </summary>
    private void GateWatch(bool ask)
    {
        if (_gateAsk is { } pending)
        {
            if (pending.Outcome is not { } outcome)
            {
                return; // the tool's own limit (ActionPolicy.ToolSeconds) ends the wait
            }

            var key = _gateAskKey!;
            _gateAsk = null;
            if (outcome.Kind == ActionOutcomeKind.Confirmed && pending.Result is { Held: true } held)
            {
                if (_aside.Release(key))
                {
                    _log.Info(LogCategory, $"autopilot set-aside: key={key}: the quest {held.Name} its portal asks is held (`quest has`)");
                }
            }
            else
            {
                _log.Info(LogCategory, $"autopilot set-aside: key={key}: the quest its portal asks is not held ({(outcome.Kind == ActionOutcomeKind.Confirmed ? "`quest has` says no" : "`quest has` was not confirmed: " + outcome.Kind)}): it stays set aside");
            }
        }

        if (!ask || _gateAsk is not null || _session is not { } session)
        {
            return;
        }

        foreach (var gated in _aside.GatedNow)
        {
            if (_gateFlags.TryGetValue(gated.Key, out var flag) && _gateAskedAt.GetValueOrDefault(gated.Key, -1) != TripsMade)
            {
                _gateAskedAt[gated.Key] = TripsMade;
                _gateAskKey = gated.Key;
                _gateAsk = session.Tools.HasQuest(flag, ActionSource.Automation);
                return;
            }
        }
    }

    /// <summary>The villa step <paramref name="step"/> failed by <paramref name="stop"/>: set aside as a quest is. A wanted house that belongs to somebody else is waited for the same way, and is told as that.</summary>
    private SetAside VillaSetAside(VillaStep step, string stop) => SetAsideNow(
        SetAsides.VillaKey(VillaSchedule.Name(step)),
        stop,
        VillaHouseWanted is { } house && stop.EndsWith(":" + VillaPurchaseStation.HouseOwned, StringComparison.Ordinal) ? (_, minutes) => AutopilotPlain.VillaTaken(house, minutes) : null);

    /// <summary>
    /// Each tick: every set-aside whose buff cycle has passed is handed back, in one line with its failure count, and weighed again as if fresh: the cycle's check may start its errand again, and the walk tries and the
    /// kill task's tries count from nothing.
    /// </summary>
    private void AsideWatch()
    {
        GateWatch(ask: false);
        foreach (var back in _aside.TakeBack(_clock))
        {
            _again.Forget(back.Key);
            _errandWalkFails.Remove(back.Key);
            _killTaskTries.Remove(back.Key);
            _finishWorkHeld.Clear();
            if (_session is { } session && QuestOf(back.Key)?.Specializes is { } gem && GemPassedOver(session, gem.Skill) is { } passed)
            {
                _log.Info(LogCategory, $"autopilot set-aside: key={back.Key}: not weighed again in this run: {passed}");
                continue;
            }

            if (QuestGated(back.Stop))
            {
                _log.Info(LogCategory, $"autopilot set-aside: key={back.Key}: the quest its portal asks is held since {back.Stop} (failure {back.Failures} of this run): it is weighed again by its own rules");
            }
            else
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: key={back.Key}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {back.Stop} (failure {back.Failures} of this run): it is weighed again by its own rules"));
            }
            if (!WaitsForVitae(back.Key))
            {
                _story.Add(_clock, AutopilotPlain.TryingAgain(AsidePlain(back.Key)));
            }
        }
    }

    /// <summary>
    /// Each tick, beside <see cref="AsideWatch"/>: the give-ups the stations keep run on the same rule. A ground given up (<see cref="ApproachHolds.GiveUp"/>), and a town stock ware (the buff bot's fee among them) whose stops failed, are
    /// handed back after one buff cycle, in one line each, and tried again as if fresh; a ware newly set aside gets its sentence.
    /// </summary>
    private void StationAsideWatch()
    {
        foreach (var (ground, why, kind) in _options.ApproachHolds.TakeBack())
        {
            _approachLogged.Remove(ground);
            _approachReported.Remove(ground + "|over-report");
            var released = new List<string>();
            foreach (var rung in (_ladder ??= _options.RoleLadder).Rungs.Where(r => r.GroundKey == ground || r.Alternates.Any(a => a.GroundKey == ground)))
            {
                if (_options.ApproachHolds.Release(rung.Key))
                {
                    released.Add(rung.Key);
                }
            }

            _options.ApproachHolds.Release(ground);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: crossing={ground}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since the crossing was given up ({why}): the next way out weighs it again{(released.Count == 0 ? string.Empty : "; the hold of " + string.Join(", ", released) + " is released")}"));
            _story.Add(_clock, AutopilotPlain.TryingAgain(GroundPlain(ground, kind)));
        }

        foreach (var (ground, why, minutes, kind) in _options.ApproachHolds.SetAsideNews())
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: crossing={ground}: the crossing is given up for one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) and weighed again in {minutes} min: {why}"));
            if (!OrderRetries(ground))
            {
                _story.Add(_clock, AutopilotPlain.SetAsideFor(GroundPlain(ground, kind), minutes)); // an order that tries again says so in its own sentence (LeaseGoesOn): "trying again in 45 minutes" is not true of it
            }

            CalibrationMiss(ground); // a give-up that no failure path of the scenario has noted yet (a walk's, a lost race's): the miss is logged once, whoever comes first
        }

        if (_session is { } session)
        {
            PackNewsWatch(session.State);
        }

        foreach (var ware in _context.Facts.TownStockSetAsideNews())
        {
            _story.Add(_clock, AutopilotPlain.SetAsideFor(WarePlain(ware), ware.Minutes));
        }

        foreach (var ware in _context.Facts.TownStockTakeBack())
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot set-aside: town-stock={ware.Wcid}{(ware.Name is null ? string.Empty : " (" + ware.Name + ")")}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since its {ware.Stops} failed stops ({ware.Why}): the next way out tries the stop again, its count from nothing"));
            _story.Add(_clock, AutopilotPlain.TryingAgain(WarePlain(ware)));
        }
    }

    private static string CrossingPlain(string ground) => "the way to " + (GroundCatalog.TryGet(ground)?.Name ?? "her next hunting ground");

    /// <summary>A ground that failed her in a player's words: the hunt there when she failed on it, else the way to it.</summary>
    private static string GroundPlain(string ground, GroundFailure kind) =>
        kind.OnTheGround() ? "the hunt at " + (GroundCatalog.TryGet(ground)?.Name ?? "her hunting ground") : CrossingPlain(ground);

    private static string WarePlain(TownStockAside ware) => ware.Name is null ? "a supply stop" : "the stop to buy " + ware.Name;

    private readonly HashSet<string> _asideVitaeNoted = new(StringComparer.Ordinal);

    /// <summary>
    /// Why the objective <paramref name="key"/> is not started yet after her death in it, or null: its last failure of this run was a death (its stop ends <c>:death</c>) and vitae is still on her
    /// (<see cref="EffectRules.VitaeValue"/> under 1). The set-aside has passed and its rules weigh it again; this check before keeps a place that killed her from being walked into weaker than she was, death after
    /// death. It is asked again at each call, and starts when the vitae is gone. It logs nothing.
    /// </summary>
    private string? AsideWaitsForVitae(IGameSessionView session, string key)
    {
        if (_aside.Last(key) is not { } last || !last.Stop.EndsWith(":death", StringComparison.Ordinal))
        {
            return null;
        }

        var vitae = EffectRules.VitaeValue(session.State.Self.Qualities);
        return vitae < 1f
            ? string.Create(CultureInfo.InvariantCulture, $"she died in it ({last.Stop}, failure {last.Failures} of this run) and her vitae is {EffectRules.VitaePercentage(vitae)}%: it starts when the vitae is gone")
            : null;
    }

    /// <summary>True when <paramref name="key"/> waits for her vitae (<see cref="AsideWaitsForVitae"/>): logged and told once for each death of the key, a WARN from its second.</summary>
    private bool WaitsForVitae(string key)
    {
        if (_session is not { } session || AsideWaitsForVitae(session, key) is not { } wait)
        {
            return false;
        }

        var failures = _aside.Failures(key);
        if (_asideVitaeNoted.Add(key + ":" + failures.ToString(CultureInfo.InvariantCulture)))
        {
            var line = $"autopilot set-aside: key={key}: check before: {wait}; the caller's way goes on and the next call asks again";
            if (failures >= 2)
            {
                _log.Warn(LogCategory, line);
            }
            else
            {
                _log.Info(LogCategory, line);
            }

            _story.Add(_clock, AutopilotPlain.WaitsToRecover(AsidePlain(key)));
        }

        return true;
    }

    /// <summary>The set-asides a restart or a re-seat brought (<paramref name="carried"/>), taken with the time each has left, one line each.</summary>
    /// <param name="carried">The carried set-asides, or null.</param>
    /// <param name="by">How they came (the hand-over, the re-seat), for the line.</param>
    /// <param name="elapsed">The seconds of this clock gone since the carry was taken; 0 when it was taken now.</param>
    private void AsideCarried(IReadOnlyList<SetAsideCarry>? carried, string by, double elapsed = 0)
    {
        var known = new List<SetAsideCarry>();
        foreach (var c in carried ?? [])
        {
            if (SetAsides.VillaStepOf(c.Key) is { } name && !Enum.GetValues<VillaStep>().Any(s => s != VillaStep.None && VillaSchedule.Name(s) == name))
            {
                _log.Warn(LogCategory, $"villa: {by}: the set-aside step '{name}' ({c.Stop}) names no villa step: not carried");
                continue;
            }

            known.Add(c);
        }

        foreach (var aside in _aside.Restore(known, _clock, elapsed))
        {
            _log.Info(LogCategory, $"autopilot set-aside: key={aside.Key}: failed earlier in this process run, {by}: {aside.Text(_clock)}");
        }
    }

    /// <summary>The objective in a player's words: <c>the Atlan wand</c>, <c>the hand-in for the villa's writs</c>.</summary>
    private string AsidePlain(string key)
    {
        if (SetAsides.VillaStepOf(key) is { } step)
        {
            return AutopilotPlain.VillaStepWords(step);
        }

        if (string.Equals(key, FinishErrand?.Key, StringComparison.Ordinal))
        {
            return FinishRule.PlainOf(FinishWeapon);
        }

        if (string.Equals(key, RollSpendKey, StringComparison.Ordinal))
        {
            return "the training for " + FinishRule.PlainOf(FinishWeapon);
        }

        if (string.Equals(key, LevelUpSpendKey, StringComparison.Ordinal))
        {
            return "the training at her level-up";
        }

        if (string.Equals(key, FocusReplaceKey, StringComparison.Ordinal))
        {
            return "the replacement of her lost focus";
        }

        if (WritFacts.Caves.Any(c => c.QuestKey == key))
        {
            return "a stone for the villa's writs";
        }

        var name = QuestOf(key)?.Name;
        return _options.KillTasks.Any(t => t.Key == key) ? (name is null ? "a kill task" : "the kill task " + name) : name is null ? "a quest" : "the quest " + name;
    }
}
