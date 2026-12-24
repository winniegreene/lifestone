using System.Globalization;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What <see cref="AutopilotSettingsLive.Set"/> did: the edit, and the revision the file is at after it.</summary>
/// <param name="Edit">The edit: its new text, or its refusal by name.</param>
/// <param name="Revision">The file's revision after it (<see cref="AutopilotSettingsLive.Revision"/>).</param>
/// <param name="Written">True when the file was written: the edit stands, changed the text, and was no dry run.</param>
public sealed record AutopilotSettingsSet(AutopilotSettingsEdit Edit, long Revision, bool Written);

/// <summary>
/// The character's active rules and the last validated edit waiting for a safe point. A disk edit
/// after the request must never change what the player approved. The host owns the file location.
/// </summary>
public sealed class AutopilotSettingsLive
{
    private readonly Func<string?> _read;
    private readonly Action<string> _write;
    private readonly IReadOnlySet<string> _catalog;
    private readonly IReadOnlySet<string> _quests = AutopilotSettingsFile.QuestKeys();
    private readonly Func<AutopilotSettings, AutopilotGroundRules> _rules;
    private readonly Lock _gate = new();
    private AutopilotGroundRules _current;
    private sealed record Pending(AutopilotGroundRules Rules, IReadOnlyList<AutopilotSettingsProblem> Notes, bool FromChat);
    private Pending? _pending;
    private long _revision;
    private long _readRevision;

