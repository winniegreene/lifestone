using System.Globalization;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// The file work of Koji's desk, which his host supplies (Lifestone.Client does no file I/O). Paths are relative to the desk's folder with forward slashes. A failure is an <see cref="IOException"/> or an
/// <see cref="UnauthorizedAccessException"/>; the desk names it and tries again on its next poll.
/// </summary>
public interface IBotDeskFiles
{
    /// <summary>The names of the inbox's finished files (<c>*.json</c>; a <c>.tmp</c> is still being written).</summary>
    IReadOnlyList<string> InboxNames();

    /// <summary>An inbox file's size in bytes.</summary>
    /// <param name="name">The file's name.</param>
    long InboxSize(string name);

    /// <summary>When an inbox file was last written.</summary>
    /// <param name="name">The file's name.</param>
    DateTimeOffset InboxWritten(string name);

    /// <summary>An inbox file's bytes.</summary>
    /// <param name="name">The file's name.</param>
    byte[] ReadInbox(string name);

    /// <summary>Moves an answered inbox file to <c>taken/</c>.</summary>
    /// <param name="name">The file's name.</param>
    void TakeInbox(string name);

    /// <summary>The ids of the reports in <c>outbox/</c>.</summary>
    IReadOnlyList<string> ReportIds();

    /// <summary>A report's text.</summary>
    /// <param name="id">The order's id.</param>
    string ReadReport(string id);

    /// <summary>Replaces a file in one step (a temporary file, then a move over the old one), so a reader sees the old text or the new.</summary>
    /// <param name="path">The relative path (<c>status.json</c>, <c>inventory.json</c>, <c>outbox/&lt;id&gt;.json</c>).</param>
    /// <param name="text">The text.</param>
    void Replace(string path, string text);
}

/// <summary>
/// Koji's desk (docs/bot-orders.md section 2): his inbox read every <see cref="PollSeconds"/>, each order refused by name or taken, a report in <c>outbox/&lt;id&gt;.json</c> at each change of its state, and the picture files.
/// Pure over <see cref="IBotDeskFiles"/>; the brain calls it on its own thread once a second, and decides and acts on what it hands over.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Refused unread:</b> a name not of the form <c>&lt;seq&gt;-&lt;id&gt;.json</c>, a file over <see cref="MaxOrderBytes"/>, a file written before this run started (<c>restarted</c>: nothing is replayed, and the sender decides again from fresh status).</item>
/// <item><b>Refused read:</b> anything <see cref="BotOrders.Parse"/> refuses, a guard that names another character (<c>wrong-character</c>), a take-by already past (<c>expired</c>), more than <see cref="MaxWaiting"/> waiting (<c>queue-full</c>).</item>
/// <item><b>An id already reported</b> is a duplicate: the earlier report stands, nothing acts, and the file is moved to <c>taken/</c>.</item>
/// <item><b>A restart</b> turns every report still running into <c>refused:restarted</c> (<see cref="Recover"/>).</item>
/// <item><b>The report is written before the file is moved</b>, so a stop between the two leaves a file the next run reads as a duplicate.</item>
/// </list>
/// </remarks>
/// <param name="files">The files.</param>
/// <param name="started">When this run started: an inbox file older than it is refused <c>restarted</c>.</param>
/// <param name="warn">Where a file failure is named (the brain's log).</param>
public sealed class BotOrderDesk(IBotDeskFiles files, DateTimeOffset started, Action<string> warn)
{
    /// <summary>Seconds between two looks at the inbox.</summary>
    public const double PollSeconds = 1;

    /// <summary>Seconds between two writes of the status picture.</summary>
    public const double PictureSeconds = 2;

    /// <summary>The largest order read, in bytes; a bigger file is refused unread.</summary>
    public const long MaxOrderBytes = 16 * 1024;

    /// <summary>The most orders waiting for him to be free.</summary>
    public const int MaxWaiting = 16;

    /// <summary>How many polls one unreadable inbox file gets before it is refused by name (the steer spool's rule).</summary>
    public const int FileTries = SteerSpool.FileTries;

    private readonly IBotDeskFiles _files = files ?? throw new ArgumentNullException(nameof(files));
    private readonly Action<string> _warn = warn ?? throw new ArgumentNullException(nameof(warn));
    private readonly Queue<(BotOrder Order, string File)> _waiting = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _fileOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _fileTries = new(StringComparer.Ordinal);
    private string? _lastItems;
    private string? _lastError;

    /// <summary>Orders waiting for him to be free.</summary>
    public int Waiting => _waiting.Count;

    /// <summary>The order acting now, or null.</summary>
    public BotOrder? InHand { get; private set; }

    /// <summary>The inventory file's version: it rises each time what he carries changes.</summary>
    public long InventoryVersion { get; private set; }

    /// <summary>True once the desk has closed (the run's last picture was written).</summary>
    public bool Closed { get; private set; }

