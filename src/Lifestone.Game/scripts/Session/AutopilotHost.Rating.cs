using System;
using Godot;
using Lifestone.Client.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

/// <summary>The game provides the DAT readers, scheduling and storage for live hunt selection.</summary>
public sealed partial class AutopilotHost
{
    private LiveHuntSelection? _selection;
    private RatingDesk? _ratingDesk;
    private bool _ratingRead;

    private void TickRating(GameSession session)
    {
        if (!_ratingRead)
        {
            _ratingRead = true;
            var automatic = LiveHuntSelection.Automatic(_jobOptions);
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

            if (options.Mode != RatingPlayMode.Off && _ratingDesk is { } desk && _jobOptions is { } job)
            {
                var steer = _hostOptions.SteerDirectory is { Length: > 0 } dir ? System.IO.Path.GetFullPath(dir) : null;
                _selection = new LiveHuntSelection(job, _logic, desk, GodotLogSink.Instance, TimeProvider.System,
                    steer is null ? null : new RatingFolder(steer), options.Mode);
                Log.Info(LogCategory, $"autopilot: rating={options.Mode} automatic={automatic} settings={job.GroundRules?.File ?? "defaults"}");
            }
        }

        if (_ratingDesk is { } shared)
        {
            OutfitScoreDesk.For(session.State).Rating = shared; // --outfit-score reads the same tables and maps
        }

        _selection?.Tick(session);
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
