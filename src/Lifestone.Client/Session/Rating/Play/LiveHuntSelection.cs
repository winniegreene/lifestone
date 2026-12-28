using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Rating;

/// <summary>Runs one selection policy across the game and headless hosts, including moves between rungs.</summary>
public sealed class LiveHuntSelection
{
    private readonly AutopilotOptions _job;
    private readonly AutopilotHostLogic _logic;
    private readonly RatingPlay _rating;
    public RatingPlay.Report? LatestReport => _rating.LatestReport;
    private readonly RatedSwitch _switch;
    private readonly bool _automatic;
    private AutopilotGroundRules? _rules;
    private string? _ratingOwn;
    private string _lastHunt = string.Empty;

    /// <summary>Bind the live sheet, entry rules, switch and fight plan to the same job.</summary>
    public LiveHuntSelection(AutopilotOptions job, AutopilotHostLogic logic, RatingDesk desk, ILogSink log, TimeProvider clock,
        IRatingStore? reports = null, RatingPlayMode diagnosticMode = RatingPlayMode.Off)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(desk);
        _job = job;
        _logic = logic ?? throw new ArgumentNullException(nameof(logic));
        _automatic = Automatic(job);
        var mode = _automatic ? RatingPlayMode.On : diagnosticMode;
        _rules = job.GroundRules;
        var ignored = _rules?.GatesIgnored == true;
        _rating = new RatingPlay(mode, desk, reports, log, clock)
        {
            Experience = job.GroundExperience,
            GeneratedGiven = GeneratedGrounds.Available,
            GatesIgnored = ignored,
            Buff = job.Buff ?? new Mage.BuffOptions(),
            AsksBuffBot = job.BuffBot,
            Held = (key, level) => _logic.Scenario?.RatingRefusal(key, level),
        };
        _switch = new RatedSwitch(mode, job.Leases, log) { GatesIgnored = ignored };
        if (_automatic)
        {
            job.FirstPick.Arm(log, _rating.AskStart, _rating.RateAgain);
        }
    }

    /// <summary>Only ordinary level-up jobs can choose their own destination.</summary>
    public static bool Automatic(AutopilotOptions? job) => job is { Job: AutopilotJob.LevelUp, Task.Kind: AutopilotTaskKind.Job };

    /// <summary>Read the current run after its dial tick. The order must be queued before the departure is released.</summary>
    public void Tick(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_logic.Scenario is not { } scenario)
        {
            return;
        }

        // Withhold picks from the previous rules or catalog, including a pass still on the worker.
        if (!ReferenceEquals(_rules, _job.GroundRules))
        {
            _rules = _job.GroundRules;
            _rating.GeneratedGiven = GeneratedGrounds.Available;
            _switch.GatesIgnored = _rating.GatesIgnored = _rules?.GatesIgnored == true;
            _rating.RateAgain();
        }

        // Under her own switch the sums are weighed against the ground her own rung choice names, so the margin is re-based when her level opens a new rung.
        var switched = _switch.Lease is { Steers: true };
        _ratingOwn = switched ? scenario.RungDisplacedGround ?? _ratingOwn ?? scenario.Ground.Key : scenario.Ground.Key;
        var place = AutopilotScenario.Classify(session.State, scenario.Ground);
        var home = place == AutopilotPlace.Home;
        var ordered = !switched && _job.Leases.Steering is not null;
        if (place == AutopilotPlace.Ground && !ordered)
        {
            _lastHunt = scenario.Ground.Key;
            _rating.AskStart(); // a reconnect in the field has no first departure to trigger the sums
        }

        _rating.Tick(session.State, session.Clock.Now, scenario.BuffCycles, _ratingOwn, home, ordered, _lastHunt);
        var last = _rating.Last;
        if (_automatic && home && last is null)
        {
            _job.FirstPick.Invalidate();
        }

        _switch.Tick(new RatedSwitchNow(last, scenario.Ground.Key, _ratingOwn, AutopilotHostLogic.LevelOf(session), home, _automatic, scenario.Order, scenario.AskOrder, scenario.CancelOrder, _rating.RateAgain));
        scenario.EarlierTrip = place == AutopilotPlace.Ground ? _switch.EarlierTrip : null;
        if (_automatic && last is not null)
        {
            _job.FirstPick.Picked(last); // after her switch read it: an order the pick asks is in the run's hand before the departure goes on
        }
    }
}
