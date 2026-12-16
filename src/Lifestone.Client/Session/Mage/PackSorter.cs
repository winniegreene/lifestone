using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M5 7 D121: the sort of the packs as a frame-stepped machine, for a caller with no script (the start-up audit, and the known state after a death; the resupply's gear phase sorts in its own script). The layout and the moves are planned once, at the first step
/// (<see cref="PackLayout.Sort"/>); each move is one <see cref="IActionApi.MoveToPack"/> waited for, logged with its outcome; a refused move is counted and the next one goes. Every send is <see cref="ActionSource.Automation"/>.
/// Then the side column is put in its order (<see cref="SideColumn"/>), planned once from the layout after the moves, each move a put into the player at its place with the same check after.
/// </summary>
/// <param name="rules">The ground's pack rules.</param>
/// <param name="keptAside">True for a guid the keep-aside rule kept.</param>
/// <param name="rotation">True for a guid the self-equip took off.</param>
/// <param name="log">Where the lines go.</param>
/// <param name="category">The log category.</param>
/// <param name="why">What began the sort, for the lines.</param>
public sealed class PackSorter(PackRules rules, Func<uint, bool> keptAside, Func<uint, bool> rotation, ILogSink log, string category, string why)
{
    private readonly HashSet<uint> _mergeSkip = [];
    private PackMerge _merge;
    private ActionHandle? _pendingMerge;
    private bool _merged;
    private List<PackMove>? _moves;
    private int _next;
    private PackMove _current;
    private ActionHandle? _pending;
    private List<ColumnMove>? _column;
    private int _nextColumn;
    private ColumnMove _currentColumn;
    private ActionHandle? _pendingColumn;
    private uint _lowest;

    /// <summary>The moves the server confirmed.</summary>
    public int Moved { get; private set; }

    /// <summary>The moves refused or timed out (the item stays where it is).</summary>
    public int Refused { get; private set; }

    /// <summary>The items that belong elsewhere but found their pack full.</summary>
    public int Stayed { get; private set; }

    /// <summary>The portal gem merges the server confirmed.</summary>
    public int Merged { get; private set; }

    /// <summary>The portal gem merges refused or not seen to land.</summary>
    public int MergeRefused { get; private set; }

    /// <summary>The moves planned.</summary>
    public int Planned => _moves?.Count ?? 0;

    /// <summary>The side column's moves the server confirmed at the place planned.</summary>
    public int Reordered { get; private set; }

    /// <summary>The side column's moves refused, timed out, or put elsewhere than planned.</summary>
    public int ReorderRefused { get; private set; }

    /// <summary>One frame: true while a move is in flight or due, false once every planned move settled.</summary>
    /// <param name="session">The session.</param>
    public bool Step(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!_merged && StepMerge(session))
        {
            return true;
        }

        if (_moves is null)
        {
            var layout = PackLayout.Of(session.State, rules, keptAside, rotation);
            layout.Publish();
            log.Info(category, $"packs: layout ({why}): {layout.Why}; {layout.SlotsLine()}");
            var stays = new List<string>();
            _moves = layout.Sort(PackLayout.Items(session.State), rules, keptAside, rotation, stays);
            Stayed = stays.Count;
            foreach (var line in stays)
            {
                log.Info(category, line);
            }

            if (layout.Unjudged > 0)
            {
                log.Info(category, string.Create(CultureInfo.InvariantCulture, $"packs: {layout.Unjudged} caster(s) and wearable(s) not appraised yet stay in their packs ({why}): the sort that follows their appraisal judges them"));
            }

            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"packs: {_moves.Count} item(s) to move ({why}), {Stayed} left for a full pack"));
        }

        if (_pending is { Outcome: null })
        {
            return true;
        }

        if (_pending is { Outcome: { } outcome })
        {
            if (outcome.Kind == ActionOutcomeKind.Confirmed)
            {
                Moved++;
                log.Info(category, _current + ": done");
            }
            else
            {
                Refused++;
                log.Warn(category, _current + ": " + outcome.Kind + (outcome.Detail is null ? string.Empty : " " + outcome.Detail) + " (counted; it stays where it is)");
            }

            _pending = null;
        }

        while (_next < _moves.Count)
        {
            _current = _moves[_next++];
            if (!session.State.Self.Inventory.Contains(_current.Guid))
            {
                continue;
            }

            _pending = session.Actions.MoveToPack(_current.Guid, _current.Container, 0, ActionSource.Automation);
            return true;
        }

        return StepColumn(session);
    }

    /// <summary>The portal gems' part stacks merge before the moves (<see cref="PackLayout.NextMerge"/>), each one sent, then read back: the target grew by the amount. True while one is in flight or due.</summary>
    private bool StepMerge(IGameSessionView session)
    {
        if (_pendingMerge is { Outcome: null })
        {
            return true;
        }

        if (_pendingMerge is { Outcome: { } outcome })
        {
            if (outcome.Kind == ActionOutcomeKind.Confirmed && _merge.Landed(session.State))
            {
                Merged++;
                log.Info(category, _merge + ": done");
            }
            else
            {
                MergeRefused++;
                _mergeSkip.Add(_merge.From);
                log.Warn(category, _merge + ": " + outcome.Kind + (outcome.Detail is null ? string.Empty : " " + outcome.Detail) + " (counted; the stacks stay as they are)");
            }

            _pendingMerge = null;
        }

        if (PackLayout.NextMerge(session.State, _mergeSkip, out _merge))
        {
            log.Info(category, _merge + $" ({why})");
            _pendingMerge = session.Actions.MergeStack(_merge.From, _merge.To, _merge.Amount, ActionSource.Automation);
            return true;
        }

        _merged = true;
        return false;
    }

    /// <summary>The side column's order after the item moves: planned once, each move sent and checked (the entry is at its place in the column), a refusal counted and the next one sent.</summary>
    private bool StepColumn(IGameSessionView session)
    {
        if (_column is null)
        {
            _lowest = PackLayout.Of(session.State, rules, keptAside, rotation).PackOf(PackJob.Review)?.Guid ?? 0;
            var now = SideColumn.Read(session.State);
            _column = SideColumn.Plan(now, _lowest);
            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"packs: column ({why}): {SideColumn.Words(now)}: {(_column.Count == 0 ? "in order (the foci on top, the major-cantrip pack lowest)" : $"{_column.Count} move(s) to put it in order")}"));
            if (_column.Count > 0)
            {
                PackSwapDesk.For(session.State).Note(new PackNews(PackNewsKind.Ordered, string.Empty));
            }
        }

        if (_pendingColumn is { Outcome: null })
        {
            return true;
        }

        if (_pendingColumn is { Outcome: { } outcome })
        {
            var at = SideColumn.Read(session.State).FindIndex(e => e.Guid == _currentColumn.Guid);
            if (outcome.Kind == ActionOutcomeKind.Confirmed && at == _currentColumn.Placement)
            {
                Reordered++;
                log.Info(category, _currentColumn + ": done");
            }
            else
            {
                ReorderRefused++;
                log.Warn(category, string.Create(CultureInfo.InvariantCulture, $"{_currentColumn}: {outcome.Kind}{(outcome.Detail is null ? string.Empty : " " + outcome.Detail)}, at place {at + 1} (counted; the next sort puts it in order)"));
            }

            _pendingColumn = null;
        }

        while (_nextColumn < _column.Count)
        {
            _currentColumn = _column[_nextColumn++];
            if (SideColumn.Read(session.State).FindIndex(e => e.Guid == _currentColumn.Guid) < 0)
            {
                continue;
            }

            _pendingColumn = session.Actions.MoveToPack(_currentColumn.Guid, 0, (uint)_currentColumn.Placement, ActionSource.Automation);
            return true;
        }

        return false;
    }

    /// <summary>The sort's finding for a summary: <c>&lt;moved&gt;/&lt;planned&gt;</c>, with the refused, the stayed and the side column's moves when there are any.</summary>
    public string Finding() => string.Create(CultureInfo.InvariantCulture, $"{Moved}/{Planned}{(Refused > 0 ? $"+refused{Refused}" : string.Empty)}{(Stayed > 0 ? $"+full{Stayed}" : string.Empty)}{(Reordered + ReorderRefused > 0 ? $"+column{Reordered}/{Reordered + ReorderRefused}" : string.Empty)}");
}