    /// <summary>Creates the holder over the rules read at the start.</summary>
    /// <param name="file">The file's name (<see cref="AutopilotSettingsFile.FileName"/>).</param>
    /// <param name="read">Reads the file's text; null when there is none.</param>
    /// <param name="write">Writes the file's text.</param>
    /// <param name="catalog">The ground catalog's keys.</param>
    /// <param name="rules">Builds the rules of a file's values, as the start built <paramref name="start"/>.</param>
    /// <param name="start">The rules read at the start.</param>
    public AutopilotSettingsLive(string file, Func<string?> read, Action<string> write, IReadOnlySet<string> catalog, Func<AutopilotSettings, AutopilotGroundRules> rules, AutopilotGroundRules start)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        File = file;
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _write = write ?? throw new ArgumentNullException(nameof(write));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _current = start ?? throw new ArgumentNullException(nameof(start));
    }

    /// <summary>The file's name.</summary>
    public string File { get; }

    /// <summary>The delayed answer to a local reload, after the session has picked up the new rules.</summary>
    public event Action<string>? Reloaded;

    internal void ConfirmReload() => Reloaded?.Invoke($"Lifestone: applied {File} revision {ReadRevision}.");

    /// <summary>The rules in force: the start's, then those of the last <see cref="TakeChange"/>.</summary>
    public AutopilotGroundRules Rules
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>The latest accepted revision, from either the desk or local chat.</summary>
    public long Revision => Interlocked.Read(ref _revision);

    /// <summary>The revision her last safe point read (<see cref="TakeChange"/>).</summary>
    public long ReadRevision => Interlocked.Read(ref _readRevision);

    /// <summary>The file as it is now, read with the catalog's keys and the quests the file holds: its values and every line kept out.</summary>
    public AutopilotSettingsRead Read() => AutopilotSettingsFile.Parse(_read(), _catalog, _quests);

    /// <summary>
    /// Changes one line of the file and queues the written revision for the next safe point.
    /// </summary>
    /// <param name="section">The section.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value; empty takes the line out.</param>
    /// <param name="dryRun">Every check, no write.</param>
    public AutopilotSettingsSet Set(string section, string key, string? value, bool dryRun)
    {
        lock (_gate)
        {
            var text = _read();
            var edit = AutopilotSettingsFile.Edit(text, section, key, value, _catalog, _quests);
            var write = false;
            if (edit.Text is { } candidate && !string.Equals(candidate, text, StringComparison.Ordinal))
            {
                var read = AutopilotSettingsFile.Parse(candidate, _catalog, _quests);
                if (read.Problems.FirstOrDefault(p => !p.Retired) is { } problem)
                {
                    return new(AutopilotSettingsEdit.Refused(problem.Kind, problem.ToString()), Revision, false);
                }

                if (!dryRun)
                {
                    AutopilotSettingsFile.PrepareReload(_current.Settings, read.Settings);
                    var pending = new Pending(_rules(read.Settings), read.Problems, false);
                    _write(candidate);
                    write = true;
                    _pending = pending;
                    Interlocked.Increment(ref _revision);
                }
            }

            return new AutopilotSettingsSet(edit, Revision, write);
        }
    }

    /// <summary>Checks a saved file without writing it. Only an explicit reload queues the validated snapshot.</summary>
    public IReadOnlyList<string> Reload(bool preview)
    {
        lock (_gate)
        {
            try
            {
                var text = _read();
                if (text is null)
                {
                    return [$"Lifestone: {File} was not found. No changes made."];
                }

                var read = AutopilotSettingsFile.ParseProfile(text, _catalog, _quests, out var hasValues);
                var lines = read.Problems.Select(p => p.ToString()).ToList();
                if (read.Settings.OldLadder.Count != 0)
                {
                    lines.Add("The old [Ladder] section needs conversion at startup.");
                }

                if (!hasValues)
                {
                    lines.Add("The file contains no valid settings.");
                }

                if (!hasValues || read.Problems.Any(p => !p.Retired) || read.Settings.OldLadder.Count != 0)
                {
                    lines.Insert(0, $"Lifestone: {File} failed validation. No changes made.");
                    return lines;
                }

                var (changes, restart) = AutopilotSettingsFile.PrepareReload(_current.Settings, read.Settings);
                var rules = _rules(read.Settings);
                var refused = rules.RefusedRanges.Except(_current.RefusedRanges).ToList();
                if (refused.Count > 0)
                {
                    return [$"Lifestone: {File} failed validation. No changes made.", .. refused];
                }

                if (rules.Settings.Restock != rules.Restock && rules.Settings.Restock != _current.Settings.Restock)
                {
                    return [$"Lifestone: {File} requests a supply grant for a cheat-free character. No changes made."];
                }

                lines.AddRange(changes.Select(c => $"Live: {c}"));
                lines.AddRange(restart.Select(c => $"Next launch: {c}"));
                string status;
                if (preview)
                {
                    status = changes.Count == 0 ? "No live changes." : "Preview only. Type /auto reload to apply.";
                    if (_pending is not null)
                    {
                        status += $" Revision {Revision} is waiting.";
                    }
                }
                else if (changes.Count == 0 && _pending is null)
                {
                    status = "No live changes.";
                }
                else
                {
                    _pending = new Pending(rules, read.Problems, true);
                    var revision = Interlocked.Increment(ref _revision);
                    status = $"Revision {revision} queued for the next safe point.";
                }

                lines.Insert(0, $"Lifestone: {File}. {status}");
                return lines;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or FormatException or OverflowException)
            {
                return [$"Lifestone: could not load {File}. {e.Message} No changes made."];
            }
        }
    }

    /// <summary>Apply one accepted revision. A quiet break in a hunt also accepts local reloads.</summary>
    /// <param name="log">The run's log.</param>
    /// <param name="category">The log's category.</param>
    public AutopilotGroundRules? TakeChange(ILogSink log, string category) => ApplyPending(log, category, false, out _);

    internal AutopilotGroundRules? ApplyPending(ILogSink log, string category, bool lull, out bool fromChat)
    {
        ArgumentNullException.ThrowIfNull(log);
        lock (_gate)
        {
            fromChat = false;
            if (_pending is not { } pending || (lull && !pending.FromChat))
            {
                return null;
            }

            var revision = Revision;
            fromChat = pending.FromChat;
            _pending = null;
            foreach (var problem in pending.Notes)
            {
                log.Warn(category, $"autopilot settings: a line kept out: {problem} ({File})");
            }

            _current = pending.Rules;
            foreach (var note in _current.Notes)
            {
                log.Warn(category, $"autopilot settings: {note}");
            }

            Interlocked.Exchange(ref _readRevision, revision);
            var settings = _current.Settings;
            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"autopilot settings: {File} read again at her safe point, revision {revision}: {settings.Grounds.Count} ground(s), {settings.Ranges.Count} range(s), {settings.Items.Count} item(s), {settings.Quests.Count} quest(s), {pending.Notes.Count} line(s) kept out"));
            return _current;
        }
    }
}
