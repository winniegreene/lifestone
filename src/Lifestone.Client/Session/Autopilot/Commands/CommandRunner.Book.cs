using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>
/// The runner's order book (M7 slice S4, docs/instructions.md section 5): read at construction, written on change. Nothing here builds a scenario order: an entry rebuilt from the book is re-read through the runner's own checks
/// (<see cref="Read"/>) and asked of the dial only at its take, after her start checks (the <c>held:resume</c> gate in <c>Before</c>).
/// </summary>
public sealed partial class CommandRunner
{
    private const string GuardCharacterToken = "guard-character";

    private readonly List<CommandEntry> _bookEntries = [];
    private readonly List<(CommandEntry Entry, string Name, string Detail)> _bookRefused = [];
    private readonly HashSet<CommandHistoryEntry> _bookHistory = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<CommandEntry>> _groups = new(StringComparer.Ordinal);
    private uint _bookFileGuid; // the guid the book belongs to: the file's at load, hers once bound
    private uint _bookGuid;
    private bool _bookGuidPending; // true while the book is not bound to the character in the world: nothing is written
    private bool _bookBound; // bound once in this process: a later login of her name under another guid sets aside what this process saved
    private uint _bookLoginGuid; // the login last judged (her guid and name): a new one is judged again
    private string? _bookLoginName;
    private string? _bookOther; // another character's name while that character is in the world and the book is unbound
    private string? _bookStuck; // why a refused book could not be moved aside: nothing is written until it is moved or gone
    private double _bookStuckAt = double.NaN;
    private int _bookStuckTries;
    private long _bookVersion;
    private double _bookAt = double.NaN;
    private string? _bookKey;
    private bool _bookFailing;

