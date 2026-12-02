using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Mcp.Run;

/// <summary>What <see cref="InboxWriter.SendAsync"/> did: the order's id once its file is in the inbox, or a refusal token with its reason.</summary>
/// <param name="Id">The order's id; null when refused.</param>
/// <param name="Refusal">The refusal; null when sent.</param>
public readonly record struct InboxSend(string? Id, string? Refusal);

/// <summary>
/// The writer of the orders that act (M7 slice S3, docs/instructions.md sections 3 and 7): <c>instruct</c>, <c>queue_edit</c>, <c>policy</c> and the owner's <c>exit</c>. Probes stay
/// <see cref="RunFolder.ProbeAsync"/>'s. Each order's text is the one envelope builder's (<see cref="SteerEnvelope.Text"/>), so the desk reads what its own tests
/// drop; it goes in only while this server holds the folder's writer lock, under <see cref="RunFolder"/>'s id rule and its temp-then-move write. This writer is
/// the only taker of that lock, and only an act tool (a director's or the owner's) reaches it, so the lock is taken on the server's first act call and an
/// observer never holds it. The guard is the character the desk's picture names (<c>status.character.guid</c>) and the process it was written by
/// (<c>status.boot</c>, stamped as <c>guard.boot</c> when the picture has one). From M7 slice S4 the desk reads that boot first: an order whose boot is not
/// its own game's (written onto the last picture of a game that has since restarted) is refused <c>guard-boot</c>, a normal answer that tells the model to
/// read the status again. The writer keeps no queue and never retries: the game is the judge of every order.
/// </summary>
public sealed class InboxWriter
{
    /// <summary>The <c>instruct</c> order: one group of items, all or none.</summary>
    public const string Instruct = "instruct";

    /// <summary>The <c>queue_edit</c> order: cancel, clear, move, stop, pause or resume, against the queue version last read.</summary>
    public const string QueueEdit = "queue_edit";

    /// <summary>The <c>policy</c> order: a standing rule, stored at once.</summary>
    public const string Policy = "policy";

    /// <summary>The <c>exit</c> order (the owner's role only): she logs off and the game closes, as the desk's <c>leave</c> does.</summary>
    public const string Exit = SteerKinds.Exit;

    /// <summary>The steer probe that draws her figure for the gear page's doll (docs/gear-page.md, "The doll"), sent under the writer lock as the owner's.</summary>
    public const string DollRender = SteerKinds.DollRender;

    /// <summary>
    /// <c>TODO(m7-mcp-take-by)</c>: an order's take-by (its envelope's <c>expires_s</c>): the desk must take the file within it, or it ends <c>expired</c>. An
    /// instruction item's own life is its <c>life_s</c> (<see cref="InstructionLimits.DefaultItemLife"/>), not this. It is the probes' take-by,
    /// <see cref="RunFolder.ProbeExpiresSeconds"/>, until the owner sets one.
    /// </summary>
    public const int TakeBySeconds = RunFolder.ProbeExpiresSeconds;

    /// <summary>
    /// The take-by of a <c>queue_edit</c> pause or resume. The desk keeps such an entry until it reaches its safe point, and it lives by the envelope's take-by
    /// (OrderDesk.TickCommands ends it <c>expired</c> there), so it carries the runner's own longest wait for a safe point,
    /// <see cref="CommandRunner.MaxWaitSeconds"/>: the same pause typed in chat waits that long (M7 slice S3 review, mcp#5).
    /// </summary>
    public const int PauseTakeBySeconds = (int)CommandRunner.MaxWaitSeconds;

    /// <summary>
    /// <c>TODO(m7-mcp-stale-s)</c>: how old the desk's picture (<c>status.at_utc</c>) may be, on this server's clock, before an act order is refused
    /// <c>desk-stale</c> (section 9's writer staleness). The desk rewrites the picture every <see cref="OrderDesk.StatusSeconds"/> while it is open, so this is
    /// ten of its writes; a game that has exited leaves its last picture behind, and an order written to it would only spend the budget.
    /// </summary>
    public const double StaleSeconds = 10 * OrderDesk.StatusSeconds;

    // As RunFolder.WriteInboxAsync writes the file: UTF-8 with no byte-order mark, so the text's byte count is the file's size the spool reads.
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly RunFolder _run;
    private readonly TimeProvider _clock;

