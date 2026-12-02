using System.Globalization;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What <see cref="AutopilotSettingsLive.Set"/> did: the edit, and the revision the file is at after it.</summary>
/// <param name="Edit">The edit: its new text, or its refusal by name.</param>
/// <param name="Revision">The file's revision after it (<see cref="AutopilotSettingsLive.Revision"/>).</param>
/// <param name="Written">True when the file was written: the edit stands, changed the text, and was no dry run.</param>
public sealed record AutopilotSettingsSet(AutopilotSettingsEdit Edit, long Revision, bool Written);

/// <summary>
/// A character's settings file while the autopilot plays her (docs/session.md section 220, "Changed in play"): the rules in force, one line changed through <see cref="AutopilotSettingsFile.Edit"/> (the steer desk's
/// <c>settings</c> order), and the file read again at her next safe point (<see cref="TakeChange"/>, the known state's). The host gives the file's store as two delegates. Everything runs on the game thread; the lock
/// only keeps a read from another thread whole.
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

    /// <summary>How many times <see cref="Set"/> has written the file in this process.</summary>
    public long Revision => Interlocked.Read(ref _revision);

    /// <summary>The revision her last safe point read (<see cref="TakeChange"/>).</summary>
    public long ReadRevision => Interlocked.Read(ref _readRevision);

    /// <summary>The file as it is now, read with the catalog's keys and the quests the file holds: its values and every line kept out.</summary>
    public AutopilotSettingsRead Read() => AutopilotSettingsFile.Parse(_read(), _catalog, _quests);

    /// <summary>
    /// Changes one line of the file (<see cref="AutopilotSettingsFile.Edit"/>) and writes it, unless it is refused, changes nothing or is a dry run. The rules in force do not change here: her next safe point reads the
    /// file again (<see cref="TakeChange"/>).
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
            var write = edit.Text is { } changed && !dryRun && !string.Equals(changed, text, StringComparison.Ordinal);
            if (write)
            {
                _write(edit.Text!);
                Interlocked.Increment(ref _revision);
            }

            return new AutopilotSettingsSet(edit, Revision, write);
        }
    }

    /// <summary>
    /// At her safe point: when the file was written since the last read, reads it again, builds its rules and puts them in force, logging each line kept out and each note; returns the new rules, or null when nothing was
    /// written. A file that no longer reads keeps its lines out as at the start; the rest of it is in force.
    /// </summary>
    /// <param name="log">The run's log.</param>
    /// <param name="category">The log's category.</param>
    public AutopilotGroundRules? TakeChange(ILogSink log, string category)
    {
        ArgumentNullException.ThrowIfNull(log);
        lock (_gate)
        {
            var revision = Revision;
            if (revision == ReadRevision)
            {
                return null;
            }

            var read = Read();
            foreach (var problem in read.Problems)
            {
                log.Warn(category, $"autopilot settings: a line kept out: {problem} ({File})");
            }

            _current = _rules(read.Settings);
            foreach (var note in _current.Notes)
            {
                log.Warn(category, $"autopilot settings: {note}");
            }

            Interlocked.Exchange(ref _readRevision, revision);
            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"autopilot settings: {File} read again at her safe point, revision {revision}: {read.Settings.Grounds.Count} ground(s), {read.Settings.Ranges.Count} range(s), {read.Settings.Items.Count} item(s), {read.Settings.Quests.Count} quest(s), {read.Problems.Count} line(s) kept out"));
            return _current;
        }
    }
}