    /// <summary>
    /// Reads the book at construction (B7): every live item comes back queued and held <c>resume</c> (<see cref="CommandEntry.Resumed"/>), a running one with one more cut, the active one first; the ended items of a group with a live
    /// member come back final, outside the queue, for the desk's reports; the history, the entry numbers and the versions go on past the book's. An item whose line no longer reads (a quest gone from the catalog, a kind no longer
    /// built) is kept out of the queue and ends refused by that name once her guid settles. Nothing is written until then (B9).
    /// </summary>
    /// <returns>The desk's entries and their ids (<see cref="BookDeskEntries"/>, <see cref="BookDeskIds"/>), fixed here.</returns>
    private (IReadOnlyList<CommandEntry> Entries, IReadOnlySet<string> Ids) RestoreBook(OrderBookBinding book)
    {
        _bookGuidPending = true; // settled at the first frame the dial reads her guid and her name: no write before it
        var data = OrderBookData.Load(book.Store, book.Character, out var note, out var warn, out var stuck);
        _bookVersion = note is null ? QueueVersion : -1; // a file read or set aside: the first settled write records her guid, the boot and the resumed state
        if (stuck)
        {
            Stick(note!);
            note += StuckClause;
        }

        if (note is not null)
        {
            Note(note, warn);
        }

        RestorePolicy(data);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (data is null)
        {
            return ([], ids);
        }

        _bookFileGuid = data.CharacterGuid;
        foreach (var row in data.History)
        {
            _history.Add(row);
            _bookHistory.Add(row);
        }

        var number = data.NextNumber;
        var desk = new List<CommandEntry>();
        foreach (var item in data.Items)
        {
            var entry = new CommandEntry(item.Number, item.Id, item.Line, item.Source, item.Person, item.By) { Since = _dial.Now, Joined = true };
            (entry.Group, entry.Item, entry.OnFail, entry.LifeUtc, entry.After, entry.Kind) = (item.Group, item.Item, item.OnFail, item.LifeUtc, item.After, item.Kind);
            (entry.AcceptedUtc, entry.StartedUtc, entry.Attempts, entry.Cuts) = (item.AcceptedUtc, item.StartedUtc, item.Attempts, item.Cuts);
            number = Math.Max(number, item.Number);
            var refused = Read(entry, item.Line);
            (entry.SavedLease, entry.ClaimsMade) = (item.Lease, item.ClaimsMade);
            if (OrderBookData.IsLive(item.State))
            {
                var hunt = entry.Spec?.Action == CommandAction.Hunt; // a lease is no station: its saved progress is its evidence, so a restart is no cut and nothing can act twice
                if (item.State == CommandEntryState.Running && !hunt)
                {
                    entry.Cuts++; // taken when the process ended: the restart cut it
                }

                entry.Resumed = true;
                entry.MayHaveBegun = !hunt && entry.Cuts > 0; // taken when the process ended, or cut while taken before it: a queued item never taken never began
                entry.TakenBefore = hunt && item.Lease is not null; // the book saves a lease's progress only once it armed
                entry.ResumeWait = ResumeWait.Guid;
                (entry.State, entry.Name, entry.Detail) = (CommandEntryState.Queued, HeldPrefix + ResumeHold, ResumeDetail(entry));
                if (refused is { } bad)
                {
                    _bookRefused.Add((entry, bad.Name, bad.Detail));
                }
                else
                {
                    _queue.Add(entry);
                }

                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {entry.Label} ({entry.Id}) from the {entry.Source} by {entry.By}: from the order book: it was {StateWord(item.State)}:{item.Name}; held:resume, cuts {entry.Cuts}, attempts {entry.Attempts}{(refused is { } r ? $"; its line no longer reads ({r.Name}): it ends refused once her guid is read" : string.Empty)}"));
            }
            else
            {
                (entry.State, entry.Name, entry.Detail) = (item.State, item.Name, "it ended before the restart (the order book keeps a live group's ended items)");
            }

            if (entry.Group is { } group)
            {
                if (!_groups.TryGetValue(group, out var members))
                {
                    _groups[group] = members = [];
                }

                members.Add(entry);
                if (entry.Source == DeskSource)
                {
                    ids.Add(group);
                }
            }

            _bookEntries.Add(entry);
            if (entry.Source == DeskSource)
            {
                desk.Add(entry);
                ids.Add(entry.Id);
            }
        }

        foreach (var row in _history)
        {
            if (row.Id.StartsWith(ChatIdPrefix, StringComparison.Ordinal) && int.TryParse(row.Id.AsSpan(ChatIdPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                number = Math.Max(number, n); // a chat id never repeats an ended one
            }
        }

        _number = number;
        QueueVersion = data.QueueVersion + 1; // both rise past the book's: a picture or an expect_version written before the restart never matches
        MembershipVersion = data.EditVersion + 1;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: the order book: {_queue.Count + _bookRefused.Count} live item(s) back held:resume, {_bookEntries.Count - _queue.Count - _bookRefused.Count} ended item(s) of live groups, {_history.Count} ended; numbers from {_number + 1}; versions {QueueVersion} and {MembershipVersion}; the desk's ids: {(ids.Count == 0 ? "none" : string.Join(",", ids.Order(StringComparer.Ordinal)))}"));
        return (desk, ids);
    }

    /// <summary>
    /// The login check (B9; M7 slice S4, the review), at the head of each frame: each login is judged once, when the dial reads her guid and her name (the name follows her PlayerCreate in her own CreateObject; nothing is written in
    /// between). Another character's name leaves the book unbound: nothing is written or set aside, its saved orders wait <c>held:resume</c>, and one note says so. Her name: the file's guid is none or hers, so the book is
    /// bound to her (the items whose line no longer reads end refused now); or it is another guid (one re-created under the same name), so the file is set aside, every item it brought ends refused <c>guard-character</c> and is left
    /// out of her history, and the book's history is dropped. A guid of 0 (she left the world) keeps the binding, and the next login is judged again.
    /// </summary>
    private void SettleBookGuid()
    {
        if (_book is null)
        {
            return;
        }

        var now = _dial.CharacterGuid;
        if (now == 0)
        {
            (_bookLoginGuid, _bookLoginName, _bookOther) = (0, null, null); // out of the world: the next login is judged again
            return;
        }

        var name = _dial.CharacterName;
        if (name is null)
        {
            if (now != _bookLoginGuid)
            {
                _bookGuidPending = true; // a new login whose name is not read yet: nothing is written until it is judged
            }

            return;
        }

        if (now == _bookLoginGuid && string.Equals(name, _bookLoginName, StringComparison.Ordinal))
        {
            return; // this login is judged
        }

        (_bookLoginGuid, _bookLoginName) = (now, name);
        if (!string.Equals(name, _book.Character, StringComparison.OrdinalIgnoreCase))
        {
            _bookGuidPending = true;
            _bookOther = name;
            Note(string.Create(CultureInfo.InvariantCulture, $"order book: not bound: the character in the world is {name}, not {_book.Character} (guid 0x{now:X8}): nothing is written or set aside, and its saved orders wait held:resume until {_book.Character} is in the world"), warn: true);
            return;
        }

        _bookOther = null;
        if (_bookFileGuid == 0 || _bookFileGuid == now)
        {
            Bind(now);
            return;
        }

        SetAsideForeign(now);
    }

    /// <summary>Binds the book to her guid: written from now on (the items whose line no longer reads end refused at the first binding).</summary>
    private void Bind(uint now)
    {
        var (again, named) = (_bookBound, _bookFileGuid != 0);
        _bookGuidPending = false;
        (_bookGuid, _bookFileGuid, _bookBound) = (now, now, true);
        _dial.Policy?.Bind(now);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: the order book is bound to 0x{now:X8}{(again ? " again (a new login of hers)" : !named ? " (the file named no guid: it was written before her first login, or there was none)" : string.Empty)}"));
        foreach (var (entry, name, why) in _bookRefused)
        {
            End(entry, CommandEntryState.Refused, name, why + " (re-read from the order book)");
        }

        _bookRefused.Clear();
        foreach (var entry in _queue.Where(e => e.SavedLease?.EndAsked is not null).ToList())
        {
            var saved = entry.SavedLease!;
            var (state, name) = LeaseEndOf(saved.EndAsked);
            Leave(entry);
            End(entry, state, name, string.Create(CultureInfo.InvariantCulture, $"its end was asked ({saved.EndAsked}) and the process ended before the lull: it ends so at the restart and is not armed again (kills {saved.Kills}, fight {saved.FightSeconds} s, re-read from the order book)"));
        }
    }

    /// <summary>
    /// Her name under another guid than the book's: a character re-created under the same name. The file is set aside (when the move fails, nothing is written until it is moved or gone), the saved orders end refused
    /// <c>guard-character</c> (at the first binding, the items the book brought; at a later login, every live order this process saved for the old guid) and are left out of her history, and the book is bound to her.
    /// </summary>
    private void SetAsideForeign(uint now)
    {
        var fileGuid = _bookFileGuid;
        var where = TrySetAside();
        var detail = string.Create(CultureInfo.InvariantCulture, $"the saved queue was another character's (guid 0x{fileGuid:X8} in the file, 0x{now:X8} now)");
        List<CommandEntry> live;
        if (_bookBound)
        {
            live = [.. _queue];
            if (Active is { Final: false } active)
            {
                active.AskedOf?.CancelOrder(detail);
                ForgetLease(active, "refused:" + GuardCharacterToken, detail);
                Active = null;
                live.Insert(0, active);
            }
        }
        else
        {
            live = _bookEntries.Where(e => !e.Final).ToList();
        }

        foreach (var entry in live)
        {
            Leave(entry); // all off first, so none is named for another's end
        }

        _bookRefused.Clear();
        foreach (var entry in live)
        {
            End(entry, CommandEntryState.Refused, GuardCharacterToken, detail, keep: false);
        }

        if (_bookBound)
        {
            _history.Clear(); // every end this process kept was the old character's
        }
        else
        {
            _history.RemoveAll(h => _bookHistory.Contains(h) || _bookEntries.Exists(e => e.Id == h.Id)); // another character's ends are not hers
        }

        _bookHistory.Clear();
        _bookVersion = -1; // the next write is a fresh book, hers
        _bookGuidPending = false;
        (_bookGuid, _bookFileGuid, _bookBound) = (now, now, true);
        var (pins, keeps) = (_dial.Policy?.Pins.Count ?? 0, _dial.Policy?.Keeps.Count ?? 0);
        _dial.Policy?.Clear(); // a pin's guid and a keep's weenie were the old character's
        _dial.Policy?.Bind(now);
        var note = string.Create(CultureInfo.InvariantCulture, $"order book: set aside: another character (guid 0x{fileGuid:X8} in the file, 0x{now:X8} now: a character re-created under the same name); {where}; {live.Count} saved order(s) refused {GuardCharacterToken}; {pins} pin(s) and {keeps} keep(s) dropped{(_bookStuck is null ? string.Empty : StuckClause)}");
        Note(note, warn: true);
        Line?.Invoke(Prefix + note);
    }

    /// <summary>The words after a failed move aside: nothing is written until the move lands or the file is gone, tried again at most once a <see cref="InstructionLimits.BookCoalesce"/>.</summary>
    private static string StuckClause => string.Create(CultureInfo.InvariantCulture, $"; nothing is written until it is moved (tried again every {InstructionLimits.BookCoalesce.TotalSeconds:0.###} s) or the file is gone");

    /// <summary>Moves the book aside: where it went, or the failure's words (then the book is stuck: <see cref="BookWritable"/>).</summary>
    private string TrySetAside()
    {
        try
        {
            var where = "moved to " + _book!.Store.SetAside();
            _bookStuck = null;
            return where;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Stick(e.Message);
            return "it could not be moved aside: " + e.Message;
        }
    }

    /// <summary>A refused book could not be moved aside: nothing is written until it is (<see cref="BookWritable"/>). The note that says so is the caller's, once.</summary>
    private void Stick(string why)
    {
        (_bookStuck, _bookStuckAt, _bookStuckTries) = (why, _dial.Now, 1);
    }

    /// <summary>
    /// True when the book may be written: no move aside is owed. While one is (a refused book whose move failed, at load or at the login check), the move is tried again at most once a <see cref="InstructionLimits.BookCoalesce"/>
    /// (a step of the session clock backwards is due at once); the book is written again once it lands, or once the store reads no file. One note when it does; the failed tries are counted in it.
    /// </summary>
    private bool BookWritable()
    {
        if (_bookStuck is not { } why)
        {
            return true;
        }

        var now = _dial.Now;
        if (!double.IsNaN(_bookStuckAt) && now >= _bookStuckAt && now - _bookStuckAt < InstructionLimits.BookCoalesce.TotalSeconds)
        {
            return false; // TODO(m7-book-coalesce-ms): the gap between two tries
        }

        _bookStuckAt = now;
        _bookStuckTries++;
        string where;
        try
        {
            where = "moved to " + _book!.Store.SetAside();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!BookGone())
            {
                return false; // still held: the note said so once
            }

            where = "the file is gone (" + e.Message + ")";
        }

        var tries = _bookStuckTries;
        _bookStuck = null;
        Note(string.Create(CultureInfo.InvariantCulture, $"order book: set aside at last after {tries} tries (the first failed: {why}): {where}; the book is written again"), warn: false);
        return true;
    }

    /// <summary>True when the store reads no file (a read that fails is not "gone").</summary>
    private bool BookGone()
    {
        try
        {
            return _book!.Store.Read() is null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A note of the book (read, set aside, another character's): the newest is <see cref="BookNote"/>, the host's chat and the desk tell each once (<see cref="BookNotes"/>).</summary>
    private void Note(string note, bool warn)
    {
        BookNote = note;
        BookNotes++;
        if (warn)
        {
            _log.Warn(LogCategory, "autopilot " + note);
        }
        else
        {
            _log.Info(LogCategory, "autopilot " + note);
        }
    }

    /// <summary>
    /// The coalesced write (B8), at the end of each frame: when the queue moved, at most once a <see cref="InstructionLimits.BookCoalesce"/> (a step of the session clock backwards, a fresh session, is due at once). Nothing while the
    /// book is unbound, or while a move aside is owed (<see cref="BookWritable"/>, which tries it again).
    /// </summary>
    private void TickBook()
    {
        if (_book is null || !BookWritable() || _bookGuidPending || QueueVersion == _bookVersion)
        {
            return;
        }

        var now = _dial.Now;
        if (!double.IsNaN(_bookAt) && now >= _bookAt && now - _bookAt < InstructionLimits.BookCoalesce.TotalSeconds)
        {
            return; // TODO(m7-book-coalesce-ms): the gap between two writes
        }

        WriteBook(now);
    }

    /// <summary>
    /// Builds the book and writes it, unless what it holds is the last one written, its time aside. M7 slice S4 (the review): its versions and its next number count, so an answer or a dry run, which moves only those, is written
    /// too (coalesced): a restart starts past every version shown and every chat id given. A store that cannot be written is noted once per run of failures, and the queue goes on.
    /// </summary>
    private void WriteBook(double now)
    {
        var data = Snapshot();
        var key = (data with { WrittenUtc = DateTimeOffset.UnixEpoch }).ToJson();
        if (key == _bookKey)
        {
            _bookVersion = QueueVersion; // nothing the book holds changed (an answer, a dry run): no write
            return;
        }

        _bookAt = now;
        try
        {
            _book!.Store.Write(data.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_bookFailing)
            {
                _bookFailing = true;
                _log.Warn(LogCategory, $"autopilot order book: could not be written to {_book!.Store.Describe} ({e.Message}): the queue goes on; it is tried again at each change, noted again only after a write lands");
            }

            return;
        }

        if (_bookFailing)
        {
            _bookFailing = false;
            _log.Info(LogCategory, $"autopilot order book: written again to {_book.Store.Describe}");
        }

        (_bookKey, _bookVersion) = (key, QueueVersion);
    }

    /// <summary>The book now: the active entry first, then the queue in order, then the ended items of every group with a live member (a group with none is forgotten here).</summary>
    private OrderBookData Snapshot()
    {
        var items = new List<OrderBookItem>(_queue.Count + 1);
        if (Active is { Final: false } active)
        {
            items.Add(Saved(active));
        }

        foreach (var entry in _queue)
        {
            items.Add(Saved(entry));
        }

        List<string>? over = null;
        foreach (var (group, members) in _groups)
        {
            if (!members.Exists(m => !m.Final))
            {
                (over ??= []).Add(group);
                continue;
            }

            foreach (var member in members)
            {
                if (member.Final)
                {
                    items.Add(Saved(member));
                }
            }
        }

        foreach (var group in over ?? [])
        {
            _groups.Remove(group);
        }

        return new OrderBookData(OrderBookData.CurrentSchema, _book!.Character, _bookGuid, _book.Boot, _dial.Utc, _number, QueueVersion, MembershipVersion, items, [.. _history], _dial.Policy?.Snapshot());
    }

    /// <summary>
    /// The book's pins and keeps become the process's, under the file's guid (none for no book, or one set aside: what it held was another character's or unreadable). The scenario reads them only once her guid is the book's
    /// (<see cref="OrderPolicy.For"/>).
    /// </summary>
    private void RestorePolicy(OrderBookData? data)
    {
        if (_dial.Policy is not { } policy)
        {
            return;
        }

        policy.Restore(data?.Policy, data?.CharacterGuid ?? 0);
        if (data?.Policy is { } saved)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot policy: from the order book: {saved.Pins.Count} pin(s), {saved.Keeps.Count} keep(s), for 0x{data.CharacterGuid:X8}; revision {policy.Revision}; in force at her first safe point once she is in the world"));
        }
    }

    private static OrderBookItem Saved(CommandEntry e) =>
        new(e.Id, e.Number, e.Text, e.Spec?.Name, e.Kind, e.Source, e.Person, e.By, e.Group, e.Item, e.OnFail, e.After, e.Intent, e.AcceptedUtc, e.StartedUtc, e.LifeUtc, e.State, e.Name, e.Attempts, e.Cuts, e.Lease?.Progress ?? e.SavedLease, e.ClaimsMade);

    /// <summary>
    /// Keeps a group's items while one of them is live, so the book saves its ended ones beside them; M7 slice S4 (the review): with a book or without, its end (its last item's) releases the orders that come <c>after</c> it
    /// (<see cref="ReleaseAfter"/>), which then forgets it.
    /// </summary>
    private void NoteGroup(string group, List<CommandEntry> entries) => _groups[group] = entries;

    private static string StateWord(CommandEntryState state) => state.ToString().ToLowerInvariant();
}