    /// <summary>After a restart every report still running becomes <c>refused:restarted</c>: nothing is replayed.</summary>
    /// <param name="utc">Now.</param>
    /// <returns>The reports turned.</returns>
    public int Recover(DateTimeOffset utc)
    {
        var turned = 0;
        try
        {
            foreach (var id in _files.ReportIds())
            {
                if (BotOrderReport.IsRunning(_files.ReadReport(id), out var kind))
                {
                    _files.Replace($"outbox/{id}.json", new BotOrderReport(id, kind, BotOrderStates.Refused, "restarted", "his client restarted before this order ended: read his status and order again", utc).ToJson());
                    turned++;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("recovering the unfinished reports: " + e.GetType().Name + " " + e.Message);
        }

        return turned;
    }

    /// <summary>Reads the inbox: every new file is refused by name (its report written and the file moved) or taken. Taken orders that act wait in the desk (<see cref="Next"/>); the rest are handed back to be answered at once.</summary>
    /// <param name="utc">Now.</param>
    /// <param name="self">His object id: an order's guard must name it.</param>
    /// <returns>The orders to answer now (ping, credit), in the inbox's order.</returns>
    public IReadOnlyList<BotOrder> Poll(DateTimeOffset utc, uint self)
    {
        if (Closed)
        {
            return [];
        }

        IReadOnlyList<string> names;
        try
        {
            names = _files.InboxNames();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("listing the inbox: " + e.GetType().Name + " " + e.Message);
            return [];
        }

        var now = new List<BotOrder>();
        foreach (var name in names.OrderBy(Sequence).ThenBy(n => n, StringComparer.Ordinal))
        {
            if (_fileOf.ContainsValue(name))
            {
                continue; // taken and not ended
            }

            try
            {
                if (Examine(name, utc, self) is { } order)
                {
                    if (BotOrderKinds.Acts(order.Kind))
                    {
                        _waiting.Enqueue((order, name));
                        Write(new BotOrderReport(order.Id, order.Kind, BotOrderStates.Running, "waiting", string.Create(CultureInfo.InvariantCulture, $"taken: it acts once he has no cast, round or bank give in hand (by {SteerJson.Utc(order.TakeBy)})"), utc));
                    }
                    else
                    {
                        now.Add(order);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Warn($"reading the inbox file {name}: {e.GetType().Name} {e.Message} (tried again at the next poll)");
            }
        }

        return now;
    }

    /// <summary>The next waiting order that may still start; one past its take-by ends <c>expired</c> on the way.</summary>
    /// <param name="utc">Now.</param>
    public BotOrder? Next(DateTimeOffset utc)
    {
        while (_waiting.Count > 0)
        {
            var (order, _) = _waiting.Dequeue();
            if (utc > order.TakeBy)
            {
                End(order, BotOrderStates.Expired, "expired", string.Create(CultureInfo.InvariantCulture, $"not started by its take-by {SteerJson.Utc(order.TakeBy)} ({order.ExpiresSeconds} s): he was busy"), utc);
                continue;
            }

            InHand = order;
            return order;
        }

        return null;
    }

    /// <summary>Writes a running report for the order in hand: what it is doing now.</summary>
    /// <param name="order">The order.</param>
    /// <param name="name">The state's name (<c>acting</c>).</param>
    /// <param name="detail">In words.</param>
    /// <param name="utc">Now.</param>
    /// <param name="evidence">What was read.</param>
    public void Progress(BotOrder order, string name, string detail, DateTimeOffset utc, IReadOnlyList<KeyValuePair<string, object>>? evidence = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        Write(new BotOrderReport(order.Id, order.Kind, BotOrderStates.Running, name, detail, utc, evidence));
    }

    /// <summary>Ends an order: its final report, then its inbox file moved to <c>taken/</c>.</summary>
    /// <param name="order">The order.</param>
    /// <param name="state">The final state.</param>
    /// <param name="name">Its name.</param>
    /// <param name="detail">In words.</param>
    /// <param name="utc">Now.</param>
    /// <param name="evidence">What was read.</param>
    public void End(BotOrder order, string state, string name, string detail, DateTimeOffset utc, IReadOnlyList<KeyValuePair<string, object>>? evidence = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (state == BotOrderStates.Running)
        {
            throw new ArgumentException("an order ends in a final state", nameof(state));
        }

        if (ReferenceEquals(InHand, order))
        {
            InHand = null;
        }

        Write(new BotOrderReport(order.Id, order.Kind, state, name, detail, utc, evidence));
        if (_fileOf.Remove(order.Id, out var file))
        {
            Take(file);
        }
    }

    /// <summary>Closes the desk at the end of a run: every order waiting or in hand ends <c>failed:closed</c>, and nothing more is read.</summary>
    /// <param name="why">Why the run ended.</param>
    /// <param name="utc">Now.</param>
    public void Close(string why, DateTimeOffset utc)
    {
        if (InHand is { } hand)
        {
            End(hand, BotOrderStates.Failed, "closed", "his run ended before the order did: " + why, utc);
        }

        while (_waiting.Count > 0)
        {
            End(_waiting.Dequeue().Order, BotOrderStates.Failed, "closed", "his run ended before the order started: " + why, utc);
        }

        Closed = true;
    }

    private int? _openingTapers;

    /// <summary>Writes the picture: the status every call, the inventory when what he carries changed (its version rises first, so the status names the new one).</summary>
    /// <param name="snapshot">What he is and carries now.</param>
    /// <param name="closedWhy">Null while the desk is open; why it closed, for the run's last picture.</param>
    public void Picture(BotSnapshot snapshot, string? closedWhy = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        // His first self buffs can use tapers before the sprint launcher reads the desk.
        _openingTapers ??= snapshot.OwnCount(BuffBotWire.TaperWcid);
        snapshot = snapshot with { OpeningTapers = _openingTapers };
        var items = BotPicture.Signature(snapshot); // the file itself is built only when this changes
        try
        {
            if (!string.Equals(items, _lastItems, StringComparison.Ordinal))
            {
                _files.Replace(BotPicture.InventoryFile, BotPicture.Inventory(snapshot, InventoryVersion + 1));
                InventoryVersion++; // only once written: a failed write tries the same version again
                _lastItems = items;
            }

            _files.Replace(BotPicture.StatusFile, BotPicture.Status(snapshot, open: closedWhy is null && !Closed, closedWhy, InventoryVersion));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("writing the picture: " + e.GetType().Name + " " + e.Message);
        }
    }

    private BotOrder? Examine(string name, DateTimeOffset utc, uint self)
    {
        if (!SteerFileName.TryParse(name, out _, out var id))
        {
            // No id to answer under: the file is moved aside unread, and the log names it.
            Warn($"the inbox file {name} is not named <seq>-<id>.json: moved to taken/ unread");
            Take(name);
            return null;
        }

        if (_seen.Contains(id) || _files.ReportIds().Contains(id, StringComparer.Ordinal))
        {
            Take(name); // a duplicate: the earlier report stands
            return null;
        }

        long size;
        DateTimeOffset written;
        byte[] bytes;
        try
        {
            size = _files.InboxSize(name);
            written = _files.InboxWritten(name);
            bytes = size > MaxOrderBytes || written < started ? [] : _files.ReadInbox(name);
            _fileTries.Remove(name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Most often the sender still has it open: the next poll tries again, up to FileTries, and then it is refused by name.
            var tries = _fileTries.GetValueOrDefault(name) + 1;
            _fileTries[name] = tries;
            if (tries < FileTries)
            {
                throw;
            }

            _fileTries.Remove(name);
            _seen.Add(id);
            _fileOf[id] = name;
            return Refuse(id, null, "unreadable", string.Create(CultureInfo.InvariantCulture, $"{e.GetType().Name} on {tries} polls"), utc);
        }

        _seen.Add(id);
        _fileOf[id] = name;
        if (size > MaxOrderBytes)
        {
            return Refuse(id, null, "too-large", string.Create(CultureInfo.InvariantCulture, $"{size} bytes, over the {MaxOrderBytes}-byte limit; not read"), utc);
        }

        if (written < started)
        {
            return Refuse(id, null, "restarted", "the file is older than his run: read his status and order again", utc);
        }

        var parsed = BotOrders.Parse(bytes);
        if (parsed.Order is not { } order)
        {
            return Refuse(id, parsed.Kind, parsed.Refusal!, parsed.Detail, utc);
        }

        if (order.Id != id)
        {
            return Refuse(id, order.Kind, "id-mismatch", $"the file's name says '{id}', its id says '{order.Id}'", utc);
        }

        if (order.Guard is { } guard && guard != self)
        {
            return Refuse(id, order.Kind, "wrong-character", string.Create(CultureInfo.InvariantCulture, $"the order was written for 0x{guard:X8}; he is 0x{self:X8}"), utc);
        }

        if (utc > order.TakeBy)
        {
            return Refuse(id, order.Kind, "expired", $"its take-by {SteerJson.Utc(order.TakeBy)} had passed when he read it", utc, BotOrderStates.Expired);
        }

        if (BotOrderKinds.Acts(order.Kind) && _waiting.Count >= MaxWaiting)
        {
            return Refuse(id, order.Kind, "queue-full", string.Create(CultureInfo.InvariantCulture, $"{MaxWaiting} orders already wait for him to be free"), utc);
        }

        return order;
    }

    private BotOrder? Refuse(string id, string? kind, string name, string detail, DateTimeOffset utc, string state = BotOrderStates.Refused)
    {
        Write(new BotOrderReport(id, kind ?? string.Empty, state, name, detail, utc));
        if (_fileOf.Remove(id, out var file))
        {
            Take(file);
        }

        return null;
    }

    private void Write(BotOrderReport report)
    {
        try
        {
            _files.Replace($"outbox/{report.Id}.json", report.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn($"writing the report of {report.Id} ({report.State}:{report.Name}): {e.GetType().Name} {e.Message}");
        }
    }

    private void Take(string name)
    {
        try
        {
            _files.TakeInbox(name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn($"moving the inbox file {name} to taken/: {e.GetType().Name} {e.Message}");
        }
    }

    private void Warn(string text)
    {
        if (text != _lastError)
        {
            _lastError = text;
            _warn(text);
        }
    }

    private static long Sequence(string name) => SteerFileName.TryParse(name, out var sequence, out _) ? sequence : long.MaxValue;
}
