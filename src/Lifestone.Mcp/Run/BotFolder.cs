using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Mcp.Run;

/// <summary>
/// The buff bot's desk folder (docs/bot-orders.md section 2), as his windowless client writes it: <c>status.json</c> and <c>inventory.json</c> (his picture), <c>outbox/</c> (one report an order). The server writes only
/// <c>inbox/</c>, an order at a time, under the run folder's id rule and its temp-then-move write (<see cref="RunFolder"/>, opened on this folder), so ids from several servers never meet. No writer lock: only the owner's role
/// orders him, each order stands alone, and his desk takes them in their file order.
/// </summary>
public sealed class BotFolder : IDisposable
{
    /// <summary>
    /// TODO(m7-bot-stale-s): how old his picture (<c>status.json</c>'s <c>at_utc</c>) may be, on this server's clock, before an order is refused <c>bot-stale</c>: ten of his
    /// <see cref="BotOrderDesk.PictureSeconds"/> writes, as the run folder's <see cref="InboxWriter.StaleSeconds"/> is ten of the steer desk's.
    /// </summary>
    public const double StaleSeconds = 10 * BotOrderDesk.PictureSeconds;

    private readonly RunFolder _run;
    private readonly TimeProvider _clock;

    /// <summary>Opens his folder; nothing is written until an order is sent.</summary>
    /// <param name="directory">The folder.</param>
    /// <param name="clock">The clock (tests pass their own).</param>
    /// <param name="processId">The id every order id names; null: this process's.</param>
    public BotFolder(string directory, TimeProvider? clock = null, int? processId = null)
    {
        _clock = clock ?? TimeProvider.System;
        _run = new RunFolder(directory, _clock, processId);
    }

    /// <summary>The folder.</summary>
    public string Directory => _run.Directory;

    /// <summary>His status picture, or null when he has written none.</summary>
    public JsonObject? Status() => _run.Status();

    /// <summary>His inventory, or null when he has written none.</summary>
    public JsonObject? Inventory() => RunFolder.ReadJson(Path.Combine(_run.Directory, BotPicture.InventoryFile)) as JsonObject;

    /// <summary>An order's report, or null.</summary>
    /// <param name="id">The order's id.</param>
    public JsonObject? Report(string id) => _run.Report(id);

    /// <summary>How old his picture is on this server's clock, or null when it has no readable <c>at_utc</c>.</summary>
    /// <param name="status">The picture.</param>
    public double? AgeSeconds(JsonObject? status) =>
        status?["at_utc"] is JsonValue at && at.TryGetValue<string>(out var text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var written)
            ? (_clock.GetUtcNow() - written).TotalSeconds
            : null;

    /// <summary>
    /// Writes one order to his inbox. Refused, with nothing written: a picture that cannot vouch for an open desk (<c>bot-stale</c>: no picture, no character guid, <c>desk.open</c> not true, or older than
    /// <see cref="StaleSeconds"/>), or an order over his desk's <see cref="BotOrderDesk.MaxOrderBytes"/> (<c>too-large</c>).
    /// </summary>
    /// <param name="kind">One of <see cref="BotOrderKinds.All"/>.</param>
    /// <param name="args">The order's arguments.</param>
    /// <param name="why">Why, for his log.</param>
    /// <param name="by">The writer's token: the server's role.</param>
    /// <param name="dryRun">Every check, no act.</param>
    /// <param name="takeBySeconds">The order's take-by.</param>
    /// <param name="cancel">Cancels the write before its file is moved in.</param>
    /// <returns>The order's id, or the refusal.</returns>
    public async Task<InboxSend> SendAsync(string kind, JsonObject args, string why, string by, bool dryRun, int takeBySeconds, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(args);
        var status = Status();
        if (status is null)
        {
            return new(null, "bot-stale: his desk has written no status.json (is his client running from a build with the order desk?); nothing was written");
        }

        if (status["character"] is not JsonObject character || character["guid"] is not JsonValue g || !g.TryGetValue<string>(out var guid) || !BotOrders.TryGuid(guid, out var id) || id == 0)
        {
            return new(null, "bot-stale: his status.json names no character guid; nothing was written");
        }

        if (status["desk"] is not JsonObject desk || desk["open"] is not JsonValue open || open.GetValueKind() != System.Text.Json.JsonValueKind.True)
        {
            var why2 = status["desk"]?["closed_why"] is JsonValue c && c.TryGetValue<string>(out var closed) ? closed : "no reason written";
            return new(null, $"bot-stale: his desk is closed ({why2}); nothing was written");
        }

        if (AgeSeconds(status) is not { } age || age > StaleSeconds)
        {
            return new(null, string.Create(CultureInfo.InvariantCulture, $"bot-stale: his status.json is {(AgeSeconds(status) is { } a ? a.ToString("0.#", CultureInfo.InvariantCulture) + " s" : "of no readable age")} old, over {StaleSeconds:0} s (TODO(m7-bot-stale-s)): is his client still running?; nothing was written"));
        }

        var (seq, orderId) = _run.NextId();
        var order = new JsonObject
        {
            ["v"] = BotOrders.Version,
            ["id"] = orderId,
            ["kind"] = kind,
            ["by"] = by,
            ["why"] = why,
            ["issued_utc"] = SteerJson.Utc(_clock.GetUtcNow()),
            ["expires_s"] = takeBySeconds,
            ["dry_run"] = dryRun,
            ["guard"] = new JsonObject { ["character_guid"] = SteerJson.Guid(id) },
            ["args"] = args,
        };
        var text = order.ToJsonString();
        var bytes = System.Text.Encoding.UTF8.GetBytes(text); // RunFolder writes UTF-8 with no byte-order mark: this is the file his desk reads
        if (bytes.Length > BotOrderDesk.MaxOrderBytes)
        {
            return new(null, string.Create(CultureInfo.InvariantCulture, $"too-large: the order would be {bytes.Length} bytes, over his desk's {BotOrderDesk.MaxOrderBytes}-byte limit; nothing was written"));
        }

        // His desk's own reader first: an order it would refuse unread is refused here, and nothing is written.
        if (BotOrders.Parse(bytes) is { Order: null } refused)
        {
            return new(null, $"{refused.Refusal}: {refused.Detail}; nothing was written");
        }

        await _run.WriteInboxAsync(seq, orderId, text, cancel).ConfigureAwait(false);
        return new(orderId, null);
    }

    /// <summary>Reads <c>outbox/&lt;id&gt;.json</c> until it is final or the time is up; a cancel ends the wait (the order stands either way).</summary>
    /// <param name="id">The order's id.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="poll">How often to look.</param>
    /// <param name="cancel">Ends the wait.</param>
    /// <returns>The last report read (null when he wrote none), and whether it is final.</returns>
    public async Task<(JsonObject? Report, bool Final)> WaitAsync(string id, TimeSpan timeout, TimeSpan poll, CancellationToken cancel)
    {
        var until = _clock.GetUtcNow() + timeout;
        while (true)
        {
            var report = Report(id);
            if (report?["state"] is JsonValue s && s.TryGetValue<string>(out var state) && state != BotOrderStates.Running)
            {
                return (report, true);
            }

            if (_clock.GetUtcNow() >= until)
            {
                return (report, false);
            }

            await Task.Delay(poll, _clock, cancel).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _run.Dispose();
}
