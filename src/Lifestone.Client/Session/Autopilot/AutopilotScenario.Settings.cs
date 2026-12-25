using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What her settings file's <c>[Settings]</c> make the run do (docs/session.md section 220, "In play"): <c>restock</c> over the counters' stock verdicts (<see cref="RestockInPlace"/>, <see cref="RestockGrantFrame"/>).
/// <c>gates</c> is read by the rung owner and the rating (<see cref="AutopilotGroundRules.GatesIgnored"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    private RestockGrant? _restockGrant;

    private void SetJourneySettings()
    {
        var settings = _options.GroundRules?.Settings;
        _context.Facts.KojiPortals = KojiPortalRule.On(_options.KojiPortals, settings?.KojiPortals);
        _context.Facts.IndoorTargetBand = settings?.IndoorTargetBand ?? IndoorTargetBandMode.Off;
        _context.Facts.PackSlotsKeptFree = settings?.PackSlotsKeptFree;
        _context.Facts.ApproachReportOnly = _options.RungHoldsReportOnly;
    }

    private void SetSessionSettings(GameState state)
    {
        if (_options.CharacterPolicy is { } policy)
        {
            state.Policy = policy;
        }

        if (_options.GroundRules is { } rules)
        {
            state.OwnerFigures = rules.Figures;
            var level = state.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var at) ? at : 0;
            SalvageGoals.For(state).State(SalvageGoals.ModeAt(rules.Settings.Salvage, rules.Settings.SalvageFromLevel, level), rules.SalvageWants);
        }
    }

    private void ApplyTuning(AutopilotTuning tuning, FightScenario? active)
    {
        var buff = tuning.Apply(_options.Buff!);
        var load = _options.HourLoad with { On = tuning.For(AutopilotSettingsFile.HourLoadKey)?.HourLoad ?? _options.HourLoad.On };
        _options = _options with { Buff = buff, HourLoad = load };
        _context.Facts.Buff = _buffOptions = buff;
        if (_session is { } session)
        {
            BuffPasses.For(session.State).Retune(tuning);
        }
        JourneyStations.Retune(_factory, tuning);
        _context.Facts.Retune(tuning);
        _context.Keeper?.Retune(tuning);
        _context.Facts.KillLoot = _options.LootOn ? Lifestone.Client.Session.Fighter.LootRules.Default : null;
        _context.Facts.VisitScrolls = _options.VisitScrolls && _options.Job == AutopilotJob.LevelUp;
        _context.Facts.LightTownStock = _options.LightTownStock;
        _manaWatch.Memory.ChargesAtOnce = _options.ManaChargesAtOnce;
        HourLoad?.SetEnabled(load.On);
        active?.Retune(tuning);
    }

    private bool ReadBetweenFights(IGameSessionView session, FightScenario fight) =>
        !_deathSeen && _stopAsked is null && _finalStop is null && _keeperBack is null &&
        !_survivalHeld && !_survivalKeeper && !_survivalModeBack && _context.Keeper?.Busy != true &&
        session.State.Self.Travel == SelfTravel.Present && ReadSettings(session, lull: true, active: fight);

    // Refresh all consumers in the same decision, without replacing the current station or job.
    private bool ReadSettings(IGameSessionView session, bool lull = false, FightScenario? active = null)
    {
        var previous = _options.SettingsLive?.Tuning;
        if (_options.SettingsLive is not { HasPending: true } live ||
            live.ApplyPending(_log, LogCategory, lull, out var fromChat, _ground.Key,
                atHome: !lull && !_deathSeen && session.State.Self.Travel == SelfTravel.Present && Classify(session.State, _ground) == AutopilotPlace.Home) is not { } rules)
        {
            return false;
        }

        if (live.Tuning is { } tuning && !ReferenceEquals(previous, tuning))
        {
            if (previous?.For(AutopilotSettingsFile.StopAtLevelKey)?.StopAtLevel != tuning.For(AutopilotSettingsFile.StopAtLevelKey)?.StopAtLevel)
            {
                _levelStopDue = false;
                _finishStartRead = false;
                _finish = null;
            }

            ApplyTuning(tuning, active);
            _wardrobeState = null;
            BindWardrobe(session);
        }

        _options.FirstPick.Invalidate();
        _ladder = rules.Ladder;
        SetJourneySettings();
        SetSessionSettings(session.State);
        if (FightCastChance(_options) is { } cast)
        {
            Wardrobe.For(session.State).StateKeepCastChance(cast.Chance, cast.Source);
        }

        var noted = rules.NoteHolds(_options.ApproachHolds);
        if (noted.Count > 0)
        {
            _log.Info(LogCategory, $"autopilot settings: grounds held by {rules.File}: {string.Join(",", noted)}");
        }

        if (fromChat)
        {
            live.ConfirmReload();
        }

        return true;
    }

    /// <summary>The grant in place running now, or null (the tests).</summary>
    internal RestockGrant? RestockGrantRunning => _restockGrant;

    /// <summary>
    /// The <c>restock</c> word over a stock verdict that would call a trip (<see cref="AutopilotRestockRule.Decide"/>, the character's policy read again live). True when the word took it, so no trip is called: <c>stop</c> asks the
    /// run's stop by name (<see cref="AutopilotRestockRule.StopName"/>), made at the next safe point as every stop rule is; <c>grant</c> starts a top-up in place (<see cref="RestockGrantFrame"/>), or waits for the one running.
    /// False: the trip, as without a settings file.
    /// </summary>
    private bool RestockInPlace(IGameSessionView session, LogisticsVerdict verdict)
    {
        if (_options.GroundRules is not { } rules || !(verdict.IsTrip || verdict.IsStop))
        {
            return false;
        }

        var move = AutopilotRestockRule.Decide(rules.Restock, verdict, session.State.Policy.CheatFree, out var line);
        if (move == RestockMove.Trip)
        {
            if (line is not null && _restockSaid != line)
            {
                _restockSaid = line;
                _log.Warn(LogCategory, line);
            }

            return false;
        }

        if (_restockGrant is { State: RestockGrantState.Waiting or RestockGrantState.Ready } || _restockQueue.Count > 0)
        {
            return true; // one grant at a time: the counters ask again after it
        }

        var stock = verdict.Line!;
        _log.Warn(LogCategory, line!);
        if (move == RestockMove.Stop)
        {
            _stopAsked ??= AutopilotRestockRule.StopName(stock);
            _story.Add(_clock, AutopilotPlain.RestockStops(stock.Name));
            return true;
        }

        _restockGrant = new RestockGrant(stock);
        RestockGrantFrame(session);
        return true;
    }

    private string? _restockSaid;

    /// <summary>
    /// Each frame: the grant in place one step on, check, act, check (<see cref="RestockGrant.Step"/>): the count of the line's weenie read, the server mod's item verb asked for the shortfall, the count read again. Done, it is said on
    /// the screen; failed after its one recovery, the run's stop is asked by name (<see cref="AutopilotRestockRule.GrantFailedPrefix"/>).
    /// </summary>
    private void RestockGrantFrame(IGameSessionView session)
    {
        if (_restockGrant is null or { State: RestockGrantState.Done } && _restockQueue.Count > 0)
        {
            _restockGrant = _restockQueue.Dequeue(); // the start's next line (GrantAtStart): one grant at a time
        }

        if (_restockGrant is not { } grant || grant.State is RestockGrantState.Done or RestockGrantState.Failed)
        {
            return;
        }

        var said = grant.Step(_clock, HeldCountOf(grant.Line.Wcid), n => session.Tools.SpawnItem(grant.Line.Wcid, n, ActionSource.Automation));
        if (said is not null)
        {
            _log.Info(LogCategory, said);
        }

        if (grant.State == RestockGrantState.Done && grant.Asks > 0)
        {
            _story.Add(_clock, AutopilotPlain.RestockGranted(grant.Line.Name, HeldCountOf(grant.Line.Wcid)));
        }
        else if (grant.State == RestockGrantState.Failed)
        {
            _restockQueue.Clear(); // the run stops by the grant's name
            _stopAsked ??= grant.Stop;
            _story.Add(_clock, AutopilotPlain.RestockGrantFailed(grant.Line.Name));
        }
    }

    private readonly Queue<RestockGrant> _restockQueue = new();

    /// <summary>
    /// The start audit's supplies under <c>restock = grant</c> (<see cref="AutopilotRestockRule.AtStart"/>, the character's policy read again live), or null for any other word and for a cheat-free character, whose audit runs as it
    /// always has. Each line it names is topped up in place, one grant at a time (<see cref="RestockGrantFrame"/>), and a burden over the line is said and calls no trip.
    /// </summary>
    private RestockStart? GrantAtStart(IGameSessionView session, KitReading kit, TopUpReading topUp)
    {
        if (_options.GroundRules is not { Restock: AutopilotRestock.Grant } rules)
        {
            return null; // a cheat-free character's rules already read grant as trip (AutopilotGroundRules.Restock)
        }

        var state = session.State;
        var counters = TripReader;
        var start = AutopilotRestockRule.AtStart(rules.Restock, state.Policy.CheatFree, kit.Verdict, AutopilotRestockRule.StartLines(counters), topUp.Applies ? topUp.Short : [], kit.FloorShort, PackBudgetRead.Fit(state, _ground, counters, StockFitRule.GameSlowsPercent));
        if (start is null)
        {
            return null;
        }

        foreach (var g in start.Grants)
        {
            _log.Warn(LogCategory, AutopilotRestockRule.StartGrantLine(g));
            _restockQueue.Enqueue(new RestockGrant(g.Line, g.Target));
        }

        if (start.Burden is { } burden)
        {
            _log.Warn(LogCategory, StartupAudit.Line("kit", $"{burden} at the start", "none: restock = grant makes no trip at the start: her supplies are sized under the line (StockFitRule), and the fight's counters judge the burden as mid-hunt"));
        }

        RestockGrantFrame(session);
        return start;
    }
}