    /// <summary>Creates the writer.</summary>
    /// <param name="run">The run folder.</param>
    /// <param name="clock">The clock for <c>issued_utc</c> and the waits (tests pass their own).</param>
    public InboxWriter(RunFolder run, TimeProvider? clock = null)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The <c>settings</c> order (the owner's role only): one line of her settings file, written by the game at once.</summary>
    public const string Settings = SteerKinds.Settings;

    /// <summary>The kinds this writer sends.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [Instruct, QueueEdit, Policy, Exit, DollRender, Settings];

    /// <summary>
    /// Writes one order to the inbox. Refused, in this order: a kind it does not send (<c>not-an-act</c>), another server holding the writer lock
    /// (<c>not-writer</c>), a picture that cannot vouch for an open desk (<c>desk-stale</c>: no character guid, <c>desk.open</c> not true, or <c>at_utc</c>
    /// missing or older than <see cref="StaleSeconds"/> on this writer's clock), an order file over the spool's <see cref="SteerSpool.MaxOrderBytes"/>
    /// (<c>too-large</c>: the desk would refuse it unread), then <paramref name="admit"/>'s answer (the budget). Nothing is written and nothing is spent when refused.
    /// </summary>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    /// <param name="args">The order's arguments.</param>
    /// <param name="why">Why, for the desk's log.</param>
    /// <param name="by">The writer's token: the server's role, never the model's word.</param>
    /// <param name="dryRun">Every check, no act.</param>
    /// <param name="takeBySeconds">The envelope's take-by (<c>expires_s</c>): <see cref="TakeBySeconds"/>, or <see cref="PauseTakeBySeconds"/> for a pause or resume.</param>
    /// <param name="admit">Asked last, just before the write: null lets it through, else the refusal. <paramref name="release"/> undoes it when the write then fails.</param>
    /// <param name="release">Undoes an admit whose order never reached the inbox.</param>
    /// <param name="cancel">Cancels the write before its file is moved in.</param>
    public async Task<InboxSend> SendAsync(string kind, JsonObject args, string why, string by, bool dryRun, int takeBySeconds, Func<string?>? admit, Action? release, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (!Kinds.Contains(kind, StringComparer.Ordinal))
        {
            return new(null, $"not-an-act: this writer sends {string.Join(", ", Kinds)}, not '{kind}'");
        }

        if (!_run.TryTakeWriter())
        {
            return new(null, "not-writer: another MCP server holds this run folder's writer lock (a director's or the owner's; an observer never takes it)");
        }

        var status = _run.Status();
        if (!TryGuid(status?["character"]?["guid"], out var guid))
        {
            return new(null, "desk-stale: no status.json with the character's guid yet (is the desk open?); nothing was written");
        }

        var now = _clock.GetUtcNow();
        if (Stale(status!, now) is { } stale)
        {
            return new(null, stale);
        }

        long? boot = status?["boot"] is JsonValue b && b.TryGetValue<long>(out var bootValue) ? bootValue : null;
        var (seq, id) = _run.NextId();
        var text = SteerEnvelope.Text(id, kind, args, by, why, now, takeBySeconds, guid, boot, dryRun);
        var size = Utf8.GetByteCount(text);
        if (size > SteerSpool.MaxOrderBytes)
        {
            return new(null, string.Create(CultureInfo.InvariantCulture, $"too-large: the order would be {size} bytes, over the desk's {SteerSpool.MaxOrderBytes}-byte limit, and the desk refuses a larger file unread; nothing was written or spent"));
        }

        if (admit?.Invoke() is { } refused)
        {
            return new(null, refused);
        }

        try
        {
            await _run.WriteInboxAsync(seq, id, text, cancel).ConfigureAwait(false);
        }
        catch
        {
            release?.Invoke(); // the order never reached the inbox, so it spends nothing
            throw;
        }

        return new(id, null);
    }

    // The picture vouches for an open desk only when it says so (desk.open true) and it is fresh: the desk rewrites it every StatusSeconds while open, and a
    // game that exited leaves its last one (desk.open true when it was killed, false when the desk closed itself).
    private static string? Stale(JsonObject status, DateTimeOffset now)
    {
        if (status["desk"] is not JsonObject desk || desk["open"] is not JsonValue open || open.GetValueKind() != System.Text.Json.JsonValueKind.True)
        {
            return "desk-stale: status.json does not say the desk is open (desk.open is not true): it closed, so it takes no order; nothing was written";
        }

        if (status["at_utc"] is not JsonValue at || !at.TryGetValue<string>(out var atText)
            || !DateTimeOffset.TryParse(atText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var written))
        {
            return "desk-stale: status.json has no at_utc, so its age is not known; nothing was written";
        }

        var age = (now - written).TotalSeconds;
        return age > StaleSeconds
            ? string.Create(CultureInfo.InvariantCulture, $"desk-stale: status.json is {age:0.#} s old (at_utc {atText}), over {StaleSeconds:0} s (TODO(m7-mcp-stale-s): ten of the desk's {OrderDesk.StatusSeconds:0} s writes): is the game still running?; nothing was written")
            : null;
    }

    /// <summary>
    /// Reads <c>outbox/&lt;id&gt;.json</c> every <paramref name="poll"/> until <paramref name="enough"/> says the report will do, or the time is up; a cancel ends
    /// it at once (the order stands either way).
    /// </summary>
    /// <param name="id">The order's id.</param>
    /// <param name="enough">True for a report the caller can answer with.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="poll">How often to look.</param>
    /// <param name="cancel">Ends the wait.</param>
    /// <returns>The last report read (null when the desk wrote none), and whether it was enough.</returns>
    public async Task<(JsonObject? Report, bool Enough)> WaitAsync(string id, Func<JsonObject, bool> enough, TimeSpan timeout, TimeSpan poll, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(enough);
        var until = _clock.GetUtcNow() + timeout;
        while (true)
        {
            var report = _run.Report(id);
            if (report is not null && enough(report))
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

    // status.character.guid as the desk writes it, "0x50000A12".
    private static bool TryGuid(JsonNode? node, out uint guid)
    {
        guid = 0;
        return node is JsonValue v && v.TryGetValue<string>(out var text) && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out guid) && guid != 0;
    }
}
