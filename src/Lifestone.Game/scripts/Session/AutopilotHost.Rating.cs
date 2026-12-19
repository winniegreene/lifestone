using System;
using Godot;
using Lifestone.Client.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

/// <summary>
/// Connects the live rating desk to the run and its folders. Only the outfit search uses the
/// movement planner's thread. Dungeon ratings run independently (docs/rating.md, "In play").
/// </summary>
public sealed partial class AutopilotHost
{
    private RatingPlay? _rating;
    private RatingDesk? _ratingDesk;
    private RatedSwitch? _ratedSwitch;
    private string? _ratingOwn; // the ground she would otherwise set off for, as last read
    private bool _ratingRead;
    private string _lastHunt = string.Empty;

    private void TickRating(GameSession session)
    {
        if (!_ratingRead)
        {
            _ratingRead = true;
            var automatic = _jobOptions is { Job: AutopilotJob.LevelUp, Task.Kind: Lifestone.Client.Session.Contracts.AutopilotTaskKind.Job };
            var options = RatingPlayOptions.FromArguments(CommandLineArgument.ParseAll(_arguments ?? []), automatic);
            foreach (var error in options.Errors)
            {
                Log.Error(LogCategory, "autopilot: " + error);
            }

            if (_dats is { } desked)
            {
                _ratingDesk = new RatingDesk(desked, new RatingFolder(ProjectSettings.GlobalizePath("user://rating/maps")), _account ?? string.Empty, GodotLogSink.Instance,
                    _thinking.Run, TimeProvider.System);
            }

            if (options.Mode != RatingPlayMode.Off && _ratingDesk is { } desk)
            {
                var steer = _hostOptions.SteerDirectory is { Length: > 0 } dir ? System.IO.Path.GetFullPath(dir) : null;
                _rating = new RatingPlay(options.Mode, desk, steer is null ? null : new RatingFolder(steer), GodotLogSink.Instance, TimeProvider.System)
                {
                    Experience = _jobOptions?.GroundExperience,
                    GeneratedGiven = GeneratedGrounds.Available,
                    GatesIgnored = _jobOptions?.GroundRules?.GatesIgnored == true,
                    Held = (key, level) => _logic.Scenario?.RatingRefusal(key, level),
                };
                if (_jobOptions is { } job)
                {
                    _ratedSwitch = new RatedSwitch(options.Mode, job.Leases, GodotLogSink.Instance) { GatesIgnored = job.GroundRules?.GatesIgnored == true };
                    if (automatic)
                    {
                        job.FirstPick.Arm(GodotLogSink.Instance, _rating.AskStart); // her own ladder's first departure from town waits for the start pick
                    }
                }

                Log.Info(LogCategory, $"autopilot: the rating in play is {options.Mode.ToString().ToLowerInvariant()}: the grounds are rated at the run's start and at each buff cycle off the game thread (rating-pick lines); the maps are kept in {ProjectSettings.GlobalizePath("user://rating/maps")}; {(options.Mode == RatingPlayMode.On ? "she switches ground by herself at a departure from town (rating-switch lines), and her first departure waits for the start pick" : "nothing she does changes")}; generated grounds: {(_hostOptions.GroundsDirectory is { Length: > 0 } given ? "from " + given : "automatic discovery")}; never picked: {(_jobOptions?.GroundRules is { } read ? $"every ground that is not auto at her level in {read.File}" : "none named (no settings file read)")}");
            }
        }

        if (_ratingDesk is { } shared)
        {
            OutfitScoreDesk.For(session.State).Rating = shared; // --outfit-score reads the same tables and maps
        }

        if (_rating is not { } rating || _logic.Scenario is not { } scenario)
        {
            return;
        }

        // Under her own switch the sums are weighed against the ground her own rung choice names, so the margin is re-based when her level opens a new rung.
        var switched = _ratedSwitch?.Lease is { Steers: true };
        _ratingOwn = switched ? scenario.RungDisplacedGround ?? _ratingOwn ?? scenario.Ground.Key : scenario.Ground.Key;
        var place = AutopilotScenario.Classify(session.State, scenario.Ground);
        var home = place == AutopilotPlace.Home;
        var ordered = !switched && _jobOptions?.Leases.Steering is not null;
        if (place == AutopilotPlace.Ground && !ordered)
        {
            _lastHunt = scenario.Ground.Key;
            rating.AskStart(); // a reconnect in the field has no first departure to trigger the sums
        }

        rating.Tick(session.State, session.Clock.Now, scenario.BuffCycles, _ratingOwn, home, ordered, _lastHunt);
        var last = rating.Last;
        if (home && last is null)
        {
            _jobOptions?.FirstPick.Invalidate();
        }

        _ratedSwitch?.Tick(new RatedSwitchNow(last, scenario.Ground.Key, _ratingOwn, AutopilotHostLogic.LevelOf(session), home, _jobOptions is { Job: AutopilotJob.LevelUp, Task.Kind: Lifestone.Client.Session.Contracts.AutopilotTaskKind.Job }, scenario.Order, scenario.AskOrder, scenario.CancelOrder, rating.RateAgain));
        if (last is not null)
        {
            _jobOptions?.FirstPick.Picked(last); // after her switch read it: an order the pick asks is in the run's hand before the departure goes on
        }
    }
}

/// <summary>The rating's files in one folder of the disk: a write is a temporary file, then a move over the old one.</summary>
public sealed class RatingFolder(string folder) : IRatingStore
{
    /// <inheritdoc/>
    public string? Read(string name) => System.IO.Path.Combine(folder, name) is var path && System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;

    /// <inheritdoc/>
    public void Write(string name, string text)
    {
        System.IO.Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, name);
        System.IO.File.WriteAllText(path + ".tmp", text);
        System.IO.File.Move(path + ".tmp", path, overwrite: true);
    }
}
